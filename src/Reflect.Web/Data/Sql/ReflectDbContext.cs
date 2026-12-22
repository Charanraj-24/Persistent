using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reflect.Domain.Entities;
using Reflect.Domain.Entities.ProviderDashboard;

namespace Reflect.Web.Data.Sql;

/// <summary>One saved assistant chat message. The identity id keeps question and answer in order.</summary>
public class AssistantMessageRow
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    /// <summary>ProviderClient id, or null for the caseload thread.</summary>
    public Guid? ClientId { get; set; }
    public string Role { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset At { get; set; }
    public bool Offline { get; set; }
    public bool IsError { get; set; }
    public string Model { get; set; } = string.Empty;
}

/// <summary>A notification key one user has marked as read.</summary>
public class NotificationReadRow
{
    public Guid UserId { get; set; }
    public string NotificationKey { get; set; } = string.Empty;
    public DateTimeOffset ReadAt { get; set; }
}

/// <summary>
/// Azure SQL storage for the provider dashboard. Product analytics, clinical, billing and audit data sit in separate
/// schemas (see docs/ARCHITECTURE.md). Soft-deleted rows are hidden from every query by a global filter.
/// </summary>
public class ReflectDbContext : DbContext
{
    public ReflectDbContext(DbContextOptions<ReflectDbContext> options) : base(options) { }

    public DbSet<ProviderProfile> Providers => Set<ProviderProfile>();
    public DbSet<ProviderClient> Clients => Set<ProviderClient>();
    public DbSet<AppSession> Sessions => Set<AppSession>();
    public DbSet<MoodCheckIn> CheckIns => Set<MoodCheckIn>();
    public DbSet<AssessmentResult> Assessments => Set<AssessmentResult>();
    public DbSet<Observation> Observations => Set<Observation>();
    public DbSet<RtmTimeEntry> TimeEntries => Set<RtmTimeEntry>();
    public DbSet<IngestEvent> Events => Set<IngestEvent>();
    public DbSet<AccessAuditEntry> Audit => Set<AccessAuditEntry>();
    public DbSet<ClientNote> Notes => Set<ClientNote>();
    public DbSet<AssistantMessageRow> AssistantMessages => Set<AssistantMessageRow>();
    public DbSet<NotificationReadRow> NotificationReads => Set<NotificationReadRow>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<ProviderProfile>(b =>
        {
            Base(b, "ProviderProfiles", "billing");
            b.Property(x => x.FullName).HasMaxLength(200);
            b.Property(x => x.Credentials).HasMaxLength(200);
            b.Property(x => x.Email).HasMaxLength(256);
            b.Property(x => x.Npi).HasMaxLength(20);
            b.Property(x => x.FacilityName).HasMaxLength(200);
            b.HasIndex(x => x.UserId).IsUnique();
            b.HasIndex(x => x.FacilityId);
        });

