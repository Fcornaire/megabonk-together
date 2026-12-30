using MegabonkTogether.Common.Models;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;

namespace MegabonkTogether.Server.Services
{

    public interface IMetricsService
    {
        void RegisterConnectedClientsProvider(Func<int> provider);
        void RegisterLobbiesProvider(Func<(int shared, int regular)> provider);
        void RegisterMatchmakingQueueProvider(Func<(int shared, int regular)> provider);
        void RegisterRelaySessionsProvider(Func<int> provider);
        void RegisterClientsByCountryProvider(Func<Dictionary<string, int>> provider);
        void RegisterClientsBySourceProvider(Func<Dictionary<ClientSource, int>> provider);
        void ClientConnected(string? ipAddress);
        void MatchCreated(bool isSharedExperience, int playerCount);
        void RunStarted(int playerCount, string mapName, int stageLevel, List<string> characters);
    }

    public class MetricsService : IMetricsService, IDisposable
    {
        private readonly Meter meter;
        private readonly Counter<int> matchesCreated;
        private readonly Counter<int> connections;
        private readonly Counter<int> runsStarted;
        private readonly Counter<int> characterPicks;
        private Func<int>? connectedClientsProvider;
        private Func<(int shared, int regular)>? lobbiesProvider;
        private Func<(int shared, int regular)>? matchmakingQueueProvider;
        private Func<int>? relaySessionsProvider;
        private Func<Dictionary<string, int>>? clientsByCountryProvider;
        private Func<Dictionary<ClientSource, int>>? clientsBySourceProvider;
        private readonly ConcurrentDictionary<string, byte> publishedCountries = new();
        private readonly ConcurrentDictionary<string, DateTime> dailyUniqueConnections = new(); //No logs !
        private int allTimeTotalConnections = 0;
        private int peakUniqueConnections = 0;
        private DateTime lastResetDate = DateTime.UtcNow.Date;
        private readonly object resetLock = new();
        private readonly Timer resetTimer;

        public MetricsService()
        {
            meter = new Meter("MegabonkTogether.Server", "1.0.0");

            meter.CreateObservableGauge(
                "megabonk.connected_clients",
                () => connectedClientsProvider?.Invoke() ?? 0,
                description: "Number of currently connected clients");

            meter.CreateObservableGauge(
                "megabonk.clients_by_country",
                GetClientsByCountry,
                description: "Number of currently connected clients, by country code");

            meter.CreateObservableGauge(
                "megabonk.clients_by_source",
                GetClientsBySource,
                description: "Number of currently connected clients, by mod download source");

            meter.CreateObservableGauge(
                "megabonk.daily_unique_clients",
                () => GetDailyUniqueClientsCount(),
                description: "Number of unique clients connected today");

            meter.CreateObservableGauge(
                "megabonk.alltime_total_connections",
                () => allTimeTotalConnections,
                description: "Total number of connections all time (including reconnections)");

            meter.CreateObservableGauge(
                "megabonk.peak_unique_connections",
                () => Math.Max(peakUniqueConnections, dailyUniqueConnections.Count),
                description: "Peak number of unique clients connected in a single day");

            meter.CreateObservableGauge(
                "megabonk.active_shared_experience_lobbies",
                () => lobbiesProvider?.Invoke().shared ?? 0,
                description: "Number of active lobbies in shared experience mode");

            meter.CreateObservableGauge(
                "megabonk.active_regular_lobbies",
                () => lobbiesProvider?.Invoke().regular ?? 0,
                description: "Number of active lobbies in regular mode");

            meter.CreateObservableGauge(
                "megabonk.matchmaking_queue",
                GetMatchmakingQueue,
                description: "Players waiting in the random matchmaking queue");

            meter.CreateObservableGauge(
                "megabonk.relay_sessions",
                () => relaySessionsProvider?.Invoke() ?? 0,
                description: "Games currently relayed through the server");

            matchesCreated = meter.CreateCounter<int>(
                "megabonk.matches_created",
                description: "Random matches formed by the matchmaker");

            connections = meter.CreateCounter<int>(
                "megabonk.connections",
                description: "Client connections (including reconnections)");

            runsStarted = meter.CreateCounter<int>(
                "megabonk.runs_started",
                description: "Runs started, by map, stage and player count");

            characterPicks = meter.CreateCounter<int>(
                "megabonk.character_picks",
                description: "Characters picked at run start");

            resetTimer = new Timer(CheckAndResetIfNewDay, null, TimeSpan.Zero, TimeSpan.FromHours(1));
        }

