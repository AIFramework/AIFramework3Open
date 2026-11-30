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


def export_convolution():
    """scipy.signal.convolve/correlate (full, same, valid; прямой и через ДПФ), scipy.ndimage.convolve/correlate (режимы края)."""
    from scipy import signal, ndimage
    rng = np.random.default_rng(7)
    one = []
    for n, m in ((50, 7), (7, 50), (700, 120), (1, 1), (64, 64)):
        x = rng.standard_normal(n)
        h = rng.standard_normal(m)
        case = {'n': n, 'm': m, 'x': arr(x), 'h': arr(h)}
        for mode in ('full', 'same', 'valid'):
            case['conv_' + mode] = arr(signal.convolve(x, h, mode=mode, method='direct'))
            case['corr_' + mode] = arr(signal.correlate(x, h, mode=mode, method='direct'))
        one.append(case)
    xc = rng.standard_normal(40) + 1j * rng.standard_normal(40)
    yc = rng.standard_normal(9) + 1j * rng.standard_normal(9)
    zc = signal.correlate(xc, yc, mode='full', method='direct')
    complex_case = {'x_re': arr(xc.real), 'x_im': arr(xc.imag), 'y_re': arr(yc.real), 'y_im': arr(yc.imag),
                    'z_re': arr(zc.real), 'z_im': arr(zc.imag)}
    two = []
    img = rng.standard_normal((23, 31))
    kernels = {'k3x3': rng.standard_normal((3, 3)), 'k4x2': rng.standard_normal((4, 2)), 'k31x29': rng.standard_normal((31, 29))}
    for kname, k in kernels.items():
        for mode in ('reflect', 'mirror', 'nearest', 'constant', 'wrap'):
            two.append({'kernel': kname, 'mode': mode, 'kh': k.shape[0], 'kw': k.shape[1], 'k': arr(k),
                        'corr': arr(ndimage.correlate(img, k, mode=mode, cval=0.0)),
                        'conv': arr(ndimage.convolve(img, k, mode=mode, cval=0.0))})
    sep_r = rng.standard_normal(5)
    sep_c = rng.standard_normal(3)
    sep = ndimage.convolve1d(ndimage.convolve1d(img, sep_r, axis=1, mode='reflect'), sep_c, axis=0, mode='reflect')
    return {'one': one, 'complex': complex_case, 'image': arr(img), 'h': 23, 'w': 31, 'two': two,
            'sep_row': arr(sep_r), 'sep_col': arr(sep_c), 'sep': arr(sep)}


def main():
    path = OUT / 'primitives.json'
    g = json.loads(path.read_text(encoding='utf-8')) if path.exists() else {}
    g['windows'] = export_windows()
    g['fft'], g['fft2'] = export_fft()
    g['conv'] = export_convolution()
    path.write_text(json.dumps(g, ensure_ascii=False, allow_nan=False), encoding='utf-8')
    print('written', path)


if __name__ == '__main__':
    main()
