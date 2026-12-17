using System.Text.Json;

namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Матрица «модель × провайдер»: модели с ячейками, режимы вызова, провайдеры и цепочки моделей на пару
/// «роль × режим». Читается из раздела <c>aif</c> файла продукта и проверяется целиком при загрузке, а не во время
/// хода.
/// </summary>
/// <remarks>
/// <para>
/// Файл продукта один, разделов в нем несколько, у каждого своя версия схемы. AIF читает только <c>aif</c>;
/// остальные разделы (например, раздел маршрутизатора продукта) ссылаются на идентификаторы моделей AIF, и AIF их
/// не читает и не проверяет.
/// </para>
/// <para>
/// Схема раздела, версия 2:
/// <c>{ "schemaVersion": 2, "modes": { "&lt;режим&gt;": { "outboundAllowed": bool } }, "providers": { "&lt;провайдер&gt;":
/// { "outbound": bool, "modes": [ "&lt;режим&gt;", … ] } }, "models": { "&lt;id&gt;": { "cells": [ ячейка… ] } },
/// "chains": { "&lt;роль&gt;": { "&lt;режим&gt;": [ "&lt;id&gt;", … ] } } }</c>.
/// Каждая пара «роль × режим» объявляется явно; пустая цепочка — роль в режиме недоступна (вызов кончается кодом
/// <see cref="LlmFailure.RoleUnavailable"/>). Провайдер с выходом наружу не может быть допущен в режим, где выход
/// запрещен.
/// </para>
/// <para>
/// Ячейка: <c>provider</c>, <c>providerModel</c>, <c>price</c> (необязательно: <c>input</c>, <c>cachedInput</c>,
/// <c>output</c> за 1 млн токенов и <c>currency</c>), <c>contextWindow</c>, <c>maxOutputTokens</c>,
/// <c>supportsTools</c> (по умолчанию false), <c>enabled</c> (по умолчанию true), <c>admission</c> (необязательно:
/// <c>maxCostPerCall</c>, <c>roles</c>, <c>taskKinds</c>), <c>cooldown</c> (<c>failures</c>, <c>seconds</c>),
/// <c>modes</c> (только схема 2, необязательно: сужает режимы провайдера). Незнакомое поле — ошибка: опечатка не
/// должна тихо выключать условие.
/// </para>
/// <para>
/// Версия 1 (без <c>modes</c> и <c>providers</c>, цепочки <c>"&lt;роль&gt;": [ … ]</c>) читается как матрица с одним
/// режимом <see cref="DefaultMode"/>: выход наружу разрешен, каждый провайдер считается внешним.
/// </para>
/// </remarks>
public sealed class ModelMatrix
{
    /// <summary>Новейшая поддерживаемая версия схемы раздела. Версия 1 тоже читается (как один режим).</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>Режим вызова, в котором <see cref="ModelAsk.Mode"/> не задан, и единственный режим схемы 1.</summary>
    public const string DefaultMode = "work";

    private readonly Dictionary<string, Dictionary<string, string[]>> _chains;
    private readonly Dictionary<string, ModelCell[]> _cellsByModel;
    private readonly Dictionary<string, ModelCell> _cellsByName;
    private readonly Dictionary<string, MatrixMode> _modesByName;