        model.Entity<ProviderClient>(b =>
        {
            Base(b, "ProviderClients", "clinical");
            b.Ignore(x => x.FullName);
            b.Ignore(x => x.Initials);
            b.Property(x => x.FirstName).HasMaxLength(100);
            b.Property(x => x.LastName).HasMaxLength(100);
            b.Property(x => x.Mrn).HasMaxLength(50);
            b.Property(x => x.PrimaryDiagnosisCode).HasMaxLength(20);
            b.Property(x => x.PrimaryDiagnosisLabel).HasMaxLength(300);
            b.Property(x => x.PayerName).HasMaxLength(200);
            b.Property(x => x.TreatmentGoals).HasMaxLength(2000);
            b.HasOne<ProviderProfile>().WithMany().HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => x.ClientUserId).IsUnique();
        });

        // No foreign key on purpose: analytics joins to clients only by ClientUserId.
        model.Entity<AppSession>(b =>
        {
            Base(b, "AppSessions", "analytics");
            b.Ignore(x => x.DurationMinutes);
            b.Property(x => x.ModuleKey).HasMaxLength(100);
            b.Property(x => x.Source).HasMaxLength(50);
            b.HasIndex(x => new { x.ClientUserId, x.StartedAt });
        });

        model.Entity<MoodCheckIn>(b =>
        {
            Base(b, "MoodCheckIns", "clinical");
            b.Property(x => x.EmotionTags).HasMaxLength(300);
            b.HasIndex(x => new { x.ClientUserId, x.RecordedAt });
        });

        model.Entity<AssessmentResult>(b =>
        {
            Base(b, "AssessmentResults", "clinical");
            b.Property(x => x.Source).HasMaxLength(50);
            b.HasIndex(x => new { x.ClientUserId, x.CompletedAt });
        });

        model.Entity<Observation>(b =>
        {
            Base(b, "Observations", "clinical");
            b.Property(x => x.Code).HasMaxLength(50);
            b.Property(x => x.Value).HasPrecision(12, 4);
            b.Property(x => x.Unit).HasMaxLength(50);
            b.Property(x => x.SourceDevice).HasMaxLength(100);
            b.Property(x => x.Context).HasMaxLength(20);
            b.Property(x => x.Source).HasMaxLength(50);
            b.HasIndex(x => new { x.ClientUserId, x.EffectiveAt });
        });

        model.Entity<RtmTimeEntry>(b =>
        {
            Base(b, "RtmTimeEntries", "billing");
            b.Ignore(x => x.Minutes);
            b.Ignore(x => x.IsRealTimeInteraction);
            b.Property(x => x.Note).HasMaxLength(2000);
            b.Property(x => x.TrackingKey).HasMaxLength(64);
            b.HasOne<ProviderProfile>().WithMany().HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ProviderClient>().WithMany().HasForeignKey(x => x.ClientId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.ProviderId, x.StartedAt });
            b.HasIndex(x => new { x.ClientId, x.StartedAt });
            // One live entry per viewing session, so the same review time can't be billed twice.
            b.HasIndex(x => new { x.ProviderId, x.TrackingKey }).IsUnique().HasFilter("[TrackingKey] <> N'' AND [IsDeleted] = 0");
        });

        model.Entity<ClientNote>(b =>
        {
            Base(b, "ClientNotes", "clinical");
            b.Property(x => x.AuthorName).HasMaxLength(200);
            b.Property(x => x.Body).HasMaxLength(ClientNote.MaxLength);
            b.Property(x => x.SubjectLabel).HasMaxLength(200);
            b.HasOne<ProviderClient>().WithMany().HasForeignKey(x => x.ProviderClientId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<IngestEvent>(b =>
        {
            Base(b, "IngestEvents", "clinical"); // the summary holds scores and mood values
            b.Property(x => x.Kind).HasMaxLength(50);
            b.Property(x => x.Summary).HasMaxLength(500);
            b.Property(x => x.Source).HasMaxLength(50);
            b.HasIndex(x => new { x.ClientUserId, x.ReceivedAt });
        });

        model.Entity<AccessAuditEntry>(b =>
        {
            Base(b, "AccessAuditEntries", "audit");
            b.Property(x => x.ActorName).HasMaxLength(200);
            b.Property(x => x.ActorRole).HasMaxLength(50);
            b.Property(x => x.Detail).HasMaxLength(200);
            b.HasIndex(x => x.OccurredAt);
            b.HasIndex(x => new { x.ClientId, x.OccurredAt });
        });

        model.Entity<AssistantMessageRow>(b =>
        {
            b.ToTable("AssistantMessages", "clinical");
            b.HasKey(x => x.Id);
            b.Property(x => x.Role).HasMaxLength(20);
            b.Property(x => x.Model).HasMaxLength(200);
            b.HasIndex(x => new { x.UserId, x.ClientId, x.Id });
        });

        model.Entity<NotificationReadRow>(b =>
        {
            b.ToTable("NotificationReads", "clinical");
            b.HasKey(x => new { x.UserId, x.NotificationKey });
            b.Property(x => x.NotificationKey).HasMaxLength(200);
        });
    }

    private static void Base<T>(EntityTypeBuilder<T> b, string table, string schema) where T : BaseEntity
    {
        b.ToTable(table, schema);
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever(); // BaseEntity sets the id
        b.HasQueryFilter(x => !x.IsDeleted);
    }
}
