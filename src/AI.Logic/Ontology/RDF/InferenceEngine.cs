using System;
using System.Collections.Generic;

namespace AI.Logic.Ontology.RDF;

/// <summary>
/// Класс для выполнения логического вывода в RDF-онтологии.
/// </summary>
[Serializable]
public class InferenceEngine
{
    private Ontology ontology;

    /// <summary>
    /// Инициализирует новый экземпляр класса InferenceEngine.
    /// </summary>
    /// <param name="ontology">Онтология для выполнения логического вывода.</param>
    public InferenceEngine(Ontology ontology)
    {
        this.ontology = ontology;
    }

    /// <summary>
    /// Выполняет логический вывод по правилам RDFS.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Правила: rdfs9 — <c>x rdf:type C</c> и <c>C rdfs:subClassOf D</c> дают <c>x rdf:type D</c>; rdfs7 — <c>x P y</c> и
    /// <c>P rdfs:subPropertyOf Q</c> дают <c>x Q y</c>; rdfs11 и rdfs5 — транзитивность иерархий классов и свойств.
    /// Возвращаются только новые триплеты, без повторов; циклы в иерархии не зацикливают вывод.
    /// </para>
    /// <para>
    /// Прежде вывод шёл в обратную сторону — экземпляр получал тип подкласса (<c>rex type Dog</c> из <c>rex type Animal</c>),
    /// а «универсальное» правило склеивало любые два триплета с общим звеном (<c>tom subClassOf Animal</c>). Из
    /// <c>Dog subClassOf Animal</c> и <c>tom type Dog</c> теперь выводится <c>tom type Animal</c>.
    /// </para>
    /// </remarks>
    /// <returns>Список выведенных триплетов.</returns>
    public List<Triple> Infer()
    {
        List<Triple> triples = ontology.GetTriples();
        var known = new HashSet<(string, string, string)>();
        foreach (Triple triple in triples) known.Add((triple.Subject, triple.Predicate, triple.Object));

        var inferred = new List<Triple>();

        void Add(string subject, string predicate, string obj)
        {
            if (known.Add((subject, predicate, obj))) inferred.Add(new Triple(subject, predicate, obj));
        }

        Dictionary<string, HashSet<string>> superClasses = Ancestors(triples, "rdfs:subClassOf");
        Dictionary<string, HashSet<string>> superProperties = Ancestors(triples, "rdfs:subPropertyOf");

        // rdfs11, rdfs5: транзитивное замыкание иерархий
        foreach ((string cls, HashSet<string> ancestors) in superClasses)
            foreach (string ancestor in ancestors) Add(cls, "rdfs:subClassOf", ancestor);

        foreach ((string property, HashSet<string> ancestors) in superProperties)
            foreach (string ancestor in ancestors) Add(property, "rdfs:subPropertyOf", ancestor);

        foreach (Triple triple in triples)
        {
            // rdfs9: экземпляр класса — экземпляр всех его надклассов
            if (triple.Predicate == "rdf:type" && superClasses.TryGetValue(triple.Object, out HashSet<string> classes))
                foreach (string cls in classes) Add(triple.Subject, "rdf:type", cls);

            // rdfs7: утверждение с под-свойством верно и для всех над-свойств
            if (superProperties.TryGetValue(triple.Predicate, out HashSet<string> properties))
                foreach (string property in properties) Add(triple.Subject, property, triple.Object);
        }

        return inferred;
    }

    /// <summary>Для каждого узла иерархии — все его предки по отношению <paramref name="relation"/> (обход в ширину).</summary>
    private static Dictionary<string, HashSet<string>> Ancestors(List<Triple> triples, string relation)
    {
        var parents = new Dictionary<string, List<string>>();
        foreach (Triple triple in triples)
        {
            if (triple.Predicate != relation) continue;
            if (!parents.TryGetValue(triple.Subject, out List<string> list)) parents[triple.Subject] = list = [];
            list.Add(triple.Object);
        }

        var result = new Dictionary<string, HashSet<string>>();
        foreach (string node in parents.Keys)
        {
            var ancestors = new HashSet<string>();
            var queue = new Queue<string>(parents[node]);
            while (queue.Count > 0)
            {
                string next = queue.Dequeue();
                if (next == node || !ancestors.Add(next)) continue;
                if (parents.TryGetValue(next, out List<string> up))
                    foreach (string parent in up) queue.Enqueue(parent);
            }

            result[node] = ancestors;
        }

        return result;
    }
}
