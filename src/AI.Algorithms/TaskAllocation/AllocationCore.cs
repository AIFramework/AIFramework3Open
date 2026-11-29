using System;
using System.Collections.Generic;

namespace AI.Algorithms.TaskAllocation;

/// <summary>
/// Общая часть решателей распределения задач: одна стоимость пары «агент — задача», места агентов по вместимости,
/// одно правило ремонта назначения и сборка результата.
/// </summary>
/// <remarks>
/// Задача папки одна: назначить как можно больше задач (у агента не больше <see cref="AgentDef.Capacity"/>),
/// а среди таких назначений — с наименьшей суммарной стоимостью. Эталон — <see cref="OptimalAllocation"/>.
/// Прежде стоимость была записана в десяти классах дословно, правил ремонта было два разных.
/// </remarks>
internal static class AllocationCore
{
    /// <summary>
    /// Стоимость: элемент <see cref="TaskDef.CostVector"/> по номеру агента, если он задан, иначе евклидово расстояние.
    /// </summary>
    internal static double Cost(List<AgentDef> agents, List<TaskDef> tasks, int agent, int task)
    {
        var t = tasks[task];
        if (t.CostVector != null && agent < t.CostVector.Length)
            return t.CostVector[agent];

        var a = agents[agent];
        double dx = a.X - t.X;
        double dy = a.Y - t.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>
    /// Места: агент с вместимостью k даёт k мест. Возвращает номер агента для каждого места и матрицу стоимостей
    /// «место × задача».
    /// </summary>
    internal static double[,] SlotCosts(List<AgentDef> agents, List<TaskDef> tasks, out int[] slotAgent)
    {
        var slots = new List<int>();
        for (int a = 0; a < agents.Count; a++)
            for (int k = 0; k < Math.Max(agents[a].Capacity, 0); k++)
                slots.Add(a);

        slotAgent = slots.ToArray();
        var cost = new double[slotAgent.Length, tasks.Count];
        for (int s = 0; s < slotAgent.Length; s++)
            for (int t = 0; t < tasks.Count; t++)
                cost[s, t] = Cost(agents, tasks, slotAgent[s], t);

        return cost;
    }

    /// <summary>
    /// Ремонт: из мест, претендующих на одну задачу, её оставляет самое дешёвое; остальные места и места без задачи
    /// по очереди берут самую дешёвую свободную задачу, пока задачи есть. Число назначенных задач становится
    /// наибольшим возможным.
    /// </summary>
    internal static void Repair(int[] slotTask, double[,] cost)
    {
        int slots = slotTask.Length;
        int tasks = cost.GetLength(1);
        var taken = new bool[tasks];

        var order = new List<int>();
        for (int s = 0; s < slots; s++)
            if (slotTask[s] >= 0 && slotTask[s] < tasks) order.Add(s);
            else slotTask[s] = -1;

        order.Sort((x, y) => cost[x, slotTask[x]].CompareTo(cost[y, slotTask[y]]));

        foreach (int s in order)
        {
            if (taken[slotTask[s]]) slotTask[s] = -1;
            else taken[slotTask[s]] = true;
        }

        for (int s = 0; s < slots; s++)
        {
            if (slotTask[s] >= 0) continue;

            int best = -1;
            for (int t = 0; t < tasks; t++)
                if (!taken[t] && (best < 0 || cost[s, t] < cost[s, best])) best = t;

            if (best < 0) break;
            slotTask[s] = best;
            taken[best] = true;
        }
    }

    /// <summary>Суммарная стоимость назначения мест.</summary>
    internal static double Total(int[] slotTask, double[,] cost)
    {
        double sum = 0;
        for (int s = 0; s < slotTask.Length; s++)
            if (slotTask[s] >= 0) sum += cost[s, slotTask[s]];
        return sum;
    }

    /// <summary>Результат по назначению мест; задача, взятая двумя местами, засчитывается один раз.</summary>
    internal static AllocationResult Result(int[] slotTask, int[] slotAgent, double[,] cost,
        List<AgentDef> agents, List<TaskDef> tasks)
    {
        var result = new AllocationResult();
        var assigned = new HashSet<int>();

        for (int s = 0; s < slotTask.Length; s++)
        {
            int t = slotTask[s];
            if (t < 0 || !assigned.Add(t)) continue;

            result.Assignments.Add((agents[slotAgent[s]].Id, tasks[t].Id));
            result.TotalCost += cost[s, t];
            result.TotalValue += tasks[t].Value;
        }

        result.UnassignedTasks = tasks.Count - assigned.Count;
        return result;
    }

    /// <summary>Держатели задач: номер места или −1.</summary>
    internal static int[] Holders(int[] slotTask, int tasks)
    {
        var holder = new int[tasks];
        Array.Fill(holder, -1);
        for (int s = 0; s < slotTask.Length; s++)
            if (slotTask[s] >= 0) holder[slotTask[s]] = s;
        return holder;
    }

    /// <summary>
    /// Лучший ход места: взять свободную задачу или обменяться задачами с её держателем (место без задачи забирает
    /// задачу, держатель остаётся без неё). Выигрыш — уменьшение суммарной стоимости; число назначений не меняется.
    /// </summary>
    internal static (double Gain, int Task) BestMove(int s, int[] slotTask, int[] holder, double[,] cost)
    {
        int cur = slotTask[s];
        double best = 0;
        int bestTask = -1;

        for (int t = 0; t < holder.Length; t++)
        {
            if (t == cur) continue;
            int h = holder[t];
            if (h < 0 && cur < 0) continue;

            double before = (cur >= 0 ? cost[s, cur] : 0) + (h >= 0 ? cost[h, t] : 0);
            double after = cost[s, t] + (h >= 0 && cur >= 0 ? cost[h, cur] : 0);
            double gain = before - after;

            if (gain > best + 1e-12) { best = gain; bestTask = t; }
        }

        return (best, bestTask);
    }

    /// <summary>Выполняет ход из <see cref="BestMove"/>.</summary>
    internal static void Apply(int s, int task, int[] slotTask, int[] holder)
    {
        int cur = slotTask[s];
        int h = holder[task];

        slotTask[s] = task;
        holder[task] = s;

        if (h >= 0)
        {
            slotTask[h] = cur;
            if (cur >= 0) holder[cur] = h;
        }
        else if (cur >= 0)
        {
            holder[cur] = -1;
        }
    }

    /// <summary>Начальное назначение для локального поиска: диагональ, отремонтированная общим правилом.</summary>
    internal static int[] Diagonal(double[,] cost)
    {
        int slots = cost.GetLength(0), tasks = cost.GetLength(1);
        var slotTask = new int[slots];
        for (int s = 0; s < slots; s++) slotTask[s] = s < tasks ? s : -1;
        Repair(slotTask, cost);
        return slotTask;
    }
}
