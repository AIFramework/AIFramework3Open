using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Алгоритм MGM (Maximum Gain Message) для распределённого распределения задач.
/// На каждой итерации каждый агент вычисляет потенциальный выигрыш от смены
/// назначения и обменивается сообщениями; меняет назначение тот,
/// у кого максимальный выигрыш.
/// </summary>
/// <remarks>
/// Ограничение «одна задача — одному месту» делает соседями все места, поэтому за итерацию ходит одно место с
/// наибольшим выигрышем (при равенстве — с меньшим номером), а ход с обменом согласуется с держателем задачи, как в
/// MGM-2. Суммарная стоимость не растёт, поиск останавливается в локальном оптимуме по обменам.
/// Прежде место могло перейти только на свободную задачу: в квадратной задаче ходов не было.
/// </remarks>
[Serializable]
public class MGM
{
    private readonly List<AgentDef> _agents;
    private readonly List<TaskDef> _tasks;
    private readonly int _maxIterations;

    /// <summary>
    /// Создаёт экземпляр алгоритма MGM
    /// </summary>
    /// <param name="agents">Список агентов</param>
    /// <param name="tasks">Список задач</param>
    /// <param name="maxIterations">Максимальное число итераций</param>
    public MGM(List<AgentDef> agents, List<TaskDef> tasks, int maxIterations = 100)
    {
        _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _maxIterations = maxIterations;
    }

    /// <summary>
    /// Решает задачу распределения методом MGM
    /// </summary>
    public AllocationResult Solve()
    {
        double[,] cost = AllocationCore.SlotCosts(_agents, _tasks, out int[] slotAgent);
        int slots = slotAgent.Length, tasks = _tasks.Count;

        if (slots == 0 || tasks == 0)
            return new AllocationResult { UnassignedTasks = tasks };

        int[] slotTask = AllocationCore.Diagonal(cost);
        int[] holder = AllocationCore.Holders(slotTask, tasks);

        for (int iter = 0; iter < _maxIterations; iter++)
        {
            int winner = -1, winnerTask = -1;
            double winnerGain = 0;

            for (int s = 0; s < slots; s++)
            {
                (double gain, int task) = AllocationCore.BestMove(s, slotTask, holder, cost);
                if (task >= 0 && gain > winnerGain)
                {
                    winnerGain = gain;
                    winner = s;
                    winnerTask = task;
                }
            }

            if (winner < 0) break;
            AllocationCore.Apply(winner, winnerTask, slotTask, holder);
        }

        return AllocationCore.Result(slotTask, slotAgent, cost, _agents, _tasks);
    }
}
