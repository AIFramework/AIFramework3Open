using AI.DataStructs.Algebraic;
using System;

namespace AI.HighLevelFunctions;

/// <summary>
/// Сингулярное разложение (односторонний метод Якоби): <c>A = U·Σ·Vᵀ</c>.
/// </summary>
/// <remarks>
/// Единственная реализация во фреймворке. Лежит в ядре, потому что её зовёт канон МНК
/// (<see cref="AI.Statistics.OrdinaryLeastSquares"/>); прежнее имя <c>AI.ClassicMath.MatrixUtils.Svd</c> —
/// переходник с пометкой [Obsolete].
/// </remarks>
[Serializable]
public static class SingularValueDecomposition
{
    /// <summary>
    /// SVD с возвратом сингулярных значений как Vector (рекомендуемый API).
    /// </summary>
    /// <param name="A">Матрица произвольного размера (m×n)</param>
    /// <param name="maxSweeps">Максимальное число проходов</param>
    /// <param name="eps">Порог сходимости</param>
    public static (Matrix U, Vector Sigma, Matrix V) DecomposeVector(
        Matrix A, int maxSweeps = 200, double eps = 1e-12)
    {
        var (u, s, v) = Decompose(A, maxSweeps, eps);
        return (u, new Vector(s), v);
    }

    /// <summary>
    /// Выполняет сингулярное разложение матрицы A методом одностороннего вращения Якоби.
    /// Возвращает матрицу U, массив сингулярных значений sigma и матрицу V.
    /// </summary>
    /// <param name="A">Матрица произвольного размера (m×n)</param>
    /// <param name="maxSweeps">Максимальное число проходов</param>
    /// <param name="eps">Порог сходимости</param>
    public static (Matrix U, double[] sigma, Matrix V) Decompose(
        Matrix A, int maxSweeps = 200, double eps = 1e-12)
    {
        int m = A.Height;
        int n = A.Width;

        Matrix B = A.Copy();

        Matrix V = new Matrix(n, n);
        for (int i = 0; i < n; i++) V[i, i] = 1.0;

        for (int sweep = 0; sweep < maxSweeps; sweep++)
        {
            double offNorm = 0;
            bool rotated = false;

            for (int p = 0; p < n - 1; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    double alpha = 0, beta = 0, gamma = 0;
                    for (int i = 0; i < m; i++)
                    {
                        alpha += B[i, p] * B[i, p];
                        beta += B[i, q] * B[i, q];
                        gamma += B[i, p] * B[i, q];
                    }

                    offNorm += gamma * gamma;

                    // Столбцы уже ортогональны с относительной точностью eps; нулевое скалярное произведение
                    // пропускается явно: при двух нулевых столбцах zeta была бы 0/0
                    if (gamma == 0 || Math.Abs(gamma) < eps * Math.Sqrt(alpha * beta))
                        continue;

                    rotated = true;

                    double zeta = (beta - alpha) / (2.0 * gamma);

                    // При равных нормах столбцов zeta = 0 и нужен поворот на 45 градусов;
                    // Math.Sign(0) дал бы t = 0, то есть вращение молча пропускалось бы
                    double sign = zeta >= 0 ? 1.0 : -1.0;
                    double t = sign / (Math.Abs(zeta) + Math.Sqrt(1.0 + zeta * zeta));
                    double c = 1.0 / Math.Sqrt(1.0 + t * t);
                    double s = c * t;

                    for (int i = 0; i < m; i++)
                    {
                        double bp = B[i, p];
                        double bq = B[i, q];
                        B[i, p] = c * bp - s * bq;
                        B[i, q] = s * bp + c * bq;
                    }

                    for (int i = 0; i < n; i++)
                    {
                        double vp = V[i, p];
                        double vq = V[i, q];
                        V[i, p] = c * vp - s * vq;
                        V[i, q] = s * vp + c * vq;
                    }
                }
            }

            // Проход без единого поворота значит, что все пары столбцов ортогональны по относительному критерию:
            // абсолютный порог offNorm на плохо масштабированных матрицах недостижим, и шли все проходы
            if (!rotated || offNorm < eps * eps) break;
        }

        double[] norms = new double[n];

        for (int j = 0; j < n; j++)
        {
            double norm = 0;
            for (int i = 0; i < m; i++) norm += B[i, j] * B[i, j];
            norms[j] = Math.Sqrt(norm);
        }

        // Сингулярные числа по убыванию, как numpy.linalg.svd и LAPACK: потребители (Кабш, псевдообратная,
        // ранг, нуль-пространство) берут последний столбец как направление наименьшего числа
        int[] order = new int[n];
        for (int j = 0; j < n; j++) order[j] = j;
        Array.Sort(order, (a, b) => norms[b].CompareTo(norms[a]) != 0 ? norms[b].CompareTo(norms[a]) : a.CompareTo(b));

        double[] sigma = new double[n];
        Matrix U = new Matrix(m, n);
        Matrix sortedV = new Matrix(n, n);

        double largest = n > 0 ? norms[order[0]] : 0;
        double floor = Math.Max(m, n) * MachineEpsilon * largest;
        var filled = new bool[n];

        for (int j = 0; j < n; j++)
        {
            int source = order[j];
            sigma[j] = norms[source];

            for (int i = 0; i < n; i++) sortedV[i, j] = V[i, source];

            if (sigma[j] > floor && sigma[j] > 0)
            {
                double inv = 1.0 / sigma[j];
                for (int i = 0; i < m; i++) U[i, j] = B[i, source] * inv;
                filled[j] = true;
            }
        }

        CompleteOrthonormal(U, filled);

        return (U, sigma, sortedV);
    }

    private const double MachineEpsilon = 2.220446049250313e-16;

    /// <summary>
    /// Дополняет столбцы U при нулевых сингулярных числах до ортонормированного набора (как в редуцированном
    /// SVD numpy): иначе произведение V·Uᵀ вырождено, и, например, поворот Кабша для плоской молекулы не ортогонален.
    /// </summary>
    private static void CompleteOrthonormal(Matrix u, bool[] filled)
    {
        int m = u.Height, n = u.Width;
        int count = 0;
        foreach (bool f in filled) if (f) count++;

        int basis = 0;
        var candidate = new double[m];

        for (int j = 0; j < n && count < m; j++)
        {
            if (filled[j]) continue;

            while (basis < m)
            {
                Array.Clear(candidate);
                candidate[basis++] = 1;

                // Ортогонализация дважды: одного прохода Грама — Шмидта мало для точной ортогональности
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int k = 0; k < n; k++)
                    {
                        if (!filled[k]) continue;

                        double dot = 0;
                        for (int i = 0; i < m; i++) dot += u[i, k] * candidate[i];
                        for (int i = 0; i < m; i++) candidate[i] -= dot * u[i, k];
                    }
                }

                double norm = 0;
                for (int i = 0; i < m; i++) norm += candidate[i] * candidate[i];
                norm = Math.Sqrt(norm);

                if (norm < 0.5) continue;

                for (int i = 0; i < m; i++) u[i, j] = candidate[i] / norm;
                filled[j] = true;
                count++;
                break;
            }
        }
    }
}
