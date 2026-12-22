// Azure SQL implementations of the dashboard repositories (EF Core). Same behavior as Data/InMemory.
using Microsoft.EntityFrameworkCore;
using Reflect.Domain.Entities.ProviderDashboard;
using Reflect.Domain.Exceptions;
using Reflect.Domain.Interfaces.Repositories;

namespace Reflect.Web.Data.Sql;

public class SqlProviderProfileRepository : IProviderProfileRepository
{
    private readonly ReflectDbContext _db;
    public SqlProviderProfileRepository(ReflectDbContext db) => _db = db;

    public async Task<ProviderProfile> GetByUserIdAsync(Guid userId, CancellationToken ct) =>
        await _db.Providers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct)
            ?? throw new EntityNotFoundException("Provider profile not found.");

    public Task<List<ProviderProfile>> GetByFacilityAsync(Guid facilityId, CancellationToken ct) =>
        _db.Providers.AsNoTracking().Where(x => x.FacilityId == facilityId).OrderBy(x => x.FullName).ToListAsync(ct);
}

public class SqlProviderClientRepository : IProviderClientRepository
{
    private readonly ReflectDbContext _db;
    public SqlProviderClientRepository(ReflectDbContext db) => _db = db;

    public Task<List<ProviderClient>> GetByProviderAsync(Guid providerId, CancellationToken ct) =>
        _db.Clients.AsNoTracking().Where(c => c.ProviderId == providerId).OrderBy(c => c.LastName).ThenBy(c => c.FirstName).ToListAsync(ct);

    public async Task<ProviderClient> GetByIdAsync(Guid id, CancellationToken ct) =>
        await _db.Clients.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new EntityNotFoundException("Client not found.");

    public async Task<ProviderClient> GetByClientUserIdAsync(Guid clientUserId, CancellationToken ct) =>
        await _db.Clients.AsNoTracking().FirstOrDefaultAsync(x => x.ClientUserId == clientUserId, ct)
            ?? throw new EntityNotFoundException("Client not found.");
}

public class SqlAppSessionRepository : IAppSessionRepository
{
    private readonly ReflectDbContext _db;
    public SqlAppSessionRepository(ReflectDbContext db) => _db = db;

    public Task<List<AppSession>> GetForClientsAsync(IReadOnlyCollection<Guid> clientUserIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var ids = clientUserIds.Distinct().ToList();
        return _db.Sessions.AsNoTracking().Where(s => ids.Contains(s.ClientUserId) && s.StartedAt >= fromUtc && s.StartedAt <= toUtc)
            .OrderBy(s => s.StartedAt).ToListAsync(ct);
    }

    public Task AddAsync(AppSession session, CancellationToken ct)
    {
        _db.Sessions.Add(session);
        return _db.SaveChangesAsync(ct);
    }
}

public class SqlMoodCheckInRepository : IMoodCheckInRepository
{
    private readonly ReflectDbContext _db;
    public SqlMoodCheckInRepository(ReflectDbContext db) => _db = db;

    public Task<List<MoodCheckIn>> GetForClientsAsync(IReadOnlyCollection<Guid> clientUserIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var ids = clientUserIds.Distinct().ToList();
        return _db.CheckIns.AsNoTracking().Where(c => ids.Contains(c.ClientUserId) && c.RecordedAt >= fromUtc && c.RecordedAt <= toUtc)
            .OrderBy(c => c.RecordedAt).ToListAsync(ct);
    }

    public Task AddAsync(MoodCheckIn checkIn, CancellationToken ct)
    {
        _db.CheckIns.Add(checkIn);
        return _db.SaveChangesAsync(ct);
    }
}

public class SqlAssessmentResultRepository : IAssessmentResultRepository
{
    private readonly ReflectDbContext _db;
    public SqlAssessmentResultRepository(ReflectDbContext db) => _db = db;

    public Task<List<AssessmentResult>> GetForClientsAsync(IReadOnlyCollection<Guid> clientUserIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var ids = clientUserIds.Distinct().ToList();
        return _db.Assessments.AsNoTracking().Where(a => ids.Contains(a.ClientUserId) && a.CompletedAt >= fromUtc && a.CompletedAt <= toUtc)
            .OrderBy(a => a.CompletedAt).ToListAsync(ct);
    }

    public Task AddAsync(AssessmentResult result, CancellationToken ct)
    {
        _db.Assessments.Add(result);
        return _db.SaveChangesAsync(ct);
    }
}

public class SqlObservationRepository : IObservationRepository
{
    private readonly ReflectDbContext _db;
    public SqlObservationRepository(ReflectDbContext db) => _db = db;

