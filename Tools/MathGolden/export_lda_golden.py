"""Эталон LDA Фишера sklearn для AIFramework.UnitTests (волна 6, Н6).

Запуск: py -3 Tools/MathGolden/export_lda_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/lda.json
"""
import json
import os

import numpy as np
from sklearn.discriminant_analysis import LinearDiscriminantAnalysis

rng = np.random.default_rng(6)
means = np.array([[0.0, 0.0, 0.0], [2.0, 1.0, -1.0], [-1.0, 2.5, 1.0]])
cov = np.array([[1.0, 0.4, 0.1], [0.4, 1.5, -0.3], [0.1, -0.3, 0.8]])
x = np.vstack([rng.multivariate_normal(m, cov, size=n) for m, n in zip(means, (40, 55, 35))])
y = np.repeat([0, 1, 2], (40, 55, 35))
model = LinearDiscriminantAnalysis(solver="lsqr").fit(x, y)
probe = rng.normal(size=(12, 3)) * 2

out = {"x": x.tolist(), "y": y.tolist(), "probe": probe.tolist(),
       "proba": model.predict_proba(probe).tolist(), "predict": model.predict(probe).tolist(),
       "coef": model.coef_.tolist(), "intercept": model.intercept_.tolist()}
path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "lda.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path))
