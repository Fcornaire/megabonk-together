using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Passives
{
    [HarmonyPatch(typeof(PassiveAbilityGamba))]
    internal static class PassiveAbilityGambaPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// Give the random stat only to the passive's owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PassiveAbilityGamba.OnLevelup))]
        public static bool OnLevelup_Prefix(PassiveAbilityGamba __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return playerManagerService.GetPassiveOwnerId(__instance) == playerManagerService.GetLocalPlayer().ConnectionId;
        }
    }
}
