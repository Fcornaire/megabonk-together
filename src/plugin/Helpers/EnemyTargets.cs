using Assets.Scripts.Actors.Enemies;
using Il2CppInterop.Runtime.InteropTypes;
using System;
using System.Collections.Generic;

namespace MegabonkTogether.Helpers
{
    internal static class EnemyTargets
    {
        private static readonly Dictionary<IntPtr, uint> targets = [];

        public static void Set(Enemy enemy, uint playerId) => targets[PointerOf(enemy)] = playerId;

        public static uint? Get(Enemy enemy) => enemy is not null && TryGet(PointerOf(enemy), out var playerId) ? playerId : null;

        public static bool TryGet(IntPtr enemy, out uint playerId) => targets.TryGetValue(enemy, out playerId);

        public static void Clear() => targets.Clear();

        private static IntPtr PointerOf(Enemy enemy) => ((Il2CppObjectBase)(object)enemy).Pointer;
    }
}
