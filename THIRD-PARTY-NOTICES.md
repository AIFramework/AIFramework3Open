# Уведомления о стороннем коде и пакетах

Third-party notices for AIFramework 3.0 Open. The file lists borrowed source code with the original
license texts and the NuGet packages the libraries depend on.

Сам AIFramework распространяется под лицензией Apache 2.0 — файл [LICENSE](LICENSE). Здесь собрано
всё чужое: код, перенесённый в репозиторий, и пакеты NuGet, от которых зависят библиотеки. Это
единственное место для таких уведомлений: остальные документы ссылаются сюда, а этот файл кладётся
в каждый пакет NuGet (правило в `build/NuGet.props`).

## Заимствованный код

Тексты благодарностей и лицензий приведены так, как их дают авторы.

### NWaves

Part of the source code for the IRR filter was taken from this repository. The [NWaves library](https://github.com/ar1st0crat/NWaves) was also added as a backend for signal processing. It is licensed under the MIT license.

- **Где лежит:** `src/AI.DSP/BackEnds/DSP/NWaves/` (13 файлов кода и lic.txt после волны 5: чтение и запись WAV, дизайн КИХ методом окна и Ремеза; файл лицензии автора `lic.txt` лежит там же)
- **В какой пакет входит:** `AI.DSP`

```
MIT License

Copyright (c) 2017 Tim

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### Стеммер Портера для русского языка

[Porter's algorithm for stemming for Russian language C#](https://github.com/SergeiGalkovskii/Porter-s-algorithm-for-stemming-for-russian-language-csharp) (MIT).

- **Где лежит:** `src/AI.NLP/Stemmers/Stemmer.cs`
- **В какой пакет входит:** `AI.NLP`

```
MIT License

Copyright (c) 2017 Sergei Galkovskii

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### K-means

[K-means](https://github.com/TYoshimura/KMeans ) implementation (MIT license)

- **Где лежит:** `src/AI.ML/Clustering/KMeans.cs`
- **В какой пакет входит:** `AI.ML`

```
MIT License

Copyright (c) 2019 T.Yoshimura

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

### BertTokenizers

BertTokenizers  
The code from [this](https://github.com/NMZivkovic/BertTokenizers) repository was used as the basis for the Bert tokenizer. The code is licensed under the MIT license.

- **Где лежит:** `src/AI.DataPrepaire/Backends/BertTokenizers/` (4 файла)
- **В какой пакет входит:** `AI.DataPrepaire`

```
MIT License

Copyright (c) 2021 Othneil Drew

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### ONNX (onnx.proto)

Описание формата ONNX на языке Protocol Buffers из проекта [ONNX](https://github.com/onnx/onnx).
При сборке из него порождаются классы C#, которые входят в библиотеку.

- **Где лежит:** `src/AI.NeuralNetworks.Onnx/Proto/onnx.proto`
- **В какой пакет входит:** `AI.NeuralNetworks.Onnx`
- **Лицензия:** Apache-2.0 (`SPDX-License-Identifier: Apache-2.0` в заголовке файла).
  Copyright (c) ONNX Project Contributors.
- **Текст лицензии:** тот же, что у самого AIFramework, — файл [LICENSE](LICENSE),
  <https://www.apache.org/licenses/LICENSE-2.0>.

## Зависимости NuGet

Библиотеки AIFramework подключают перечисленные пакеты как отдельные пакеты NuGet, без изменений:
их код в репозиторий не копируется и в пакеты AIFramework не входит. Каждый пакет приходит со своей
лицензией. В таблице — прямые зависимости (`PackageReference`) всех публикуемых проектов из `src`;
то, что эти пакеты тянут за собой, они описывают сами.

| Пакет | Версия | Лицензия | Текст лицензии | Кто подключает |
|---|---|---|---|---|
| Avalonia | 11.2.1 | MIT | <https://licenses.nuget.org/MIT> | AI.Charts.Avalonia |
| ClosedXML | 0.104.2 | MIT | <https://licenses.nuget.org/MIT> | AI.Script.Office |
| DocumentFormat.OpenXml | 3.5.1 | MIT | <https://licenses.nuget.org/MIT> | AI.Script.Office |
| Google.Protobuf | 3.29.3 | BSD-3-Clause | <https://licenses.nuget.org/BSD-3-Clause> | AI.NeuralNetworks.Onnx |
| Grpc.Tools | 2.68.1 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.NeuralNetworks.Onnx (только при сборке) |
| ILGPU | 1.5.3 | NCSA | <https://www.nuget.org/packages/ILGPU/1.5.3/License> | AI.NeuralNetworks.Gpu |
| ILGPU.Algorithms | 1.5.3 | NCSA | <https://www.nuget.org/packages/ILGPU.Algorithms/1.5.3/License> | AI.NeuralNetworks.Gpu |
| Microsoft.CSharp | 4.7.0 | MIT | <https://licenses.nuget.org/MIT> | AI.DataPrepaire |
| Microsoft.Data.Sqlite | 10.0.10 | MIT | <https://licenses.nuget.org/MIT> | AI.Script.Data |
| Microsoft.ML.OnnxRuntime | 1.16.0 | MIT | <https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.16.0/License> | AI.ONNX |
| Microsoft.SemanticKernel | 1.74.0 | MIT | <https://licenses.nuget.org/MIT> | AI.LLM |
| ModelContextProtocol.AspNetCore | 1.2.0 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.LLM |
| NCDK | 1.6.1 | LGPL-2.1-only | <https://licenses.nuget.org/LGPL-2.1-only> | AI.Solvers.Chem |
| Newtonsoft.Json | 13.0.3 | MIT | <https://licenses.nuget.org/MIT> | AI.LLM |
| OpenBlasSharp | 0.3.4 | BSD-3-Clause | <https://licenses.nuget.org/BSD-3-Clause> | AI.NeuralNetworks |
| OpenBlasSharp.Windows | 2026.1.17 | BSD-3-Clause | <https://licenses.nuget.org/BSD-3-Clause> | AI.NeuralNetworks |
| Parquet.Net | 6.1.0 | MIT | <https://licenses.nuget.org/MIT> | AI.Script.Data |
| PdfPig | 0.1.15 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.Script.Office |
| Serilog | 4.3.0 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.LLM |
| Serilog.Sinks.Console | 6.1.1 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.LLM |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.LLM |
| SkiaSharp | 2.88.9 | MIT | <https://licenses.nuget.org/MIT> | AI.Charts, AI.Charts.Avalonia, AI.Charts.WinForms |
| SkiaSharp | 3.116.1 | MIT | <https://licenses.nuget.org/MIT> | AI.ComputerVision, AI.ImageEditor |
| SkiaSharp.Views.WindowsForms | 2.88.9 | MIT | <https://licenses.nuget.org/MIT> | AI.Charts.WinForms |
| SQLitePCLRaw.lib.e_sqlite3 | 2.1.12 | Apache-2.0 | <https://licenses.nuget.org/Apache-2.0> | AI.Script.Data |
| System.Net.Http.Json | 8.0.0 | MIT | <https://licenses.nuget.org/MIT> | AI.DataPrepaire |
| System.Net.Http.Json | 10.0.0 | MIT | <https://licenses.nuget.org/MIT> | AI.LLM |
| System.Resources.Extensions | 9.0.0 | MIT | <https://licenses.nuget.org/MIT> | AI.Charts.WinForms |
| System.Text.Json | 10.0.4 | MIT | <https://licenses.nuget.org/MIT> | AI.LLM |
| YamlDotNet | 18.1.0 | MIT | <https://licenses.nuget.org/MIT> | AI.DataPrepaire |

Лицензии взяты из описаний самих пакетов (`.nuspec`). У ILGPU, ILGPU.Algorithms и
Microsoft.ML.OnnxRuntime лицензия задана файлом внутри пакета, поэтому ссылка ведёт на страницу
лицензии этой версии на nuget.org. С пакетами OpenBlasSharp.Windows, SkiaSharp,
SQLitePCLRaw.lib.e_sqlite3 и Microsoft.ML.OnnxRuntime приходят нативные библиотеки (OpenBLAS, Skia,
SQLite, ONNX Runtime) — на условиях этих пакетов.

### ILGPU и ILGPU.Algorithms (NCSA)

[ILGPU](https://github.com/m4rs-mt/ILGPU) — компилятор кода .NET для графических процессоров,
Copyright (c) 2016-2025 ILGPU Project. Лицензия University of Illinois/NCSA Open Source License:
разрешительная, по условиям близка к BSD — при распространении сохраняются уведомление об авторских
правах и текст лицензии.

- **Кто подключает:** `AI.NeuralNetworks.Gpu`, версия 1.5.3.
- **Как используется:** подключаются как отдельные пакеты NuGet без изменений; их код в репозиторий
  не копируется.
- **Текст лицензии:** <https://www.nuget.org/packages/ILGPU/1.5.3/License>.

### NCDK (LGPL-2.1-only)

[NCDK](https://github.com/kazuyaujihara/NCDK) — реализация Chemistry Development Kit на C#,
Copyright © 2016-2021 Kazuya Ujihara. Единственная зависимость с лицензией, обязывающей делиться
изменениями (GNU Lesser General Public License, версия 2.1).

- **Кто подключает:** `AI.Solvers.Chem`, версия 1.6.1.
- **Как используется:** подключается как отдельный пакет NuGet без изменений. Код NCDK в
  репозиторий AIFramework не копируется и в пакет `AI.Solvers.Chem` не входит: NCDK остаётся
  отдельной библиотекой, которую можно заменить своей сборкой той же версии.
- **Исходный код NCDK:** <https://github.com/kazuyaujihara/NCDK>.
- **Текст лицензии:** <https://licenses.nuget.org/LGPL-2.1-only>,
  <https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html>.
