using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Algorithms.MAPF;

/// <summary>
/// Контейнер решения задачи многоагентного поиска пути.
/// Хранит пути всех агентов и предоставляет метрики.
/// </summary>
[Serializable]
public class MAPFSolution
{
    /// <summary>Пути агентов: для каждого агента — список позиций по временным шагам.</summary>
    public List<List<(int X, int Y)>> Paths { get; set; } = new List<List<(int X, int Y)>>();

    /// <summary>Максимальная длина пути среди всех агентов (мейкспен).</summary>
    public int Makespan => Paths.Count == 0 ? 0 : Paths.Max(p => p.Count);

    /// <summary>Сумма длин всех путей (SoC).</summary>
    public int SumOfCosts => Paths.Sum(p => p.Count);

    /// <summary>
    /// Решение допустимо: проверено решателем перед возвратом (<see cref="FindViolation"/> не нашёл нарушений).
    /// Ложь — решатель не справился и вернул лучшее, что нашёл; причина — в <see cref="FailureReason"/>.
    /// </summary>
    public bool IsSolved { get; set; }

    /// <summary>Почему решение недопустимо; <c>null</c>, если <see cref="IsSolved"/>.</summary>
    public string FailureReason { get; set; }

    /// <summary>
    /// Проверяет корректность решения: все пути допустимы, агенты достигают
    /// целей, нет столкновений (вершинных и рёберных).
    /// </summary>
    /// <param name="map">Карта.</param>
    /// <param name="agents">Список агентов.</param>
    public bool IsValid(GridMap map, List<MAPFAgent> agents) => FindViolation(map, agents) == null;

    /// <summary>
    /// Ищет первое нарушение допустимости: путь не с того старта или не до цели, выход за карту или в стену,
    /// прыжок через клетку, столкновение в клетке или встречный обмен.
    /// </summary>
    /// <param name="map">Карта.</param>
    /// <param name="agents">Список агентов.</param>
    /// <returns>Описание нарушения или <c>null</c>, если решение допустимо.</returns>
    public string FindViolation(GridMap map, List<MAPFAgent> agents)
    {
        if (Paths.Count != agents.Count)
            return $"путей {Paths.Count}, агентов {agents.Count}";

        for (int i = 0; i < agents.Count; i++)
        {
            var path = Paths[i];
            if (path == null || path.Count == 0) return $"у агента {i} нет пути";

            if (path[0].X != agents[i].StartX || path[0].Y != agents[i].StartY)
                return $"агент {i} начинает не со старта";

            var last = path[^1];
            if (last.X != agents[i].GoalX || last.Y != agents[i].GoalY)
                return $"агент {i} не достиг цели";

            for (int t = 0; t < path.Count; t++)
            {
                var (x, y) = path[t];
                if (!map.InBounds(x, y) || map.IsBlocked(x, y))
                    return $"агент {i} в момент {t} вне карты или в стене";

                if (t > 0)
                {
                    int dx = Math.Abs(x - path[t - 1].X);
                    int dy = Math.Abs(y - path[t - 1].Y);
                    if (dx + dy > 1) return $"агент {i} в момент {t} прыгает через клетку";
                }
            }
        }

        int maxT = Makespan;
        for (int t = 0; t < maxT; t++)
        {
            for (int i = 0; i < agents.Count; i++)
            {
                var pi = Pos(i, t);
                for (int j = i + 1; j < agents.Count; j++)
                {
                    var pj = Pos(j, t);
                    if (pi == pj) return $"агенты {i} и {j} в одной клетке в момент {t}";

                    if (t > 0)
                    {
                        var piPrev = Pos(i, t - 1);
                        var pjPrev = Pos(j, t - 1);
                        if (pi == pjPrev && pj == piPrev) return $"агенты {i} и {j} меняются местами в момент {t}";
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Проверка решателя перед возвратом: ставит <see cref="IsSolved"/> и <see cref="FailureReason"/>.
    /// </summary>
    internal static MAPFSolution Checked(MAPFSolution solution, GridMap map, List<MAPFAgent> agents)
    {
        solution ??= new MAPFSolution();
        solution.FailureReason = solution.FindViolation(map, agents);
        solution.IsSolved = solution.FailureReason == null;
        return solution;
    }

    private (int X, int Y) Pos(int agent, int t)
    {
        var p = Paths[agent];
        return t < p.Count ? p[t] : p[^1];
    }
}
