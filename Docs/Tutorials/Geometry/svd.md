# Сингулярное разложение (SVD)

Сингулярное разложение — одна из важнейших факторизаций в линейной алгебре.
Существует для любой матрицы (не обязательно квадратной или симметричной).
Применяется в PCA, вычислении псевдообратной, сжатии данных, TLS и решении гомогенных систем.

## Определение

Для матрицы $A \in \mathbb{R}^{m \times n}$:

$$A = U\,\Sigma\,V^T$$

- $U \in \mathbb{R}^{m \times m}$ — ортогональная матрица (левые сингулярные векторы).
- $\Sigma \in \mathbb{R}^{m \times n}$ — диагональная матрица с $\sigma_1 \geq \sigma_2 \geq \cdots \geq 0$.
- $V \in \mathbb{R}^{n \times n}$ — ортогональная матрица (правые сингулярные векторы).

## Геометрический смысл

Линейное преобразование $A$ раскладывается на три шага:

1. **Поворот** (или отражение) $V^T$ в пространстве $\mathbb{R}^n$.
2. **Масштабирование** $\Sigma$ вдоль координатных осей.
3. **Поворот** (или отражение) $U$ в пространстве $\mathbb{R}^m$.

## Основные применения

| Задача | Использование SVD |
|--------|-------------------|
| PCA | Правые сингулярные векторы $V$ — главные компоненты |
| Псевдообратная | $A^+ = V\Sigma^+ U^T$ |
| Ранг матрицы | Число ненулевых $\sigma_i$ |
| Наименьшие квадраты (TLS) | Правый сингулярный вектор, соответствующий наименьшему $\sigma$ |
| Низкоранговое приближение | $A_k = \sum_{i=1}^{k}\sigma_i\,u_i\,v_i^T$ (теорема Эккарта–Янга) |

## Усечённое SVD

Для $k \ll \min(m,n)$ достаточно вычислить $k$ наибольших сингулярных чисел и соответствующих векторов. Это экономит память и время.

## Числовые замечания

- Сложность полного SVD: $O(\min(mn^2, m^2n))$.
- Сингулярные числа всегда неотрицательны.
- Отношение $\sigma_1 / \sigma_{\min}$ — число обусловленности матрицы.
- Порог отсечения малых $\sigma_i$: обычно $\varepsilon \cdot \sigma_1 \cdot \max(m,n)$, где $\varepsilon$ — машинная точность.

## API

Разложение одно во фреймворке и живёт в ядре: статический класс `SingularValueDecomposition` (`AI.HighLevelFunctions`), всё возвращается кортежем. Сингулярные числа идут по убыванию, как в `numpy.linalg.svd`; столбцы U при нулевых числах дополнены до ортонормированного набора. Прежнее имя `AI.ClassicMath.MatrixUtils.Svd` оставлено переходником с пометкой `[Obsolete]`.

| Член | Описание |
|------|----------|
| `SingularValueDecomposition.Decompose(Matrix A)` | `(Matrix U, double[] sigma, Matrix V)` |
| `SingularValueDecomposition.DecomposeVector(Matrix A)` | То же, но $\sigma$ как `Vector` |

$\Sigma$ отдаётся вектором сингулярных чисел, а не матрицей: диагональ приходится собирать самому.

Исходник: `src/AI/HighLevelFunctions/SingularValueDecomposition.cs`.

## Код

```csharp
using AI.HighLevelFunctions;
using AI.DataStructs.Algebraic;

var A = new Matrix(3, 3);
A[0, 0] = 4; A[0, 1] = 0; A[0, 2] = 1;
A[1, 0] = 0; A[1, 1] = 3; A[1, 2] = 0;
A[2, 0] = 1; A[2, 1] = 0; A[2, 2] = 2;

var (U, sigma, V) = SingularValueDecomposition.Decompose(A);

Console.WriteLine($"σ = [{string.Join(", ", sigma.Select(s => s.ToString("F4")))}]");
Console.WriteLine($"Число обусловленности: {sigma[0] / sigma[^1]:F2}");

// Проверка A = U Σ Vᵀ: Σ приходится собирать из вектора вручную
var S = new Matrix(3, 3);
for (int i = 0; i < sigma.Length; i++) S[i, i] = sigma[i];

var restored = U * S * V.Transpose();
double err = 0;
for (int r = 0; r < 3; r++)
    for (int c = 0; c < 3; c++)
        err += Math.Pow(A[r, c] - restored[r, c], 2);

Console.WriteLine($"‖A − UΣVᵀ‖²F = {err:E3}");
```

Усечённое SVD — отбрасывание малых $\sigma_i$ — даёт наилучшее приближение матрицы меньшего ранга:

```csharp
int k = 2;                            // оставляем две компоненты
var Sk = new Matrix(3, 3);
for (int i = 0; i < k; i++) Sk[i, i] = sigma[i];

var Ak = U * Sk * V.Transpose();
Console.WriteLine($"Доля сохранённой энергии: " +
                  $"{sigma.Take(k).Sum(s => s * s) / sigma.Sum(s => s * s):P1}");
```
