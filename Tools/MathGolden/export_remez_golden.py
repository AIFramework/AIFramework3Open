"""Эталон равноволнового КИХ (Паркс — Макклеллан) для канона AI.DSP.FIR.Remez (волна 7, реестр № 63):
scipy.signal.remez, частоты в долях частоты дискретизации (fs = 1, полосы от 0 до 0,5), плотность сетки 16.

Запуск: py -3 Tools/MathGolden/export_remez_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/remez.json
"""
import json
import os

from scipy import signal

cases = [
    {"name": "lowpass", "taps": 57, "bands": [0, 0.15, 0.17, 0.5], "desired": [1, 0], "weight": [0.01, 0.1]},
    {"name": "highpass", "taps": 31, "bands": [0, 0.2, 0.28, 0.5], "desired": [0, 1], "weight": [1, 1]},
    {"name": "bandpass", "taps": 41, "bands": [0, 0.1, 0.15, 0.3, 0.35, 0.5], "desired": [0, 1, 0], "weight": [1, 2, 1]},
    {"name": "bandstop", "taps": 45, "bands": [0, 0.12, 0.18, 0.3, 0.36, 0.5], "desired": [1, 0, 1], "weight": [1, 10, 1]},
]
for c in cases:
    c["kernel"] = signal.remez(c["taps"], c["bands"], c["desired"], weight=c["weight"], fs=1.0, grid_density=16).tolist()

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "remez.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump({"cases": cases}, f)
print("written", os.path.abspath(path))
