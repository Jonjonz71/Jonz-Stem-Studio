import os,sys,subprocess
from pathlib import Path
from checkpoints import verify

def preset(free,total):
    if total < 5: return "Minimal",4,2048
    if total < 7.5 or free < 6.5: return "Compact",8,4096
    return "Balanced",16,8192

def probe():
    import torch
    if not torch.cuda.is_available() or not torch.cuda.is_bf16_supported(including_emulation=False):
        raise RuntimeError("Check your NVIDIA driver. This beta needs CUDA and native BF16 hardware.")
    free,total=[v/2**30 for v in torch.cuda.mem_get_info()]
    name,rows,tokens=preset(free,total)
    env=os.environ
    env.setdefault("DEFORMER_VRAM_FRACTION","0.93")
    rows=env.setdefault("DEFORMER_FUSE_ROWS",str(rows))
    tokens=env.setdefault("DEFORMER_CHUNK_TOKENS",str(tokens))
    driver="unknown"
    try:
        driver=subprocess.check_output(["nvidia-smi","--query-gpu=driver_version","--format=csv,noheader"],text=True,timeout=5,stderr=subprocess.DEVNULL).splitlines()[0]
    except (OSError,subprocess.SubprocessError,IndexError):
        pass
    print(f"{torch.cuda.get_device_name()} | {free:.1f}/{total:.1f} GiB free | {name}")
    print(f"Driver {driver} | Fusion rows {rows} | Tokens {tokens} | VRAM cap {env['DEFORMER_VRAM_FRACTION']}")
    if total<5: print("Under 5 GiB. Even Small may run out of memory.")
    elif total<7.5: print("Use Small. Medium requires an 8 GB class card in this beta.")
    else: print("Small recommended for speed. Medium available.")
    return total

def read_selection(path):
    import torch, soundfile as sf, numpy as np
    start,end=map(int,os.environ["JONZ_RANGE_MS"].split(","))
    with sf.SoundFile(path) as f:
        sr=f.samplerate
        if not 0<=start<end<=round(len(f)*1000/sr):
            raise ValueError("Selection is outside this track.")
        first=round(start*sr/1000)
        last=len(f) if end==round(len(f)*1000/sr) else round(end*sr/1000)
        if last<=first: raise ValueError("Selection too short.")
        f.seek(first)
        data=f.read(last-first,dtype="float32",always_2d=True)
        if len(data)!=last-first: raise ValueError("Incomplete selection.")
    print(f"Processing only {len(data)/sr:.3f} seconds",flush=True)
    return torch.from_numpy(np.ascontiguousarray(data.T)),sr

def main():
    total=probe()
    if sys.argv[1:]==["--probe"]: return
    model=Path(sys.argv[sys.argv.index("--ckpt")+1])
    if total<7.5 and model.name=="deformer_m.pt":
        raise RuntimeError("Select Small. Medium needs an 8 GB class GPU.")
    verify(model)
    import torch
    from run_lowvram import _install_writer, _stats, SKIP_SILENT
    try:
        cli=_install_writer()
        if os.environ.get("JONZ_RANGE_MS"):
            cli.read_audio=read_selection
        cli.main()
    except torch.cuda.OutOfMemoryError:
        raise SystemExit("GPU memory exhausted. Close other GPU apps and try Small with one stem.")
    print(f"Peak reserved GPU memory {torch.cuda.max_memory_reserved()/2**30:.2f} GiB")
    if SKIP_SILENT and not _stats["written"]:
        print("All stems fell below the silence threshold. Try keeping all 12.")

if __name__=="__main__":
    try: main()
    except (RuntimeError,ImportError,OSError,ValueError) as e: sys.exit(str(e))
