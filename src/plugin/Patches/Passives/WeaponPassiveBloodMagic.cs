using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.WeaponPassives;
using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MegabonkTogether.Patches.Passives
{
    [HarmonyPatch(typeof(WeaponPassiveBloodMagic))]
    internal static class WeaponPassiveBloodMagicPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        /// <summary>
        /// Gives max hp to the local player only for their own weapon and kills
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(WeaponPassiveBloodMagic.OnEnemyDied))]
        public static bool OnEnemyDied_Prefix(WeaponPassiveBloodMagic __instance, Enemy enemy)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return playerManagerService.GetNetPlayerByWeapon(__instance.weaponBase) == null && trackerService.IsLocalKill(enemy);
        }
    }
}
