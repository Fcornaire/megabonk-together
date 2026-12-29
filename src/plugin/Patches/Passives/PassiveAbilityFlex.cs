using Assets.Scripts.Inventory__Items__Pickups.AbilitiesPassive.Implementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Passives
{
    [HarmonyPatch(typeof(PassiveAbilityFlex))]
    internal static class PassiveAbilityFlexPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// The block cooldown is shared by every Flex, so only the local player's level can change it
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(PassiveAbilityFlex.OnLevelup))]
        public static bool OnLevelup_Prefix(PassiveAbilityFlex __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return playerManagerService.GetPassiveOwnerId(__instance) == playerManagerService.GetLocalPlayer().ConnectionId;
        }
    }
}
