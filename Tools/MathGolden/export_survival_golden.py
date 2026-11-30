"""Эталоны анализа доживания и мощности для ядра AI.Statistics (SurvivalAnalysis, PowerAnalysis).

    py Tools/MathGolden/export_survival_golden.py <путь к surv.txt>

surv.txt — данные стенда разведки (domain/harness/economics-product/data): столбцы время, событие, группа, …
Эталоны: Каплан — Мейер и интервал Гринвуда (лог-лог) на numpy (lifelines в окружении нет), scipy.stats.ecdf для кривой,
scipy.stats.logrank для лог-рангового критерия, statsmodels PHReg (ties="breslow") для регрессии Кокса, формулы размера выборки на scipy.stats.norm.
Результат: Tests/unit/AIFramework.UnitTests/Golden/survival.json.
"""
import json
import sys
from pathlib import Path

import numpy as np
from scipy import stats

REPO = Path(__file__).resolve().parents[2]
OUT = REPO / 'Tests' / 'unit' / 'AIFramework.UnitTests' / 'Golden' / 'survival.json'


def arr(v):
    return [float(x) for x in np.asarray(v, dtype=np.float64).ravel()]


def main(path):
    S = np.loadtxt(path)
    T, E, G, X = S[:, 0], S[:, 1] > 0, S[:, 2].astype(int), S[:, 3:5]
    ts = np.unique(T[E])
    s, gw, surv, lo, hi, risk, ev = 1.0, 0.0, [], [], [], [], []
    z = stats.norm.ppf(0.975)
    for t in ts:
        n = (T >= t).sum(); d = ((T == t) & E).sum()
        s *= 1 - d / n
        if n > d: gw += d / (n * (n - d))
        surv.append(s); risk.append(n); ev.append(d)
        if 0 < s < 1 and gw > 0:
            se = np.sqrt(gw) / abs(np.log(s)); lo.append(s ** np.exp(z * se)); hi.append(s ** np.exp(-z * se))
        else:
            lo.append(s); hi.append(s)
    surv = np.array(surv)
    e = stats.ecdf(stats.CensoredData(uncensored=T[E], right=T[~E]))
    ecdf = [float(np.asarray(e.sf.probabilities)[np.searchsorted(np.asarray(e.sf.quantiles), t)]) for t in ts]
    assert np.allclose(ecdf, surv, rtol=0, atol=1e-15)
    tt = np.r_[0, ts[ts <= 12], 12]; ss = np.r_[1, surv[ts <= 12]]
    lr = stats.logrank(stats.CensoredData(uncensored=T[E & (G == 0)], right=T[~E & (G == 0)]),
                       stats.CensoredData(uncensored=T[E & (G == 1)], right=T[~E & (G == 1)]))
    za, zb = stats.norm.ppf(0.975), stats.norm.ppf(0.8)
    g = {
        'time': arr(T), 'event': [bool(x) for x in E], 'group': [int(x) for x in G],
        'km': {'times': arr(ts), 'survival': arr(surv), 'lower': arr(lo), 'upper': arr(hi), 'at_risk': arr(risk), 'events': arr(ev),
               'median': float(ts[np.argmax(surv <= 0.5)]), 'rmst12': float((ss * np.diff(tt)).sum()),
               's65': float(surv[ts <= 6.5][-1])},
        'logrank': {'chi2': float(lr.statistic ** 2), 'p': float(lr.pvalue)},
        'power': {'prop_n': float(np.ceil((za + zb) ** 2 * (0.1 * 0.9 + 0.11 * 0.89) / 0.01 ** 2)),
                  'means_n': float(np.ceil(2 * (za + zb) ** 2 * 30 ** 2 / 5 ** 2))},
    }
    from statsmodels.duration.hazard_regression import PHReg
    ph = PHReg(T, X, status=E.astype(int), ties='breslow').fit()
    w = np.exp(X @ ph.params); cum = 0.0; h0 = []
    for t in ts:
        cum += ((T == t) & E).sum() / w[T >= t].sum(); h0.append(cum)
    risk = X @ ph.params; conc = comp = 0.0
    for i in range(len(T)):
        if not E[i]: continue
        mk = T > T[i]
        comp += mk.sum(); conc += (risk[i] > risk[mk]).sum() + 0.5 * (np.abs(risk[i] - risk[mk]) < 1e-12).sum()
    g['cox'] = {'x': [arr(r) for r in X], 'beta': arr(ph.params), 'se': arr(ph.bse), 'llf': float(ph.llf),
                'baseline': arr(h0), 'concordance': float(conc / comp)}
    OUT.write_text(json.dumps(g, ensure_ascii=False, allow_nan=False), encoding='utf-8')
    print('written', OUT)


if __name__ == '__main__':
    main(sys.argv[1])
