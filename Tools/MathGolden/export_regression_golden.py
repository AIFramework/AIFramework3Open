"""Эталоны регрессии и общих тестов: statsmodels OLS/WLS/Logit, Бройш — Паган, Жарк — Бера, Льюнг — Бокс,
F по RSS, AIC/BIC, критические значения Йохансена и МакКиннона.

Запуск: py Tools/MathGolden/export_regression_golden.py
Результат: Tests/unit/AIFramework.UnitTests/Golden/regression.json
"""
import json
import os
import warnings

import numpy as np
import scipy
import scipy.stats
import statsmodels
import statsmodels.api as sm
from statsmodels.stats.diagnostic import acorr_ljungbox, het_breuschpagan
from statsmodels.stats.stattools import jarque_bera
from statsmodels.tsa.adfvalues import mackinnoncrit, mackinnonp
from statsmodels.tsa.coint_tables import c_sja, c_sjt

warnings.simplefilter("ignore")
rng = np.random.default_rng(20261129)


def vec(a):
    return [float(v) for v in np.asarray(a).ravel()]


def mat(a):
    return [[float(v) for v in row] for row in np.asarray(a)]


class Centered:
    """Та же модель в центрированных регрессорах: β₀ = α − x̄ᵀb. statsmodels (pinv, rcond 1e-15) на данных со
    сдвигом 1e8 отбрасывает малое сингулярное число и даёт неверные оценки, поэтому эталон там — эта форма."""

    def __init__(self, fit, mean):
        k = len(mean) + 1
        self.t = np.eye(k)
        self.t[0, 1:] = -mean
        self.fit = fit
        self.params = self.t @ fit.params

    def cov(self, f=None):
        return self.t @ (f or self.fit).cov_params() @ self.t.T

    def bse(self, f=None):
        return np.sqrt(np.diag(self.cov(f)))


def ols_case(name, x, y, weights=None, clusters=None, hac_lags=4, centered=False):
    """x — регрессоры без свободного члена; свободный член добавляется первым столбцом."""
    x = np.asarray(x, dtype=float).reshape(len(y), -1)
    exog = sm.add_constant(x, has_constant="add")
    y = np.asarray(y, dtype=float)
    # как condition_number statsmodels: по взвешенной матрице плана (wexog)
    raw_condition = float(np.linalg.cond(exog if weights is None else exog * np.sqrt(np.asarray(weights))[:, None]))
    if centered:
        mean = np.average(x, axis=0, weights=weights)
        exog = sm.add_constant(x - mean, has_constant="add")
    model = sm.WLS(y, exog, weights=weights) if weights is not None else sm.OLS(y, exog)
    fit = model.fit()
    shift = Centered(fit, mean) if centered else None
    case = dict(
        name=name, x=mat(np.asarray(x).reshape(len(y), -1)), y=vec(y),
        weights=None if weights is None else vec(weights),
        params=vec(fit.params), bse=vec(fit.bse), tvalues=vec(fit.tvalues), pvalues=vec(fit.pvalues),
        conf_low=vec(fit.conf_int()[:, 0]), conf_high=vec(fit.conf_int()[:, 1]), reference="statsmodels" if not centered else "statsmodels, центрированная форма",
        rsquared=float(fit.rsquared), rsquared_adj=float(fit.rsquared_adj),
        fvalue=float(fit.fvalue), f_pvalue=float(fit.f_pvalue), llf=float(fit.llf), aic=float(fit.aic), bic=float(fit.bic),
        ssr=float(fit.ssr), scale=float(fit.scale), df_resid=float(fit.df_resid), rank=int(np.linalg.matrix_rank(exog)),
        condition_number=raw_condition, resid=vec(fit.resid),
        cov=mat(fit.cov_params()),
    )
    if centered:
        params = shift.params
        bse = shift.bse()
        tv = params / bse
        pv = 2 * scipy.stats.t.sf(np.abs(tv), fit.df_resid)
        q = scipy.stats.t.ppf(0.975, fit.df_resid)
        case.update(params=vec(params), bse=vec(bse), tvalues=vec(tv), pvalues=vec(pv),
                    conf_low=vec(params - q * bse), conf_high=vec(params + q * bse), cov=mat(shift.cov()))
    if weights is None:
        for kind in ("HC0", "HC1", "HC2", "HC3"):
            robust = model.fit(cov_type=kind)
            case[kind] = dict(bse=vec(shift.bse(robust) if centered else robust.bse), fvalue=float(robust.fvalue))
        hac = model.fit(cov_type="HAC", cov_kwds=dict(maxlags=hac_lags, use_correction=True))
        case["HAC"] = dict(lags=hac_lags, bse=vec(shift.bse(hac) if centered else hac.bse), fvalue=float(hac.fvalue))
        if clusters is not None:
            cl = model.fit(cov_type="cluster", cov_kwds=dict(groups=np.asarray(clusters)))
            case["cluster"] = dict(groups=[int(g) for g in clusters], bse=vec(cl.bse), fvalue=float(cl.fvalue))
        bp = het_breuschpagan(fit.resid, exog)  # версия Кенкера (robust=True по умолчанию): n·R²
        case["breusch_pagan"] = dict(lm=float(bp[0]), lm_pvalue=float(bp[1]), f=float(bp[2]), f_pvalue=float(bp[3]))
        jb = jarque_bera(fit.resid)
        case["jarque_bera"] = dict(statistic=float(jb[0]), pvalue=float(jb[1]))
    return case


