t=False)
            else:
                h = block(h)
        # Back to the trunk width, with a per-slot channel affine (FiLM) for the shared decoder.
        return self.contract(h) * self.affine_scale + self.affine_shift


class PerSlotReadout(nn.Module):
    """K independent band-split up-samplers for the last decoder stage (K folded on batch).

    Weights are scaled by 1/sqrt(K) at init so the readout starts at the scale
    of a single `dims[0] * K`-channel readout.
    """

    def __init__(self, channels_in: int, channels_out: int, bands: tp.Sequence[BandSpec], n_slots: int):
        super().__init__()
        self.slots = nn.ModuleList([BandSplitUp(channels_in, channels_out, bands)
                                    for _ in range(n_slots)])
        with torch.no_grad():
            for param in self.slots.parameters():
                param.mul_(1 / math.sqrt(n_slots))

    def forward(self, x: torch.Tensor, sizes: list, sizes_out: list) -> torch.Tensor:
        """x [B*K, Cin, Fr', T] -> [B*K, Cout, Fr, T]."""
        xs = x.view(-1, len(self.slots), *x.shape[1:])
        out = [up(xs[:, k], sizes, sizes_out) for k, up in enumerate(self.slots)]
        return torch.stack(out, dim=1).flatten(0, 1)

    def forward_summed(self, x: torch.Tensor, sizes: list, sizes_out: list) -> torch.Tensor:
        """Sum of all K readouts of one tensor: x [B, Cin, Fr', T] -> [B, Cout, Fr, T]."""
        return sum(up(x, sizes, sizes_out) for up in self.slots)
