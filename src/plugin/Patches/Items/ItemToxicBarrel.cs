using Assets.Scripts.Inventory__Items__Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemToxicBarrel))]
    internal static class ItemToxicBarrelPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// Poison only when the item's owner is hurt
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemToxicBarrel.OnTakeDamage))]
        public static bool OnTakeDamage_Prefix(ItemToxicBarrel __instance, PlayerHealth ph, out bool __state)
        {
            __state = Plugin.CAN_SEND_DEBUFFS;

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (playerManagerService.IsRemotePlayerHealth(ph) || playerManagerService.GetItemOwnerId(__instance) != playerManagerService.GetLocalPlayer().ConnectionId)
            {
                return false;
            }

            Plugin.CAN_SEND_DEBUFFS = !(synchronizationService.IsServerMode() ?? false);
            return true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(ItemToxicBarrel.OnTakeDamage))]
        public static void OnTakeDamage_Finalizer(bool __state)
        {
            Plugin.CAN_SEND_DEBUFFS = __state;
        }
    }
}
