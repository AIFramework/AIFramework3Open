"""Эталоны sklearn для разбиения выборки (волна 6, № 49, 50): train_test_split, KFold, StratifiedKFold.

Сравниваются номера объектов без перемешивания — там алгоритм определяет ответ целиком; с перемешиванием у numpy
другой генератор, и сверяются только свойства разбиения (тесты C#).

Запуск: py -3 Tools/MathGolden/export_data_split_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/data_split.json
"""
import json
import math
import os

import numpy as np
from sklearn.model_selection import KFold, StratifiedKFold, train_test_split

out = {"train_test": [], "kfold": [], "stratified": []}

# Доли на границе округления: 0,3 · 10, 0,1 · 3, 0,25 · 7, 1/3 · 9 — ⌈доля · n⌉ в двоичной арифметике.
for n, test in [(10, 0.25), (10, 0.3), (3, 0.1), (7, 0.25), (9, 1 / 3), (12, 0.5), (5, 0.7)]:
    idx = np.arange(n)
    tr, te = train_test_split(idx, test_size=test, shuffle=False)
    assert len(te) == math.ceil(test * n)
    out["train_test"].append({"n": n, "test": test, "train_idx": tr.tolist(), "test_idx": te.tolist()})

for n, k in [(10, 3), (7, 7), (11, 4), (5, 2)]:
    assignment = np.empty(n, dtype=int)
    for fold, (_, te) in enumerate(KFold(n_splits=k).split(np.zeros(n))):
        assignment[te] = fold
    out["kfold"].append({"n": n, "k": k, "assignment": assignment.tolist()})

rng = np.random.default_rng(3)
cases = [
    ([1, 1, 0, 2, 0, 1, 1, 0, 2, 2, 1, 0, 0, 1], 3),
    ([0] * 7 + [1] * 3, 3),
    (rng.integers(0, 4, size=40).tolist(), 5),
    ([5, -1, 5, 5, -1, 7, 7, 5, -1, 7, 5, 5], 2),
]
for labels, k in cases:
    y = np.asarray(labels)
    assignment = np.empty(len(y), dtype=int)
    for fold, (_, te) in enumerate(StratifiedKFold(n_splits=k).split(np.zeros(len(y)), y)):
        assignment[te] = fold
    out["stratified"].append({"labels": [int(v) for v in labels], "k": k, "assignment": assignment.tolist()})

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "data_split.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f, indent=1)
print("written", os.path.normpath(path))
