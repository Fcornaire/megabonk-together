using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Passives
{
    [HarmonyPatch(typeof(PassiveAbilityPlague))]
    internal static class PassiveAbilityPlaguePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Spread only from the kills of the passive's owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PassiveAbilityPlague.OnEnemyDied))]
        public static bool OnEnemyDied_Prefix(PassiveAbilityPlague __instance, Enemy enemy)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsKilledBy(enemy, playerManagerService.GetPassiveOwnerId(__instance));
        }
    }
}
