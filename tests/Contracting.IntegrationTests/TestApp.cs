using System.Collections.Concurrent;
using System.Reflection;
using Contracting.API.Controllers;
using Contracting.Infrustructure.Extensions.Helpers;
using Contracting.Infrustructure.Inteface.Helper;
using Contracting.Infrustructure.Persistence;
using Hangfire;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Contracting.IntegrationTests;

/// <summary>
/// The real API, in process, on a throw-away LocalDB database built from the current model
/// (the migrations do not run from an empty database: two of them create ChatGroups).
/// It can never reach a shared server: the connection string is fixed here and overrides
/// appsettings, and every notification goes to <see cref="NotificationLog"/> instead of a phone.
/// </summary>
public class TestApp : WebApplicationFactory<EngineerController>
{
    public string DatabaseName { get; } = "ContractingTests_" + Guid.NewGuid().ToString("N");

    private string ConnectionString =>
        $@"Server=(localdb)\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True";

    /// <summary>
    /// Creates the schema and marks every migration as applied, so the API's own startup migration
    /// finds nothing to do.
    /// </summary>
    public async Task CreateDatabaseAsync()
    {
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(ConnectionString).Options);
        await db.Database.EnsureCreatedAsync();

        var history = db.GetService<IHistoryRepository>();
        await db.Database.ExecuteSqlRawAsync(history.GetCreateIfNotExistsScript());
        foreach (var migration in db.Database.GetMigrations())
            await db.Database.ExecuteSqlRawAsync(history.GetInsertScript(new HistoryRow(migration, "8.0.8")));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("JwtSettings:Key", "integration-tests-signing-key-0123456789-0123456789");
        builder.UseSetting("JwtSettings:Issuer", "tests");
        builder.UseSetting("JwtSettings:Audience", "tests");
        builder.UseSetting("JwtSettings:DurationInMinutes", "60");
        builder.UseSetting("JwtSettings:RefreshTokenTtlDays", "1");
        builder.UseSetting("MailerSendSettings:ApiToken", "tests");
        builder.UseSetting("MailerSendSettings:FromEmail", "tests@tests.local");
        builder.UseSetting("MailerSendSettings:FromName", "tests");
        builder.UseSetting("AWSConfiguration:Region", "eu-north-1");
        builder.UseSetting("AWSConfiguration:DefaultBucket", "tests");
        builder.UseSetting("AWSConfiguration:AWSAccessKey", "tests");
        builder.UseSetting("AWSConfiguration:AWSSecretKey", "tests");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<INotificationService>();
            services.AddSingleton<NotificationLog>();
            services.AddScoped(sp =>
            {
                var proxy = DispatchProxy.Create<INotificationService, NotificationRecorder>();
                ((NotificationRecorder)(object)proxy).Log = sp.GetRequiredService<NotificationLog>();
                return proxy;
            });

            // No scheduled jobs: they would move requests on while a test is looking at them.
            foreach (var job in services.Where(d => d.ServiceType == typeof(IHostedService)
                         && d.ImplementationFactory?.Method.Module.Assembly == typeof(BackgroundJobServer).Assembly).ToList())
                services.Remove(job);
        });
    }

    public async Task<T> WithDb<T>(Func<ApplicationDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    public NotificationLog Notifications => Services.GetRequiredService<NotificationLog>();

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(@"Server=(localdb)\MSSQLLocalDB;Database=master;Trusted_Connection=True;TrustServerCertificate=True");
        await master.OpenAsync();
        await using var drop = master.CreateCommand();
        drop.CommandText = $"IF DB_ID('{DatabaseName}') IS NOT NULL BEGIN ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{DatabaseName}] END";
        await drop.ExecuteNonQueryAsync();
    }
}

/// <summary>Who would have been notified about which request.</summary>
public class NotificationLog
{
    private readonly ConcurrentBag<(Guid UserId, Guid? RequestId)> _sent = new();
    public void Add(Guid userId, Guid? requestId) => _sent.Add((userId, requestId));
    public HashSet<Guid> RecipientsOf(Guid requestId) =>
        _sent.Where(n => n.RequestId == requestId).Select(n => n.UserId).ToHashSet();
}

public class NotificationRecorder : DispatchProxy
{
    public NotificationLog Log { get; set; } = null!;

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name is nameof(INotificationService.SendNotificationToUserAsync) or nameof(INotificationService.SendFanOutNotificationAsync))
        {
            Log.Add((Guid)args![0]!, (Guid?)args[3]);
            return Task.CompletedTask;
        }
        if (method.ReturnType == typeof(Task)) return Task.CompletedTask;
        throw new NotSupportedException($"{method.Name} is not faked.");
    }
}
