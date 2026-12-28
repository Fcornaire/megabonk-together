using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Passives
{
    [HarmonyPatch(typeof(PassiveAbilityZooma))]
    internal static class PassiveAbilityZoomaPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Zap only on the hits of the passive's owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PassiveAbilityZooma.OnEnemyDamage))]
        public static bool OnEnemyDamage_Prefix(PassiveAbilityZooma __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsHitBy(playerManagerService.GetPassiveOwnerId(__instance));
        }
    }
}
