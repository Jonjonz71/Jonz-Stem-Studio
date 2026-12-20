"""Low-VRAM launcher for DeFormer (keeps the repo untouched).

Same CLI as deformer.cli (deformer-separate), but fits 8 GB GPUs:
  * attention / MLP / fusion are processed in independent row-chunks (never along the token axis),
    writing into a preallocated output (no list + torch.cat doubling),
  * the 12 stem decoders run in small slot groups (DEFORMER_SLOT_GROUP, default 1),
  * q/k are cast to the value dtype (bf16) and SDPA is pinned to flash / mem-efficient kernels,
  * prints "[progress] i/N" after every window.
Env: DEFORMER_SLOT_GROUP (1), DEFORMER_ROW_CHUNK (4), DEFORMER_CHUNK_TOKENS (8192),
     DEFORMER_FUSE_ROWS (16), DEFORMER_VRAM_FRACTION (unset).
Stem selection: --stems a,b (same as deformer-separate) and/or DEFORMER_ONLY_STEMS=a,b. Only those
     slots are decoded (the encoder + De-Mix bottleneck still see all 12, so quality is unchanged);
     other slots are left as zeros and are never written.
Silent stems: DEFORMER_SKIP_SILENT=1 skips writing stems without sufficient RMS activity at DEFORMER_SILENT_DB (-45).
"""
import os, sys, math
import torch
import torch.nn.functional as F
from torch.nn.attention import sdpa_kernel, SDPBackend
from deformer.model import deformer as _dm
from deformer.model import layers as _layers
from deformer.model import blocks as _blocks
from deformer.model.blocks import PerSlotReadout
from deformer import inference as _inf

GROUP = int(os.environ.get("DEFORMER_SLOT_GROUP", "1"))
ROW_CHUNK = int(os.environ.get("DEFORMER_ROW_CHUNK", "4"))
CHUNK_TOKENS = int(os.environ.get("DEFORMER_CHUNK_TOKENS", "8192"))
FUSE_ROWS = int(os.environ.get("DEFORMER_FUSE_ROWS", "16"))

SILENT_DB = float(os.environ.get("DEFORMER_SILENT_DB", "-45.0"))
SKIP_SILENT = os.environ.get("DEFORMER_SKIP_SILENT", "0").strip().lower() in ("1", "true", "yes", "on")


def _requested_stems():
    """Slot names asked for via --stems / --stems=... or DEFORMER_ONLY_STEMS (None = all)."""
    raw = None
    argv = sys.argv
    for i, a in enumerate(argv):
        if a == "--stems" and i + 1 < len(argv):
            raw = argv[i + 1]
        elif a.startswith("--stems="):
            raw = a.split("=", 1)[1]
    if not raw:
        raw = os.environ.get("DEFORMER_ONLY_STEMS")
    names = [s.strip() for s in (raw or "").split(",") if s.strip()]
    return names or None


ONLY_STEMS = _requested_stems()

_frac = os.environ.get("DEFORMER_VRAM_FRACTION")
if _frac and torch.cuda.is_available():
    torch.cuda.set_per_process_memory_fraction(float(_frac))


# ---- attention: explicit bf16 q/k/v + flash / mem-efficient SDPA -------------------------------
_SDPA_BACKENDS = [SDPBackend.FLASH_ATTENTION, SDPBackend.EFFICIENT_ATTENTION]


def _joint_attn_forward(self, x, ids):
    B, L, C = x.shape
    q, k, v = self.qkv(x).view(B, L, 3, self.num_heads, self.head_dim).permute(2, 0, 3, 1, 4)
    cos, sin = self.rope(ids)
    q = self.rope.rotate(self.q_norm(q), cos, sin).to(v.dtype)   # RMSNorm scale is fp32 -> would promote q/k
    k = self.rope.rotate(self.k_norm(k), cos, sin).to(v.dtype)
    if q.is_cuda:
        try:
            with sdpa_kernel(_SDPA_BACKENDS):
                o = F.scaled_dot_product_attention(q, k, v)
        except RuntimeError as e:
            if "out of memory" in str(e).lower():
                raise
            o = F.scaled_dot_product_attention(q, k, v)
    else:
        o = F.scaled_dot_product_attention(q, k, v)
    return self.out(o.transpose(1, 2).reshape(B, L, C))


