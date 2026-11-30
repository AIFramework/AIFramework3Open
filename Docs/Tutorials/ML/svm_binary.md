# Машина опорных векторов (SVM)

## Назначение

**SVM** (Support Vector Machine) ищет разделяющую поверхность с **максимальным зазором** между классами. Решение
выражается через немногие точки выборки — **опорные векторы**. Ядро позволяет строить нелинейную границу, не выписывая
признаки явно. Класс `SupportVectorClassifier` устроен как `sklearn.svm.SVC` (C-SVC LIBSVM).

## Математическая основа

Прямая задача:

$$
\min_{w, b} \frac{1}{2}\|w\|^2 + C \sum_{i=1}^n \max(0,\; 1 - y_i(w^T \varphi(x_i) + b))
$$

Двойственная, которую и решает метод:

$$
\min_{\alpha} \frac{1}{2}\alpha^T Q \alpha - \sum_i \alpha_i, \quad 0 \le \alpha_i \le C, \quad \sum_i y_i \alpha_i = 0,
\quad Q_{ij} = y_i y_j K(x_i, x_j)
$$

Решающая функция $f(x) = \sum_i \alpha_i y_i K(x_i, x) + b$; опорные векторы — точки с $\alpha_i > 0$.

## Ядра

| Ядро | $K(x, z)$ |
|---|---|
| `Linear` | $x^T z$ |
| `Rbf` | $\exp(-\gamma \lVert x - z \rVert^2)$ |
| `Polynomial` | $(\gamma\, x^T z + c_0)^{d}$ |

По умолчанию $\gamma$ как `gamma="scale"` в sklearn: $1/(\text{число признаков} \cdot \operatorname{Var} X)$.

## Алгоритм SMO

На каждом шаге меняется пара переменных $\alpha_i, \alpha_j$, нарушающая условия ККТ сильнее других (выбор по второму
порядку, правило WSS3 LIBSVM); шаг решается аналитически и обрезается к ящику $[0, C]$. Остановка — когда нарушение
не больше `Tolerance` (1e-3). Больше двух классов — «один против одного» и голосование.

## Параметры класса `SupportVectorClassifier`

| Параметр | Тип | Описание |
|---|---|---|
| `Kernel` | `SvmKernel` | Ядро (по умолчанию `Rbf`) |
| `C` | `double` | Штраф за нарушение зазора |
| `Gamma` | `double` | γ ядер; 0 — «scale» |
| `Degree`, `Coef0` | `int`, `double` | Степень и свободный член полиномиального ядра |
| `Tolerance` | `double` | Допуск остановки SMO |

Прежний `SVMBinary` (градиентный спуск по нескольким точкам эпохи, двойственную задачу не решал) — устаревший адаптер
над `SupportVectorClassifier` с линейным ядром.

## Примеры

```csharp
using AI.ML.Classification;

var svm = new SupportVectorClassifier { Kernel = SvmKernel.Rbf, C = 1.0 };
svm.Train(features, labels);

int predicted = svm.Classify(x);
double[] f = svm.Decision(x);
int supportCount = svm.SupportVectors.Length;
```

## Сравнение с `LinearClassifierBinarry`

| Критерий | LinearClassifier | SupportVectorClassifier |
|---|---|---|
| Обучение | градиентный спуск по всей выборке | двойственная задача (SMO) |
| Граница | линейная | линейная или нелинейная (ядро) |
| Максимальный зазор | не гарантируется | точное решение задачи с допуском ККТ |
| Классов | два | сколько угодно |
