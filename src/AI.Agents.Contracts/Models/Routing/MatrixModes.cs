namespace AI.Agents.Contracts.Models.Routing;

/// <summary>
/// Режим вызова — строка данных матрицы (например, <c>personal</c>, <c>work</c>, <c>contour</c>). Режим задает,
/// можно ли данным вызова уходить наружу; цепочки моделей объявляются на пару «роль × режим».
/// </summary>
public sealed record MatrixMode
{
    /// <summary>Имя режима.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Выход наружу разрешен. Если нет, в режим допускаются только ячейки провайдеров без выхода наружу
    /// (<see cref="MatrixProvider.Outbound"/> = <see langword="false"/>); это проверяется при загрузке.
    /// </summary>
    public required bool OutboundAllowed { get; init; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>
/// Провайдер матрицы: единственное место схемы, где сказано, уходят ли данные наружу и в каких режимах провайдер
/// допустим. Ячейка может сузить режимы своего провайдера, но не расширить.
/// </summary>
public sealed record MatrixProvider
{
    /// <summary>Ключ провайдера (<see cref="ModelCell.Provider"/>).</summary>
    public required string Name { get; init; }

    /// <summary>Данные вызова уходят за пределы своего контура (внешний сервис).</summary>
    public required bool Outbound { get; init; }

    /// <summary>Режимы, в которых провайдер допустим.</summary>
    public required IReadOnlyList<string> Modes { get; init; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}
