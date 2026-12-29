using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using System.Collections.Generic;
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

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (isServer)
            {
                synchronizationService.OnPickupSpawned(__result, ePickup, pos, value);
            }
        }

        /// <summary>
        /// Clients never merge pickups
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PickupManager.CheckOverlap))]
        public static bool CheckOverlap_Prefix(ref bool __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || (synchronizationService.IsServerMode() ?? false))
            {
                return true;
            }

            __result = false;
            return false;
        }

        /// <summary>
        /// A pickup already flying to a player can't receive another one
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PickupManager.CheckOverlap))]
        public static void CheckOverlap_Postfix(Pickup overlappingPickup, ref bool __result)
        {
            if (__result && synchronizationService.HasNetplaySessionStarted() && DynamicData.For(overlappingPickup).Get<uint?>("ownerId").HasValue)
            {
                __result = false;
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

            var pickupIdsByPlayer = new Dictionary<uint, List<uint>>();
            var xpPickups = pickupManagerService.GetAllPickupXp();
            foreach ((var pickupId, var pickup) in xpPickups)
            {
                var dynPickup = DynamicData.For(pickup);
                if (dynPickup.Get<uint?>("ownerId").HasValue)
                {
                    continue;
                }

                var playerId = playerManagerService.GetRandomPlayerAliveConnectionId();
                if (!playerId.HasValue)
                {
                    continue;
                }

                var target = playerManagerService.IsLocalConnectionId(playerId.Value)
                    ? GameManager.Instance.player.transform
                    : playerManagerService.GetNetPlayerByNetplayId(playerId.Value)?.Model.transform;
                if (target == null)
                {
                    continue;
                }

                dynPickup.Set("ownerId", playerId.Value);
                pickup.StartFollowingPlayer(target);

                if (!pickupIdsByPlayer.TryGetValue(playerId.Value, out var pickupIds))
                {
                    pickupIds = [];
                    pickupIdsByPlayer[playerId.Value] = pickupIds;
                }
                pickupIds.Add(pickupId);
            }

            foreach (var (playerId, pickupIds) in pickupIdsByPlayer)
            {
                synchronizationService.SendPickupsFollowingPlayer(playerId, pickupIds);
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
