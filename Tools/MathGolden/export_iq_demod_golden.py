"""Эталон квадратурной демодуляции FastHilbert.EnvelopeIQ / PhaseIQ (волна 7): перенос на нуль частоты f0,
ФНЧ Баттерворта 5-го порядка со срезом f0, нулевая фаза (scipy.signal.butter + sosfiltfilt). Причинный режим
FastHilbert.IQ(..., IqFiltering.Causal) — Баттерворт 7-го порядка со срезом f0/4, scipy.signal.sosfilt (как приемник
SignalLabs QudratureDemodulation).

Запуск: py -3 Tools/MathGolden/export_iq_demod_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/iq_demod.json
"""
import json
import os

import numpy as np
from scipy import signal

fd, f0, n = 1000.0, 100.0, 400
t = np.arange(n) / fd
x = (1 + 0.5 * np.cos(2 * np.pi * 5 * t)) * np.cos(2 * np.pi * f0 * t + 0.3)
sos = signal.butter(5, f0, fs=fd, output="sos")
i = signal.sosfiltfilt(sos, x * np.cos(2 * np.pi * f0 * t))
q = signal.sosfiltfilt(sos, x * np.sin(2 * np.pi * f0 * t))

causal = signal.butter(7, f0 / 4, fs=fd, output="sos")
ci = signal.sosfilt(causal, x * np.cos(2 * np.pi * f0 * t))
cq = signal.sosfilt(causal, x * np.sin(2 * np.pi * f0 * t))

out = {"fd": fd, "f0": f0, "x": x.tolist(), "i": i.tolist(), "q": q.tolist(), "envelope": np.hypot(i, q).tolist(),
       "causal": {"order": 7, "cutoff": f0 / 4, "i": ci.tolist(), "q": cq.tolist()}}
path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "iq_demod.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(out, f)
print("written", os.path.abspath(path))
