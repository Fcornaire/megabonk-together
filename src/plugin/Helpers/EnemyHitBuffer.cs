using MegabonkTogether.Common.Messages;
using System;
using System.Collections.Generic;

namespace MegabonkTogether.Helpers
{
    internal class EnemyHitBuffer
    {
        private const int MAX_MESSAGE_BYTES = 900;
        private const int DAMAGE_BYTES = 70;
        private const int DEBUFF_BYTES = 25;
        private const int STRIKE_BYTES = 80;

        private readonly Dictionary<uint, EnemyHits> hitsByEnemy = [];

        public void Add(EnemyDamaged damage, bool isSourceNeeded)
        {
            var damages = GetHits(damage.EnemyId).Damages;
            var total = damage.DamageProcCoefficient > 0f ? null : damages.Find(d => CanMerge(d, damage, isSourceNeeded));
            if (total == null)
            {
                damages.Add(damage);
                return;
            }

            total.Damage += damage.Damage;
            total.DamageBlockedByArmor += damage.DamageBlockedByArmor;
            total.DamageKnockback = Math.Max(total.DamageKnockback, damage.DamageKnockback);
        }

        public void Add(EnemyDebuffed debuff)
        {
            var debuffs = GetHits(debuff.EnemyId).Debuffs;
            var total = debuffs.Find(d => d.Debuff == debuff.Debuff && d.OwnerId == debuff.OwnerId);
            if (total == null)
            {
                debuffs.Add(debuff);
                return;
            }

            total.Stacks += debuff.Stacks;
            total.Duration = Math.Max(total.Duration, debuff.Duration);
        }

        public void Add(LightningStrike strike)
        {
            var strikes = GetHits(strike.EnemyId).Strikes;
            if (!strikes.Exists(s => s.OwnerId == strike.OwnerId))
            {
                strikes.Add(strike);
            }
        }

        public EnemyHits Take(uint enemyId) => hitsByEnemy.Remove(enemyId, out var hits) ? hits : null;

        public List<EnemyHits> TakeAll()
        {
            var messages = new List<EnemyHits>();
            var bytes = MAX_MESSAGE_BYTES;

            foreach (var hits in hitsByEnemy.Values)
            {
                var added = hits.Damages.Count * DAMAGE_BYTES + hits.Debuffs.Count * DEBUFF_BYTES + hits.Strikes.Count * STRIKE_BYTES;
                if (bytes + added > MAX_MESSAGE_BYTES)
                {
                    messages.Add(new EnemyHits());
                    bytes = 0;
                }

                var message = messages[^1];
                message.Damages.AddRange(hits.Damages);
                message.Debuffs.AddRange(hits.Debuffs);
                message.Strikes.AddRange(hits.Strikes);
                bytes += added;
            }

            hitsByEnemy.Clear();
            return messages;
        }

        public void Clear() => hitsByEnemy.Clear();

        private EnemyHits GetHits(uint enemyId)
        {
            if (!hitsByEnemy.TryGetValue(enemyId, out var hits))
            {
                hits = new EnemyHits();
                hitsByEnemy[enemyId] = hits;
            }

            return hits;
        }

        private static bool CanMerge(EnemyDamaged a, EnemyDamaged b, bool isSourceNeeded)
        {
            return a.DamageProcCoefficient <= 0f
                && a.AttackerId == b.AttackerId
                && a.DamageIsCrit == b.DamageIsCrit
                && a.DamageFlags == b.DamageFlags
                && (!isSourceNeeded || a.DamageSource == b.DamageSource);
        }
    }
}
