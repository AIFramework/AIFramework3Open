using AI.Extensions;
using System;
using System.Collections.Generic;
using AI.DataPrepaire.NLPUtils.RegexpNLP;

namespace AI.NLP;

/// <summary>
/// Суммаризация
/// </summary>
[Serializable]
public class TextSummarization
{
    private readonly List<DataSummText> dataSummTexts = new List<DataSummText>();
    private ProbabilityDictionaryData<string>[] probabilityDictionaryDatas;
    private readonly ProbabilityDictionary probabilityDictionary = new ProbabilityDictionary();
    private ProbabilityDictionaryData<string>[][] probabilityDictionaryDataSeqs;
    private string[] seqs;
    private Dictionary<string, double> globalProb;

    /// <summary>
    /// Суммаризация
    /// </summary>
    public TextSummarization()
    {

    }

    /// <summary>
    /// Суммаризация текста
    /// </summary>
    /// <param name="text">Текст</param>
    /// <param name="num">Кол-во предложений для описания текста</param>
    /// <returns></returns>
    public string Summarization(string text, int num = 1)
    {
        Step1(text);
        Step2();

        dataSummTexts.Sort((a, b) => b.W.CompareTo(a.W));

        int take = Math.Min(num, dataSummTexts.Count);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < take; i++)
            _ = sb.Append(dataSummTexts[i].Str).Append("\n\n");

        return sb.ToString();
    }

    /// <summary>
    /// Выдает предложения — адаптер на канон <see cref="SentencesTokenizer"/> (реестр № 84, № 182; решение Д16).
    /// </summary>
    /// <remarks>
    /// Прежняя своя разбивка ошибалась на обычном тексте: «Работал в США. Потом вернулся.» давала одно
    /// предложение «…в СШ Потом…» (удаляла заглавную букву с точкой как инициал), выбрасывала скобки и инициалы.
    /// </remarks>
    /// <param name="text">Текст</param>
    [Obsolete("Используйте AI.DataPrepaire.NLPUtils.RegexpNLP.SentencesTokenizer.Tokenize (реестр № 84).")]
    public static string[] GetSeqs(string text) => Sentences(text);

    private static string[] Sentences(string text) => [.. Splitter.Tokenize(text ?? string.Empty)];

    private static readonly SentencesTokenizer Splitter = new();

    /// <summary>
    /// Первый шаг алгоритма (составление вероятностных словарей)
    /// </summary>
    /// <param name="text">Текст</param>
    private void Step1(string text)
    {
        seqs = Sentences(text);

        probabilityDictionaryDataSeqs = new ProbabilityDictionaryData<string>[seqs.Length][];

        for (int i = 0; i < seqs.Length; i++)
            probabilityDictionaryDataSeqs[i] = probabilityDictionary.Run(seqs[i]);

        string text2 = string.Join(" ", seqs);
        probabilityDictionaryDatas = probabilityDictionary.Run(text2);

        // Индексируем глобальные вероятности по слову — избавляет GetW от O(n*m) перебора.
        globalProb = new Dictionary<string, double>(probabilityDictionaryDatas.Length, StringComparer.Ordinal);
        for (int i = 0; i < probabilityDictionaryDatas.Length; i++)
        {
            string w = probabilityDictionaryDatas[i].Word;
            if (!globalProb.ContainsKey(w))
                globalProb[w] = probabilityDictionaryDatas[i].Probability;
        }
    }


    // Второй шаг составления списка: предложение, вес
    private void Step2()
    {
        dataSummTexts.Clear();
        for (int i = 0; i < seqs.Length; i++)
        {
            double w = GetW(i);
            if (!(double.IsNaN(w) || double.IsInfinity(w)))
                dataSummTexts.Add(new DataSummText(seqs[i], w));
        }
    }


    // Расчет семантического веса
    private double GetW(int ind)
    {
        ProbabilityDictionaryData<string>[] seq = probabilityDictionaryDataSeqs[ind];
        int len = seq.Length;
        if (len == 0) return double.NaN;

        double w = 0;
        int valid = 0;
        for (int i = 0; i < len; i++)
        {
            double inSeqProb = seq[i].Probability;
            if (inSeqProb <= 0) continue;

            if (globalProb.TryGetValue(seq[i].Word, out double gp) && gp > 0)
            {
                w += gp / inSeqProb;
                valid++;
            }
        }

        return valid == 0 ? 0 : w / len;
    }



}

/// <summary>
/// Данные предложений
/// </summary>
public class DataSummText
{
    /// <summary>
    /// Вес
    /// </summary>
    public double W { get; set; }
    /// <summary>
    /// Содержание
    /// </summary>
    public string Str { get; set; }

    /// <summary>
    /// Данные предложений
    /// </summary>
    /// <param name="str">строка</param>
    /// <param name="w">вес</param>
    public DataSummText(string str, double w)
    {
        W = w;
        Str = str;
    }
}
