"""Эталоны обучения PyTorch для NNW.V2.Tests (волна 6, Н1/Н5): оптимизаторы, планировщики шага, GELU.

Запуск: py -3 Tools/MathGolden/export_torch_training_golden.py
Пишет Tests/NNW.V2.Tests/Golden/torch_training.json. Счёт в float64; тест сравнивает float32-реализацию V2.
"""
import json
import math
import os

import torch

torch.set_default_dtype(torch.float64)
THETA0 = [1.5, -2.0, 0.3, 0.8]
COEF = [1.0, 3.0, 0.5, 2.0]
STEPS = 10


def trajectory(make):
    theta = torch.tensor(THETA0, requires_grad=True)
    coef = torch.tensor(COEF)
    opt = make([theta])
    out = []
    for _ in range(STEPS):
        opt.zero_grad()
        loss = (coef * theta * theta).sum()
        loss.backward()
        opt.step()
        out.append(theta.detach().tolist())
    return out


optimizers = {
    "adam": trajectory(lambda p: torch.optim.Adam(p, lr=0.1)),
    "adam_amsgrad": trajectory(lambda p: torch.optim.Adam(p, lr=0.1, amsgrad=True)),
    "nadam": trajectory(lambda p: torch.optim.NAdam(p, lr=0.1)),
    "radam": trajectory(lambda p: torch.optim.RAdam(p, lr=0.1)),
    "sgd_dampening": trajectory(lambda p: torch.optim.SGD(p, lr=0.1, momentum=0.9, dampening=0.5)),
    "sgd_nesterov": trajectory(lambda p: torch.optim.SGD(p, lr=0.05, momentum=0.9, nesterov=True)),
}


def lrs(make, steps, metrics=None):
    p = torch.zeros(1, requires_grad=True)
    opt = torch.optim.SGD([p], lr=0.1)
    sched = make(opt)
    out = [opt.param_groups[0]["lr"]]
    for k in range(steps):
        opt.step()
        if metrics is None:
            sched.step()
        else:
            sched.step(metrics[k])
        out.append(opt.param_groups[0]["lr"])
    return out


S = torch.optim.lr_scheduler
plateau_metrics = [1.0, 0.9, 0.9, 0.9, 0.9, 0.85, 0.85, 0.85, 0.85, 0.85]
schedulers = {
    "step": lrs(lambda o: S.StepLR(o, step_size=3, gamma=0.5), 12),
    "multistep": lrs(lambda o: S.MultiStepLR(o, milestones=[2, 5], gamma=0.1), 12),
    "exponential": lrs(lambda o: S.ExponentialLR(o, gamma=0.9), 12),
    "cosine": lrs(lambda o: S.CosineAnnealingLR(o, T_max=5), 12),
    "warm_restarts": lrs(lambda o: S.CosineAnnealingWarmRestarts(o, T_0=3, T_mult=2), 12),
    "linear": lrs(lambda o: S.LinearLR(o, start_factor=1 / 3, total_iters=4), 12),
    "onecycle": lrs(lambda o: S.OneCycleLR(o, max_lr=0.1, total_steps=20, cycle_momentum=False), 20),
    "plateau": lrs(lambda o: S.ReduceLROnPlateau(o, factor=0.5, patience=2), len(plateau_metrics), plateau_metrics),
}

x = torch.linspace(-4, 4, 33, requires_grad=True)
gelu = {"x": x.detach().tolist()}
for mode in ("none", "tanh"):
    y = torch.nn.functional.gelu(x, approximate=mode)
    (g,) = torch.autograd.grad(y.sum(), x)
    gelu[mode] = {"y": y.detach().tolist(), "dy": g.tolist()}

out = {"theta0": THETA0, "coef": COEF, "optimizers": optimizers, "schedulers": schedulers,
       "plateau_metrics": plateau_metrics, "gelu": gelu, "torch": torch.__version__}
path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "NNW.V2.Tests", "Golden", "torch_training.json")
os.makedirs(os.path.dirname(path), exist_ok=True)
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f, indent=1)
print("written", os.path.abspath(path))
