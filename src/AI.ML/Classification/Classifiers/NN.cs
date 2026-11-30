using AI.DataStructs;
using AI.DataStructs.Algebraic;
using AI.ML.DataHandling.DataSets;
using AI.ML.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace AI.ML.Classification;


/// <summary>
/// Классификатор, работающий по принципу метода эталонов
/// </summary>
[Serializable]
public class NN : IClassifier
{
    private StructClasses _classes;// Классификатор

    /// <summary>
    /// Функция расстояния
    /// </summary>
    [JsonIgnore]
    public Func<Vector, Vector, double> Dist { get; set; } = Distances.BaseDist.SquareEucl;

    /// <summary>
    /// Классы
    /// </summary>
    public StructClasses Classes
    {
        get => _classes;
        set => _classes = value;
    }

    /// <summary>
    ///  Классификатор, работающий по принципу метода эталонов
    /// </summary>
    public NN()
    {
        _classes = new StructClasses();
    }
    /// <summary>
    ///  Классификатор, работающий по принципу метода эталонов
    /// </summary>
    /// <param name="path">Путь до файла</param>
    public NN(string path)
    {
        _classes = new StructClasses();
        _ = Load(path);
    }
    /// <summary>
    ///  Классификатор, работающий по принципу метода эталонов
    /// </summary>
    /// <param name="classifikator">Классы</param>
    public NN(StructClasses classifikator)
    {
        _classes = classifikator;
    }

    // Поиск центра класса
    private Vector GetCentr(Vector[] vectors)
    {
        int Count = vectors.Length;
        Vector output = vectors[0];

        for (int i = 1; i < Count; i++)
            output += vectors[i];

        return output / Count;
    }
    /// <summary>
    /// Добавить эталон в классификатор
    /// </summary>
    /// <param name="tDataset">Набор данных</param>
    /// <param name="numClass">Индекс класса</param>
		public void AddClass(Vector[] tDataset, int numClass)
    {
        Vector a = GetCentr(tDataset);
        _classes.Add(new VectorDatasetItem(a, numClass));
    }
    /// <summary>
    /// Распознавание вектора
    /// </summary>
    /// <param name="inp">Вход</param>
    public int Classify(Vector inp)
    {
        if (_classes.Count == 0)
            return -1;

        // Ближайший эталон — канон поиска соседей (k = 1); при равных расстояниях — первый добавленный
        var distances = new double[_classes.Count];
        for (int i = 0; i < distances.Length; i++)
            distances[i] = Dist(inp, _classes[i].Features);
        return _classes[AI.ML.Utils.MetricsTools.NearestNeighbors.TopK(distances, 1)[0]].ClassMark;
    }
    /// <summary>
    /// Добавить класс
    /// </summary>
    /// <param name="features">Вектор признаков</param>
    /// <param name="num">Метка </param>
    public void AddClass(Vector features, int num)
    {
        VectorDatasetItem structClass = new VectorDatasetItem
        {
            Features = features.Clone(),
            ClassMark = num
        };
        _classes.Add(structClass);
    }
    /// <summary>
    /// Возвращает вектор, длина которого равна количеству классов, значение по индексу искомого класса устанавливается равным единице, а по остальным индексам равно нулю.
    /// </summary>
    /// <param name="inp">Вектор входных данных</param>
    public Vector ClassifyProbVector(Vector inp)
    {
        List<int> indexis = new List<int>();

        for (int i = 0; i < _classes.Count; i++)
            indexis.Add(_classes[i].ClassMark);

        int Max = indexis.Max();

        Vector classes = new Vector(Max + 1)
        {
            [Classify(inp)] = 1
        };

        return classes;
    }
    /// <summary>
    /// Обучение классификатора
    /// </summary>
    /// <param name="features">Признаки</param>
    /// <param name="classes">Метки классов</param>
    public void Train(Vector[] features, int[] classes)
    {
        if (features.Length != classes.Length)
            throw new InvalidOperationException("Число вектров признаков и число меток классов не совпадают");


        for (int i = 0; i < features.Length; i++)
            AddClass(features[i], classes[i]);
    }
    /// <summary>
    /// Обучение классификатора
    /// </summary>
    /// <param name="dataset">Набор данных признаки-метка</param>
    public void Train(VectorDataset dataset)
    {
        for (int i = 0; i < dataset.Count; i++)
            AddClass(dataset[i].Features, dataset[i].ClassMark);
    }

    /// <summary>
    /// Обучение классификатора (группировка данных)
    /// </summary>
    /// <param name="dataset">Набор данных признаки-метка</param>
    public void TrainGroup(VectorDataset dataset)
    {
        VectorDataset data = dataset.GroupMean();

        for (int i = 0; i < data.Count; i++)
            AddClass(data[i].Features, data[i].ClassMark);
    }
    /// <summary>
    /// Сохранить в файл
    /// </summary>
    /// <param name="path">Путь до файла</param>
    public void Save(string path)   => SafeSerializer.Save(path, this, AiMlJsonOptions.Default);

    /// <summary>
    /// Сохранить в поток
    /// </summary>
    /// <param name="stream">Поток</param>
    public void Save(Stream stream) => SafeSerializer.Save(stream, this, AiMlJsonOptions.Default);

    /// <summary>
    /// Загрузить из файла
    /// </summary>
    /// <param name="path">Путь до файла</param>
    /// <returns></returns>
    public static NN Load(string path)   => SafeSerializer.Load<NN>(path, AiMlJsonOptions.Default);

    /// <summary>
    /// Загрузить из потока
    /// </summary>
    /// <param name="stream">Поток</param>
    /// <returns></returns>
    public static NN Load(Stream stream) => SafeSerializer.Load<NN>(stream, AiMlJsonOptions.Default);
}