        public void RegisterConnectedClientsProvider(Func<int> provider)
        {
            connectedClientsProvider = provider;
        }

        public void RegisterLobbiesProvider(Func<(int shared, int regular)> provider)
        {
            lobbiesProvider = provider;
        }

        public void RegisterMatchmakingQueueProvider(Func<(int shared, int regular)> provider)
        {
            matchmakingQueueProvider = provider;
        }

        public void RegisterRelaySessionsProvider(Func<int> provider)
        {
            relaySessionsProvider = provider;
        }

        public void RegisterClientsByCountryProvider(Func<Dictionary<string, int>> provider)
        {
            clientsByCountryProvider = provider;
        }

        public void RegisterClientsBySourceProvider(Func<Dictionary<ClientSource, int>> provider)
        {
            clientsBySourceProvider = provider;
        }

        public void MatchCreated(bool isSharedExperience, int playerCount)
        {
            matchesCreated.Add(1,
                new KeyValuePair<string, object?>("mode", isSharedExperience ? "shared" : "regular"),
                new KeyValuePair<string, object?>("players", playerCount));
        }

        private IEnumerable<Measurement<int>> GetMatchmakingQueue()
        {
            var (shared, regular) = matchmakingQueueProvider?.Invoke() ?? (0, 0);

            yield return new Measurement<int>(shared, new KeyValuePair<string, object?>("mode", "shared"));
            yield return new Measurement<int>(regular, new KeyValuePair<string, object?>("mode", "regular"));
        }

        private IEnumerable<Measurement<int>> GetClientsByCountry()
        {
            var counts = clientsByCountryProvider?.Invoke() ?? new Dictionary<string, int>();

            foreach (var country in counts.Keys)
            {
                publishedCountries.TryAdd(country, 0);
            }

            return publishedCountries.Keys
                .Select(country => new Measurement<int>(counts.GetValueOrDefault(country), new KeyValuePair<string, object?>("country", country)));
        }

        private IEnumerable<Measurement<int>> GetClientsBySource()
        {
            var counts = clientsBySourceProvider?.Invoke() ?? new Dictionary<ClientSource, int>();

            return Enum.GetValues<ClientSource>()
                .Select(source => new Measurement<int>(counts.GetValueOrDefault(source), new KeyValuePair<string, object?>("source", source.ToString())));
        }

        public void ClientConnected(string? ipAddress)
        {
            ResetIfNewDay();

            connections.Add(1);
            Interlocked.Increment(ref allTimeTotalConnections);

            if (!string.IsNullOrEmpty(ipAddress))
            {
                dailyUniqueConnections.TryAdd(ipAddress, DateTime.UtcNow);
            }
        }

        public void RunStarted(int playerCount, string mapName, int stageLevel, List<string> characters)
        {
            runsStarted.Add(1,
                new KeyValuePair<string, object?>("map", mapName),
                new KeyValuePair<string, object?>("stage", stageLevel),
                new KeyValuePair<string, object?>("players", playerCount));

            foreach (var character in characters)
            {
                characterPicks.Add(1, new KeyValuePair<string, object?>("character", character));
            }
        }

        private int GetDailyUniqueClientsCount()
        {
            return dailyUniqueConnections.Count;
        }

        private void CheckAndResetIfNewDay(object? state)
        {
            ResetIfNewDay();
        }

        private void ResetIfNewDay()
        {
            var today = DateTime.UtcNow.Date;

            if (lastResetDate < today)
            {
                lock (resetLock)
                {
                    if (lastResetDate < today)
                    {
                        var currentUniqueCount = dailyUniqueConnections.Count;
                        if (currentUniqueCount > peakUniqueConnections)
                        {
                            peakUniqueConnections = currentUniqueCount;
                        }

                        dailyUniqueConnections.Clear();
                        lastResetDate = today;
                    }
                }
            }
        }

        public void Dispose()
        {
            resetTimer?.Dispose();
            meter?.Dispose();
        }
    }
}
