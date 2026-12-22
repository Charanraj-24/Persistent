using Microsoft.EntityFrameworkCore;
using Reflect.Web.Services.Assistant;
using Reflect.Web.Services.Notifications;

namespace Reflect.Web.Data.Sql;

/// <summary>Assistant conversations in Azure SQL, under the same access rules as the in-memory store.</summary>
public class SqlAssistantChatStore : IAssistantChatStore
{
    private readonly ReflectDbContext _db;
    public SqlAssistantChatStore(ReflectDbContext db) => _db = db;

    private IQueryable<AssistantMessageRow> Thread(Guid userId, Guid? clientId) =>
        _db.AssistantMessages.Where(m => m.UserId == userId && m.ClientId == clientId);

    public async Task<IReadOnlyList<AssistantChatMessage>> GetAsync(Guid userId, Guid? clientId, CancellationToken ct)
    {
        var rows = await Thread(userId, clientId).AsNoTracking().OrderByDescending(m => m.Id)
            .Take(AssistantChatStore.MaxMessagesPerThread).ToListAsync(ct);
        rows.Reverse();
        return rows.Select(m => new AssistantChatMessage(m.Role, m.Text, m.At, m.Offline, m.IsError, m.Model)).ToList();
    }

    public async Task AppendAsync(Guid userId, Guid? clientId, IReadOnlyList<AssistantChatMessage> messages, CancellationToken ct)
    {
        foreach (var m in messages)
        {
            _db.AssistantMessages.Add(new AssistantMessageRow
            {
                UserId = userId, ClientId = clientId, Role = m.Role, Text = m.Text, At = m.At,
                Offline = m.Offline, IsError = m.IsError, Model = m.Model
            });
            await _db.SaveChangesAsync(ct); // one at a time, so ids follow the conversation order
        }

        var oldestKept = await Thread(userId, clientId).OrderByDescending(m => m.Id).Select(m => m.Id)
            .Skip(AssistantChatStore.MaxMessagesPerThread - 1).FirstOrDefaultAsync(ct);
        if (oldestKept > 0) await Thread(userId, clientId).Where(m => m.Id < oldestKept).ExecuteDeleteAsync(ct);
    }

    public Task ClearAsync(Guid userId, Guid? clientId, CancellationToken ct) => Thread(userId, clientId).ExecuteDeleteAsync(ct);
}

/// <summary>Which notifications each user has read, in Azure SQL.</summary>
public class SqlNotificationReadState : INotificationReadState
{
    private readonly ReflectDbContext _db;
    public SqlNotificationReadState(ReflectDbContext db) => _db = db;

    public async Task<IReadOnlySet<string>> GetReadAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var wanted = keys.Distinct().ToList();
        var read = await _db.NotificationReads.AsNoTracking().Where(r => r.UserId == userId && wanted.Contains(r.NotificationKey))
            .Select(r => r.NotificationKey).ToListAsync(ct);
        return read.ToHashSet();
    }

    public async Task MarkReadAsync(Guid userId, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var wanted = keys.Where(k => !string.IsNullOrEmpty(k)).Distinct().Take(500).ToList();
        var already = await GetReadAsync(userId, wanted, ct);
        var now = DateTimeOffset.UtcNow;
        _db.NotificationReads.AddRange(wanted.Where(k => !already.Contains(k))
            .Select(k => new NotificationReadRow { UserId = userId, NotificationKey = k, ReadAt = now }));
        await _db.SaveChangesAsync(ct);
    }
}