cases = []

# 1. Обычные данные
n = 120
x1 = rng.normal(size=(n, 3)) * np.array([1.0, 2.0, 0.5])
y1 = 1.5 + x1 @ np.array([0.8, -0.3, 2.0]) + rng.normal(size=n) * (1 + 0.5 * np.abs(x1[:, 0]))
clusters = np.repeat(np.arange(12), 10)
cases.append(ols_case("обычные, n = 120, три регрессора", x1, y1, clusters=clusters))

# 2. Малая выборка: p по t(n − k) против нормального
n = 12
x2 = rng.normal(size=(n, 2))
y2 = 0.5 + x2 @ np.array([0.4, 0.2]) + rng.normal(size=n)
cases.append(ols_case("малая выборка, n = 12", x2, y2))

# 3. Плохо обусловленные: многочлен шестой степени на [0; 1]
n = 60
t = np.linspace(0, 1, n)
x3 = np.column_stack([t ** j for j in range(1, 13)])
y3 = np.sin(3 * t) + 0.01 * rng.normal(size=n)
cases.append(ols_case("плохо обусловленные: многочлен степени 12 на [0; 1]", x3, y3))

# 4. Сдвиг 1e8
n = 80
base = rng.normal(size=(n, 2)) * np.array([3.0, 1.0])
x4 = base + 1e8
y4 = 2.0 + base @ np.array([0.5, -1.2]) + 0.1 * rng.normal(size=n)
cases.append(ols_case("сдвиг 1e8, два регрессора", x4, y4, centered=True))

# 5. Сдвиг 1e8, один регрессор (для парных копий)
n = 50
b5 = rng.normal(size=n) * 2
x5 = (b5 + 1e8).reshape(-1, 1)
y5 = 3.0 + 1.658 * b5 + 0.2 * rng.normal(size=n)
cases.append(ols_case("сдвиг 1e8, один регрессор", x5, y5, centered=True))

# 6. Обычный парный
n = 40
x6 = rng.normal(size=(n, 1)) * 5
y6 = -1.0 + 0.7 * x6[:, 0] + rng.normal(size=n)
cases.append(ols_case("парная, обычные данные", x6, y6))

# 7. Две одинаковые колонки: ранг 2 из 3, решение псевдообратной
n = 50
z = rng.normal(size=n)
x7 = np.column_stack([z, z])
y7 = 1.0 + 2.0 * z + 0.3 * rng.normal(size=n)
c7 = ols_case("две одинаковые колонки", x7, y7)
cases.append(c7)

