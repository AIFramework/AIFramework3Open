"""Эталоны плотной линейной алгебры: LU, определитель, обратная, решение, SVD, Кабш, PCA.

Запуск: py Tools/MathGolden/export_linalg_golden.py
Результат: Tests/unit/AIFramework.UnitTests/Golden/linalg.json

Эталоны: scipy.linalg.lu (та же схема частичного выбора, что у getrf), numpy.linalg.det/inv/solve/svd,
алгоритм Кабша на numpy, sklearn.decomposition.PCA.
"""
import json
import math
import os

import numpy as np
import scipy
import scipy.linalg
import sklearn
from sklearn.decomposition import PCA

rng = np.random.default_rng(20261129)


def mat(a):
    return [[float(v) for v in row] for row in np.asarray(a)]


# ---------------------------------------------------------------- LU, det, inv, solve
lu_cases = []


def lu_case(name, a, b=None):
    a = np.asarray(a, dtype=float)
    n = a.shape[0]
    if b is None:
        b = rng.normal(size=n)
    p, l, u = scipy.linalg.lu(a)  # a = p @ l @ u
    # перестановка в виде «номер исходной строки на i-м месте»: (pᵀ a)[i] = a[perm[i]]
    perm = [int(np.argmax(p[:, i])) for i in range(n)]
    case = dict(name=name, a=mat(a), b=[float(v) for v in b], perm=perm, l=mat(l), u=mat(u),
                det=float(np.linalg.det(a)))
    rank = int(np.linalg.matrix_rank(a))
    case["singular"] = rank < n
    if rank == n:
        case["cond"] = float(np.linalg.cond(a))
        case["inv"] = mat(np.linalg.inv(a))
        case["x"] = [float(v) for v in np.linalg.solve(a, b)]
    else:
        # номер (с нуля) первого столбца, линейно зависящего от предыдущих
        col = next(j for j in range(1, n + 1) if np.linalg.matrix_rank(a[:, :j]) < j) - 1
        case["dependent_column"] = col
    lu_cases.append(case)


lu_case("обычная 4×4", rng.normal(size=(4, 4)))
lu_case("нужна перестановка", [[0.0, 2.0, 1.0], [1.0, 1.0, 0.0], [3.0, 0.0, 1.0]])
lu_case("Гильберт 8", [[1.0 / (i + j + 1) for j in range(8)] for i in range(8)])
lu_case("сдвиг 1e8", 1e8 + rng.normal(size=(4, 4)) * np.array([1.0, 10.0, 100.0, 1000.0]))
lu_case("малый масштаб 1e-6·I + шум", 1e-6 * (np.eye(3) + 0.1 * rng.normal(size=(3, 3))))
lu_case("вырожденная 1..9", [[1.0, 2.0, 3.0], [4.0, 5.0, 6.0], [7.0, 8.0, 9.0]])
lu_case("вырожденная: третий столбец = первый + второй",
        [[1.0, 2.0, 3.0, 0.5], [2.0, -1.0, 1.0, 1.0], [0.5, 4.0, 4.5, 2.0], [3.0, 3.0, 6.0, -1.0]])
lu_case("нулевой столбец", [[1.0, 0.0, 2.0], [3.0, 0.0, 1.0], [4.0, 0.0, 5.0]])

# ---------------------------------------------------------------- SVD
svd_cases = []
for name, a in [
    ("3×3", rng.normal(size=(3, 3))),
    ("6×3 высокая", rng.normal(size=(6, 3))),
    ("4×4 ранг 2", rng.normal(size=(4, 2)) @ rng.normal(size=(2, 4))),
    ("5×3 разный масштаб столбцов", rng.normal(size=(5, 3)) * np.array([1e-3, 1.0, 1e3])),
    ("уже убывающий порядок не задан: diag(1, 5, 3)", np.diag([1.0, 5.0, 3.0])),
]:
    s = np.linalg.svd(a, compute_uv=False)
    svd_cases.append(dict(name=name, a=mat(a), sigma=[float(v) for v in s]))


