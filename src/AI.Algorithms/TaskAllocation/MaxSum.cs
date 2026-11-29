using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Алгоритм Max-Sum (передача сообщений на факторном графе)
/// для распределённого распределения задач
/// </summary>
/// <remarks>
/// <para>
/// Сообщения — как у передачи сообщений для паросочетания наибольшего веса (Bayati, Shah, Sharma, 2008):
/// место → задача: w − max(0, лучшее из сообщений других задач этому месту); задача → место — симметрично;
/// ноль — вариант «не назначено». Вес пары w = P − c, P больше любой разницы стоимостей, поэтому сначала
/// наибольшее число назначений, затем наименьшая стоимость (задача папки, эталон — <see cref="OptimalAllocation"/>).
/// Сообщения сглаживаются пополам. Решение по сообщениям ремонтируется общим правилом папки: задача, на которую
/// претендуют двое, остаётся за более дешёвым местом, остальные места берут свободные задачи.
/// </para>
/// <para>
/// Прежде сообщение агента к задаче росло, когда привлекательны другие задачи (знак наоборот), а пара выбиралась
/// только при положительной пользе Value − c: при Value = 1 и расстояниях больше 1 не назначалось ничего.
/// <see cref="TaskDef.Value"/> теперь входит только в <see cref="AllocationResult.TotalValue"/>.
/// </para>
/// </remarks>
[Serializable]
public class MaxSum
{
    private readonly List<AgentDef> _agents;
    private readonly List<TaskDef> _tasks;
    private readonly int _maxIterations;

    /// <summary>
    /// Создаёт экземпляр алгоритма Max-Sum
    /// </summary>
    /// <param name="agents">Список агентов</param>
    /// <param name="tasks">Список задач</param>
    /// <param name="maxIterations">Максимальное число итераций</param>
    public MaxSum(List<AgentDef> agents, List<TaskDef> tasks, int maxIterations = 50)
    {
        _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _maxIterations = maxIterations;
    }

    /// <summary>
    /// Решает задачу распределения методом Max-Sum
    /// </summary>
    public AllocationResult Solve()
    {
        double[,] cost = AllocationCore.SlotCosts(_agents, _tasks, out int[] slotAgent);
        int slots = slotAgent.Length, tasks = _tasks.Count;

        if (slots == 0 || tasks == 0)
            return new AllocationResult { UnassignedTasks = tasks };

        double maxCost = 0;
        foreach (double c in cost) maxCost = Math.Max(maxCost, Math.Abs(c));
        double prize = 1 + 2 * (Math.Min(slots, tasks) + 1) * maxCost;

        var toTask = new double[slots, tasks];
        var toSlot = new double[slots, tasks];

        for (int iter = 0; iter < _maxIterations; iter++)
        {
            for (int s = 0; s < slots; s++)
            {
                (double first, int arg, double second) = Top2Row(toSlot, s, tasks);
                for (int t = 0; t < tasks; t++)
                {
                    double other = t == arg ? second : first;
                    double message = prize - cost[s, t] - Math.Max(0, other);
                    toTask[s, t] = 0.5 * toTask[s, t] + 0.5 * message;
                }
            }

            for (int t = 0; t < tasks; t++)
            {
                (double first, int arg, double second) = Top2Column(toTask, t, slots);
                for (int s = 0; s < slots; s++)
                {
                    double other = s == arg ? second : first;
                    double message = prize - cost[s, t] - Math.Max(0, other);
                    toSlot[s, t] = 0.5 * toSlot[s, t] + 0.5 * message;
                }
            }
        }

        var slotTask = new int[slots];
        for (int s = 0; s < slots; s++)
        {
            (double best, int arg, _) = Top2Row(toSlot, s, tasks);
            slotTask[s] = best > 0 ? arg : -1;
        }

        AllocationCore.Repair(slotTask, cost);
        return AllocationCore.Result(slotTask, slotAgent, cost, _agents, _tasks);
    }

    private static (double First, int Arg, double Second) Top2Row(double[,] m, int row, int count)
    {
        double first = double.NegativeInfinity, second = double.NegativeInfinity;
        int arg = -1;
        for (int j = 0; j < count; j++)
        {
            double v = m[row, j];
            if (v > first) { second = first; first = v; arg = j; }
            else if (v > second) second = v;
        }
        return (first, arg, second);
    }

    private static (double First, int Arg, double Second) Top2Column(double[,] m, int column, int count)
    {
        double first = double.NegativeInfinity, second = double.NegativeInfinity;
        int arg = -1;
        for (int i = 0; i < count; i++)
        {
            double v = m[i, column];
            if (v > first) { second = first; first = v; arg = i; }
            else if (v > second) second = v;
        }
        return (first, arg, second);
    }
}