# 8. Взвешенный МНК (math № 29: взвешенный R² по взвешенному среднему)
n = 90
x8 = rng.normal(size=(n, 2))
w8 = rng.uniform(0.2, 5.0, size=n)
y8 = 0.3 + x8 @ np.array([1.0, -0.5]) + rng.normal(size=n) / np.sqrt(w8)
cases.append(ols_case("взвешенный МНК", x8, y8, weights=w8))

# --- логит
n = 300
xl = rng.normal(size=(n, 2))
eta = -0.4 + xl @ np.array([1.2, -0.7])
yl = (rng.uniform(size=n) < 1 / (1 + np.exp(-eta))).astype(float)
logit = sm.Logit(yl, sm.add_constant(xl)).fit(disp=0)
logit_case = dict(name="логит, n = 300", x=mat(xl), y=vec(yl), params=vec(logit.params), bse=vec(logit.bse),
                  zvalues=vec(logit.tvalues), pvalues=vec(logit.pvalues),
                  conf_low=vec(logit.conf_int()[:, 0]), conf_high=vec(logit.conf_int()[:, 1]),
                  llf=float(logit.llf), llnull=float(logit.llnull), prsquared=float(logit.prsquared),
                  aic=float(logit.aic), bic=float(logit.bic))

# --- Льюнг — Бокс
series = np.cumsum(rng.normal(size=200)) * 0.1 + rng.normal(size=200)
lb = acorr_ljungbox(series, lags=[10], model_df=0, return_df=False) if False else acorr_ljungbox(series, lags=[10])
ljung = dict(series=vec(series), lags=10, statistic=float(lb["lb_stat"].iloc[0]), pvalue=float(lb["lb_pvalue"].iloc[0]))

# --- F по RSS (вложенные модели): полная — случай 1, ограниченная — без x2 и x3
full = sm.OLS(y1, sm.add_constant(x1)).fit()
restricted = sm.OLS(y1, sm.add_constant(x1[:, :1])).fit()
f_stat, f_p, df_diff = full.compare_f_test(restricted)
nested = dict(rss_restricted=float(restricted.ssr), rss_full=float(full.ssr), restrictions=int(df_diff),
              df_resid=float(full.df_resid), f=float(f_stat), pvalue=float(f_p))

# --- Йохансен: таблицы statsmodels (det_order = 0 — константа вне соотношения), уровни 90 / 95 / 99 %
johansen = dict(trace=[vec(c_sjt(r, 0)) for r in range(1, 7)], max_eigen=[vec(c_sja(r, 0)) for r in range(1, 7)])

# --- МакКиннон: критические значения ADF с поправкой на объём выборки и p-значения
adf = []
for regression in ("n", "c", "ct"):
    for nobs in (25, 50, 100, 250, 500):
        adf.append(dict(regression=regression, nobs=nobs, crit=vec(mackinnoncrit(1, regression, nobs))))
adf_p = [dict(regression=r, statistic=s, pvalue=float(mackinnonp(s, r, 1))) for r in ("n", "c", "ct") for s in (-4.5, -3.2, -2.5, -1.5, 0.3)]

golden = dict(
    generator="Tools/MathGolden/export_regression_golden.py",
    versions=dict(numpy=np.__version__, scipy=scipy.__version__, statsmodels=statsmodels.__version__),
    ols=cases, logit=logit_case, ljung_box=ljung, nested_f=nested, johansen=johansen, adf_crit=adf, adf_p=adf_p,
)

out = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "regression.json")
def clean(value):
    if isinstance(value, float) and not np.isfinite(value):
        return None  # NaN statsmodels (например, F при неполном ранге) — null в JSON
    if isinstance(value, dict):
        return {k: clean(v) for k, v in value.items()}
    if isinstance(value, list):
        return [clean(v) for v in value]
    return value


with open(out, "w", encoding="utf-8") as f:
    json.dump(clean(golden), f, ensure_ascii=False, indent=1)
print("записано", os.path.normpath(out))
print("обусловленность:", [round(c["condition_number"], 1) for c in cases])
print("сдвиг:", cases[3]["params"], cases[4]["params"])
print("ранг одинаковых колонок:", c7["rank"], "коэффициенты:", c7["params"])