_layers.JointAttention.forward = _joint_attn_forward


# ---- row-chunked residual attention (dim 0 rows are independent: B*Fr for time, B*T for freq) --
def _attn_forward(self, x):
    B = x.shape[0]
    if x.ndim < 3 or B <= ROW_CHUNK:
        return x + self.attn(self.norm(x), self.ids)
    out = None
    for lo in range(0, B, ROW_CHUNK):
        xs = x[lo:lo + ROW_CHUNK]
        r = xs + self.attn(self.norm(xs), self.ids)
        if out is None:
            out = torch.empty((B,) + tuple(r.shape[1:]), dtype=r.dtype, device=r.device)
        out[lo:lo + r.shape[0]].copy_(r)
        del r
    return out


# ---- position-wise MLP: chunk along the largest non-channel axis, preallocated output -----------
def _mlp_forward(self, x):
    shape = x.shape
    toks = x.numel() // shape[-1]
    if toks <= CHUNK_TOKENS:
        return x + self.mlp(self.norm(x))
    ax = max(range(x.ndim - 1), key=lambda a: shape[a])
    per = toks // shape[ax]
    step = max(1, CHUNK_TOKENS // per)
    out = None
    for lo in range(0, shape[ax], step):
        xs = x.narrow(ax, lo, min(step, shape[ax] - lo))
        r = xs + self.mlp(self.norm(xs))
        if out is None:
            out = torch.empty(shape, dtype=r.dtype, device=r.device)
        out.narrow(ax, lo, r.shape[ax]).copy_(r)
        del r
    return out


_layers.ResidualAttention.forward = _attn_forward
_layers.ResidualMLP.forward = _mlp_forward


# ---- fusion layer tiled along frequency rows ---------------------------------------------------
_orig_fuse = _blocks.JointFusionLayer._fuse


def _fuse_tiled(self, x, skip):
    B, C, Fr, T = x.shape
    if Fr <= FUSE_ROWS:
        return _orig_fuse(self, x, skip)
    out = None
    for lo in range(0, Fr, FUSE_ROWS):
        hi = min(Fr, lo + FUSE_ROWS)
        r = _orig_fuse(self, x[:, :, lo:hi, :], skip[:, :, lo:hi, :])
        if out is None:
            out = torch.empty((B, C, Fr, T), dtype=r.dtype, device=r.device)
        out[:, :, lo:hi, :].copy_(r)
        del r
    return out


_blocks.JointFusionLayer._fuse = _fuse_tiled


# ---- decoder: run the K stem decoders in small groups ------------------------------------------
def _decode_grouped(self, x, levels, rows_per_item, summed_readout=False):
    wanted = None
    if ONLY_STEMS and not summed_readout and rows_per_item > 1:
        names = list(self.cfg.sources)
        bad = [n for n in ONLY_STEMS if n not in names]
        if bad:
            raise SystemExit("Unknown stem name(s): " + ", ".join(bad) + ". Valid: " + ", ".join(names))
        wanted = sorted(names.index(n) for n in set(ONLY_STEMS))
    if wanted is None and (summed_readout or GROUP >= rows_per_item or rows_per_item <= 1):
        return _orig_decode(self, x, levels, rows_per_item, summed_readout)
    K = rows_per_item
    B = x.shape[0] // K
    xv = x.view(B, K, *x.shape[1:])
    slots_to_run = list(range(K)) if wanted is None else wanted
    groups = [slots_to_run[i:i + GROUP] for i in range(0, len(slots_to_run), GROUP)]
    outs = []
    for grp in groups:
        s = grp[0]
        g = len(grp)
        # slots in a group are consecutive unless a stem was skipped; run non-consecutive ones one by one
        if grp != list(range(s, s + g)):
            for j in grp:
                outs.append((j, _decode_slots(self, xv, levels, B, j, 1)))
            continue
        outs.append((s, _decode_slots(self, xv, levels, B, s, g)))
    first = outs[0][1]
    res = torch.zeros((B, K) + tuple(first.shape[2:]), dtype=first.dtype, device=first.device)
    for s, o in outs:
        res[:, s:s + o.shape[1]].copy_(o)
    return res.flatten(0, 1)


def _decode_slots(self, xv, levels, B, s, g):
    if True:
        xs = xv[:, s:s + g].flatten(0, 1)
        for fusion, upsample, (skip, sizes, sizes_in) in zip(self.fusions, self.upsamplers, reversed(levels)):
            sk = skip if g == 1 else skip.repeat_interleave(g, dim=0)
            xs = fusion(xs, sk)
            if isinstance(upsample, PerSlotReadout):
                v = xs.view(B, g, *xs.shape[1:])
                xs = torch.stack([upsample.slots[s + j](v[:, j], sizes, sizes_in) for j in range(g)], dim=1).flatten(0, 1)
            else:
                xs = upsample(xs, sizes, sizes_in)
        return xs.view(B, g, *xs.shape[1:])


_orig_decode = _dm.DeFormer._decode
_dm.DeFormer._decode = _decode_grouped

_orig_sep = _inf.Separator.separate_tensor


def _sep_progress(self, wav):
    seg = self.cfg.segment_samples
    n = max(wav.shape[-1], seg)
    total = math.ceil(len(self._window_starts(n)) / self.batch_size)
    state = {"i": 0}
    fwd = self.model.forward

    def counted(*a, **k):
        out = fwd(*a, **k)
        state["i"] += 1
        print(f"[progress] {state['i']}/{total}", flush=True)
        return out

    self.model.forward = counted
    try:
        return _orig_sep(self, wav)
    finally:
        self.model.forward = fwd


_inf.Separator.separate_tensor = _sep_progress

# ---- stem writing: peak report + optional silent-stem skipping ----------------------------------
_stats = {"written": 0, "skipped": 0}


def _activity(wav, sample_rate, threshold):
    """Measure half-second RMS across channels. Never trim a retained track."""
    if not wav.numel():
        return False, float("-inf"), 0.0
    block = max(1, sample_rate // 2)
    samples = wav.shape[-1]
    audio = wav.detach().reshape(-1, samples)
    # Pad only the last window so a tiny tail cannot dominate the result.
    powers = []
    for chunk in audio.split(block * 64, dim=-1):
        if samples > block and chunk.size(-1) % block:
            chunk = F.pad(chunk, (0, -chunk.size(-1) % block))
        frames = chunk.float().reshape(audio.size(0), -1, min(block, samples))
        powers.append(frames.square().mean(dim=(0, 2)))
    levels = torch.cat(powers)
    peak = float(levels.max())
    db = 10 * math.log10(peak) if peak > 0 else float("-inf")
    active = int((levels >= 10 ** (threshold / 10)).sum())
    needed = min(6, max(1, samples // block))
    return active >= needed or db >= threshold + 12, db, min(active * block, samples) / sample_rate


def _install_writer():
    from deformer import cli as _cli
    _orig_write = _cli.write_audio

    def write_audio(path, wav, sample_rate, subtype="FLOAT"):
        name = os.path.splitext(os.path.basename(str(path)))[0]
        keep, db, seconds = _activity(wav, sample_rate, SILENT_DB)
        detail = f"max window {db:.1f} dB RMS, {seconds:.1f}s at or above {SILENT_DB:g} dB"
        if SKIP_SILENT and not keep:
            _stats["skipped"] += 1
            print(f"Skipped quiet stem: {name} ({detail})", flush=True)
            return
        _stats["written"] += 1
        print(f"Stem {name}: {detail}", flush=True)
        _orig_write(path, wav, sample_rate, subtype)

    _cli.write_audio = write_audio
    return _cli


if __name__ == "__main__":
    _cli = _install_writer()
    _cli.main()
    if SKIP_SILENT and _stats["written"] == 0 and _stats["skipped"] > 0:
        print(f"All stems were below {SILENT_DB:.0f} dB - the input looks silent, so nothing was written.", flush=True)
