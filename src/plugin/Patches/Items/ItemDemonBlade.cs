using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemDemonBlade))]
    internal static class ItemDemonBladePatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Heals the local player
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemDemonBlade.OnEnemyDamaged))]
        public static bool OnEnemyDamaged_Prefix(ItemDemonBlade __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsLocalHit() && playerManagerService.GetItemOwnerId(__instance) == playerManagerService.GetLocalPlayer().ConnectionId;
        }
    }
}
