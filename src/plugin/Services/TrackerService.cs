using Assets.Scripts.Actors;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Inventory__Items__Pickups.Weapons;
using MegabonkTogether.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MegabonkTogether.Services
{
    public interface ITrackerService
    {
        public uint? CurrentAttackerId { get; }

        public uint? SetAttacker(uint playerId);
        public uint? SetAttackerFromWeapon(WeaponBase weapon);
        public uint? SetAttackerFromDamage(Enemy enemy, DamageContainer dc);
        public void RestoreAttacker(uint? previous);

        public DamageContainer ReplayedDamage { set; }
        public bool IsReplayedDamage(DamageContainer dc);

        public void RegisterWeaponDamage(WeaponBase weapon, DamageContainer dc);
        public void RegisterDebuff(Enemy enemy, EDebuff debuff, DamageContainer dc);
        public uint? GetDebuffOwnerId(Enemy enemy, EDebuff debuff);
        public void RegisterKill(Enemy enemy);

        public uint? GetKillerId(Enemy enemy);
        public bool IsKilledBy(Enemy enemy, uint? playerId);
        public bool IsLocalKill(Enemy enemy);

        public bool IsHitBy(uint? playerId);
        public bool IsLocalHit();

        public void ForgetEnemy(Enemy enemy);
        public void ResetForNextLevel();
    }

    internal class TrackerService(IPlayerManagerService playerManagerService) : ITrackerService
    {
        private static readonly EDebuff[] damagingDebuffs = [EDebuff.Poison, EDebuff.Burn, EDebuff.Echo, EDebuff.Bloodmark];
        private static readonly Dictionary<string, EDebuff> debuffByDamageSource = damagingDebuffs.ToDictionary(debuff => debuff.ToString());

        private readonly Dictionary<IntPtr, uint> killers = [];
        private readonly Dictionary<(IntPtr, EDebuff), uint> debuffOwners = [];

        private DamageContainer lastWeaponDamage;
        private uint lastWeaponOwnerId;

        public uint? CurrentAttackerId { get; private set; }

        public DamageContainer ReplayedDamage { private get; set; }

        public bool IsReplayedDamage(DamageContainer dc) => IsSame(ReplayedDamage, dc);

        private uint LocalId => playerManagerService.GetLocalPlayer().ConnectionId;

        public uint? SetAttacker(uint playerId) => ReplaceAttacker(playerId);

        public uint? SetAttackerFromWeapon(WeaponBase weapon) => ReplaceAttacker(GetWeaponOwnerId(weapon));

        public uint? SetAttackerFromDamage(Enemy enemy, DamageContainer dc)
        {
            return ReplaceAttacker(GetWeaponDamageOwnerId(dc) ?? GetDebuffDamageOwnerId(enemy, dc) ?? CurrentAttackerId);
        }

        public void RestoreAttacker(uint? previous) => CurrentAttackerId = previous;

        public void RegisterWeaponDamage(WeaponBase weapon, DamageContainer dc)
        {
            lastWeaponDamage = dc;
            lastWeaponOwnerId = GetWeaponOwnerId(weapon);
        }

        public void RegisterDebuff(Enemy enemy, EDebuff debuff, DamageContainer dc)
        {
            if (damagingDebuffs.Contains(debuff))
            {
                debuffOwners[(EnemyTargets.PointerOf(enemy), debuff)] = GetWeaponDamageOwnerId(dc) ?? CurrentAttackerId ?? LocalId;
            }
        }

        public uint? GetDebuffOwnerId(Enemy enemy, EDebuff debuff)
        {
            return debuffOwners.TryGetValue((EnemyTargets.PointerOf(enemy), debuff), out var ownerId) ? ownerId : null;
        }

        public void RegisterKill(Enemy enemy) => killers[EnemyTargets.PointerOf(enemy)] = CurrentAttackerId ?? LocalId;

        public uint? GetKillerId(Enemy enemy) => killers.TryGetValue(EnemyTargets.PointerOf(enemy), out var killerId) ? killerId : null;

        public bool IsKilledBy(Enemy enemy, uint? playerId) => playerId.HasValue && GetKillerId(enemy) == playerId;

        public bool IsLocalKill(Enemy enemy) => IsKilledBy(enemy, LocalId);

        public bool IsHitBy(uint? playerId) => playerId.HasValue && (CurrentAttackerId ?? LocalId) == playerId.Value;

        public bool IsLocalHit() => IsHitBy(LocalId);

        public void ForgetEnemy(Enemy enemy)
        {
            var pointer = EnemyTargets.PointerOf(enemy);
            killers.Remove(pointer);
            foreach (var debuff in damagingDebuffs)
            {
                debuffOwners.Remove((pointer, debuff));
            }
        }

        public void ResetForNextLevel()
        {
            killers.Clear();
            debuffOwners.Clear();
            lastWeaponDamage = null;
        }

        private uint? ReplaceAttacker(uint? playerId)
        {
            var previous = CurrentAttackerId;
            CurrentAttackerId = playerId;
            return previous;
        }

        private uint GetWeaponOwnerId(WeaponBase weapon) => playerManagerService.GetNetPlayerByWeapon(weapon)?.ConnectionId ?? LocalId;

        private uint? GetWeaponDamageOwnerId(DamageContainer dc)
        {
            return IsSame(lastWeaponDamage, dc) ? lastWeaponOwnerId : null;
        }

        private static bool IsSame(DamageContainer a, DamageContainer b) => a is not null && b is not null && a.Pointer == b.Pointer;

        private uint? GetDebuffDamageOwnerId(Enemy enemy, DamageContainer dc)
        {
            if (dc?.damageSource is not { } source || !debuffByDamageSource.TryGetValue(source, out var debuff))
            {
                return null;
            }

            return GetDebuffOwnerId(enemy, debuff);
        }
    }
}
