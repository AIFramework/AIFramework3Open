"""Эталоны sklearn для AIFramework.UnitTests (волна 6, остаток Н6): GaussianNB, LogisticRegression, KNeighborsClassifier.

Запуск: py -3 Tools/MathGolden/export_ml_classic_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/ml_classic.json
"""
import json
import os

import numpy as np
from sklearn.datasets import make_blobs
from sklearn.linear_model import LogisticRegression
from sklearn.naive_bayes import GaussianNB
from sklearn.neighbors import KNeighborsClassifier

rng = np.random.default_rng(11)
out = {}

# Наивный Байес: 3 класса × 4 признака; и 300 признаков — прежний код отдавал равномерное распределение
x, y = make_blobs(n_samples=120, centers=3, n_features=4, cluster_std=1.5, random_state=2)
probe = x[:10] + rng.normal(size=(10, 4))
nb = GaussianNB().fit(x, y)
out["nb"] = {"x": x.tolist(), "y": y.tolist(), "probe": probe.tolist(), "proba": nb.predict_proba(probe).tolist()}

xw, yw = make_blobs(n_samples=60, centers=2, n_features=300, cluster_std=4.0, random_state=5)
probe_w = xw[:5] + rng.normal(size=(5, 300))
nbw = GaussianNB().fit(xw, yw)
out["nb_wide"] = {"x": xw.tolist(), "y": yw.tolist(), "probe": probe_w.tolist(), "proba": nbw.predict_proba(probe_w).tolist()}

# Логит с L2: C = 1 и C = 0,1; признаки перекрываются, чтобы оптимум был внутренним
xl, yl = make_blobs(n_samples=150, centers=2, n_features=3, cluster_std=2.5, random_state=8)
out["logit"] = {"x": xl.tolist(), "y": yl.tolist()}
for c in (1.0, 0.1):
    m = LogisticRegression(C=c, tol=1e-12, max_iter=10000).fit(xl, yl)
    out["logit"][f"C{c}"] = {"intercept": float(m.intercept_[0]), "coef": m.coef_[0].tolist(),
                             "proba": m.predict_proba(xl[:8])[:, 1].tolist()}

# kNN, k = 5, евклидово расстояние, перебор
xk, yk = make_blobs(n_samples=90, centers=3, n_features=2, cluster_std=2.0, random_state=9)
probe_k = rng.uniform(xk.min(0), xk.max(0), size=(25, 2))
knn = KNeighborsClassifier(n_neighbors=5, algorithm="brute").fit(xk, yk)
out["knn"] = {"x": xk.tolist(), "y": yk.tolist(), "probe": probe_k.tolist(),
              "predict": knn.predict(probe_k).tolist(), "proba": knn.predict_proba(probe_k).tolist()}

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "ml_classic.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path))
