using AI.HighLevelFunctions;
using AI.ClassicMath.MatrixUtils;
using AI.DataStructs.Algebraic;
using System;
using System.Collections.Generic;

namespace AI.ML.DataHandling.FeaturesTransforms;

/// <summary>
/// Метод главных компонент
/// </summary>
[Serializable]
public class PCA
{
    /// <summary>
    /// Наибольшее число проходов сингулярного разложения
    /// </summary>
    public int Iterations { get; set; } = 50;

    /// <summary>
    /// Информация об экземпляре
    /// </summary>
    public PCAInfo Info { get; protected set; }

    /// <summary>
    /// Дисперсии вдоль главных компонент (собственные числа выборочной ковариационной матрицы, делитель n − 1),
    /// по убыванию; как explained_variance_ в sklearn
    /// </summary>
    public Vector Eigenvalues { get; protected set; }

    /// <summary>
    /// Допуск невязки собственной пары, ниже которого разложение считается сошедшимся (<see cref="PCAInfo.IsConvergence"/>)
    /// </summary>
    public double Eps { get; set; } = 0.5;

    /// <summary>
    /// Матрица преобразования: столбцы — главные компоненты в исходных координатах
    /// </summary>
    public Matrix Components => _pca;

    /// <summary>
    /// Средние признаков обучающей выборки; <see cref="Transform(Matrix, bool)"/> вычитает их перед проекцией
    /// </summary>
    public Vector Mean => _mean?.Clone();

    // Число компонент
    private readonly int? _k;
    // Матрица преобразования
    private Matrix _pca;
    // Центр обучающей выборки
    private Vector _mean;

    /// <summary>
    /// Корень из собственных чисел ков матрицы
    /// </summary>
    private Vector _sqrtEigenvalues;

    /// <summary>
    /// Метод главных компонент
    /// </summary>
    /// <param name="k">Число компонент null - все</param>
    public PCA(int? k = null)
    {
        _k = k;
    }

    /// <summary>
    /// Обучение PCA
    /// </summary>
    /// <remarks>
    /// Как <c>sklearn.decomposition.PCA</c>: признаки центрируются, главные компоненты — правые сингулярные
    /// векторы центрированной матрицы данных, дисперсии — σ²/(n − 1). Ковариационная матрица не строится:
    /// её обусловленность — квадрат обусловленности данных, и малые компоненты теряли бы точность. Знак
    /// компоненты выбран, как в sklearn: наибольший по модулю элемент положителен.
    /// </remarks>
    /// <param name="matrix">Матрица данных: строка — объект, столбец — признак</param>
    /// <exception cref="ArgumentException">Объектов меньше двух</exception>
    public PCAInfo Train(Matrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);

        int samples = matrix.Height, features = matrix.Width;

        if (samples < 2)
            throw new ArgumentException("Для метода главных компонент нужны хотя бы два объекта.", nameof(matrix));

        _mean = new Vector(features);
        for (int j = 0; j < features; j++)
        {
            double sum = 0;
            for (int i = 0; i < samples; i++) sum += matrix[i, j];
            _mean[j] = sum / samples;
        }

        Matrix centred = Center(matrix);
        (_, double[] sigma, Matrix v) = SingularValueDecomposition.Decompose(centred, Math.Max(Iterations, 1) * 4);

        var spectrum = new Vector(features);
        for (int j = 0; j < features; j++) spectrum[j] = sigma[j] * sigma[j] / (samples - 1);

        FlipSigns(v);

        Info = new PCAInfo();

        // Определение числа компонент
        int k = _k == null ? features : Math.Min(_k.Value, features);

        Info.SaveVar = 0;
        Info.LastVar = 0;
        for (int i = 0; i < k; i++) Info.SaveVar += spectrum[i]; // Объясненная дисперсия
        for (int i = k; i < features; i++) Info.LastVar += spectrum[i]; // Остаточная дисперсия

        // Мера сходимости: наибольшая невязка ||C·v - λ·v|| по всем найденным парам, C = XᵀX/(n − 1)
        Info.EpsEigenvalues = Residual(centred, spectrum, v);
        Info.IsConvergence = Info.EpsEigenvalues <= Eps;

        Eigenvalues = spectrum.CutAndZero(k); // Топ k собственных чисел
        _sqrtEigenvalues = Eigenvalues.Transform(Math.Sqrt); // Корни из собственных чисел (для нормализации)

        _pca = new Matrix(features, k); // Матрица преобразования: столбцы - компоненты

