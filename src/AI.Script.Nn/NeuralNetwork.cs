using AI.DataStructs.Algebraic;
using AI.ML.NeuralNetworks.V2;
using AI.ML.NeuralNetworks.V2.Losses;
using AI.ML.NeuralNetworks.V2.Nn;
using AI.ML.NeuralNetworks.V2.Optim;
using AI.ML.NeuralNetworks.V2.Train;
using AI.Script.Runtime;
using AI.Script.Semantics;
using AI.Statistics;

// Тензор здесь — тензор нейросетевой библиотеки: одноимённый тип из AI.DataStructs к сети
// отношения не имеет, и молчаливое разрешение неоднозначности компилятором было бы хуже,
// чем явная строка.
using Tensor = AI.ML.NeuralNetworks.V2.Tensor;

namespace AI.Script.Nn;

/// <summary>Чему учится сеть.</summary>
public enum NetworkTask
{
    /// <summary>Классификация: выход — вероятности классов.</summary>
    Classification,

    /// <summary>Регрессия: выход — одно число.</summary>
    Regression,
}

/// <summary>
/// Обученная сеть прямого распространения.
/// </summary>
/// <remarks>
/// Тонкая оболочка над <c>AI.NeuralNetworks</c>, знающая ровно то, что нужно скрипту: как
/// превратить матрицу признаков в предсказание и насколько хорошо это выходит. Архитектура
/// задаётся списком размеров скрытых слоёв, а не конструированием модулей: язык описывает
/// конвейеры, и авторство архитектур в нём было бы вторым языком внутри первого.
/// <para>
/// Нормировка входа не делается: её место в <c>prep</c>, где параметры запоминаются и
/// применяются к тесту. Скрытая нормировка внутри сети рассогласовала бы обучение с
/// применением ровно тогда, когда об этом забыли.
/// </para>
/// </remarks>
public sealed class NeuralNetwork
{
    private readonly Sequential _model;
    private readonly int _classes;

    private NeuralNetwork(Sequential model, NetworkTask task, int inputs, int classes, Vector history)
    {
        _model = model;
        _classes = classes;

        Task = task;
        Inputs = inputs;
        History = history;
    }

    /// <summary>Чему обучена сеть.</summary>
    public NetworkTask Task { get; }

    /// <summary>Сколько признаков ожидает вход.</summary>
    public int Inputs { get; }

    /// <summary>Сколько классов различает; для регрессии — единица.</summary>
    public int Classes => _classes;

    /// <summary>Значение функции потерь по эпохам.</summary>
    public Vector History { get; }

    /// <summary>Скорость обучения на каждом шаге оптимизатора.</summary>
    public Vector LearningRates { get; private init; } = new Vector(0);

    /// <summary>Размеры скрытых слоёв.</summary>
    public IReadOnlyList<int> Hidden { get; private init; } = [];

    /// <summary>Имя функции активации.</summary>
    public string Activation { get; private init; } = "relu";

    /// <summary>Сколько параметров обучено.</summary>
    public long ParameterCount
    {
        get
        {
            long total = 0;

            foreach (Parameter parameter in _model.Parameters()) total += parameter.Tensor.NumElements;

            return total;
        }
    }

