using System;
using System.Collections.Generic;
using AI.Algorithms.Matching;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Оптимальное распределение задач: венгерский алгоритм по местам агентов (агент с вместимостью k — k мест).
/// Назначает наибольшее возможное число задач, среди таких — с наименьшей суммарной стоимостью.
/// </summary>
/// <remarks>
/// Эталон для распределённых и жадных решателей папки: их стоимость не меньше стоимости этого решения.
/// Сложность — O(n³), n — большее из числа мест и числа задач.
/// </remarks>
[Serializable]
public class OptimalAllocation
{
    private readonly List<AgentDef> _agents;
    private readonly List<TaskDef> _tasks;

    /// <summary>
    /// Создаёт оптимальный решатель.
    /// </summary>
    /// <param name="agents">Список агентов</param>
    /// <param name="tasks">Список задач</param>
    public OptimalAllocation(List<AgentDef> agents, List<TaskDef> tasks)
    {
        _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
    }

    /// <summary>
    /// Находит оптимальное распределение.
    /// </summary>
    public AllocationResult Solve()
    {
        double[,] cost = AllocationCore.SlotCosts(_agents, _tasks, out int[] slotAgent);

        if (slotAgent.Length == 0 || _tasks.Count == 0)
            return new AllocationResult { UnassignedTasks = _tasks.Count };

        int[] slotTask = new Hungarian(cost).Assignment;
        for (int s = 0; s < slotTask.Length; s++)
            if (slotTask[s] >= _tasks.Count) slotTask[s] = -1;

        return AllocationCore.Result(slotTask, slotAgent, cost, _agents, _tasks);
    }
}