        for (int component = 0; component < k; component++)
            for (int row = 0; row < features; row++)
                _pca[row, component] = v[row, component];

        return Info;
    }

    // Знак компоненты: наибольший по модулю элемент положителен (sklearn, svd_flip по строкам Vᵀ)
    private static void FlipSigns(Matrix v)
    {
        for (int column = 0; column < v.Width; column++)
        {
            int largest = 0;
            for (int row = 1; row < v.Height; row++)
                if (Math.Abs(v[row, column]) > Math.Abs(v[largest, column])) largest = row;

            if (v[largest, column] < 0)
                for (int row = 0; row < v.Height; row++) v[row, column] = -v[row, column];
        }
    }

    // Данные минус средние обучения
    private Matrix Center(Matrix data)
    {
        if (data.Width != _mean.Count)
            throw new ArgumentException($"Признаков {data.Width}, а модель обучена на {_mean.Count}.", nameof(data));

        var centred = new Matrix(data.Height, data.Width);
        for (int i = 0; i < data.Height; i++)
            for (int j = 0; j < data.Width; j++) centred[i, j] = data[i, j] - _mean[j];

        return centred;
    }

    // Наибольшая невязка собственной пары ковариационной матрицы: max_k ||Xᵀ(X·v_k)/(n − 1) − λ_k·v_k||_inf
    private static double Residual(Matrix centred, Vector values, Matrix vectors)
    {
        int n = centred.Width;
        double worst = 0;

        for (int k = 0; k < n; k++)
        {
            var column = new Vector(n);
            for (int i = 0; i < n; i++) column[i] = vectors[i, k];
            Vector projected = centred.MulMatrOnVectColumn(column);
            Vector back = centred.TransposeMultiply(projected);

            for (int i = 0; i < n; i++)
                worst = Math.Max(worst, Math.Abs((back[i] / (centred.Height - 1)) - (values[k] * column[i])));
        }

        return worst;
    }

    /// <summary>
    /// Обучение PCA
    /// </summary>
    /// <param name="vectors">Матрица данных</param>
    public PCAInfo Train(Vector[] vectors)
    {
        Matrix matrix = Matrix.FromVectorsAsRows(vectors);
        return Train(matrix);
    }

    /// <summary>
    /// Прямое преобразование
    /// </summary>
    /// <param name="data">Данные</param>
    /// <param name="isNormal">Нормализовывать ли</param>
    public Vector[] Transform(IEnumerable<Vector> data, bool isNormal = false)
    {
        Matrix dMatr = Matrix.FromVectorsAsRows(data);
        return Matrix.GetRows(Transform(dMatr, isNormal));
    }

    /// <summary>
    /// Прямое преобразование одного вектора
    /// </summary>
    /// <param name="vector">Данные</param>
    /// <param name="isNormal">Нормализовывать ли</param>
    public Vector Transform(Vector vector, bool isNormal = false)
    {
        return Transform(new[] { vector }, isNormal)[0];
    }

    /// <summary>
    /// Прямое преобразование: проекция центрированных данных на главные компоненты
    /// </summary>
    /// <param name="data">Данные</param>
    /// <param name="isNormal">Нормализовывать ли (делить на корень из дисперсии компоненты, как whiten в sklearn)</param>
    public Matrix Transform(Matrix data, bool isNormal = false)
    {

        if (_pca == null)
            throw new Exception("Обучите алгоритм PCA!");

        // Как sklearn: проекция центрированных данных (средние — с обучения)
        Matrix res = Center(data) * _pca;

        // Нужна ли нормализация 
        if (isNormal)
        {
            for (int i = 0; i < res.Width; i++)
                for (int j = 0; j < res.Height; j++)
                    res[j, i] /= _sqrtEigenvalues[i];
        }

        return res;
    }
}

/// <summary>
/// Информация о преобразовании
/// </summary>
[Serializable]
public class PCAInfo
{
    /// <summary>
    /// Доля сохраненной энергии
    /// </summary>
    public double InfoSaveEnergy => SaveVar / (SaveVar + LastVar);

    /// <summary>
    /// Остаточная дисперсия
    /// </summary>
    public double LastVar { get; set; }

    /// <summary>
    /// Сохраненная дисперсия
    /// </summary>
    public double SaveVar { get; set; }

    /// <summary>
    /// Ошибка при вычисление собственных чисел
    /// </summary>
    public double EpsEigenvalues { get; set; }

    /// <summary>
    /// Сошелся ли алгоритм
    /// </summary>
    public bool IsConvergence { get; set; }

}
