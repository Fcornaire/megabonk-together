using Assets.Scripts.Inventory__Items__Pickups;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(PlayerHealth))]
    internal static class PlayerHealthPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Spectate instead of ending the run until everybody is dead
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.PlayerDied))]
        public static bool PlayerDied_Prefix(PlayerHealth __instance)
        {
            if (!synchronizationService.IsDeathPrevented())
            {
                return true;
            }

            __instance.hp = 0;
            __instance.shield = 0;
            __instance.overheal = 0;
            Plugin.Instance.SpectateRandomPlayer();

            return false;
        }

        /// <summary>
        /// Synchronize player death event
        /// </summary>
        /// <param name="__instance"></param>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(PlayerHealth.PlayerDied))]
        public static void PlayerDied_Postfix(PlayerHealth __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            synchronizationService.OnPlayerDied();
        }

        /// <summary>
        /// The game always gives the max health of a level to the local player, skip others
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.OnLevelUp))]
        public static bool OnLevelUp_Prefix(PlayerHealth __instance)
        {
            return !synchronizationService.HasNetplaySessionStarted() || !playerManagerService.IsRemotePlayerHealth(__instance);
        }

        /// <summary>
        /// Prevent remote inventory tick
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.Tick))]
        public static bool Tick_Prefix(PlayerHealth __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isRemotePlayer = playerManagerService.IsRemotePlayerHealth(__instance);
            if (isRemotePlayer)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Lifesteal only for the local player and their own hits
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PlayerHealth.OnEnemyDamaged))]
        public static bool OnEnemyDamaged_Prefix(PlayerHealth __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsLocalHit() && trackerService.IsHitBy(playerManagerService.GetPlayerHealthOwnerId(__instance));
        }
    }
}
