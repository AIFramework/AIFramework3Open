"""Эталон WAV для канона AI.DSP.IO.WavFile (волна 7, реестр № 63): файлы пишет и читает scipy.io.wavfile.

Случаи: PCM 8 (беззнаковый), 16 стерео, 24 (через модуль wave), 32 и IEEE float 32, плюс файл с лишним блоком LIST
перед data. Для каждого — байты файла (base64) и целые коды отсчётов по каналам, как их отдаёт scipy.

Запуск: py -3 Tools/MathGolden/export_wav_golden.py -> Tests/unit/AIFramework.UnitTests/Golden/wav.json
"""
import base64
import io
import json
import os
import struct
import wave

import numpy as np
from scipy.io import wavfile

rate = 8000
t = np.arange(50) / rate
x = 0.9 * np.sin(2 * np.pi * 440 * t)
y = 0.5 * np.cos(2 * np.pi * 1000 * t)


def scipy_bytes(data):
    buf = io.BytesIO()
    wavfile.write(buf, rate, data)
    return buf.getvalue()


cases = []
pcm8 = np.round(x * 127 + 128).astype(np.uint8)
cases.append({"name": "pcm8", "bits": 8, "float": False, "bytes": scipy_bytes(pcm8), "codes": [(pcm8.astype(int) - 128).tolist()]})

pcm16 = np.stack([np.round(x * 32767), np.round(y * 32767)], axis=1).astype(np.int16)
cases.append({"name": "pcm16_stereo", "bits": 16, "float": False, "bytes": scipy_bytes(pcm16), "codes": pcm16.T.astype(int).tolist()})

pcm24 = np.round(x * (2 ** 23 - 1)).astype(np.int32)
buf = io.BytesIO()
with wave.open(buf, "wb") as w:
    w.setnchannels(1)
    w.setsampwidth(3)
    w.setframerate(rate)
    w.writeframes(b"".join(struct.pack("<i", int(v))[:3] for v in pcm24))
cases.append({"name": "pcm24", "bits": 24, "float": False, "bytes": buf.getvalue(), "codes": [pcm24.tolist()]})

pcm32 = np.round(x * (2 ** 31 - 1)).astype(np.int32)
cases.append({"name": "pcm32", "bits": 32, "float": False, "bytes": scipy_bytes(pcm32), "codes": [pcm32.tolist()]})

f32 = x.astype(np.float32)
cases.append({"name": "float32", "bits": 32, "float": True, "bytes": scipy_bytes(f32), "codes": [(f32.astype(np.float64) * 2 ** 31).tolist()]})

# Блок LIST между fmt и data — читатель обязан его перешагнуть.
raw = scipy_bytes(pcm16[:, 0].copy())
fmt_end = 12 + 8 + 16
info = b"INFOISFT" + struct.pack("<I", 5) + b"test\x00\x00"
chunk = b"LIST" + struct.pack("<I", len(info)) + info
with_list = raw[:fmt_end] + chunk + raw[fmt_end:]
with_list = with_list[:4] + struct.pack("<I", len(with_list) - 8) + with_list[8:]
_, check = wavfile.read(io.BytesIO(with_list))
assert np.array_equal(check, pcm16[:, 0])
cases.append({"name": "pcm16_list_chunk", "bits": 16, "float": False, "bytes": with_list, "codes": [pcm16[:, 0].astype(int).tolist()]})

for c in cases:
    c["bytes"] = base64.b64encode(c["bytes"]).decode("ascii")

path = os.path.join(os.path.dirname(__file__), "..", "..", "Tests", "unit", "AIFramework.UnitTests", "Golden", "wav.json")
with open(path, "w", encoding="utf-8") as f:
    json.dump({"rate": rate, "cases": cases}, f)
print("written", os.path.abspath(path))
