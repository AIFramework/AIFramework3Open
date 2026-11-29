"""Эталоны для исправлений эконометрики (вторая волна, этап 3).

Запускается один раз вручную; тесты читают готовый JSON и Python не требуют.

    py Tools/EconGolden/export_econ_fixes_golden.py

Источники эталонов:
  * панель с фиксированными эффектами — statsmodels.OLS с фиктивными переменными объектов (LSDV), классическая
    и HC1-ковариация; кластерная — на внутригрупповом преобразовании (как xtreg, fe vce(cluster));
  * случайные эффекты (Свами — Арора) и тест Хаусмана с общей σ эффективной оценки (sigmamore в Stata);
  * двусторонние эффекты на сбалансированной и несбалансированной панели — LSDV с фиктивными объектов и периодов;
  * тобит — максимум правдоподобия scipy.optimize, нулевая модель — максимум по (μ, σ) со свободным членом,
    расчётные значения E[y|x] = Φ(xb/σ)·xb + σ·φ(xb/σ);
  * отрицательная биномиальная — statsmodels.NegativeBinomial, llnull;
  * гипергеометрическая функция — scipy.special.hyp2f1;
  * критерий Уэлча — scipy.stats.ttest_ind(equal_var=False), дробные степени свободы;
  * CUPED — θ = cov/var по объединённым группам, затем Уэлч.

Результат: Tests/unit/AI.Economics.UnitTests/Golden/econometrics_fixes.json.
"""
import json
from pathlib import Path

import numpy as np
import scipy
import scipy.optimize as so
import scipy.special as sp
import scipy.stats as st
import statsmodels
import statsmodels.api as sm

REPO = Path(__file__).resolve().parents[2]
OUT = REPO / 'Tests' / 'unit' / 'AI.Economics.UnitTests' / 'Golden'


def panel_case():
    rng = np.random.default_rng(20261130)
    n_units, periods = 30, 6
    effects = rng.normal(size=n_units)
    unit = np.repeat(np.arange(n_units), periods)
    period = np.tile(np.arange(periods), n_units)
    x1 = 0.7 * effects[unit] + rng.normal(size=n_units * periods)
    x2 = rng.normal(size=n_units * periods)
    y = 1 + 1.5 * x1 - 0.5 * x2 + effects[unit] + rng.normal(size=n_units * periods)
    x = np.column_stack([x1, x2])

    dummies = (unit[:, None] == np.arange(n_units)[None, :]).astype(float)
    lsdv = sm.OLS(y, np.column_stack([x, dummies])).fit()
    lsdv_hc1 = sm.OLS(y, np.column_stack([x, dummies])).fit(cov_type='HC1')

    within_x = x - (dummies @ (dummies.T @ x)) / periods
    within_y = y - (dummies @ (dummies.T @ y)) / periods
    cluster = sm.OLS(within_y, within_x).fit(cov_type='cluster', cov_kwds={'groups': unit})

    mean_x = (dummies.T @ x) / periods
    mean_y = (dummies.T @ y) / periods
    between = sm.OLS(mean_y, sm.add_constant(mean_x)).fit()
    sigma_e2 = lsdv.scale
    sigma_u2 = max(between.scale - sigma_e2 / periods, 0)
    theta = 1 - np.sqrt(sigma_e2 / (periods * sigma_u2 + sigma_e2))
    xq = np.column_stack([np.ones(len(y)) * (1 - theta), x - theta * mean_x[unit]])
    yq = y - theta * mean_y[unit]
    random = sm.OLS(yq, xq).fit()

    bread_fe = np.linalg.inv(within_x.T @ within_x)
    bread_re = random.normalized_cov_params[1:, 1:]
    difference = lsdv.params[:2] - random.params[1:]
    hausman = float(difference @ np.linalg.inv(random.scale * (bread_fe - bread_re)) @ difference)

    return {
        'x': x.tolist(), 'y': y.tolist(), 'unit': unit.tolist(), 'period': period.tolist(),
        'fe_beta': lsdv.params[:2].tolist(),
        'fe_se_classical': lsdv.bse[:2].tolist(),
        'fe_se_hc1': lsdv_hc1.bse[:2].tolist(),
        'fe_se_cluster': cluster.bse.tolist(),
        'fe_sigma': float(np.sqrt(lsdv.scale)),
        'fe_df': float(lsdv.df_resid),
        're_theta': float(theta),
        're_sigma_unit': float(np.sqrt(sigma_u2)),
        're_beta': random.params[1:].tolist(),
        'hausman': hausman,
        'hausman_p': float(st.chi2.sf(hausman, 2)),
    }


