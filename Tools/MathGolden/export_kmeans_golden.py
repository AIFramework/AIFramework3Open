"""Эталон k-средних sklearn для AIFramework.UnitTests (волна 6, Н6).

Запуск: py -3 Tools/MathGolden/export_kmeans_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/kmeans.json
"""
import json
import os

import numpy as np
from sklearn.cluster import KMeans
from sklearn.datasets import make_blobs

cases = {}
for name, (n, k, std, seed) in {"blobs4": (300, 4, 1.0, 0), "overlap5": (400, 5, 2.5, 3)}.items():
    x, _ = make_blobs(n_samples=n, centers=k, cluster_std=std, random_state=seed)
    model = KMeans(n_clusters=k, n_init=50, random_state=0, algorithm="lloyd", tol=0).fit(x)
    order = np.lexsort((model.cluster_centers_[:, 1], model.cluster_centers_[:, 0]))
    cases[name] = {"k": k, "x": x.tolist(), "inertia": float(model.inertia_),
                   "centers": model.cluster_centers_[order].tolist()}

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "kmeans.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(cases, f)
print("written", os.path.abspath(path), {k: v["inertia"] for k, v in cases.items()})
