using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Распределённый стохастический алгоритм (DSA) для распределения задач.
/// На каждой итерации каждый агент с заданной вероятностью меняет
/// своё назначение на более выгодное.
/// </summary>
/// <remarks>
/// Ход места — взять свободную задачу или обменяться задачами с её держателем (общий ход папки,
/// <see cref="AllocationCore"/>); число назначений при этом не меняется, начальное назначение — наибольшее возможное.
/// Прежде место могло перейти только на свободную задачу: в квадратной задаче начальная диагональ занимала все
/// задачи и ходов не было (агенты (10, 0), (0, 0), задачи (1, 0), (9, 0): стоимость 18 вместо 2).
/// </remarks>
[Serializable]
public class DSA
{
    private readonly List<AgentDef> _agents;
    private readonly List<TaskDef> _tasks;
    private readonly double _activationProb;
    private readonly int _maxIterations;
    private readonly Random _rng;

    /// <summary>
    /// Создаёт экземпляр алгоритма DSA
    /// </summary>
    /// <param name="agents">Список агентов</param>
    /// <param name="tasks">Список задач</param>
    /// <param name="activationProb">Вероятность активации агента</param>
    /// <param name="maxIterations">Максимальное число итераций</param>
    /// <param name="seed">Начальное значение генератора случайных чисел</param>
    public DSA(List<AgentDef> agents, List<TaskDef> tasks,
        double activationProb = 0.7, int maxIterations = 100, int seed = 42)
    {
        _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _activationProb = activationProb;
        _maxIterations = maxIterations;
        _rng = new Random(seed);
    }

    /// <summary>
    /// Решает задачу распределения методом DSA
    /// </summary>
    public AllocationResult Solve()
    {
        double[,] cost = AllocationCore.SlotCosts(_agents, _tasks, out int[] slotAgent);
        int slots = slotAgent.Length, tasks = _tasks.Count;

        if (slots == 0 || tasks == 0)
            return new AllocationResult { UnassignedTasks = tasks };

        int[] slotTask = AllocationCore.Diagonal(cost);
        int[] holder = AllocationCore.Holders(slotTask, tasks);
        double bestCost = AllocationCore.Total(slotTask, cost);
        int[] best = (int[])slotTask.Clone();

        for (int iter = 0; iter < _maxIterations; iter++)
        {
            bool moved = false;
            for (int s = 0; s < slots; s++)
            {
                if (_rng.NextDouble() > _activationProb) continue;

                (double gain, int task) = AllocationCore.BestMove(s, slotTask, holder, cost);
                if (task < 0) continue;

                AllocationCore.Apply(s, task, slotTask, holder);
                moved = true;
            }

            double total = AllocationCore.Total(slotTask, cost);
            if (total < bestCost)
            {
                bestCost = total;
                best = (int[])slotTask.Clone();
            }

            if (!moved && _activationProb >= 1) break;
        }

        return AllocationCore.Result(best, slotAgent, cost, _agents, _tasks);
    }
}
