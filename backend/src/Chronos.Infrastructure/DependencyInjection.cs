using Chronos.Infrastructure.Data;
using Chronos.Infrastructure.Services;
using Chronos.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Chronos.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database and application services. Database:Provider chooses SqlServer
    /// (Docker / production) or Sqlite (zero-setup local runs and tests).
    /// </summary>
    public static IServiceCollection AddChronosInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var provider = config["Database:Provider"] ?? "Sqlite";
        var connection = config.GetConnectionString("Chronos") ?? "Data Source=chronos.db";
        services.AddDbContext<ChronosDbContext>(o =>
        {
            if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
                o.UseSqlServer(connection, sql => { sql.EnableRetryOnFailure(10); sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery); });
            else
                o.UseSqlite(connection, sql => sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
        });

        services.AddSingleton<CpSatSchedulingEngine>();
        services.AddSingleton<GreedyRepairEngine>();
        services.AddSingleton<BenchmarkRunner>();
        services.AddScoped<ProblemBuilder>();
        services.AddSingleton<ExamCalendar>();
        services.AddScoped<AuditService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<TimetableService>();
        services.AddScoped<RepairService>();
        return services;
    }
}
