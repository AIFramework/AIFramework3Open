using AI.DataStructs.Algebraic;
using System;

namespace AI.ML.Clustering;

/// <summary>
/// Прежний «быстрый» k-средних на дереве шаров.
/// </summary>
/// <remarks>
/// Делал ровно одну итерацию, а дерево шаров для поиска ближайшего центра не использовал (перебирал все центры);
/// инерция хуже Ллойда в 30 из 30 запусков разведки. Теперь — адаптер над <see cref="KMeans"/> без своей логики.
/// </remarks>
[Serializable]
[Obsolete("Используйте KMeans — единственный k-средних (k-means++ и алгоритм Ллойда); прежний FastKMeans делал одну итерацию.")]
public class FastKMeans : KMeans
{
    /// <summary>
    /// k-средних (адаптер над <see cref="KMeans"/>).
    /// </summary>
    /// <param name="groupCount">Число кластеров.</param>
    public FastKMeans(int groupCount) : base(groupCount)
    {
    }

    /// <summary>
    /// Ближайший центр (дерево шаров не нужно: центров k, перебор — то же самое).
    /// </summary>
    /// <param name="vector">Вектор.</param>
    /// <param name="ballTree">Не используется.</param>
    public int NearestVector(Vector vector, BallTree ballTree) => Classify(vector);
}
