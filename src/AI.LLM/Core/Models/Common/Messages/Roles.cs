namespace AI.LLM.Core.Models.Common.Messages;

/// <summary>
/// Roles for chat messages.
/// </summary>
[Serializable]
[Obsolete("Роль сообщения AI.LLM. Форма контракта — MessageRole (AI.Agents.Contracts.Models); перевод — ModelTranslation.ToMessageRole (AI.Agents.Interop.Models). Удаление в 5.0.")]
public enum Roles : byte
{
    Assistant = 1,
    User = 2,
    System = 3,
    Tool = 4,
}