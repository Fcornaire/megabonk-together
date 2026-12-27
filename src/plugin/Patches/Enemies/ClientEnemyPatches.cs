using Actors.Enemies;
using Assets.Scripts.Actors.Enemies;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Enemies
{
    /// <summary>
    /// So client skips some methods
    /// </summary>
    internal static class ClientEnemyPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static bool installed;

        public static void Install()
        {
            if (installed)
            {
                return;
            }

            installed = true;

            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            var skip = new HarmonyMethod(typeof(ClientEnemyPatches), nameof(Skip));
            harmony.Patch(AccessTools.Method(typeof(EnemyMovementRb), nameof(EnemyMovementRb.MyFixedUpdate)), prefix: skip);
            harmony.Patch(AccessTools.Method(typeof(EnemyMovementRb), nameof(EnemyMovementRb.FindNextPosition)), prefix: skip);
            harmony.Patch(AccessTools.Method(typeof(Enemy), nameof(Enemy.TryTeleport)), prefix: skip);
            harmony.Patch(AccessTools.Method(typeof(Enemy), nameof(Enemy.MyFixedUpdate)), prefix: new HarmonyMethod(typeof(ClientEnemyPatches), nameof(Throttle)));
        }

        private static bool IsClient => synchronizationService.HasNetplaySessionStarted() && synchronizationService.IsServerMode() != true;

        private static bool Skip() => !IsClient;

        private static bool Throttle(Enemy __instance) => !IsClient || EnemyPatch.ShouldUpdate(__instance);
    }
}
