using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemBorgor))]
    internal static class ItemBorgorPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Drop a burger only for the local player's own kills
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemBorgor.OnEnemyDied))]
        public static bool OnEnemyDied_Prefix(ItemBorgor __instance, Enemy enemy)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return playerManagerService.GetItemOwnerId(__instance) == playerManagerService.GetLocalPlayer().ConnectionId && trackerService.IsLocalKill(enemy);
        }
    }
}
