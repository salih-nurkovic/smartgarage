using System.Globalization;
using SmartGarage.Application.Abstractions;
using SmartGarage.Infrastructure.Messaging;

namespace SmartGarage.Worker;

/// <summary>
/// Tells Docker the Worker is alive without giving it an HTTP port. While the connection to
/// RabbitMQ is open, a file is touched every few seconds; the container's health check only
/// asks how old that file is. A Worker that has lost the broker, or hangs, stops touching it
/// and is reported unhealthy within a minute.
/// </summary>
public sealed class HealthHeartbeat : BackgroundService
{
    public static readonly string FilePath = Path.Combine(Path.GetTempPath(), "smartgarage-worker.alive");

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private readonly RabbitMqConnection _connection;
    private readonly IDateTimeProvider _clock;

    public HealthHeartbeat(RabbitMqConnection connection, IDateTimeProvider clock)
    {
        _connection = connection;
        _clock = clock;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            if (_connection.IsConnected)
            {
                await File.WriteAllTextAsync(FilePath, _clock.UtcNow.ToString("O", CultureInfo.InvariantCulture), stoppingToken);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
