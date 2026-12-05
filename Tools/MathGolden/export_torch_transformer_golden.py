"""Эталон пресета PyTorch для слоёв трансформера V2 (волна 7, решение В1): torch.nn.TransformerEncoderLayer и
TransformerDecoderLayer с умолчаниями PyTorch (Post-LN, ReLU, batch_first=False — вход (T, B, E)), dropout
выключен (eval).
Веса выгружаются под именами V2 (self_attn.q_proj.weight, ffn.up.weight, norm1.weight …): in_proj_weight PyTorch
режется на q, k, v. Декодер — с причинной маской цели (tgt_is_causal=True), как умолчание V2.

Запуск (из папки, где виден torch): py -3 Tools/MathGolden/export_torch_transformer_golden.py
-> Tests/NNW.V2.Tests/Golden/torch_transformer.json
"""
import json
import os

import torch

torch.manual_seed(7)
d, heads, ff, batch, t_len, s_len = 8, 2, 16, 2, 5, 4


def attention(prefix, mha, out):
    w = mha.in_proj_weight.detach()
    b = mha.in_proj_bias.detach()
    for i, name in enumerate(["q_proj", "k_proj", "v_proj"]):
        out[f"{prefix}.{name}.weight"] = w[i * d:(i + 1) * d]
        out[f"{prefix}.{name}.bias"] = b[i * d:(i + 1) * d]
    out[f"{prefix}.out_proj.weight"] = mha.out_proj.weight.detach()
    out[f"{prefix}.out_proj.bias"] = mha.out_proj.bias.detach()


def common(layer, out, norms):
    out["ffn.up.weight"] = layer.linear1.weight.detach()
    out["ffn.up.bias"] = layer.linear1.bias.detach()
    out["ffn.down.weight"] = layer.linear2.weight.detach()
    out["ffn.down.bias"] = layer.linear2.bias.detach()
    for n in norms:
        norm = getattr(layer, n)
        out[f"{n}.weight"] = norm.weight.detach()
        out[f"{n}.bias"] = norm.bias.detach()


def dump(state):
    return {k: {"shape": list(v.shape), "data": v.flatten().tolist()} for k, v in state.items()}


enc = torch.nn.TransformerEncoderLayer(d, heads, dim_feedforward=ff).eval()
enc_state = {}
attention("self_attn", enc.self_attn, enc_state)
common(enc, enc_state, ["norm1", "norm2"])
x = torch.randn(t_len, batch, d)
with torch.no_grad():
    y = enc(x)

dec = torch.nn.TransformerDecoderLayer(d, heads, dim_feedforward=ff).eval()
dec_state = {}
attention("self_attn", dec.self_attn, dec_state)
attention("cross_attn", dec.multihead_attn, dec_state)
common(dec, dec_state, ["norm1", "norm2", "norm3"])
tgt = torch.randn(t_len, batch, d)
memory = torch.randn(s_len, batch, d)
mask = torch.nn.Transformer.generate_square_subsequent_mask(t_len)
with torch.no_grad():
    z = dec(tgt, memory, tgt_mask=mask, tgt_is_causal=True)

out = {
    "torch": torch.__version__, "d_model": d, "heads": heads, "ff": ff,
    "encoder": {"state": dump(enc_state), "x": x.flatten().tolist(), "y": y.flatten().tolist(), "shape": list(x.shape)},
    "decoder": {"state": dump(dec_state), "tgt": tgt.flatten().tolist(), "memory": memory.flatten().tolist(),
                "z": z.flatten().tolist(), "tgt_shape": list(tgt.shape), "memory_shape": list(memory.shape)},
}
path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Tests", "NNW.V2.Tests", "Golden", "torch_transformer.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path))
