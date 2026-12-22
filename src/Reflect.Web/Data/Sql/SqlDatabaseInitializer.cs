using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Reflect.Web.Data.InMemory;

namespace Reflect.Web.Data.Sql;

/// <summary>
/// Runs once at startup: creates the tables if the database is empty, then loads the synthetic demo data if there are
/// no providers yet. Existing data is never touched unless Database:ResetDemoData is true.
/// </summary>
public static class SqlDatabaseInitializer
{
    public static async Task InitializeAsync(ReflectDbContext db, IConfiguration config, ILogger log, CancellationToken ct)
    {
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            await WaitUntilAwakeAsync(db, strategy, log, ct);

            if (await db.Database.EnsureCreatedAsync(ct)) log.LogInformation("Database tables created.");

            var reset = config.GetValue("Database:ResetDemoData", false);
            var empty = !await db.Providers.IgnoreQueryFilters().AnyAsync(ct);
            if (!reset && (!empty || !config.GetValue("Database:SeedDemoData", true)))
            {
                log.LogInformation("Using the data already in Azure SQL.");
                return;
            }

            await strategy.ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear(); // a retry starts clean
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                if (reset) await DeleteAllAsync(db, ct);
                AddDemoData(db);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            });
            db.ChangeTracker.Clear();

            if (reset) log.LogWarning("Database:ResetDemoData is on: all data was deleted and the demo data reloaded. Turn it off, or this happens on every start.");
            else log.LogInformation("Demo data loaded into Azure SQL.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogCritical("Could not set up the Azure SQL database. Check that the server firewall allows this computer (or Azure services), " +
                "and that the ReflectDb connection string has the right server, user and password. The error below has the details.");
            throw new InvalidOperationException("Azure SQL setup failed: " + ex.Message, ex);
        }
    }

    /// <summary>
    /// A paused serverless database can take a minute or more to wake. The execution strategy retries "not available yet"
    /// errors but not timeouts, so those are retried here. Safe to repeat: this only opens a connection.
    /// </summary>
    private static async Task WaitUntilAwakeAsync(ReflectDbContext db, IExecutionStrategy strategy, ILogger log, CancellationToken ct)
    {
        const int timeoutError = -2, maxAttempts = 3;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await strategy.ExecuteAsync(async () =>
                {
                    await db.Database.OpenConnectionAsync(ct);
                    await db.Database.CloseConnectionAsync();
                });
                return;
            }
            catch (SqlException ex) when (ex.Number == timeoutError && attempt < maxAttempts)
            {
                log.LogInformation("The database is still waking up. Trying again...");
            }
        }
    }

    private static void AddDemoData(ReflectDbContext db)
    {
        var demo = new InMemoryProviderDashboardStore();
        SyntheticDataSeeder.Seed(demo, DateTimeOffset.UtcNow);
        db.Providers.AddRange(demo.Providers);
        db.Clients.AddRange(demo.Clients);
        db.Sessions.AddRange(demo.Sessions);
        db.CheckIns.AddRange(demo.CheckIns);
        db.Assessments.AddRange(demo.Assessments);
        db.Observations.AddRange(demo.Observations);
        db.TimeEntries.AddRange(demo.TimeEntries);
        db.Events.AddRange(demo.Events);
        db.Audit.AddRange(demo.Audit);
        db.Notes.AddRange(demo.Notes);
    }

    private static async Task DeleteAllAsync(ReflectDbContext db, CancellationToken ct)
    {
        // Rows that point at clients and providers go first.
        await db.Notes.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.TimeEntries.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.AssistantMessages.ExecuteDeleteAsync(ct);
        await db.NotificationReads.ExecuteDeleteAsync(ct);
        await db.Audit.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.Events.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.Observations.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.Assessments.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.CheckIns.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.Sessions.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.Clients.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
        await db.Providers.IgnoreQueryFilters().ExecuteDeleteAsync(ct);
    }
}
