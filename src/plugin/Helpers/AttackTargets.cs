using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemySpecialAttacks.Implementations;
using Il2CppInterop.Runtime.InteropTypes;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;

namespace MegabonkTogether.Helpers
{
    internal static class AttackTargets
    {
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly Dictionary<IntPtr, uint> targets = [];

        public static void Set(EnemySpecialAttackPrefab attack, Enemy enemy)
        {
            var targetId = EnemyTargets.Get(enemy);
            if (targetId.HasValue)
            {
                targets[PointerOf(attack)] = targetId.Value;
            }
            else
            {
                targets.Remove(PointerOf(attack));
            }
        }

        public static uint? Get(EnemySpecialAttackPrefab attack)
        {
            if (targets.TryGetValue(PointerOf(attack), out var playerId) && IsStillPresent(playerId))
            {
                return playerId;
            }

            return EnemyTargets.Get(attack.enemy);
        }

        public static void Clear() => targets.Clear();

        private static bool IsStillPresent(uint playerId) => playerManagerService.IsLocalConnectionId(playerId) || playerManagerService.GetNetPlayerByNetplayId(playerId) != null;

        private static IntPtr PointerOf(EnemySpecialAttackPrefab attack) => ((Il2CppObjectBase)(object)attack).Pointer;
    }
}
