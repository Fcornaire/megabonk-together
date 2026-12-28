using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemKevin))]
    internal static class ItemKevinPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Hurts the local player only for their own item and hits
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemKevin.OnEnemyDamaged))]
        public static bool OnEnemyDamaged_Prefix(ItemKevin __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsLocalHit() && playerManagerService.GetItemOwnerId(__instance) == playerManagerService.GetLocalPlayer().ConnectionId;
        }
    }
}
