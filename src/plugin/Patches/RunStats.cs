using Assets.Scripts.Saves___Serialization.Progression.Stats;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(RunStats))]
    internal static class RunStatsPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetRequiredService<ITrackerService>();

        /// <summary>
        /// Damage dealt by the local player only
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(RunStats.OnEnemyDamaged))]
        public static bool OnEnemyDamaged_Prefix()
        {
            return !synchronizationService.HasNetplaySessionStarted() || trackerService.IsLocalHit();
        }
    }
}
