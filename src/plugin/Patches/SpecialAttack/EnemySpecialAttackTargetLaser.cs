using HarmonyLib;
using MegabonkTogether.Helpers;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.SpecialAttack
{
    [HarmonyPatch(typeof(EnemySpecialAttackTargetLaser))]
    internal static class EnemySpecialAttackTargetLaserPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// The first direction must also point to the targeted player
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EnemySpecialAttackTargetLaser.Init))]
        public static void Init_Prefix(EnemySpecialAttackTargetLaser __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }
            var targetId = AttackTargets.Get(__instance);
            if (targetId.HasValue)
            {
                playerManagerService.AddGetNetplayerPositionRequest(targetId.Value);
            }
        }

        /// <summary>
        /// Remove queued request after attack is over
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(EnemySpecialAttackTargetLaser.Init))]
        public static void Init_Postfix(EnemySpecialAttackTargetLaser __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }
            var targetId = AttackTargets.Get(__instance);
            if (targetId.HasValue)
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }

        /// <summary>
        /// Intercept projectile to target the correct player instead of the orignal function targeting always the local player.
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EnemySpecialAttackTargetLaser.FixedUpdate))]
        public static void FixedUpdate_Prefix(EnemySpecialAttackTargetLaser __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }
            var targetId = AttackTargets.Get(__instance);
            if (targetId.HasValue)
            {
                playerManagerService.AddGetNetplayerPositionRequest(targetId.Value);
            }
        }

        /// <summary>
        /// Remove queued request after attack is over.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(EnemySpecialAttackTargetLaser.FixedUpdate))]
        public static void FixedUpdate_Postfix(EnemySpecialAttackTargetLaser __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }
            var targetId = AttackTargets.Get(__instance);
            if (targetId.HasValue)
            {
                playerManagerService.UnqueueNetplayerPositionRequest();
            }
        }
    }
}