# ---------------------------------------------------------------- Кабш
def kabsch_rmsd(p, q):
    p = np.asarray(p)
    q = np.asarray(q)
    pc, qc = p - p.mean(0), q - q.mean(0)
    u, s, vt = np.linalg.svd(pc.T @ qc)
    d = np.sign(np.linalg.det(vt.T @ u.T))
    r = vt.T @ np.diag([1, 1, d]) @ u.T
    return float(np.sqrt((((r @ pc.T).T - qc) ** 2).sum() / len(p)))


def rand_rot():
    q, r = np.linalg.qr(rng.normal(size=(3, 3)))
    q = q @ np.diag(np.sign(np.diag(r)))
    if np.linalg.det(q) < 0:
        q[:, 0] = -q[:, 0]
    return q


kabsch_cases = []


def kabsch_case(name, p, q):
    kabsch_cases.append(dict(name=name, p=mat(p), q=mat(q), rmsd=kabsch_rmsd(p, q)))


p25 = rng.normal(size=(25, 3)) * 8
q25 = (rand_rot() @ p25.T).T + rng.normal(size=3) * 20 + rng.normal(size=(25, 3)) * 0.8
kabsch_case("поворот с шумом, 25 атомов", p25, q25)
kabsch_case("зеркальная пара, 25 атомов", p25, q25 * np.array([1, 1, -1]))
helix = np.array([[2.3 * math.cos(1.745 * i), 2.3 * math.sin(1.745 * i), 1.5 * i] for i in range(12)])
kabsch_case("правая спираль против левой", helix, helix * np.array([1, 1, -1]))
rr = rand_rot()
flat = np.array([[0.0, 0, 0], [3.8, 0, 0], [3.8, 3.8, 0], [0, 3.8, 0], [1.0, 2.0, 0]])
kabsch_case("плоская фигура, поворот", flat, (rr @ flat.T).T + np.array([3.0, -2.0, 7.0]))
line = np.array([[0.0, 0, 0], [3.8, 0, 0], [7.6, 0, 0], [11.4, 0, 0]])
kabsch_case("прямая, поворот", line, (rr @ line.T).T + np.array([3.0, -2.0, 7.0]))

# ---------------------------------------------------------------- PCA (sklearn)
pca_cases = []


def pca_case(name, x, k=None):
    x = np.asarray(x, dtype=float)
    model = PCA(n_components=k, svd_solver="full").fit(x)
    pca_cases.append(dict(
        name=name, x=mat(x), k=k if k is not None else x.shape[1],
        mean=[float(v) for v in model.mean_],
        explained_variance=[float(v) for v in model.explained_variance_],
        explained_variance_ratio=[float(v) for v in model.explained_variance_ratio_],
        components=mat(model.components_),  # строки — компоненты, знак как в sklearn
        transform=mat(model.transform(x[:5])),
    ))


t = rng.normal(size=60) * 3
cloud = np.column_stack([t + 0.2 * rng.normal(size=60), 2 * t + 0.3 * rng.normal(size=60),
                         -0.5 * t + rng.normal(size=60), rng.normal(size=60)])
pca_case("коррелированное облако 60×4", cloud)
pca_case("то же, две компоненты", cloud, 2)
pca_case("сдвиг 1e8", cloud + 1e8)
pca_case("признаков больше, чем объектов: 5×7", rng.normal(size=(5, 7)))

golden = dict(
    generator="Tools/MathGolden/export_linalg_golden.py",
    versions=dict(numpy=np.__version__, scipy=scipy.__version__, sklearn=sklearn.__version__),
    lu=lu_cases, svd=svd_cases, kabsch=kabsch_cases, pca=pca_cases,
)

out = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "linalg.json")
with open(out, "w", encoding="utf-8") as f:
    json.dump(golden, f, ensure_ascii=False, indent=1)
print("записано", os.path.normpath(out))
