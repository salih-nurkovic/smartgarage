using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartGarage.API.Consumers;
using SmartGarage.Application.Abstractions;
using SmartGarage.Infrastructure.Configuration;
using SmartGarage.Infrastructure.Persistence;
using SmartGarage.Infrastructure.Persistence.Seeding;
using Xunit;

namespace SmartGarage.IntegrationTests.Support;

/// <summary>
/// Boots the real API against a real SQL Server database of its own.
/// <para>
/// An in-memory provider would accept things SQL Server rejects - it has no transactions and
/// does not enforce unique indexes - and those are exactly the behaviours the authentication
/// code depends on. So the tests use the server from <c>.env</c>, but a separate database
/// that is dropped and rebuilt from the migrations on every run. The development database is
/// never touched.
/// </para>
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string TestDatabaseName = "220014_tests";

    // Uploads made by tests go to a throwaway folder, never into the source tree.
    private readonly string _uploadsRoot =
        Path.Combine(Path.GetTempPath(), $"smartgarage-tests-{Guid.NewGuid():N}");

    public ApiFactory()
    {
        // Set before the host starts: the .env loader never overwrites a variable that
        // already exists, so these two win over the file.
        Environment.SetEnvironmentVariable("DB_NAME", TestDatabaseName);
        Environment.SetEnvironmentVariable("SEED_DATA", "false");

        // The test run shares a small machine with everything else on it; a database that is
        // slow to wake up should make the run slower, not fail it.
        Environment.SetEnvironmentVariable("DB_COMMAND_TIMEOUT_SECONDS", "180");
        Environment.SetEnvironmentVariable("UPLOADS_ROOT", _uploadsRoot);

        // Every test signs in from the same in-memory "address"; the limit is tested on its own.
        Environment.SetEnvironmentVariable("AUTH_RATE_LIMIT_PER_MINUTE", "100000");

        DotEnvLoader.Load(AppContext.BaseDirectory);
    }

    public TestClock Clock { get; } = new();

    public CapturingEventPublisher Events { get; } = new();

    public FakeStripeGateway Stripe { get; } = new();

    public QueryCounter Queries { get; } = new();

    public async Task InitializeAsync()
    {
        await DropTestDatabaseAsync();

        // Resolving a service starts the host, which applies the migrations.
        await using var scope = Services.CreateAsyncScope();

        // Accounts and the catalogue are seeded. The 80-second appointment history is not:
        // no test here needs it, and it would make every run that much slower.
        await scope.ServiceProvider
            .GetRequiredService<IdentitySeeder>()
            .SeedAsync(DateTime.UtcNow, CancellationToken.None);
        await scope.ServiceProvider
            .GetRequiredService<CatalogueSeeder>()
            .SeedAsync(DateTime.UtcNow, CancellationToken.None);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await DropTestDatabaseAsync();

        if (Directory.Exists(_uploadsRoot))
        {
            Directory.Delete(_uploadsRoot, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDateTimeProvider>();
            services.AddSingleton<IDateTimeProvider>(Clock);

            services.RemoveAll<IEventPublisher>();
            services.AddSingleton<IEventPublisher>(Events);

            services.RemoveAll<IStripeGateway>();
            services.AddSingleton<IStripeGateway>(Stripe);

            services.ConfigureDbContext<SmartGarageDbContext>((_, options) => options.AddInterceptors(Queries));

            // The consumer that feeds SignalR from RabbitMQ is left out, so the tests run
            // without a broker. What it does with a message is tested by calling the notifier.
            var fanout = services.Single(d => d.ImplementationType == typeof(RealtimeFanoutConsumer));
            services.Remove(fanout);
        });

    private static async Task DropTestDatabaseAsync()
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();

        var options = new DbContextOptionsBuilder<SmartGarageDbContext>()
            .UseSqlServer(ConnectionStringBuilder.Build(configuration), sql => sql.CommandTimeout(180))
            .Options;

        await using var db = new SmartGarageDbContext(options);
        await db.Database.EnsureDeletedAsync();
    }
}

/// <summary>Every test class shares one host and one database, and runs one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "Api";
}