def two_way_cases():
    rng = np.random.default_rng(7)
    rows = []
    for u in range(8):
        effect = rng.normal(0, 1)
        for t in range(6):
            log_price = np.log(10) + 0.3 * effect + 0.1 * t + rng.normal(0, 0.25)
            log_quantity = 5 + effect + 0.3 * t - 1.5 * log_price + rng.normal(0, 0.15)
            rows.append([np.exp(log_price), np.exp(log_quantity), u, t])
    rows = np.array(rows)
    keep = np.array([not ((u < 3 and t >= 4) or (u >= 5 and t <= 1) or (u == 4 and t == 3))
                     for u, t in rows[:, 2:4].astype(int)])

    cases = []
    for name, data in (('balanced', rows), ('unbalanced', rows[keep])):
        log_price, log_quantity = np.log(data[:, 0]), np.log(data[:, 1])
        u, t = data[:, 2].astype(int), data[:, 3].astype(int)
        design = np.column_stack([log_price]
                                 + [(u == k).astype(float) for k in np.unique(u)]
                                 + [(t == k).astype(float) for k in np.unique(t)[1:]])
        fit = sm.OLS(log_quantity, design).fit()
        cases.append({
            'name': name, 'rows': data.tolist(),
            'elasticity': float(fit.params[0]), 'standard_error': float(fit.bse[0]),
            'p_value': float(fit.pvalues[0]), 'df': float(fit.df_resid),
        })
    return cases


def limited_dependent_cases():
    rng = np.random.default_rng(20261131)
    m = 300
    z = rng.normal(size=(m, 2))
    zc = sm.add_constant(z)
    mu = np.exp(0.5 + 0.6 * z[:, 0] - 0.4 * z[:, 1])
    alpha = 0.7
    y_nb = rng.negative_binomial(1 / alpha, 1 / (1 + alpha * mu)).astype(float)
    y_star = 0.5 + 1.0 * z[:, 0] - 0.7 * z[:, 1] + rng.normal(scale=1.2, size=m)
    y_tobit = np.maximum(y_star, 0.0)

    nb = sm.NegativeBinomial(y_nb, zc).fit(disp=0, maxiter=500, method='bfgs', gtol=1e-10)

    def tobit_nll(theta, design, y):
        b, s = theta[:-1], np.exp(theta[-1])
        index = design @ b
        censored = y <= 0
        ll = np.where(censored, st.norm.logcdf(-index / s), st.norm.logpdf((y - index) / s) - np.log(s))
        return -ll.sum()

    start = np.r_[np.linalg.lstsq(zc, y_tobit, rcond=None)[0], 0.0]
    opt = so.minimize(tobit_nll, start, args=(zc, y_tobit), method='BFGS', options={'gtol': 1e-10})
    opt = so.minimize(tobit_nll, opt.x, args=(zc, y_tobit), method='Nelder-Mead',
                      options={'xatol': 1e-12, 'fatol': 1e-12, 'maxiter': 20000})
    ones = np.ones((m, 1))
    null = so.minimize(tobit_nll, np.r_[y_tobit.mean(), 0.0], args=(ones, y_tobit), method='Nelder-Mead',
                       options={'xatol': 1e-12, 'fatol': 1e-12, 'maxiter': 20000})
    index = zc @ opt.x[:3]
    s = np.exp(opt.x[3])
    expected = st.norm.cdf(index / s) * index + s * st.norm.pdf(index / s)

    return {
        'x': z.tolist(), 'y_negbin': y_nb.tolist(), 'y_tobit': y_tobit.tolist(),
        'negbin_llf': float(nb.llf), 'negbin_llnull': float(nb.llnull),
        'tobit_llf': float(-opt.fun), 'tobit_llnull': float(-null.fun),
        'tobit_mcfadden': float(1 - opt.fun / null.fun),
        'tobit_fitted_mean': float(expected.mean()), 'tobit_fitted0': float(expected[0]),
    }