    /// <summary>
    /// Обучает сеть на матрице признаков.
    /// </summary>
    /// <param name="x">Матрица «объект × признак».</param>
    /// <param name="y">Метки классов либо отклик.</param>
    /// <param name="hidden">Размеры скрытых слоёв.</param>
    /// <param name="task">Чему учить.</param>
    /// <param name="activation">Имя активации: <c>relu</c>, <c>tanh</c>, <c>sigmoid</c>, <c>gelu</c>.</param>
    /// <param name="epochs">Сколько раз пройти обучающую выборку.</param>
    /// <param name="learningRate">Скорость обучения.</param>
    /// <param name="batch">Размер пачки; ноль — вся выборка целиком.</param>
    /// <param name="dropout">Доля отключаемых нейронов; ноль — без отключения.</param>
    /// <param name="random">ГСЧ прогона: от него зависит и начальная инициализация, и перемешивание.</param>
    /// <param name="oneCycle">Шаг по OneCycle (как torch OneCycleLR) на каждой пачке; иначе постоянный.</param>
    public static NeuralNetwork Fit(
        Matrix x,
        Vector y,
        IReadOnlyList<int> hidden,
        NetworkTask task,
        string activation,
        int epochs,
        double learningRate,
        int batch,
        double dropout,
        Random random,
        bool oneCycle = false)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);

        int samples = x.Height;
        int inputs = x.Width;
        int outputs = task == NetworkTask.Regression ? 1 : ClassCount(y);

        Sequential model = Build(inputs, hidden, outputs, activation, dropout, random);
        var optimizer = new Adam(model.Parameters(), (float)learningRate);

        Tensor features = Features(x);
        Tensor targets = task == NetworkTask.Regression ? Response(y) : Labels(y, outputs);

        int size = batch > 0 ? Math.Min(batch, samples) : samples;
        int batchesPerEpoch = (samples + size - 1) / size;
        int[] order = Order(samples);
        var rates = new List<double>(epochs * batchesPerEpoch);

        // Один цикл обучения фреймворка — V2 Trainer: ZeroGrad, шаг оптимизатора и планировщика там
        var trainer = new Trainer<(int Start, int Count)>(model, optimizer, new LambdaTrainStep<(int Start, int Count)>((net, b) =>
        {
            Tensor batchX = Rows(features, order, b.Start, b.Count, inputs);
            Tensor batchY = task == NetworkTask.Regression
                ? Rows(targets, order, b.Start, b.Count, 1)
                : LabelRows(targets, order, b.Start, b.Count);

            Tensor output = net.Forward(batchX);
            Tensor loss = task == NetworkTask.Regression
                ? RegressionLosses.MSE(output, batchY)
                : ClassificationLosses.CrossEntropy(output, batchY);

            loss.Backward();
            rates.Add(optimizer.LearningRate);
            return loss.GetFloat();
        }));

        if (oneCycle)
        {
            trainer.Scheduler = new OneCycleLR(optimizer, (float)learningRate, epochs * batchesPerEpoch);
            trainer.StepSchedulerEachBatch = true;
        }

        List<TrainEpochResult> epochsDone = trainer.Fit(Batches(order, size, random), epochs);
        var history = new Vector(epochs);
        for (int epoch = 0; epoch < epochs; epoch++) history[epoch] = epochsDone[epoch].AverageLoss;

        _ = model.Eval();

        return new NeuralNetwork(model, task, inputs, outputs, history)
        {
            LearningRates = new Vector([.. rates]),
            Hidden = [.. hidden],
            Activation = activation,
        };
    }

    /// <summary>Предсказание: метка класса либо значение отклика на каждый объект.</summary>
    public Vector Predict(Matrix x)
    {
        RequireInputs(x, "nn.predict");

        Tensor output = _model.Forward(Features(x));
        var result = new Vector(x.Height);

        if (Task == NetworkTask.Regression)
        {
            for (int i = 0; i < x.Height; i++) result[i] = output.GetFloat(i, 0);

            return result;
        }

        for (int i = 0; i < x.Height; i++) result[i] = ArgMax(output, i);

        return result;
    }

    /// <summary>Вероятности классов: строка на объект, столбец на класс.</summary>
    public Matrix Probabilities(Matrix x)
    {
        if (Task == NetworkTask.Regression)
        {
            throw new ScriptError(
                DiagnosticCodes.BadOperand,
                "nn.proba: сеть обучена регрессии, у неё нет классов",
                "используйте predict либо обучите сеть с task: \"classification\"");
        }

        RequireInputs(x, "nn.proba");

        Tensor output = _model.Forward(Features(x));
        var result = new Matrix(x.Height, _classes);

        for (int i = 0; i < x.Height; i++)
        {
            // Мягкий максимум считается здесь, а не слоем сети: выход обучается логитами,
            // и добавление слоя после обучения изменило бы саму модель.
            var logits = new double[_classes];
            for (int c = 0; c < _classes; c++) logits[c] = output.GetFloat(i, c);

            StatUtils.Softmax(logits, logits);
            for (int c = 0; c < _classes; c++) result[i, c] = logits[c];
        }

        return result;
    }

    /// <summary>
    /// Качество на выборке: доля верных для классификации, коэффициент детерминации для регрессии.
    /// </summary>
    /// <remarks>
    /// Две разные меры под одним именем — потому что вопрос один и тот же: «насколько хорошо».
    /// Обе растут к единице, и обе сравнимы между прогонами.
    /// </remarks>
    public double Score(Matrix x, Vector y)
    {
        if (x.Height != y.Count)
        {
            throw new ScriptError(
                DiagnosticCodes.SizeMismatch,
                $"nn.score: объектов {x.Height}, а меток {y.Count}");
        }

        Vector predicted = Predict(x);

        if (Task == NetworkTask.Classification)
        {
            // Ответ сети — номер класса числом; метка угадана, если ответ округляется к ней
            int[] expected = [.. y.ToArray().Select(value => (int)Math.Round(value))];
            int[] answered = [.. predicted.ToArray().Select(value => (int)Math.Round(value))];

            return AI.ClassicMath.AlgorithmAnalysis.MetricsForClassification.Accuracy(expected, answered);
        }

        return AI.ClassicMath.AlgorithmAnalysis.MetricsForRegression.RSquared(y, predicted);
    }

    // --- внутреннее ---

    private static Sequential Build(
        int inputs,
        IReadOnlyList<int> hidden,
        int outputs,
        string activation,
        double dropout,
        Random random)
    {
        var model = new Sequential();
        int previous = inputs;

        foreach (int size in hidden)
        {
            if (size < 1)
                throw new ScriptError(DiagnosticCodes.BadOperand, "nn.fit: размер скрытого слоя должен быть больше нуля");

            _ = model.Add(new Linear(previous, size, bias: true, random));
            _ = model.Add(ActivationOf(activation));

            if (dropout > 0) _ = model.Add(new Dropout((float)dropout, random));

            previous = size;
        }

        _ = model.Add(new Linear(previous, outputs, bias: true, random));

        return model;
    }

    private static Module ActivationOf(string name) => name switch
    {
        "relu" => new ReLU(),
        "tanh" => new Tanh(),
        "sigmoid" => new Sigmoid(),
        "gelu" => new GELU(),
        "silu" => new SiLU(),
        _ => throw new ScriptError(
            DiagnosticCodes.BadOperand,
            $"nn.fit: неизвестная активация '{name}'",
            "известны: \"relu\", \"tanh\", \"sigmoid\", \"gelu\", \"silu\""),
    };

    private static int ClassCount(Vector y)
    {
        double max = 0;

        for (int i = 0; i < y.Count; i++)
        {
            if (y[i] < 0 || y[i] != Math.Floor(y[i]))
            {
                throw new ScriptError(
                    DiagnosticCodes.BadOperand,
                    "nn.fit: метки классов — целые числа от нуля",
                    "для вещественного отклика укажите task: \"regression\"");
            }

            max = Math.Max(max, y[i]);
        }

        return (int)max + 1;
    }

    // Мост ядра и V2 — Tensor.FromMatrix / FromVector (один на фреймворк); сеть считает во float32
    private static Tensor Features(Matrix x) => Tensor.FromMatrix(x, DType.Float32);

    private static Tensor Response(Vector y) => Tensor.FromVector(y, DType.Float32).Reshape(y.Count, 1);

    private static Tensor Labels(Vector y, int classes)
    {
        var data = new int[y.Count];

        for (int i = 0; i < y.Count; i++)
        {
            int label = (int)y[i];

            if (label >= classes)
                throw new ScriptError(DiagnosticCodes.BadOperand, $"nn.fit: метка {label} вне числа классов {classes}");

            data[i] = label;
        }

        return Tensor.From(data, new Shape(y.Count));
    }

    /// <summary>Пачки эпохи; каждый проход заново перемешивает порядок объектов ГСЧ прогона.</summary>
    private static IEnumerable<(int Start, int Count)> Batches(int[] order, int size, Random random)
    {
        Shuffle(order, random);
        for (int start = 0; start < order.Length; start += size)
            yield return (start, Math.Min(size, order.Length - start));
    }

    private static int[] Order(int count)
    {
        var order = new int[count];

        for (int i = 0; i < count; i++) order[i] = i;

        return order;
    }

    /// <summary>
    /// Перемешивание Фишера — Йетса ГСЧ прогона.
    /// </summary>
    /// <remarks>
    /// Через ГСЧ прогона, а не собственный: обучение обязано воспроизводиться при том же
    /// <c>options.seed</c>, иначе точность на одних и тех же данных гуляет от запуска к запуску.
    /// </remarks>
    private static void Shuffle(int[] order, Random random)
    {
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);

            (order[i], order[j]) = (order[j], order[i]);
        }
    }

    private static Tensor Rows(Tensor source, int[] order, int start, int count, int width)
    {
        var data = new float[count * width];

        for (int i = 0; i < count; i++)
        {
            int row = order[start + i];

            for (int j = 0; j < width; j++) data[(i * width) + j] = source.GetFloat(row, j);
        }

        return Tensor.From(data, new Shape(count, width));
    }

    private static Tensor LabelRows(Tensor source, int[] order, int start, int count)
    {
        var data = new int[count];

        for (int i = 0; i < count; i++) data[i] = source.Get<int>(order[start + i]);

        return Tensor.From(data, new Shape(count));
    }

    private static int ArgMax(Tensor output, int row)
    {
        int best = 0;
        double value = double.NegativeInfinity;

        for (int c = 0; c < output.Shape[1]; c++)
        {
            double current = output.GetFloat(row, c);

            if (current <= value) continue;

            value = current;
            best = c;
        }

        return best;
    }

    private void RequireInputs(Matrix x, string what)
    {
        if (x.Width == Inputs) return;

        throw new ScriptError(
            DiagnosticCodes.SizeMismatch,
            $"{what}: сеть обучена на {Inputs} признаках, а подано {x.Width}");
    }
}
