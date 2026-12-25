using MaxMind.Db;
using MaxMind.GeoIP2;
using Microsoft.Extensions.Options;
using System.Net;

namespace MegabonkTogether.Server.Services
{
    public interface IGeoIpDatabase
    {
        string? GetCountryCode(string? ipAddress);
    }

    public class GeoIpDatabase : IGeoIpDatabase, IDisposable
    {
        private static readonly TimeSpan RELOAD_CHECK_INTERVAL = TimeSpan.FromMinutes(1);

        private readonly ILogger<GeoIpDatabase> logger;
        private readonly string? path;
        private readonly PeriodicTimer? reloadTimer;

        private volatile DatabaseReader? reader;
        private DateTime dbLoadedWriteTime;
        private bool hasWarnedMissing;

        public GeoIpDatabase(IOptions<ConfigOptions> options, ILogger<GeoIpDatabase> logger)
        {
            this.logger = logger;
            path = options.Value.GeoIpDatabasePath;

            if (string.IsNullOrWhiteSpace(path))
            {
                logger.LogInformation("GeoIP disabled");
                return;
            }

            ReloadIfChanged();
            reloadTimer = new PeriodicTimer(RELOAD_CHECK_INTERVAL);
            _ = WatchForChangesRoutineAsync(reloadTimer);
        }

        public string? GetCountryCode(string? ipAddress)
        {
            var current = reader;
            if (current == null || !IPAddress.TryParse(ipAddress, out var ip)) return null;

            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();

            try
            {
                return current.TryCountry(ip, out var response) ? response?.Country.IsoCode : null;
            }
            catch (Exception ex)
            {
                logger.LogWarning($"GeoIP lookup failed: {ex.GetType().Name}");
                return null;
            }
        }

        private async Task WatchForChangesRoutineAsync(PeriodicTimer timer)
        {
            while (await timer.WaitForNextTickAsync())
            {
                ReloadIfChanged();
            }
        }

        private void ReloadIfChanged()
        {
            try
            {
                if (!File.Exists(path))
                {
                    if (!hasWarnedMissing) logger.LogWarning($"GeoIP database not found at {path}");
                    hasWarnedMissing = true;
                    return;
                }

                var writeTime = File.GetLastWriteTimeUtc(path);
                if (reader != null && writeTime == dbLoadedWriteTime) return;

                reader = new DatabaseReader(path, FileAccessMode.Memory);
                dbLoadedWriteTime = writeTime;
                hasWarnedMissing = false;
                logger.LogInformation($"GeoIP database loaded (built {reader.Metadata.BuildDate:yyyy-MM-dd})");
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to load the GeoIP database");
            }
        }

        public void Dispose()
        {
            reloadTimer?.Dispose();
        }
    }
}