def hypergeometric_cases():
    cases = [(1.5, 2.0, 3.5, 0.3), (2.0, 3.0, 4.0, 0.9), (2.0, 3.0, 4.0, 0.99), (2.0, 3.0, 4.0, 0.999),
             (1.0, 1.0, 2.0, -0.9), (0.5, 1.5, 2.5, -0.999), (3.0, 4.0, 4.5, 0.95), (10.0, 12.0, 11.0, 0.9),
             (1.0, 2.0, 2.5, 0.999999), (0.6, 1.4, 2.7, 0.9999), (2.5, 0.5, 1.5, 0.97)]
    return [{'a': a, 'b': b, 'c': c, 'z': z, 'value': float(sp.hyp2f1(a, b, c, z))} for a, b, c, z in cases]


def welch_cases():
    rng = np.random.default_rng(11)
    cases = []
    for name, (n1, s1, n2, s2, shift) in {'unequal': (12, 1.0, 30, 3.0, 0.8), 'small': (5, 2.0, 7, 0.5, 1.1)}.items():
        a = rng.normal(shift, s1, size=n1)
        b = rng.normal(0, s2, size=n2)
        test = st.ttest_ind(a, b, equal_var=False)
        cases.append({'name': name, 'a': a.tolist(), 'b': b.tolist(),
                      'statistic': float(test.statistic), 'p_value': float(test.pvalue), 'df': float(test.df)})
    return cases


def cuped_case():
    rng = np.random.default_rng(12)
    n = 60
    control_pre = rng.normal(100, 20, size=n)
    treatment_pre = rng.normal(100, 20, size=n)
    control_post = 0.6 * control_pre + rng.normal(40, 15, size=n)
    treatment_post = 0.6 * treatment_pre + rng.normal(45, 15, size=n)
    all_pre = np.r_[control_pre, treatment_pre]
    all_post = np.r_[control_post, treatment_post]
    theta = np.cov(all_post, all_pre, ddof=1)[0, 1] / np.var(all_pre, ddof=1)
    raw = st.ttest_ind(treatment_post, control_post, equal_var=False)
    control_adjusted = control_post - theta * (control_pre - all_pre.mean())
    treatment_adjusted = treatment_post - theta * (treatment_pre - all_pre.mean())
    adjusted = st.ttest_ind(treatment_adjusted, control_adjusted, equal_var=False)
    effect = treatment_adjusted.mean() - control_adjusted.mean()
    se = np.sqrt(treatment_adjusted.var(ddof=1) / n + control_adjusted.var(ddof=1) / n)
    critical = st.t.ppf(0.975, adjusted.df)
    return {
        'control_pre': control_pre.tolist(), 'control_post': control_post.tolist(),
        'treatment_pre': treatment_pre.tolist(), 'treatment_post': treatment_post.tolist(),
        'theta': float(theta), 'raw_p': float(raw.pvalue), 'adjusted_p': float(adjusted.pvalue),
        'adjusted_low': float(effect - critical * se), 'adjusted_high': float(effect + critical * se),
    }


def main():
    payload = {
        'versions': {'numpy': np.__version__, 'scipy': scipy.__version__, 'statsmodels': statsmodels.__version__},
        'panel': panel_case(),
        'two_way': two_way_cases(),
        'limited_dependent': limited_dependent_cases(),
        'hyp2f1': hypergeometric_cases(),
        'welch': welch_cases(),
        'cuped': cuped_case(),
    }
    OUT.mkdir(parents=True, exist_ok=True)
    path = OUT / 'econometrics_fixes.json'
    path.write_text(json.dumps(payload, ensure_ascii=False, indent=1), encoding='utf-8')
    print('ok', path)


if __name__ == '__main__':
    main()
