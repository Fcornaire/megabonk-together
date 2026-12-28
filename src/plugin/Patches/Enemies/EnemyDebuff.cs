using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Game.Combat.EnemyDebuffs.Implementations;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using System.Reflection;

namespace MegabonkTogether.Patches.Enemies
{
    [HarmonyPatch]
    internal static class EnemyDebuffPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        [HarmonyTargetMethods]
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(DebuffPoison), nameof(DebuffPoison.MyTick));
            yield return AccessTools.Method(typeof(DebuffFire), nameof(DebuffFire.MyTick));
            yield return AccessTools.Method(typeof(DebuffBloodmark), nameof(DebuffBloodmark.AddStacks));
        }

        /// <summary>
        /// Poison, burn and bloodmark use the stats of the player who applied them
        /// </summary>
        [HarmonyPrefix]
        public static void ComputeDamage_Prefix(EnemyDebuff __instance, out bool __state)
        {
            __state = false;

            if (!synchronizationService.HasNetplaySessionStarted() || playerManagerService.HasNetplayerPositionRequest)
            {
                return;
            }

            var ownerId = trackerService.GetDebuffOwnerId(__instance.enemy, __instance.GetDebuffType());
            if (ownerId.HasValue && playerManagerService.IsRemoteConnectionId(ownerId.Value))
            {
                playerManagerService.AddGetNetplayerPositionRequest(ownerId.Value);
                __state = true;
            }
        }

        [HarmonyFinalizer]
        public static void ComputeDamage_Finalizer(bool __state)
        {
            if (__state)
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }
    }
}
