namespace AI.Agents.Contracts.Models;

/// <summary>
/// Модель, как ее показывают человеку: публичный идентификатор и имя из книги моделей (<c>publicId</c>,
/// <c>publicName</c>). Настоящий id модели и имя у провайдера — служебные и сюда не попадают.
/// </summary>
public sealed record ShownModel
{
    /// <summary>Публичный идентификатор; в книге не задан — id модели книги.</summary>
    public required string Id { get; init; }

    /// <summary>Имя для человека; в книге не задано — id модели книги.</summary>
    public required string Name { get; init; }
}
