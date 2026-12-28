using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Passives
{
    [HarmonyPatch(typeof(PassiveAbilityBullseye))]
    internal static class PassiveAbilityBullseyePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Skip Bullseye for net players
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PassiveAbilityBullseye.OnEnemySpawned))]
        private static bool OnEnemySpawned_Prefix(PassiveAbilityBullseye __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return true;
            }

            if (playerManagerService.IsANetPlayerAbility(__instance))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Explode only on the hits of the passive's owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PassiveAbilityBullseye.OnEnemyDamaged))]
        public static bool OnEnemyDamaged_Prefix(PassiveAbilityBullseye __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsHitBy(playerManagerService.GetPassiveOwnerId(__instance));
        }
    }
}
