using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Fuzzy.Sets;

/// <summary>
/// Генератор нечеткого множества.
/// </summary>
/// <typeparam name="ElType">Тип элемента.</typeparam>
/// <typeparam name="ImgType">Тип образа элемента.</typeparam>
[Serializable]
public class FuzzySetGenerator<ElType, ImgType>
{
    /// <summary>
    /// Имя множества
    /// </summary>
    public string Name { get; set; }    

    /// <summary>
    /// Набор образов элементов.
    /// </summary>
    public IImageSet<ElType, ImgType> Image { get; set; }

    /// <summary>
    /// Интерфейс для получения коэффициентов принадлежности.
    /// </summary>
    public IMu<ElType, ImgType> Mu { get; set; }

    /// <summary>
    /// Конструктор по умолчанию.
    /// </summary>
    public FuzzySetGenerator() { }

    /// <summary>
    /// Конструктор с параметрами.
    /// </summary>
    /// <param name="image">Набор образов элементов.</param>
    /// <param name="mu">Интерфейс для получения коэффициентов принадлежности.</param>
    public FuzzySetGenerator(IImageSet<ElType, ImgType> image, IMu<ElType, ImgType> mu)
    {
        Image = image;
        Mu = mu;
    }

    /// <summary>
    /// Получение элемента нечеткого множества.
    /// </summary>
    /// <param name="element">Элемент.</param>
    /// <returns>Элемент нечеткого множества.</returns>
    public FuzzySetElement<ElType, ImgType> GetElement(ElType element)
    {
        var im = Image.GetImage(element);

        return new FuzzySetElement<ElType, ImgType>()
        {
            Mu = Mu.GetCoef(element, im),
            Image = im,
            ElementValue = element
        };
    }

    /// <summary>
    /// Генерация нечеткого множества.
    /// </summary>
    /// <param name="elements">Коллекция элементов.</param>
    /// <returns>Нечеткое множество.</returns>
    public FuzzySet<ElType, ImgType> SetGenerate(IEnumerable<ElType> elements)
    {
        var set = new List<FuzzySetElement<ElType, ImgType>>();

        foreach (var item in elements)
        {
            set.Add(GetElement(item));
        }

        return new FuzzySet<ElType, ImgType>(set);
    }

    /// <summary>
    /// «И» (пересечение) нечётких множеств: степень элемента — пересечение степеней во всех множествах.
    /// </summary>
    /// <param name="elements">Элементы</param>
    /// <param name="fuzzySets">Множества</param>
    /// <param name="norm">Пара операций; по умолчанию Заде (минимум)</param>
    /// <param name="w">Параметр Ягера (только для <see cref="FuzzyNorm.Yager"/>)</param>
    public static FuzzySet<ElType, ImgType> And(IEnumerable<ElType> elements,
        IEnumerable<FuzzySetGenerator<ElType, ImgType>> fuzzySets, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
        => Combine(elements, fuzzySets, mu => FuzzyNorms.And(mu, norm, w));

    /// <summary>
    /// «ИЛИ» (объединение) нечётких множеств: степень элемента — объединение степеней во всех множествах.
    /// </summary>
    /// <param name="elements">Элементы</param>
    /// <param name="fuzzySets">Множества</param>
    /// <param name="norm">Пара операций; по умолчанию Заде (максимум)</param>
    /// <param name="w">Параметр Ягера (только для <see cref="FuzzyNorm.Yager"/>)</param>
    public static FuzzySet<ElType, ImgType> Or(IEnumerable<ElType> elements,
        IEnumerable<FuzzySetGenerator<ElType, ImgType>> fuzzySets, FuzzyNorm norm = FuzzyNorm.Zadeh, double w = 2)
        => Combine(elements, fuzzySets, mu => FuzzyNorms.Or(mu, norm, w));

    /// <summary>
    /// «И» по Ягеру с параметром <paramref name="w"/> (прежнее поведение).
    /// </summary>
    [Obsolete("Используйте And(elements, fuzzySets, FuzzyNorm.Yager, w): операция теперь задаётся явно, по умолчанию — Заде.")]
    public static FuzzySet<ElType, ImgType> And(IEnumerable<ElType> elements,
        IEnumerable<FuzzySetGenerator<ElType, ImgType>> fuzzySets, double w)
        => And(elements, fuzzySets, FuzzyNorm.Yager, w);

    /// <summary>
    /// «ИЛИ» по Ягеру с параметром <paramref name="w"/> (прежнее поведение).
    /// </summary>
    [Obsolete("Используйте Or(elements, fuzzySets, FuzzyNorm.Yager, w): операция теперь задаётся явно, по умолчанию — Заде.")]
    public static FuzzySet<ElType, ImgType> Or(IEnumerable<ElType> elements,
        IEnumerable<FuzzySetGenerator<ElType, ImgType>> fuzzySets, double w)
        => Or(elements, fuzzySets, FuzzyNorm.Yager, w);

    private static FuzzySet<ElType, ImgType> Combine(IEnumerable<ElType> elements,
        IEnumerable<FuzzySetGenerator<ElType, ImgType>> fuzzySets, Func<double[], double> operation)
    {
        var sets = fuzzySets.ToList();
        var image = sets[0].Image;
        var result = new FuzzySet<ElType, ImgType>();

        foreach (var el in elements)
        {
            var im = image.GetImage(el);
            double[] mu = sets.Select(set => set.Mu.GetCoef(el, im)).ToArray();

            result.Add(new FuzzySetElement<ElType, ImgType>()
            {
                ElementValue = el,
                Image = im,
                Mu = operation(mu)
            });
        }

        return result;
    }

}
