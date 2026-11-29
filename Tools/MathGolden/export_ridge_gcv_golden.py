"""Эталон обобщённой перекрёстной проверки (GCV) гребневой регрессии для OrdinaryLeastSquares.SelectRidge.

    py Tools/MathGolden/export_ridge_gcv_golden.py

GCV(λ) = n·RSS(λ)/(n − tr H(λ))², свободный член не штрафуется, штраф в стандартизованных единицах:
λ·Σ(s_j·b_j)², s_j — СКО столбца (делитель n). Считается прямо по определению: H(λ) строится явно,
β(λ) = (XcᵀXc + λ·diag(s²))⁻¹Xcᵀyc. Результат: Tests/unit/AIFramework.UnitTests/Golden/ridge_gcv.json.
"""
import json
from pathlib import Path

import numpy as np

REPO = Path(__file__).resolve().parents[2]
OUT = REPO / 'Tests' / 'unit' / 'AIFramework.UnitTests' / 'Golden' / 'ridge_gcv.json'


def gcv_scores(x, y, grid, standardized):
    n = len(y)
    xc = x - x.mean(axis=0)
    yc = y - y.mean()
    s = xc.std(axis=0)
    penalty = np.diag(s ** 2) if standardized else np.eye(x.shape[1])
    scores, dfs = [], []
    for lam in grid:
        inverse = np.linalg.inv(xc.T @ xc + lam * penalty)
        hat = xc @ inverse @ xc.T
        residual = yc - hat @ yc
        df = 1 + np.trace(hat)
        scores.append(float(n * residual @ residual / (n - df) ** 2))
        dfs.append(float(df))
    return scores, dfs


def main():
    rng = np.random.default_rng(20261130)
    n = 80
    base = rng.normal(size=(n, 1))
    # Почти коллинеарные столбцы разного масштаба: гребень здесь осмыслен, а масштаб важен
    x = np.column_stack([base[:, 0], 1000 * (base[:, 0] + 0.05 * rng.normal(size=n)), 0.01 * rng.normal(size=n)])
    y = 2 + 1.5 * x[:, 0] + 0.001 * x[:, 1] + 30 * x[:, 2] + rng.normal(size=n)
    grid = [float(n * 10 ** (-6 + 0.25 * e)) for e in range(33)]

    cases = []
    for standardized in (True, False):
        g = grid if standardized else [float(v) for v in np.logspace(-4, 6, 41)]
        scores, dfs = gcv_scores(x, y, g, standardized)
        best = int(np.argmin(scores))
        cases.append({'standardized': standardized, 'grid': g, 'scores': scores, 'dfs': dfs,
                      'best_ridge': g[best], 'best_score': scores[best]})

    OUT.write_text(json.dumps({'x': x.tolist(), 'y': y.tolist(), 'cases': cases}, indent=1), encoding='utf-8')
    print('ok', OUT)


if __name__ == '__main__':
    main()