    public Task<List<Observation>> GetForClientAsync(Guid clientUserId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        _db.Observations.AsNoTracking().Where(o => o.ClientUserId == clientUserId && o.EffectiveAt >= fromUtc && o.EffectiveAt <= toUtc)
            .OrderBy(o => o.EffectiveAt).ToListAsync(ct);

    public Task AddAsync(Observation observation, CancellationToken ct)
    {
        _db.Observations.Add(observation);
        return _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Reads are tracked here: callers change the returned entries and then call UpdateAsync, so EF writes only the
/// changed columns (a heartbeat can't overwrite an attestation saved a moment earlier).
/// </summary>
public class SqlRtmTimeEntryRepository : IRtmTimeEntryRepository
{
    private readonly ReflectDbContext _db;
    public SqlRtmTimeEntryRepository(ReflectDbContext db) => _db = db;

    public Task<List<RtmTimeEntry>> GetForProviderAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        _db.TimeEntries.Where(e => e.ProviderId == providerId && e.StartedAt >= fromUtc && e.StartedAt <= toUtc)
            .OrderBy(e => e.StartedAt).ToListAsync(ct);

    public Task<List<RtmTimeEntry>> GetForClientAsync(Guid clientId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        _db.TimeEntries.Where(e => e.ClientId == clientId && e.StartedAt >= fromUtc && e.StartedAt <= toUtc)
            .OrderBy(e => e.StartedAt).ToListAsync(ct);

    public async Task<RtmTimeEntry> GetByIdAsync(Guid id, CancellationToken ct) =>
        await _db.TimeEntries.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new EntityNotFoundException("Time entry not found.");

    public Task<RtmTimeEntry> GetByTrackingKeyAsync(Guid providerId, string trackingKey, CancellationToken ct) =>
        _db.TimeEntries.FirstOrDefaultAsync(x => x.ProviderId == providerId && x.TrackingKey == trackingKey, ct);

    public Task AddAsync(RtmTimeEntry entry, CancellationToken ct)
    {
        _db.TimeEntries.Add(entry);
        return _db.SaveChangesAsync(ct);
    }

    public Task UpdateAsync(RtmTimeEntry entry, CancellationToken ct)
    {
        if (_db.Entry(entry).State == EntityState.Detached) _db.TimeEntries.Update(entry);
        return _db.SaveChangesAsync(ct);
    }
}

public class SqlIngestEventRepository : IIngestEventRepository
{
    private readonly ReflectDbContext _db;
    public SqlIngestEventRepository(ReflectDbContext db) => _db = db;

    public Task AddAsync(IngestEvent ingestEvent, CancellationToken ct)
    {
        _db.Events.Add(ingestEvent);
        return _db.SaveChangesAsync(ct);
    }

    public Task<List<IngestEvent>> GetAfterAsync(IReadOnlyCollection<Guid> clientUserIds, DateTimeOffset afterUtc, int take, CancellationToken ct)
    {
        var ids = clientUserIds.Distinct().ToList();
        return _db.Events.AsNoTracking().Where(e => ids.Contains(e.ClientUserId) && e.ReceivedAt > afterUtc)
            .OrderBy(e => e.ReceivedAt).Take(take).ToListAsync(ct);
    }

    public Task<List<IngestEvent>> GetRecentAsync(IReadOnlyCollection<Guid> clientUserIds, int take, CancellationToken ct)
    {
        var ids = clientUserIds.Distinct().ToList();
        return _db.Events.AsNoTracking().Where(e => ids.Contains(e.ClientUserId))
            .OrderByDescending(e => e.ReceivedAt).Take(take).ToListAsync(ct);
    }
}

public class SqlAccessAuditRepository : IAccessAuditRepository
{
    private readonly ReflectDbContext _db;
    public SqlAccessAuditRepository(ReflectDbContext db) => _db = db;

    public Task AddAsync(AccessAuditEntry entry, CancellationToken ct)
    {
        _db.Audit.Add(entry);
        return _db.SaveChangesAsync(CancellationToken.None); // the access happened, so record it even if the browser left
    }

    public Task<List<AccessAuditEntry>> GetRecentAsync(DateTimeOffset fromUtc, int take, CancellationToken ct) =>
        _db.Audit.AsNoTracking().Where(e => e.OccurredAt >= fromUtc).OrderByDescending(e => e.OccurredAt).Take(take).ToListAsync(ct);

    public Task<List<AccessAuditEntry>> GetForClientAsync(Guid clientId, int take, CancellationToken ct) =>
        _db.Audit.AsNoTracking().Where(e => e.ClientId == clientId).OrderByDescending(e => e.OccurredAt).Take(take).ToListAsync(ct);
}

public class SqlClientNoteRepository : IClientNoteRepository
{
    private readonly ReflectDbContext _db;
    public SqlClientNoteRepository(ReflectDbContext db) => _db = db;

    public Task<List<ClientNote>> GetForClientAsync(Guid providerClientId, CancellationToken ct) =>
        _db.Notes.AsNoTracking().Where(n => n.ProviderClientId == providerClientId)
            .OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.DateCreated).ToListAsync(ct);

    public Task<ClientNote> GetAsync(Guid id, CancellationToken ct) => _db.Notes.FirstOrDefaultAsync(n => n.Id == id, ct);

    public Task AddAsync(ClientNote note, CancellationToken ct)
    {
        _db.Notes.Add(note);
        return _db.SaveChangesAsync(ct);
    }

    public Task UpdateAsync(ClientNote note, CancellationToken ct)
    {
        if (_db.Entry(note).State == EntityState.Detached) _db.Notes.Update(note);
        return _db.SaveChangesAsync(ct);
    }
}
