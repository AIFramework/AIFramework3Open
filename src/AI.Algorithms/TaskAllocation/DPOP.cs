using System;
using System.Collections.Generic;
using System.Linq;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Алгоритм DPOP (Dynamic Programming for distributed Optimization)
/// для распределённого распределения задач.
/// Строит дерево агентов и выполняет фазы UTIL и VALUE.
/// </summary>
/// <remarks>
/// <para>
/// Ограничение «одна задача — одному месту» связывает все места попарно, поэтому псевдодерево — цепочка, а
/// UTIL-сообщение места зависит от множества задач, занятых предками. Сообщения считаются точно: решение оптимально
/// (совпадает с <see cref="OptimalAllocation"/>). Цепочка строится по меньшей стороне (места или задачи), контекст —
/// множество занятых элементов большей стороны; число контекстов — сумма C(большая, k) по k до меньшей.
/// Если оно больше 2²², решатель отказывает с <see cref="ArgumentException"/>: точный DPOP экспоненциален по ширине.
/// </para>
/// <para>
/// Прежде контекстом был только выбор родителя, а вариант «без задачи» стоил 0 и перебирался первым: при
/// неотрицательных стоимостях не назначалось ничего (2 агента и 2 задачи — 0 назначений вместо 2).
/// </para>
/// </remarks>
[Serializable]
public class DPOP
{
    private const double MaxContexts = 1 << 22;

    private readonly List<AgentDef> _agents;
    private readonly List<TaskDef> _tasks;

    /// <summary>
    /// Создаёт экземпляр алгоритма DPOP
    /// </summary>
    /// <param name="agents">Список агентов</param>
    /// <param name="tasks">Список задач</param>
    public DPOP(List<AgentDef> agents, List<TaskDef> tasks)
    {
        _agents = agents ?? throw new ArgumentNullException(nameof(agents));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
    }

    /// <summary>
    /// Решает задачу распределения методом DPOP
    /// </summary>
    public AllocationResult Solve()
    {
        double[,] cost = AllocationCore.SlotCosts(_agents, _tasks, out int[] slotAgent);
        int slots = slotAgent.Length, tasks = _tasks.Count;

        if (slots == 0 || tasks == 0)
            return new AllocationResult { UnassignedTasks = tasks };

        bool bySlots = slots <= tasks;
        int chain = Math.Min(slots, tasks), wide = Math.Max(slots, tasks);
        double C(int i, int j) => bySlots ? cost[i, j] : cost[j, i];

        if (wide > 62 || Contexts(wide, chain) > MaxContexts)
            throw new ArgumentException(
                $"DPOP точен и экспоненциален: {Contexts(wide, chain):G3} контекстов при пределе {MaxContexts}. " +
                "Для больших задач — OptimalAllocation (тот же ответ за O(n³)).");

        // UTIL: util[k][занятые] — наименьшая стоимость элементов цепочки k.. при занятых предками элементах
        var util = new Dictionary<ulong, double>[chain + 1];
        for (int k = 0; k <= chain; k++) util[k] = new Dictionary<ulong, double>();

        double Util(int k, ulong used)
        {
            if (k == chain) return 0;
            if (util[k].TryGetValue(used, out double known)) return known;

            double best = double.PositiveInfinity;
            for (int j = 0; j < wide; j++)
            {
                ulong bit = 1UL << j;
                if ((used & bit) != 0) continue;
                best = Math.Min(best, C(k, j) + Util(k + 1, used | bit));
            }

            util[k][used] = best;
            return best;
        }

        Util(0, 0);

        // VALUE: сверху вниз — выбор, на котором достигается минимум сообщения
        var slotTask = new int[slots];
        Array.Fill(slotTask, -1);
        ulong taken = 0;

        for (int k = 0; k < chain; k++)
        {
            double target = Util(k, taken);
            int choice = -1;
            double bestGap = double.PositiveInfinity;

            for (int j = 0; j < wide; j++)
            {
                ulong bit = 1UL << j;
                if ((taken & bit) != 0) continue;
                double gap = Math.Abs(C(k, j) + Util(k + 1, taken | bit) - target);
                if (gap < bestGap) { bestGap = gap; choice = j; }
            }

            taken |= 1UL << choice;
            if (bySlots) slotTask[k] = choice;
            else slotTask[choice] = k;
        }

        return AllocationCore.Result(slotTask, slotAgent, cost, _agents, _tasks);
    }

    private static double Contexts(int wide, int chain)
    {
        double sum = 0, binom = 1;
        for (int k = 0; k <= chain; k++)
        {
            sum += binom;
            binom = binom * (wide - k) / (k + 1);
        }
        return sum;
    }
}
