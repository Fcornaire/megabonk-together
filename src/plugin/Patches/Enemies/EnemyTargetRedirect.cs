using Actors.Enemies;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using MegabonkTogether.Helpers;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace MegabonkTogether.Patches.Enemies
{
    /// <summary>
    /// Makes each enemy chase the player it targets
    /// </summary>
    internal static unsafe class EnemyTargetRedirect
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetTargetPositionFn(IntPtr result, IntPtr self, IntPtr method);

        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly Dictionary<uint, Vector3> playerPositions = [];

        private static readonly NativeDetour<GetTargetPositionFn> targetPositionDetour = new(GetTargetPosition);
        private static int enemyOffset;

        public static void Install()
        {
            try
            {
                enemyOffset = (int)IL2CPP.il2cpp_field_get_offset((IntPtr)Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(AccessTools.PropertyGetter(typeof(EnemyMovementRb), nameof(EnemyMovementRb.enemy))).GetValue(null));
                targetPositionDetour.Install(AccessTools.Method(typeof(EnemyMovementRb), nameof(EnemyMovementRb.GetTargetPosition)));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to install the enemy target redirect: {ex}");
            }
        }

        public static void OnNewPhysicsStep() => playerPositions.Clear();

        private static IntPtr GetTargetPosition(IntPtr result, IntPtr self, IntPtr method)
        {
            if (self != IntPtr.Zero && synchronizationService.HasNetplaySessionStarted() && EnemyTargets.TryGet(*(IntPtr*)(self + enemyOffset), out var playerId))
            {
                try
                {
                    if (TryGetPlayerPosition(playerId, out var position))
                    {
                        *(Vector3*)result = position;
                        return result;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError(ex);
                }
            }

            return targetPositionDetour.Original(result, self, method);
        }

        private static bool TryGetPlayerPosition(uint playerId, out Vector3 position)
        {
            if (playerPositions.TryGetValue(playerId, out position))
            {
                return true;
            }

            if (playerManagerService.IsLocalConnectionId(playerId))
            {
                position = GameManager.Instance.player.transform.position;
            }
            else
            {
                var netPlayer = playerManagerService.GetNetPlayerByNetplayId(playerId);
                if (netPlayer == null)
                {
                    return false;
                }

                position = netPlayer.Model.transform.position;
            }

            if (!playerManagerService.HasNetplayerPositionRequest)
            {
                playerPositions[playerId] = position;
            }

            return true;
        }

    }
}
