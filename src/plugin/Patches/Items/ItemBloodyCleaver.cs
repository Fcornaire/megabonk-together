using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Items
{
    [HarmonyPatch(typeof(ItemBloodyCleaver))]
    internal static class ItemBloodyCleaverPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// Only the steal of the owner
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemBloodyCleaver.OnLifestealProc))]
        public static bool OnLifestealProc_Prefix(ItemBloodyCleaver __instance)
        {
            return !synchronizationService.HasNetplaySessionStarted() || IsLocalItem(__instance);
        }

        /// <summary>
        /// The debuffs of the steal
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(ItemBloodyCleaver.Tick))]
        public static void Tick_Prefix(ItemBloodyCleaver __instance, out bool __state)
        {
            __state = Plugin.CAN_SEND_DEBUFFS;

            if (synchronizationService.HasNetplaySessionStarted() && !(synchronizationService.IsServerMode() ?? false))
            {
                Plugin.CAN_SEND_DEBUFFS = IsLocalItem(__instance);
            }
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(ItemBloodyCleaver.Tick))]
        public static void Tick_Finalizer(bool __state)
        {
            Plugin.CAN_SEND_DEBUFFS = __state;
        }

        private static bool IsLocalItem(ItemBloodyCleaver item) => playerManagerService.GetItemOwnerId(item) == playerManagerService.GetLocalPlayer().ConnectionId;
    }
}