    internal ModelMatrix(
        int schemaVersion,
        IReadOnlyList<ModelCell> cells,
        IReadOnlyList<MatrixMode> modes,
        IReadOnlyList<MatrixProvider> providers,
        Dictionary<string, Dictionary<string, string[]>> chains,
        IReadOnlyList<MatrixIssue> warnings)
    {
        SchemaVersion = schemaVersion;
        Cells = cells;
        Modes = modes;
        Providers = providers;
        Warnings = warnings;
        _chains = chains;
        _cellsByModel = cells.GroupBy(c => c.ModelId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        _cellsByName = cells.ToDictionary(c => c.Name, StringComparer.Ordinal);
        _modesByName = modes.ToDictionary(m => m.Name, StringComparer.Ordinal);
    }

    /// <summary>Версия схемы раздела, из которого прочитана матрица.</summary>
    public int SchemaVersion { get; }

    /// <summary>Все ячейки в порядке файла, включая выключенные.</summary>
    public IReadOnlyList<ModelCell> Cells { get; }

    /// <summary>Режимы вызова в порядке файла; у схемы 1 — один <see cref="DefaultMode"/>.</summary>
    public IReadOnlyList<MatrixMode> Modes { get; }

    /// <summary>Провайдеры в порядке файла; у схемы 1 — все провайдеры ячеек, внешние, в режиме <see cref="DefaultMode"/>.</summary>
    public IReadOnlyList<MatrixProvider> Providers { get; }

    /// <summary>Предупреждения загрузки: матрица рабочая, но человеку стоит посмотреть.</summary>
    public IReadOnlyList<MatrixIssue> Warnings { get; }

    /// <summary>Роли, у которых есть цепочки.</summary>
    public IReadOnlyCollection<string> Roles => _chains.Keys;

    /// <summary>Читает раздел <c>aif</c> файла продукта и проверяет его.</summary>
    /// <param name="json">Текст файла продукта.</param>
    /// <returns>Матрица; предупреждения — в <see cref="Warnings"/>.</returns>
    /// <exception cref="InvalidDataException">
    /// В матрице ошибки: в тексте все сразу, а не первая, у каждой путь в JSON. Списком их дает <see cref="Validate"/>.
    /// </exception>
    public static ModelMatrix Load(string json)
    {
        (MatrixValidation validation, ModelMatrix? matrix) = Parse(json);
        return matrix ?? throw new InvalidDataException(
            "Матрица моделей не загружена:" + Environment.NewLine + string.Join(Environment.NewLine, validation.Errors));
    }

    /// <summary>Та же проверка, что у <see cref="Load"/>, без исключения: для редактора и консольной команды.</summary>
    /// <param name="json">Текст файла продукта.</param>
    public static MatrixValidation Validate(string json) => Parse(json).Validation;

    /// <summary>Режим по имени вызова.</summary>
    /// <param name="name">Имя режима; <see langword="null"/> — <see cref="DefaultMode"/>.</param>
    /// <returns>Режим; <see langword="null"/>, если такого режима в матрице нет.</returns>
    public MatrixMode? FindMode(string? name) =>
        _modesByName.TryGetValue(name ?? DefaultMode, out MatrixMode? mode) ? mode : null;

    /// <summary>Цепочка моделей роли в режиме <see cref="DefaultMode"/> по порядку.</summary>
    /// <param name="role">Роль.</param>
    /// <exception cref="ArgumentException">У роли нет цепочек или в матрице нет режима <see cref="DefaultMode"/>.</exception>
    public IReadOnlyList<string> ChainOf(ModelRole role) => ChainOf(role, DefaultMode);

    /// <summary>Цепочка моделей пары «роль × режим» по порядку; пустая — роль в режиме недоступна.</summary>
    /// <param name="role">Роль.</param>
    /// <param name="mode">Режим.</param>
    /// <exception cref="ArgumentException">У роли нет цепочек или режима нет в матрице.</exception>
    public IReadOnlyList<string> ChainOf(ModelRole role, string mode)
    {
        if (!_chains.TryGetValue(role.Name ?? "", out Dictionary<string, string[]>? byMode))
            throw new ArgumentException($"У роли {role} нет цепочки в матрице.", nameof(role));
        return byMode.TryGetValue(mode ?? "", out string[]? chain)
            ? chain
            : throw new ArgumentException($"Режима «{mode}» нет в матрице.", nameof(mode));
    }

    /// <summary>Ячейки модели в порядке файла (статический порядок), включая выключенные.</summary>
    /// <param name="modelId">Идентификатор модели.</param>
    /// <exception cref="ArgumentException">Модели нет в матрице.</exception>
    public IReadOnlyList<ModelCell> CellsOf(string modelId) =>
        _cellsByModel.TryGetValue(modelId, out ModelCell[]? cells)
            ? cells
            : throw new ArgumentException($"Модели «{modelId}» нет в матрице.", nameof(modelId));

    /// <summary>Ячейка по имени <c>модель@провайдер</c>.</summary>
    /// <param name="name">Имя ячейки.</param>
    /// <exception cref="ArgumentException">Ячейки нет в матрице.</exception>
    public ModelCell Cell(string name) =>
        _cellsByName.TryGetValue(name, out ModelCell? cell)
            ? cell
            : throw new ArgumentException($"Ячейки «{name}» нет в матрице.", nameof(name));

    private static (MatrixValidation Validation, ModelMatrix? Matrix) Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var reader = new MatrixReader();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException e)
        {
            reader.Error(MatrixIssueKind.Missing, "$", "Текст не JSON: " + e.Message);
            return (reader.Result(), null);
        }

        using (document)
        {
            ModelMatrix? matrix = reader.Read(document.RootElement);
            MatrixValidation validation = reader.Result();
            return (validation, validation.IsValid ? matrix : null);
        }
    }
}
