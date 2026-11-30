"""Эталон sklearn.svm.SVC для AIFramework.UnitTests (волна 6, Н6): двойственная задача, ядра linear/rbf/poly.

Запуск: py -3 Tools/MathGolden/export_svm_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/svm.json
"""
import json
import os

import numpy as np
from sklearn.datasets import make_blobs
from sklearn.svm import SVC

out = {}
x2, y2 = make_blobs(n_samples=80, centers=2, cluster_std=2.2, random_state=4)
x3, y3 = make_blobs(n_samples=90, centers=3, cluster_std=1.8, random_state=7)
probe = np.random.default_rng(1).normal(size=(15, 2)) * 4
for kernel in ("linear", "rbf", "poly"):
    for name, x, y in (("bin", x2, y2), ("tri", x3, y3)):
        m = SVC(C=1.0, kernel=kernel, gamma="scale", degree=3, coef0=0.5, tol=1e-8).fit(x, y)
        p = probe + x.mean(axis=0)
        out[f"{kernel}_{name}"] = {
            "x": x.tolist(), "y": y.tolist(), "probe": p.tolist(),
            "predict": m.predict(p).tolist(),
            "decision": (m.decision_function(p).tolist() if name == "bin" else None),
            "n_support": int(m.n_support_.sum()), "gamma": float(m._gamma),
            "train_predict": m.predict(x).tolist(),
        }

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "svm.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path), {k: v["n_support"] for k, v in out.items()})
