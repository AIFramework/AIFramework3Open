"""Эталон КИХ-фильтра методом окна AI.DSP.FIR.FirWin (волна 7): scipy.signal.firwin.

Запуск: py -3 Tools/MathGolden/export_firwin_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/firwin.json
"""
import json
import os

from scipy import signal

cases = [
    {"name": "lowpass_hamming", "numtaps": 31, "cutoff": [0.3], "window": "hamming", "pass_zero": True, "scale": True, "fs": 2.0},
    {"name": "highpass_blackman", "numtaps": 41, "cutoff": [0.4], "window": "blackman", "pass_zero": False, "scale": True, "fs": 2.0},
    {"name": "bandpass_kaiser", "numtaps": 51, "cutoff": [0.2, 0.5], "window": ["kaiser", 8.0], "pass_zero": False, "scale": True, "fs": 2.0},
    {"name": "bandstop_hann", "numtaps": 33, "cutoff": [0.25, 0.45], "window": "hann", "pass_zero": True, "scale": True, "fs": 2.0},
    {"name": "multiband_hz", "numtaps": 45, "cutoff": [1000.0, 3000.0, 6000.0], "window": "hamming", "pass_zero": True, "scale": True, "fs": 16000.0},
    {"name": "bandpass_noscale_even", "numtaps": 30, "cutoff": [0.1, 0.35], "window": "hamming", "pass_zero": False, "scale": False, "fs": 2.0},
]

for c in cases:
    window = tuple(c["window"]) if isinstance(c["window"], list) else c["window"]
    c["h"] = signal.firwin(c["numtaps"], c["cutoff"], window=window, pass_zero=c["pass_zero"], scale=c["scale"], fs=c["fs"]).tolist()

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "firwin.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump(cases, f)
print("written", os.path.abspath(path))
