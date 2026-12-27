using Assets.Scripts.Inventory__Items__Pickups.Stats;
using HarmonyLib;
using MegabonkTogether.Helpers;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Runtime.InteropServices;

namespace MegabonkTogether.Patches
{
    internal static class PlayerInventoryRedirect
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate float GetStatFn(IntPtr self, int stat, IntPtr method);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetInventoryFn(IntPtr self, IntPtr method);

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        private static readonly NativeDetour<GetStatFn> statDetour = new(GetStat);
        private static readonly NativeDetour<GetInventoryFn> inventoryDetour = new(GetInventory);

        public static void Install()
        {
            statDetour.Install(AccessTools.Method(typeof(PlayerStatsNew), nameof(PlayerStatsNew.GetStat)));
            inventoryDetour.Install(AccessTools.Method(typeof(GameManager), nameof(GameManager.GetPlayerInventory)));
        }

        private static float GetStat(IntPtr self, int stat, IntPtr method)
        {
            if (playerManagerService.HasNetplayerPositionRequest)
            {
                try { self = GetInventory()?.playerStats.Pointer ?? self; }
                catch (Exception ex)
                {
                    Plugin.Log.LogError(ex);
                }
            }

            return statDetour.Original(self, stat, method);
        }

        private static IntPtr GetInventory(IntPtr self, IntPtr method)
        {
            if (playerManagerService.HasNetplayerPositionRequest)
            {
                try
                {
                    var inventory = GetInventory();
                    if (inventory != null)
                    {
                        return inventory.Pointer;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError(ex);
                }
            }

            return inventoryDetour.Original(self, method);
        }

        private static PlayerInventory GetInventory()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return null;
            }

            var requested = playerManagerService.PeakNetplayerPositionRequest();
            if (!requested.HasValue || !playerManagerService.IsRemoteConnectionId(requested.Value))
            {
                return null;
            }

            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(requested.Value);
            return netPlayer?.Inventory;
        }
    }
}
