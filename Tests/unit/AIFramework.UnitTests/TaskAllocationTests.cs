using AI.Algorithms.Matching;
using AI.Algorithms.TaskAllocation;
using Xunit;
using Xunit.Abstractions;

namespace AIFramework.UnitTests;

/// <summary>
/// Распределение задач: задача папки — назначить как можно больше задач с наименьшей суммарной стоимостью.
/// Эталон — <see cref="OptimalAllocation"/> (венгерский алгоритм), сверенный с прямым вызовом <see cref="Hungarian"/>.
/// </summary>
public class TaskAllocationTests(ITestOutputHelper output)
{
    private static readonly (string Name, Func<List<AgentDef>, List<TaskDef>, AllocationResult> Solve)[] Distributed =
    [
        ("DPOP", (a, t) => new DPOP(a, t).Solve()),
        ("MaxSum", (a, t) => new MaxSum(a, t, 200).Solve()),
        ("ADOPT", (a, t) => new ADOPT(a, t).Solve()),
        ("DSA", (a, t) => new DSA(a, t).Solve()),
        ("MGM", (a, t) => new MGM(a, t, 1000).Solve()),
    ];

    [Fact]
    public void TwoByTwo_AllSolversAssignBothTasksAtCostTwo()
    {
        // Разведка: DPOP и MaxSum не назначали ничего, DSA и MGM застревали на диагонали со стоимостью 18
        foreach (bool swapped in new[] { false, true })
        {
            var agents = new List<AgentDef>
            {
                new() { Id = 0, X = swapped ? 10 : 0 },
                new() { Id = 1, X = swapped ? 0 : 10 },
            };
            var tasks = new List<TaskDef> { new() { Id = 0, X = 1 }, new() { Id = 1, X = 9 } };

            AllocationResult optimal = new OptimalAllocation(agents, tasks).Solve();
            Assert.Equal(2, optimal.Assignments.Count);
            Assert.Equal(2, optimal.TotalCost, 12);

            foreach ((string name, var solve) in Distributed)
            {
                AllocationResult r = solve(agents, tasks);
                AssertFeasible(r, agents, tasks, name);
                Assert.Equal(0, r.UnassignedTasks);
                Assert.True(Math.Abs(r.TotalCost - 2) < 1e-9, $"{name}: {r.TotalCost}");
            }
        }
    }

    [Fact]
    public void Random20x20_FullAssignment_DpopIsExact_OthersNotBelowOptimum()
    {
        var random = new Random(2020);
        var worst = Distributed.ToDictionary(s => s.Name, _ => 1.0);

        for (int trial = 0; trial < 5; trial++)
        {
            var agents = Enumerable.Range(0, 20)
                .Select(i => new AgentDef { Id = i, X = random.NextDouble() * 100, Y = random.NextDouble() * 100 }).ToList();
            var tasks = Enumerable.Range(0, 20)
                .Select(i => new TaskDef { Id = i, X = random.NextDouble() * 100, Y = random.NextDouble() * 100 }).ToList();

            AllocationResult optimal = new OptimalAllocation(agents, tasks).Solve();
            Assert.Equal(20, optimal.Assignments.Count);

            var matrix = new double[20, 20];
            for (int a = 0; a < 20; a++)
                for (int t = 0; t < 20; t++)
                    matrix[a, t] = Math.Sqrt(Math.Pow(agents[a].X - tasks[t].X, 2) + Math.Pow(agents[a].Y - tasks[t].Y, 2));
            Assert.Equal(new Hungarian(matrix).TotalCost, optimal.TotalCost, 9);

            foreach ((string name, var solve) in Distributed)
            {
                AllocationResult r = solve(agents, tasks);
                AssertFeasible(r, agents, tasks, name);
                Assert.Equal(0, r.UnassignedTasks);
                Assert.True(r.TotalCost >= optimal.TotalCost - 1e-9, $"{name} ниже оптимума");
                worst[name] = Math.Max(worst[name], r.TotalCost / optimal.TotalCost);
            }
        }

        foreach (var (name, ratio) in worst)
            output.WriteLine($"{name}: худшее отношение к оптимуму {ratio:F4}");

        Assert.Equal(1.0, worst["DPOP"], 9);
        Assert.True(worst["MGM"] < 1.25, $"MGM {worst["MGM"]}");
        Assert.True(worst["DSA"] < 1.25, $"DSA {worst["DSA"]}");
    }

    [Fact]
    public void Capacity_GivesSeveralSlots_AndRectangularProblemsAreFull()
    {
        var agents = new List<AgentDef> { new() { Id = 7, X = 0, Capacity = 2 }, new() { Id = 8, X = 10 } };
        var tasks = new List<TaskDef> { new() { Id = 0, X = 1 }, new() { Id = 1, X = 2 }, new() { Id = 2, X = 9 }, new() { Id = 3, X = 50 } };

        AllocationResult optimal = new OptimalAllocation(agents, tasks).Solve();
        Assert.Equal(3, optimal.Assignments.Count);
        Assert.Equal(1, optimal.UnassignedTasks);
        Assert.Equal(1 + 2 + 1, optimal.TotalCost, 12);

        foreach ((string name, var solve) in Distributed)
        {
            AllocationResult r = solve(agents, tasks);
            AssertFeasible(r, agents, tasks, name);
            Assert.Equal(1, r.UnassignedTasks);
        }

        Assert.Equal(optimal.TotalCost, new DPOP(agents, tasks).Solve().TotalCost, 12);
    }

    [Fact]
    public void Dpop_RefusesProblemsBeyondItsContextLimit()
    {
        var agents = Enumerable.Range(0, 40).Select(i => new AgentDef { Id = i, X = i }).ToList();
        var tasks = Enumerable.Range(0, 40).Select(i => new TaskDef { Id = i, X = i + 0.5 }).ToList();

        var error = Assert.Throws<ArgumentException>(() => new DPOP(agents, tasks).Solve());
        Assert.Contains("OptimalAllocation", error.Message);
    }

    private static void AssertFeasible(AllocationResult r, List<AgentDef> agents, List<TaskDef> tasks, string name)
    {
        Assert.Equal(r.Assignments.Count, r.Assignments.Select(x => x.TaskId).Distinct().Count());
        foreach (var agent in agents)
            Assert.True(r.Assignments.Count(x => x.AgentId == agent.Id) <= agent.Capacity, name);
        Assert.Equal(tasks.Count - r.Assignments.Count, r.UnassignedTasks);
    }
}
