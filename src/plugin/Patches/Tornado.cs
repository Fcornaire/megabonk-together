using HarmonyLib;
using MegabonkTogether.Helpers;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(Tornado))]
    internal static class TornadoPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetRequiredService<ISynchronizationService>();

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Tornado.Start))]
        public static void Start_Postfix(Tornado __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            TornadoesHelper.Register(__instance);
        }

        /// <summary>
        /// Prevent client choosing a random direction
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Tornado.FindNewDir))]
        public static bool FindNewDir_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return synchronizationService.IsServerMode() ?? false;
        }
    }
}
