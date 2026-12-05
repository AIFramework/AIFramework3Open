"""Эталон эластичной сети sklearn для AIFramework.UnitTests (волна 7, реестр № 75).

Запуск: py -3 Tools/MathGolden/export_elastic_net_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/elastic_net.json
"""
import json
import os

import numpy as np
from sklearn.linear_model import ElasticNet

rng = np.random.default_rng(75)
n, p = 80, 6
x = rng.normal(size=(n, p)) * np.array([1.0, 2.0, 0.5, 3.0, 1.0, 10.0]) + np.array([0, 5, -2, 0, 100, 0])
true = np.array([1.5, 0.0, -2.0, 0.0, 0.7, 0.0])
y = 3.0 + x @ true + rng.normal(scale=0.5, size=n)

cases = []
for alpha, ratio in [(0.1, 0.5), (0.5, 1.0), (0.05, 0.2), (1.0, 0.9), (2.0, 0.1)]:
    m = ElasticNet(alpha=alpha, l1_ratio=ratio, tol=1e-12, max_iter=100000, fit_intercept=True).fit(x, y)
    cases.append({"alpha": alpha, "l1_ratio": ratio, "coef": m.coef_.tolist(), "intercept": float(m.intercept_)})

out = {"x": x.tolist(), "y": y.tolist(), "cases": cases}
path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "elastic_net.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path))
