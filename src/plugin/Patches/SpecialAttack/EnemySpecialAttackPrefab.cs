using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemySpecialAttacks.Implementations;
using HarmonyLib;
using MegabonkTogether.Helpers;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.SpecialAttack
{
    [HarmonyPatch(typeof(EnemySpecialAttackPrefab))]
    internal static class EnemySpecialAttackPrefabPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        /// <summary>
        /// Remember the target before the attack starts
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(EnemySpecialAttackPrefab.Set))]
        public static void Set_Prefix(EnemySpecialAttackPrefab __instance, Enemy enemy)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            AttackTargets.Set(__instance, enemy);
        }
    }
}
