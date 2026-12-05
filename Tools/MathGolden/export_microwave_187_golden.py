"""Эталоны реестра № 187 для AIFramework.UnitTests (волна 7): билинейная интерполяция (scipy),
ln det эрмитовой матрицы (numpy.linalg.slogdet), квантиль типа 1 (numpy.quantile, inverted_cdf).

Запуск: py -3 Tools/MathGolden/export_microwave_187_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/microwave_187.json
"""
import json
import os

import numpy as np
from scipy.interpolate import RegularGridInterpolator

rng = np.random.default_rng(187)

# Билинейная интерполяция: сетка 5 x 7, узлы — номера строк и столбцов
grid = rng.normal(size=(5, 7))
points = np.column_stack([rng.uniform(0, 4, 40), rng.uniform(0, 6, 40)])
points = np.vstack([points, [[0, 0], [4, 6], [4, 0], [0, 6], [2, 3], [3.999999, 5.5]]])
interp = RegularGridInterpolator((np.arange(5), np.arange(7)), grid, method="linear")
bilinear = {"grid": grid.tolist(), "points": points.tolist(), "values": interp(points).tolist()}

# ln det эрмитовой положительно определённой матрицы: I + s·H·Hᴴ, как матрица Грама канала MIMO
hermitian = []
for n, scale in [(1, 3.0), (2, 0.5), (4, 10.0), (8, 100.0)]:
    h = rng.normal(size=(n, n + 2)) + 1j * rng.normal(size=(n, n + 2))
    a = np.eye(n) + scale * h @ h.conj().T
    sign, logdet = np.linalg.slogdet(a)
    assert abs(sign - 1) < 1e-12
    hermitian.append({"re": a.real.tolist(), "im": a.imag.tolist(), "logdet": float(logdet)})

# Квантиль типа 1 (обращение функции распределения), в том числе на уровнях с n·q целым
values = rng.normal(size=25)
levels = [0.0, 0.04, 0.05, 0.1, 0.2, 0.5, 0.52, 0.9, 0.95, 0.96, 1.0]
quantile = {"values": values.tolist(), "levels": levels,
            "expected": [float(np.quantile(values, q, method="inverted_cdf")) for q in levels]}

out = {"bilinear": bilinear, "hermitian": hermitian, "quantile": quantile}
path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "microwave_187.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path))
