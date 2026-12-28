using Assets.Scripts.Actors;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Inventories
{
    [HarmonyPatch(typeof(ItemInventory))]
    internal static class ItemInventoryPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();


        /// <summary>
        /// Synchronize item addition
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ItemInventory.AddItem), [typeof(EItem)])]
        public static void AddItem_Postfix(EItem eItem)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnItemAdded(eItem);
        }

        /// <summary>
        /// Synchronize item removal
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ItemInventory.RemoveItem))]
        public static void RemoveItem_Postfix(EItem eItem)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnItemRemoved(eItem);
        }

        /// <summary>
        /// On hit items react only to the local player's own hits
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemInventory.PostDamage))]
        public static bool PostDamage_Prefix(DamageContainer dc)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            return trackerService.IsLocalHit() && (isServer || trackerService.IsReplayedDamage(dc));
        }
    }
}
