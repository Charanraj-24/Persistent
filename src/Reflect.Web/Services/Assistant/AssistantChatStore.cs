using System.Collections.Concurrent;

namespace Reflect.Web.Services.Assistant;

public sealed record AssistantChatMessage(string Role, string Text, DateTimeOffset At, bool Offline, bool IsError, string Model);

public interface IAssistantChatStore
{
    Task<IReadOnlyList<AssistantChatMessage>> GetAsync(Guid userId, Guid? clientId, CancellationToken ct);
    Task AppendAsync(Guid userId, Guid? clientId, IReadOnlyList<AssistantChatMessage> messages, CancellationToken ct);
    Task ClearAsync(Guid userId, Guid? clientId, CancellationToken ct);
}

/// <summary>
/// Keeps each provider's assistant conversations on the server: one thread for the caseload and one per client.
/// Server-side (not in the browser) because the text can contain client names and clinical details. The history is only
/// ever returned to the provider who wrote it, and client threads are opened only after the ownership check.
/// This one is held in memory and capped; with Azure SQL, SqlAssistantChatStore applies the same rules.
/// </summary>
public class AssistantChatStore : IAssistantChatStore
{
    public const int MaxMessagesPerThread = 100;
    private readonly ConcurrentDictionary<string, List<AssistantChatMessage>> _threads = new();

    private static string Key(Guid userId, Guid? clientId) => $"{userId:N}|{(clientId.HasValue ? clientId.Value.ToString("N") : "caseload")}";

    public Task<IReadOnlyList<AssistantChatMessage>> GetAsync(Guid userId, Guid? clientId, CancellationToken ct)
    {
        if (!_threads.TryGetValue(Key(userId, clientId), out var list)) return Task.FromResult<IReadOnlyList<AssistantChatMessage>>(Array.Empty<AssistantChatMessage>());
        lock (list) return Task.FromResult<IReadOnlyList<AssistantChatMessage>>(list.ToList());
    }

    public Task AppendAsync(Guid userId, Guid? clientId, IReadOnlyList<AssistantChatMessage> messages, CancellationToken ct)
    {
        var list = _threads.GetOrAdd(Key(userId, clientId), _ => new List<AssistantChatMessage>());
        lock (list)
        {
            list.AddRange(messages);
            if (list.Count > MaxMessagesPerThread) list.RemoveRange(0, list.Count - MaxMessagesPerThread);
        }
        return Task.CompletedTask;
    }

    public Task ClearAsync(Guid userId, Guid? clientId, CancellationToken ct)
    {
        _threads.TryRemove(Key(userId, clientId), out _);
        return Task.CompletedTask;
    }
}
