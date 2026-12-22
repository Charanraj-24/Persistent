using System.Collections.Concurrent;

namespace Reflect.Web.Services.Notifications;

/// <summary>Which notification keys each user has marked as read.</summary>
public interface INotificationReadState
{
    /// <summary>The subset of <paramref name="keys"/> this user has read.</summary>
    Task<IReadOnlySet<string>> GetReadAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken ct);
    Task MarkReadAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken ct);
}

/// <summary>In-memory version, lost on restart. With Azure SQL, SqlNotificationReadState is used instead.</summary>
public class NotificationReadState : INotificationReadState
{
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _read = new();

    public Task<IReadOnlySet<string>> GetReadAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>>(_read.TryGetValue(userId, out var set) ? keys.Where(set.ContainsKey).ToHashSet() : new HashSet<string>());

    public Task MarkReadAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var set = _read.GetOrAdd(userId, _ => new ConcurrentDictionary<string, byte>());
        foreach (var k in keys.Where(k => !string.IsNullOrEmpty(k)).Take(500)) set[k] = 0;
        return Task.CompletedTask;
    }
}
