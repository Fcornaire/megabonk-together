using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemDemonicBlood))]
    internal static class ItemDemonicBloodPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Stack only on the kills of the item's owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemDemonicBlood.OnEnemyDied))]
        public static bool OnEnemyDied_Prefix(ItemDemonicBlood __instance, Enemy enemy)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return trackerService.IsKilledBy(enemy, playerManagerService.GetItemOwnerId(__instance));
        }
    }
}
