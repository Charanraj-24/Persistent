using Reflect.Domain.Interfaces.Repositories;
using Reflect.Web.Data.InMemory;
using Reflect.Web.Services.Assistant;
using Reflect.Web.Services.Notifications;
#if SQL_DATABASE
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Reflect.Web.Data.Sql;
#endif

namespace Reflect.Web.Data;

/// <summary>
/// Picks where the dashboard keeps its data: Azure SQL when ConnectionStrings:ReflectDb is set, otherwise in memory
/// (synthetic data, lost on restart). The connection string is a secret: user-secrets or an App Service setting, never appsettings.json.
/// </summary>
public static class DashboardData
{
    public const string ConnectionName = "ReflectDb";

    private static bool UsesSql(IConfiguration config) => !string.IsNullOrWhiteSpace(config.GetConnectionString(ConnectionName));

    public static void AddDashboardData(this WebApplicationBuilder builder)
    {
        if (UsesSql(builder.Configuration)) AddSql(builder);
        else AddInMemory(builder.Services);
    }

    public static async Task InitializeDashboardDataAsync(this WebApplication app)
    {
        var log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Reflect.Data");
        if (!UsesSql(app.Configuration))
        {
            log.LogInformation("Data storage: in memory. Changes are lost on restart.");
            return;
        }
#if SQL_DATABASE
        log.LogInformation("Data storage: Azure SQL. Connecting (a paused database can take a minute to wake)...");
        using var scope = app.Services.CreateScope();
        await SqlDatabaseInitializer.InitializeAsync(scope.ServiceProvider.GetRequiredService<ReflectDbContext>(), app.Configuration, log, app.Lifetime.ApplicationStopping);
#else
        await Task.CompletedTask;
#endif
    }

    private static void AddInMemory(IServiceCollection services)
    {
        var store = new InMemoryProviderDashboardStore();
        SyntheticDataSeeder.Seed(store, DateTimeOffset.UtcNow);
        services.AddSingleton(store);
        services.AddScoped<IProviderProfileRepository, InMemoryProviderProfileRepository>();
        services.AddScoped<IProviderClientRepository, InMemoryProviderClientRepository>();
        services.AddScoped<IAppSessionRepository, InMemoryAppSessionRepository>();
        services.AddScoped<IMoodCheckInRepository, InMemoryMoodCheckInRepository>();
        services.AddScoped<IAssessmentResultRepository, InMemoryAssessmentResultRepository>();
        services.AddScoped<IObservationRepository, InMemoryObservationRepository>();
        services.AddScoped<IRtmTimeEntryRepository, InMemoryRtmTimeEntryRepository>();
        services.AddScoped<IIngestEventRepository, InMemoryIngestEventRepository>();
        services.AddScoped<IAccessAuditRepository, InMemoryAccessAuditRepository>();
        services.AddScoped<IClientNoteRepository, InMemoryClientNoteRepository>();
        services.AddSingleton<INotificationReadState, NotificationReadState>();
        services.AddSingleton<IAssistantChatStore, AssistantChatStore>();
    }

#if SQL_DATABASE
    private static void AddSql(WebApplicationBuilder builder)
    {
        // Azure's default 30 seconds is too short for a paused serverless database to wake up.
        var connection = new SqlConnectionStringBuilder(builder.Configuration.GetConnectionString(ConnectionName));
        if (connection.ConnectTimeout < 60) connection.ConnectTimeout = 60;
        builder.Services.AddDbContext<ReflectDbContext>(options =>
            options.UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure(maxRetryCount: 10, maxRetryDelay: TimeSpan.FromSeconds(15), errorNumbersToAdd: null)));
        var services = builder.Services;
        services.AddScoped<IProviderProfileRepository, SqlProviderProfileRepository>();
        services.AddScoped<IProviderClientRepository, SqlProviderClientRepository>();
        services.AddScoped<IAppSessionRepository, SqlAppSessionRepository>();
        services.AddScoped<IMoodCheckInRepository, SqlMoodCheckInRepository>();
        services.AddScoped<IAssessmentResultRepository, SqlAssessmentResultRepository>();
        services.AddScoped<IObservationRepository, SqlObservationRepository>();
        services.AddScoped<IRtmTimeEntryRepository, SqlRtmTimeEntryRepository>();
        services.AddScoped<IIngestEventRepository, SqlIngestEventRepository>();
        services.AddScoped<IAccessAuditRepository, SqlAccessAuditRepository>();
        services.AddScoped<IClientNoteRepository, SqlClientNoteRepository>();
        services.AddScoped<INotificationReadState, SqlNotificationReadState>();
        services.AddScoped<IAssistantChatStore, SqlAssistantChatStore>();
    }
#else
    private static void AddSql(WebApplicationBuilder builder) =>
        throw new InvalidOperationException("ConnectionStrings:ReflectDb is set, but this build left out Azure SQL (SqlDatabase=false).");
#endif
}
