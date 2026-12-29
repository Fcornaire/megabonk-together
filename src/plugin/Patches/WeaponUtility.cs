using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(WeaponUtility))]
    internal static class WeaponUtilityPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Host.Services.GetService<ISynchronizationService>();
        private static readonly ITrackerService trackerService = Plugin.Host.Services.GetService<ITrackerService>();

        /// <summary>
        /// The bounces belong to the player of the first strike
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(WeaponUtility.LightningStrike))]
        public static void LightningStrike_Prefix(Enemy enemy, DamageContainer dc, out uint? __state)
        {
            __state = synchronizationService.HasNetplaySessionStarted() ? trackerService.SetAttackerFromDamage(enemy, dc) : null;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(WeaponUtility.LightningStrike))]
        public static void LightningStrike_Finalizer(uint? __state)
        {
            trackerService.RestoreAttacker(__state);
        }

        /// <summary>
        /// Synchronize lightning strike weapon
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(WeaponUtility.LightningStrike))]
        public static void LightningStrike_Postfix(Enemy enemy, int bounces, DamageContainer dc, float bounceRange, float bounceProcCoefficient)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnLightningStrike(enemy, bounces, dc, bounceRange, bounceProcCoefficient);
        }

        /// <summary>
        /// Remember which player the damage comes from
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(WeaponUtility.GetDamageContainer), [typeof(WeaponBase), typeof(ProjectileBase), typeof(Enemy), typeof(Vector3), typeof(float)])]
        public static void GetDamageContainer_Postfix(WeaponBase weaponBase, DamageContainer __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            trackerService.RegisterWeaponDamage(weaponBase, __result);
        }
    }
}
