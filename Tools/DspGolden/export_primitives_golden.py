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


def export_fft():
    """numpy.fft: комплексный и вещественный вход, обратное, двумерное. Входы — rng(2026)."""
    rng = np.random.default_rng(2026)
    out = []
    for n in (1, 2, 3, 5, 7, 8, 12, 31, 37, 64, 1000, 1009, 1024, 2310):
        re = rng.standard_normal(n)
        im = rng.standard_normal(n)
        x = re + 1j * im
        X = np.fft.fft(x)
        R = np.fft.rfft(re)
        out.append({'n': n, 're': arr(re), 'im': arr(im), 'X_re': arr(X.real), 'X_im': arr(X.imag),
                    'R_re': arr(R.real), 'R_im': arr(R.imag)})
    two = []
    for rows, cols in ((6, 10), (17, 8), (1, 5)):
        a = rng.standard_normal((rows, cols))
        F = np.fft.fft2(a)
        two.append({'rows': rows, 'cols': cols, 'a': arr(a), 'F_re': arr(F.real), 'F_im': arr(F.imag)})
    return out, two


def main():
    path = OUT / 'primitives.json'
    g = json.loads(path.read_text(encoding='utf-8')) if path.exists() else {}
    g['windows'] = export_windows()
    g['fft'], g['fft2'] = export_fft()
    path.write_text(json.dumps(g, ensure_ascii=False, allow_nan=False), encoding='utf-8')
    print('written', path)


if __name__ == '__main__':
    main()
