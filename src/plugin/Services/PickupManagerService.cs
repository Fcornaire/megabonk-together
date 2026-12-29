using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using MegabonkTogether.Common.Models;
using MegabonkTogether.Extensions;
using MonoMod.Utils;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace MegabonkTogether.Services
{
    public interface IPickupManagerService
    {
        public IEnumerable<PickupModel> GetAllPickups();
        public IEnumerable<(uint, Pickup)> GetAllPickupXp();
        public uint AddSpawnedPickup(Pickup pickup);
        public void SetSpawnedPickup(uint pickupId, Pickup pickup);
        public Pickup GetPickupById(uint id);
        public KeyValuePair<uint, Pickup> GetPickupByReference(Pickup pickup);
        public Pickup GetSpawnedPickupById(uint id);
        public Pickup UnregisterPickup(uint id);
        public void RemoveSpawnedPickupById(uint id);
        public IEnumerable<(uint, Pickup)> GetPickupsOwnedBy(uint ownerId);
        public void ResetForNextLevel();
    }
    internal class PickupManagerService : IPickupManagerService
    {
        private readonly ConcurrentDictionary<uint, Pickup> spawnedPickups = [];
        private readonly ConcurrentDictionary<int, uint> pickupIds = [];
        private uint currentPickupId = 0; //TODO: concurrency?

        public IEnumerable<PickupModel> GetAllPickups()
        {
            return spawnedPickups.Select(kv => kv.Value.ToModel(kv.Key)).ToList();
        }

        public Pickup GetPickupById(uint id)
        {
            if (spawnedPickups.TryGetValue(id, out var pickup))
            {
                return pickup;
            }
            return null;
        }


        /// <summary>
        /// Server side
        /// </summary>
        public uint AddSpawnedPickup(Pickup pickup)
        {
            currentPickupId++;
            if (!spawnedPickups.TryAdd(currentPickupId, pickup))
            {
                Plugin.Log.LogWarning($"Attempted to add an pickup that already exists. PickupId: {currentPickupId}");
                return 0;
            }

            pickupIds[pickup.GetInstanceID()] = currentPickupId;
            return currentPickupId;
        }

        /// <summary>
        /// Client side
        /// </summary>
        public void SetSpawnedPickup(uint pickupId, Pickup pickup)
        {
            if (!spawnedPickups.TryAdd(pickupId, pickup))
            {
                Plugin.Log.LogWarning($"Attempted to add an pickup that already exists. PickupId: {pickupId}");
                return;
            }

            pickupIds[pickup.GetInstanceID()] = pickupId;
        }

        public KeyValuePair<uint, Pickup> GetPickupByReference(Pickup pickup)
        {
            return pickupIds.TryGetValue(pickup.GetInstanceID(), out var id) ? new(id, GetSpawnedPickupById(id)) : default;
        }

        public Pickup GetSpawnedPickupById(uint id)
        {
            if (spawnedPickups.TryGetValue(id, out var pickup))
            {
                return pickup;
            }
            return null;
        }

        public Pickup UnregisterPickup(uint id)
        {
            if (!spawnedPickups.TryRemove(id, out var pickup))
            {
                return null;
            }

            pickupIds.TryRemove(pickup.GetInstanceID(), out _);
            return pickup;
        }

        public void RemoveSpawnedPickupById(uint id)
        {
            var pickup = UnregisterPickup(id);
            if (pickup == null)
            {
                return;
            }

            if (pickup.ePickup == EPickup.Xp) //Properly cleanup XP pickups
            {
                PickupManager.Instance.xpList.RemovePickup(pickup);
            }
            else if (pickup.ePickup == EPickup.Gold)
            {
                PickupManager.Instance.goldList.RemovePickup(pickup);
            }
        }

        public IEnumerable<(uint, Pickup)> GetAllPickupXp()
        {
            return spawnedPickups
                .ToList()
                .Where(p => p.Value.ePickup == EPickup.Xp)
                .Select(p => (p.Key, p.Value));
        }

        public IEnumerable<(uint, Pickup)> GetPickupsOwnedBy(uint ownerId)
        {
            return spawnedPickups
                .ToList()
                .Where(p => DynamicData.For(p.Value).Get<uint?>("ownerId") == ownerId)
                .Select(p => (p.Key, p.Value));
        }

        public void ResetForNextLevel()
        {
            currentPickupId = 0;
            //spawnedPickups.Select(kv => kv.Value).ToList().ForEach(p => GameObject.Destroy(p.gameObject));
            spawnedPickups.Clear();
            pickupIds.Clear();
        }
    }
}
