using System.Collections.Concurrent;
using System.Linq;

namespace MegabonkTogether.Services
{
    public interface IEncounterService
    {
        public bool HadWindow { get; }

        public bool IsClosable();

        public void AddClosedEncounterForPlayer(uint playerId, bool hadWindow);
        public void RemoveClosedEncounterForPlayer(uint playerId);

        public void ClearClosedEncounters();

        public void Close();
        public void Unclose();
    }

    internal class EncounterService(IPlayerManagerService playerManagerService) : IEncounterService
    {
        private readonly ConcurrentDictionary<uint, bool> closedEncounterPerPlayer = new();
        private bool forceClose = false;

        public bool HadWindow => closedEncounterPerPlayer.Values.Any(hadWindow => hadWindow);

        public void AddClosedEncounterForPlayer(uint playerId, bool hadWindow)
        {
            closedEncounterPerPlayer.AddOrUpdate(playerId, hadWindow, (_, previous) => previous || hadWindow);
        }

        public void RemoveClosedEncounterForPlayer(uint playerId)
        {
            closedEncounterPerPlayer.TryRemove(playerId, out _);
        }

        public void ClearClosedEncounters()
        {
            closedEncounterPerPlayer.Clear();
            forceClose = false;
        }

        public bool IsClosable()
        {
            var allPlayerCount = playerManagerService.GetAllPlayers().Count();
            return closedEncounterPerPlayer.Count >= allPlayerCount || forceClose;
        }

        public void Close()
        {
            forceClose = true;
        }

        public void Unclose()
        {
            forceClose = false;
        }
    }
}
