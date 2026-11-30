"""Выгрузка эталонов для примитивов обработки сигналов ядра (окна, БПФ, свёртка, ДКП, Гильберт, STFT).

Запускается вручную; тесты читают готовый JSON и Python не требуют.

    py Tools/DspGolden/export_primitives_golden.py

Эталоны: scipy.signal.windows (sym=True / False), numpy.fft, scipy.signal (convolve, correlate, hilbert, stft,
spectrogram, welch), scipy.ndimage, scipy.fft.dct.

Результат: Tests/unit/AIFramework.UnitTests/Dsp/Golden/primitives.json.
"""
import json
import math
from pathlib import Path

import numpy as np
from scipy.signal import windows as sw

REPO = Path(__file__).resolve().parents[2]
OUT = REPO / 'Tests' / 'unit' / 'AIFramework.UnitTests' / 'Dsp' / 'Golden'


def arr(v):
    return [float(x) for x in np.asarray(v, dtype=np.float64).ravel()]


def export_windows():
    """Окна длины 1, 8, 9, 64: симметричные и периодические."""
    out = []
    for n in (1, 8, 9, 64):
        for periodic in (False, True):
            sym = not periodic
            cases = {
                'hann': sw.hann(n, sym=sym),
                'hamming': sw.general_hamming(n, 0.53836, sym=sym),
                'hamming054': sw.general_hamming(n, 0.54, sym=sym),
                'blackman': sw.blackman(n, sym=sym),
                'flattop': sw.flattop(n, sym=sym),
                'triangular': sw.triang(n, sym=sym),
                'gaussian': sw.gaussian(n, 0.2 * (n - 1) if n > 1 else 1.0, sym=sym),
                'kaiser5': sw.kaiser(n, 5.0, sym=sym),
                'bartlett_hann': sw.barthann(n, sym=sym),
                'lanczos': sw.lanczos(n, sym=sym),
            }
            for name, w in cases.items():
                out.append({'name': name, 'n': n, 'periodic': periodic, 'w': arr(w)})
    for n in (8, 64):
        out.append({'name': 'kbd', 'n': n, 'periodic': False, 'w': arr(sw.kaiser_bessel_derived(n, math.pi * 4.0))})
    return out


def main():
    path = OUT / 'primitives.json'
    g = json.loads(path.read_text(encoding='utf-8')) if path.exists() else {}
    g['windows'] = export_windows()
    path.write_text(json.dumps(g, ensure_ascii=False, allow_nan=False), encoding='utf-8')
    print('written', path)


if __name__ == '__main__':
    main()
