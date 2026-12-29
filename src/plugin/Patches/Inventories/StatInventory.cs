using Assets.Scripts.Inventory__Items__Pickups.Stats;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Inventories
{
    [HarmonyPatch(typeof(StatInventory))]
    internal static class StatInventoryPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>
        /// Synchronize stats gained outside of weapons , tomes (shrines, pots,...)
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(StatInventory.ChangeStat))]
        public static void ChangeStat_Postfix(StatInventory __instance, StatModifier stat, bool permanent, float timeout)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (GameManager.Instance?.player?.inventory?.statInventory?.Pointer != __instance.Pointer)
            {
                return;
            }

            synchronizationService.OnStatChanged(stat, permanent, timeout);
        }
    }
}
