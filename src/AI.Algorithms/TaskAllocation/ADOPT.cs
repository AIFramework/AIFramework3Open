using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Алгоритм ADOPT (Asynchronous Distributed OPTimization) для
/// распределённого распределения задач.
/// Имитирует асинхронную передачу сообщений в синхронном цикле.
/// </summary>
/// <remarks>
/// <para>
/// Это не полный ADOPT с нижними и верхними границами, а синхронное приближение: каждое место выбирает задачу с
/// наименьшей «своя стоимость + половина стоимостей мест, уже претендующих на неё». После каждого цикла выбор
/// ремонтируется общим правилом папки (задача остаётся за более дешёвым претендентом, остальные берут свободные),
/// запоминается лучший отремонтированный; цикл без конфликтов завершает поиск.
/// </para>
/// <para>
/// Прежде лучшее назначение запоминалось только в цикле без конфликтов: если такого не было, не назначалось ничего
/// (случайная задача 6×6: 0 назначений из 6).
/// </para>
/// </remarks>
[Serializable]
public class ADOPT
{
    private readonly List<AgentDef> _agents;
    private readonly List<TaskDef> _tasks;
    private readonly int _maxCycles;

    /// <summary>
    /// Создаёт экземпляр алгоритма ADOPT
    /// </summary>
    /// <param name="agents">Список агентов</param>
    /// <param name="tasks">Список задач</param>
    /// <param name="maxCycles">Максимальное число циклов</param>
    public ADOPT(List<AgentDef> agents, List<TaskDef> tasks, int maxCycles = 200)
    {
        _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _maxCycles = maxCycles;
    }

    /// <summary>
    /// Решает задачу распределения методом ADOPT
    /// </summary>
    public AllocationResult Solve()
    {
        double[,] cost = AllocationCore.SlotCosts(_agents, _tasks, out int[] slotAgent);
        int slots = slotAgent.Length, tasks = _tasks.Count;

        if (slots == 0 || tasks == 0)
            return new AllocationResult { UnassignedTasks = tasks };

        var current = new int[slots];
        Array.Fill(current, -1);

        int[] best = null;
        double bestCost = double.PositiveInfinity;

        for (int cycle = 0; cycle < _maxCycles; cycle++)
        {
            for (int s = 0; s < slots; s++)
            {
                int bestTask = -1;
                double bestLocal = double.PositiveInfinity;

                for (int t = 0; t < tasks; t++)
                {
                    double local = cost[s, t];
                    for (int s2 = 0; s2 < slots; s2++)
                        if (s2 != s && current[s2] == t)
                            local += cost[s2, t] * 0.5;

                    if (local < bestLocal)
                    {
                        bestLocal = local;
                        bestTask = t;
                    }
                }

                current[s] = bestTask;
            }

            var repaired = (int[])current.Clone();
            AllocationCore.Repair(repaired, cost);
            double total = AllocationCore.Total(repaired, cost);
            if (total < bestCost)
            {
                bestCost = total;
                best = repaired;
            }

            if (ConflictFree(current, tasks)) break;
        }

        return AllocationCore.Result(best, slotAgent, cost, _agents, _tasks);
    }

    private static bool ConflictFree(int[] choice, int tasks)
    {
        var seen = new bool[tasks];
        foreach (int t in choice)
        {
            if (t < 0) continue;
            if (seen[t]) return false;
            seen[t] = true;
        }
        return true;
    }
}
