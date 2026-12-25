using System.Collections.Concurrent;

namespace MegabonkTogether.Server.Services
{
    public class ClientCountries
    {
        private const string UNKNOWN = "unknown";

        private readonly IGeoIpDatabase geoIpDatabase;
        private readonly ConcurrentDictionary<uint, string?> countries = new();

        public ClientCountries(IGeoIpDatabase geoIpDatabase, IMetricsService metricsService)
        {
            this.geoIpDatabase = geoIpDatabase;
            metricsService.RegisterClientsByCountryProvider(CountByCountry);
        }

        public void Add(uint connectionId, string? ipAddress)
        {
            countries.TryAdd(connectionId, geoIpDatabase.GetCountryCode(ipAddress));
        }

        public void Remove(uint connectionId)
        {
            countries.TryRemove(connectionId, out _);
        }

        public string LabelOf(uint connectionId)
        {
            return countries.TryGetValue(connectionId, out var country) && country != null
                ? $"{connectionId} [{country}]"
                : connectionId.ToString();
        }

        public string LabelOf(string connectionId)
        {
            return uint.TryParse(connectionId, out var id) ? LabelOf(id) : "<invalid id>";
        }

        private Dictionary<string, int> CountByCountry()
        {
            return countries.Values.GroupBy(country => country ?? UNKNOWN).ToDictionary(group => group.Key, group => group.Count());
        }
    }
}
