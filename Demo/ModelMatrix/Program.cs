using AI.Agents.Contracts.Models;
using AI.Agents.Contracts.Models.Routing;
using AI.Agents.Interop.Models.Routing;
using ModelMatrixDemo;

// Матрица «модель × провайдер»: примеры правил, весь конвейер (живая проверка на заглушках) и команда редактора.
//   ModelMatrixDemo                         — все правила, конвейер и режимы
//   ModelMatrixDemo modes                   — только режимы: журнал вызовов, contour без внешних вызовов
//   ModelMatrixDemo matrix check <файл>     — проверка файла продукта
//   ModelMatrixDemo matrix show <файл>      — ячейки, цены, условия, цепочки
//   ModelMatrixDemo matrix enable|disable <файл> <модель@провайдер>
Console.OutputEncoding = System.Text.Encoding.UTF8;
if (args is ["matrix", ..])
    return MatrixCommand.Run(args[1..]);
if (args is ["modes"])
    return await Modes.Run() ? 0 : 1;

(string Name, Func<Task> Run)[] rules =
[
    ("переход по ячейкам и моделям", Rules.Fallback),
    ("выключение и возврат после пробы", Rules.Cooldown),
    ("подмена модели", Rules.Substitution),
    ("предел цены", Rules.PriceLimit),
    ("отказ политики", Rules.PolicyRefusal),
    ("порядок по замерам", Rules.OrderByMeasurements),
    ("ответ по схеме", Schema.Run),
    ("точная цепочка по виду задачи", TaskChains.Run),
    ("публичное имя модели и запись итога", ShownModels.Run),
    ("весь конвейер", Pipeline.Run),
];

foreach ((string name, Func<Task> run) in rules)
{
    Console.WriteLine($"— {name}");
    await run();
    Console.WriteLine();
}

Console.WriteLine("— режимы personal, work, contour");
return await Modes.Run() ? 0 : 1;

namespace ModelMatrixDemo
{
    /// <summary>Весь конвейер: файл → проверка → порт → вызовы с политикой, журналом и замерами → сводка.</summary>
    public static class Pipeline
    {
        public static async Task Run()
        {
            string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "matrix.json"));
            Console.Write(MatrixEditor.Report(ModelMatrix.Validate(json)));
            var bench = new Rules.Bench();
            var measurements = new InMemoryCellMeasurements(minCalls: 2);
            var policy = new Policy((r, _) => ValueTask.FromResult<IReadOnlyList<ModelCell>>(
                [.. r.Cells.OrderBy(c => c.Stats?.MeanCost ?? decimal.MaxValue).Select(c => c.Cell)]));
            var options = new RoutingOptions { Policy = policy, Measurements = measurements, Journal = new ConsoleJournal() };
            var port = bench.Port(options);

            bench["m-large@alpha"].Failure = LlmFailure.Access;
            for (int i = 1; i <= 3; i++)
                Console.WriteLine($"вызов {i}: {Rules.Line(await port.AskAsync(Rules.Ask()))}");
            Console.Write(await MatrixEditor.MeasurementsAsync(bench.Matrix, measurements, contextTokens: 1000));
        }
    }

    /// <summary>Политика порядка из делегата.</summary>
    public sealed class Policy(Func<OrderRequest, CancellationToken, ValueTask<IReadOnlyList<ModelCell>>> order) : IModelOrderPolicy
    {
        public ValueTask<IReadOnlyList<ModelCell>> OrderAsync(OrderRequest request, CancellationToken cancellationToken) => order(request, cancellationToken);
    }

    /// <summary>Журнал решений в консоль.</summary>
    public sealed class ConsoleJournal : IRoutingJournal
    {
        public ValueTask WriteAsync(RoutingDecision d, CancellationToken cancellationToken)
        {
            string asked = d.PolicyAsked ? "спрошена" : "не спрошена (замеров мало)";
            Console.WriteLine($"  журнал: {d.ModelId}: политика {asked}, порядок {string.Join(" → ", d.Ordered)}{(d.Refusal is { } r ? ", отказ " + r : "")}");
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>Часы, которые двигает пример.</summary>
    public sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Последний элемент асинхронной последовательности (в .NET 9 нет асинхронного LINQ).</summary>
    public static class AsyncSequence
    {
        public static async Task<T> LastAsync<T>(this IAsyncEnumerable<T> items)
        {
            T? last = default;
            bool any = false;
            await foreach (T item in items)
                (last, any) = (item, true);
            return any ? last! : throw new InvalidOperationException("Последовательность пуста.");
        }

        public static async IAsyncEnumerable<TResult> OfType<TResult>(this IAsyncEnumerable<LlmChunk> items)
        {
            await foreach (LlmChunk item in items)
                if (item is TResult result)
                    yield return result;
        }
    }

    /// <summary>Консольная команда редактора матрицы: проверка, показ, включение и выключение ячейки.</summary>
    public static class MatrixCommand
    {
        public static int Run(string[] args)
        {
            try
            {
                return Execute(args);
            }
            catch (InvalidDataException e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }

        private static int Execute(string[] args)
        {
            switch (args)
            {
                case ["check", string file]:
                    MatrixValidation validation = ModelMatrix.Validate(File.ReadAllText(file));
                    Console.Write(MatrixEditor.Report(validation));
                    return validation.IsValid ? 0 : 1;
                case ["show", string file]:
                    Console.Write(MatrixEditor.Table(ModelMatrix.Load(File.ReadAllText(file))));
                    return 0;
                case [("enable" or "disable") and string verb, string file, string cell]:
                    File.WriteAllText(file, MatrixEditor.SetEnabled(File.ReadAllText(file), cell, verb == "enable"));
                    Console.WriteLine($"{cell}: {(verb == "enable" ? "включена" : "выключена")}, файл проверен и записан.");
                    return 0;
                default:
                    Console.Error.WriteLine("matrix check|show <файл> | matrix enable|disable <файл> <модель@провайдер>");
                    return 2;
            }
        }
    }
}
