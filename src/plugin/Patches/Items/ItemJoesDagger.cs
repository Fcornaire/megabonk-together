using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemJoesDagger))]
    internal static class ItemJoesDaggerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Stack only on the hits of the item's owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemJoesDagger.OnEnemyDamage))]
        public static bool OnEnemyDamage_Prefix(ItemJoesDagger __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsHitBy(playerManagerService.GetItemOwnerId(__instance));
        }
    }
}
