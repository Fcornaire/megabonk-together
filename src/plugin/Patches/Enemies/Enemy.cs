using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using HarmonyLib;
using MegabonkTogether.Helpers;
using MegabonkTogether.Scripts.Enemies;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MegabonkTogether.Patches.Enemies
{
    [HarmonyPatch(typeof(Enemy))]
    internal static class EnemyPatch
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly IEnemyManagerService enemyManagerService = Plugin.Services.GetService<IEnemyManagerService>();
        private static readonly ITrackerService trackerService = Plugin.Services.GetService<ITrackerService>();

        public static readonly HashSet<string> AllowedDamageSource = new(Enum.GetNames(typeof(EItem)));

        public static readonly DistanceThrottler EnemiesDistanceThrottler = new();

        /// <summary>
        /// Enemies are pooled
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.InitEnemy))]
        public static void InitEnemy_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            trackerService.ForgetEnemy(__instance);
        }

        /// <summary>
        /// Target the player chosen for the spawn (Not necessarly the local player)
        /// Also adds TargetSwitcher component to the enemy for target switching
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.InitEnemy))]
        public static void init_PostFix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            EnemiesDistanceThrottler.Cleanup(__instance.GetInstanceID());
            var renderer = __instance.GetComponentInChildren<Renderer>();
            if (renderer != null && !renderer.enabled)
            {
                renderer.enabled = true;
            }

            var isServer = synchronizationService.IsServerMode();
            if (isServer.HasValue && isServer.Value)
            {
                var spawnTargetId = playerManagerService.SpawnTargetId;
                var remoteTarget = spawnTargetId.HasValue ? playerManagerService.GetNetPlayerByNetplayId(spawnTargetId.Value) : null;
                if (remoteTarget != null)
                {
                    __instance.target = remoteTarget.Rigidbody;
                    EnemyTargets.Set(__instance, remoteTarget.ConnectionId);
                }
                else
                {
                    EnemyTargets.Set(__instance, playerManagerService.GetLocalPlayer().ConnectionId);
                }

                var switcher = __instance.GetComponent<TargetSwitcher>() ?? __instance.gameObject.AddComponent<TargetSwitcher>();
                if (__instance.enemyData.enemyName == Actors.Enemies.EEnemy.GhostGrave1
                    || __instance.enemyData.enemyName == Actors.Enemies.EEnemy.GhostGrave2
                    || __instance.enemyData.enemyName == Actors.Enemies.EEnemy.GhostGrave3
                    || __instance.enemyData.enemyName == Actors.Enemies.EEnemy.GhostGrave4)
                {
                    var targetId = switcher.StartSwitching(__instance, true);

                    EnemyTargets.Set(__instance, targetId);
                }
                else
                {
                    switcher.StartSwitching(__instance);
                }

                enemyManagerService.InitializeSwitcher(switcher, __instance.enemyFlag, __instance.enemyData.enemyName);
            }
            else
            {
                __instance.basePowerupDropChance = 0f;
                __instance.minStayAtDistance = 0f;
            }
        }

        /// <summary>
        /// Remember the killer (stats, money and items)
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), typeof(DamageContainer))]
        public static void EnemyDied_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || __instance.deathFunctionCalled)
            {
                return;
            }

            trackerService.RegisterKill(__instance);
        }

        /// <summary>
        /// Synchronize enemy death
        /// </summary>

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), typeof(DamageContainer))]
        public static void EnemyDied_Postfix(Enemy __instance, DamageContainer dc)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnEnemyDied(__instance, dc, trackerService.CurrentAttackerId);
        }

        /// <summary>
        /// Set the player behind the hit while it is applied
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.DamageFromPlayerWeapon))]
        public static void DamageFromPlayerWeapon_Prefix(Enemy __instance, DamageContainer dc, out uint? __state)
        {
            __state = SetAttacker(__instance, dc);
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(Enemy.DamageFromPlayerWeapon))]
        public static void DamageFromPlayerWeapon_Finalizer(uint? __state)
        {
            trackerService.RestoreAttacker(__state);
        }

        /// <summary>
        /// Same as above for items and debuffs
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.DamageFromPlayerOther))]
        public static void DamageFromPlayerOther_Prefix(Enemy __instance, DamageContainer dc, out uint? __state)
        {
            __state = SetAttacker(__instance, dc);
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(Enemy.DamageFromPlayerOther))]
        public static void DamageFromPlayerOther_Finalizer(uint? __state)
        {
            trackerService.RestoreAttacker(__state);
        }

        private static uint? SetAttacker(Enemy enemy, DamageContainer dc)
        {
            return synchronizationService.HasNetplaySessionStarted() ? trackerService.SetAttackerFromDamage(enemy, dc) : null;
        }

        /// <summary>
        /// Remember who applied the debuff
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.AddDebuff))]
        public static void AddDebuff_Postfix(Enemy __instance, EDebuff eDebuff, DamageContainer dc, float duration, int stacks)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            trackerService.RegisterDebuff(__instance, eDebuff, dc);

            if (Plugin.CAN_SEND_DEBUFFS)
            {
                synchronizationService.OnEnemyDebuffed(__instance, eDebuff, duration, stacks);
            }
        }

        /// <summary>
        /// Damage applied server-side only
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.Damage))]
        public static bool Damage_Prefix(Enemy __instance, DamageContainer damageContainer)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (isServer)
            {
                return true;
            }

            if (!Plugin.Instance.CAN_DAMAGE_ENEMIES)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Synchronize enemy damage to all clients, synchronize item damage for client
        /// </summary>

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.Damage))]
        public static void Damage_Postfix(Enemy __instance, DamageContainer damageContainer)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer && (!trackerService.IsLocalHit() || trackerService.IsReplayedDamage(damageContainer)))
            {
                return;
            }

            if (isServer || AllowedDamageSource.Contains(damageContainer.damageSource))
            {
                synchronizationService.OnEnemyDamaged(__instance, damageContainer);
            }
        }

        /// <summary>
        /// Prevent clients from updating enemy movement
        /// On the server, teleport next to the player the enemy is chasing
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.TeleportToPlayer))]
        public static bool TeleportToPlayer_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            var targetId = EnemyTargets.Get(__instance);
            if (targetId.HasValue && playerManagerService.GetAllPlayersAlive().Any(p => p.ConnectionId == targetId.Value))
            {
                playerManagerService.SpawnTargetId = targetId;
            }

            return true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(Enemy.TeleportToPlayer))]
        public static void TeleportToPlayer_Finalizer()
        {
            playerManagerService.SpawnTargetId = null;
        }

        /// <summary>
        /// Prevent clients from updating enemy movement
        /// </summary> 
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.StartTeleporting))]
        public static bool StartTeleporting_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Heal applied server-side only
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.Heal))]
        public static bool Heal_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            if (!isServer)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        ///  Prevent enemies from running away from the player in netplay
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.IsRunningFromPlayer))]
        public static bool IsRunningFromPlayer_Prefix(ref bool __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            __result = false;

            return false;
        }

        /// <summary>
        /// Prevent enemies from being stationary in netplay
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.IsStationary))]
        public static bool IsStationary_Prefix(ref bool __result)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }
            __result = false;
            return false;
        }

        /// <summary>
        /// Distance-based throttling for non boss enemies
        /// only disables renderer at far distance for server and full throttling for clients
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Enemy.MyUpdate))]
        public static bool MyUpdate_Prefix(Enemy __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            return ShouldUpdate(__instance);
        }

        public static bool ShouldUpdate(Enemy enemy)
        {
            if (enemy.IsBoss() || enemy.IsStageBoss() || enemy.IsFinalBoss())
            {
                return true;
            }

            var isServer = synchronizationService.IsServerMode() ?? false;
            return EnemiesDistanceThrottler.ShouldUpdate(enemy.gameObject, enemy.GetInstanceID(), isServer);
        }

        /// <summary>
        /// Cleanup throttler tracking when enemy dies
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Enemy.EnemyDied), typeof(DamageContainer))]
        public static void EnemyDied_Cleanup(Enemy __instance)
        {
            var instanceId = __instance.GetInstanceID();
            EnemiesDistanceThrottler.Cleanup(instanceId);
        }
    }
}
