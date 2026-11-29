using System;
using System.Collections.Generic;
using AI.DataStructs.Algebraic;
using AI.Statistics.MixtureModeling;

namespace AI.Logic.Probability;

/// <summary>
/// Класс для байесовского вывода.
/// </summary>
[Serializable]
public class BayesianInference
{
    /// <summary>
    /// Вероятностное пространство.
    /// </summary>
    private Dictionary<string, double> probabilities = new Dictionary<string, double>();

    /// <summary>
    /// Устанавливает априорные вероятности.
    /// </summary>
    /// <param name="event">Событие.</param>
    /// <param name="probability">Вероятность события.</param>
    public void SetPrior(string @event, double probability)
    {
        probabilities[@event] = probability;
    }

    /// <summary>
    /// Возвращает априорную вероятность события.
    /// </summary>
    /// <param name="event">Событие.</param>
    /// <returns>Априорная вероятность события.</returns>
    public double GetPrior(string @event)
    {
        return probabilities.ContainsKey(@event) ? probabilities[@event] : 0.0;
    }

    /// <summary>
    /// Обновляет вероятность события на основе новых данных с использованием теоремы Байеса.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Апостериорные вероятности считает канон ядра <see cref="Bayesian.CalcAposteori"/> (в логарифмах, с нормировкой) —
    /// их сумма по объявленным гипотезам равна 1.
    /// </para>
    /// <para>
    /// Правдоподобие нужно для каждой гипотезы: без него знаменатель формулы Байеса не определён. Прежде гипотеза без
    /// правдоподобия сохраняла априорную вероятность, остальные нормировались без неё, и сумма апостериорных выходила
    /// больше единицы (1,4). Теперь это <see cref="ArgumentException"/>, как и наблюдение, невозможное ни при одной гипотезе.
    /// </para>
    /// </remarks>
    /// <param name="likelihoods">Вероятности доказательства при различных гипотезах.</param>
    /// <param name="hypotheses">Гипотезы и их априорные вероятности.</param>
    /// <exception cref="ArgumentException">Не для всех гипотез задано правдоподобие или все правдоподобия нулевые.</exception>
    public void UpdateProbabilities(Dictionary<string, double> likelihoods, Dictionary<string, double> hypotheses)
    {
        ArgumentNullException.ThrowIfNull(likelihoods);
        ArgumentNullException.ThrowIfNull(hypotheses);

        var names = new List<string>(hypotheses.Keys);
        var missing = names.FindAll(name => !likelihoods.ContainsKey(name));
        if (missing.Count > 0)
            throw new ArgumentException(
                $"Не задано правдоподобие для гипотез: {string.Join(", ", missing)}. Без него апостериорные вероятности не определены.",
                nameof(likelihoods));

        var prior = new Vector(names.Count);
        var likelihood = new Vector(names.Count);
        double evidence = 0;
        for (int i = 0; i < names.Count; i++)
        {
            prior[i] = hypotheses[names[i]];
            likelihood[i] = likelihoods[names[i]];
            evidence += prior[i] * likelihood[i];
        }

        if (!(evidence > 0))
            throw new ArgumentException(
                "Наблюдение невозможно ни при одной гипотезе (сумма правдоподобий, взвешенных априорными вероятностями, равна 0).",
                nameof(likelihoods));

        Vector posterior = Bayesian.CalcAposteori(likelihood, prior);
        for (int i = 0; i < names.Count; i++) probabilities[names[i]] = posterior[i];
    }

    /// <summary>
    /// Возвращает апостериорную вероятность гипотезы.
    /// </summary>
    /// <param name="hypothesis">Гипотеза.</param>
    /// <returns>Апостериорная вероятность гипотезы.</returns>
    public double GetPosterior(string hypothesis)
    {
        return probabilities.ContainsKey(hypothesis) ? probabilities[hypothesis] : 0.0;
    }
}
