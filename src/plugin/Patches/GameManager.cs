using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(GameManager))]
    internal static class GameManagerPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>
        /// Update world size for dungeon (Dungeon are outside normal world bounds)
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameManager.StartDungeon))]
        public static void StartDungeon_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            Plugin.Instance.SetWorldSize(new UnityEngine.Vector3(5000f, 5000f, 5000f));
        }

        /// <summary>
        /// Restore back original world size when exiting dungeon
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(GameManager.StopDungeon))]
        public static void StopDungeon_Prefix()
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            Plugin.Instance.SetWorldSize(Plugin.Instance.OriginalWorldSize);
        }

        /// <summary>
        /// Synchronize dungeon timer start for all players
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(GameManager.Update))]
        public static void Update_Prefix(GameManager __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (Plugin.Instance.HasDungeonTimerStarted)
            {
                return;
            }

            if (!__instance.isDungeonTimerStarted)
            {
                return;
            }

            Plugin.Instance.HasDungeonTimerStarted = true;
            synchronizationService.OnTimerStarted();
        }
    }
}
