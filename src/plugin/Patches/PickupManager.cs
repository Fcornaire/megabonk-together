using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using UnityEngine;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(PickupManager))]
    internal static class PickupManagerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IPickupManagerService pickupManagerService = Plugin.Services.GetService<IPickupManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Spawn pickups only on the server unless explicitly allowed
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickupManager.SpawnPickup))]
        public static bool SpawnPickup_Prefix(ref bool useRandomOffsetPosition)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            useRandomOffsetPosition = false;

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (isServer)
            {
                return true;
            }

            return Plugin.CAN_SPAWN_PICKUPS;
        }

        /// <summary>
        /// Synchronize spawned pickups to clients
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PickupManager.SpawnPickup))]
        public static void SpawnPickup_Postfix(Pickup __result, EPickup ePickup, ref Vector3 pos, int value)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (__result == null)
            {
                return;
            }

            DynamicData.For(__result).Data.Clear();

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (isServer)
            {
                synchronizationService.OnPickupSpawned(__result, ePickup, pos, value);
            }
        }

        /// <summary>
        /// Use random player instead of only local player (Trigerred by magnet shrines and other ?). Server side only.
        /// </summary>
        /// <returns></returns>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickupManager.PickupAllXp))]
        public static bool PickupAllXp_Postfix()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            var xpPickups = pickupManagerService.GetAllPickupXp();
            foreach ((var pickupId, var pickup) in xpPickups)
            {
                var dynPickup = DynamicData.For(pickup);

                var randomConnectionId = playerManagerService.GetRandomPlayerAliveConnectionId();
                if (randomConnectionId.HasValue)
                {
                    if (playerManagerService.IsLocalConnectionId(randomConnectionId.Value))
                    {
                        dynPickup.Set("ownerId", playerManagerService.GetLocalPlayer().ConnectionId);
                        pickup.StartFollowingPlayer(GameManager.Instance.player.transform);
                        synchronizationService.SendPickupFollowingPlayer(playerManagerService.GetLocalPlayer().ConnectionId, pickupId);
                        continue;
                    }
                    else
                    {
                        var randomNetPlayer = playerManagerService.GetNetPlayerByNetplayId(randomConnectionId.Value);
                        if (randomNetPlayer != null)
                        {
                            dynPickup.Set("ownerId", randomNetPlayer.ConnectionId);
                            pickup.StartFollowingPlayer(randomNetPlayer.Model.transform);
                            synchronizationService.SendPickupFollowingPlayer(randomNetPlayer.ConnectionId, pickupId);
                            continue;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// For echo Shard
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickupManager.OnEnemyDied))]
        public static void OnEnemyDied_Prefix(Enemy enemy, out ItemInventory __state)
        {
            __state = null;

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var killerId = trackerService.GetKillerId(enemy);
            var killer = killerId.HasValue ? playerManagerService.GetNetPlayerByNetplayId(killerId.Value) : null;
            if (killer?.Inventory?.itemInventory == null)
            {
                return;
            }

            var inventory = GameManager.Instance.player.inventory;
            __state = inventory.itemInventory;
            inventory.itemInventory = killer.Inventory.itemInventory;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(PickupManager.OnEnemyDied))]
        public static void OnEnemyDied_Finalizer(ItemInventory __state)
        {
            if (__state != null)
            {
                GameManager.Instance.player.inventory.itemInventory = __state;
            }
        }
    }
}
