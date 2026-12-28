using UnityEngine;

namespace MegabonkTogether.Helpers
{
    internal static class PhysicsRate
    {
        private const float HOST_STEP = 1f / 30f;
        private const int CROWDED_ENEMY_COUNT = 150;
        private const int CALM_ENEMY_COUNT = 100;
        private const float CALM_DURATION = 5f;

        private static float? gameStep;
        private static float lastBusyTime;

        public static void UseHostRate()
        {
            gameStep ??= Time.fixedDeltaTime;
            lastBusyTime = Time.unscaledTime;
            UpdateTimeStep(HOST_STEP);
        }

        public static void FollowEnemyCount(int enemyCount)
        {
            if (!gameStep.HasValue)
            {
                return;
            }

            if (enemyCount > CALM_ENEMY_COUNT)
            {
                lastBusyTime = Time.unscaledTime;
            }

            if (enemyCount > CROWDED_ENEMY_COUNT)
            {
                UpdateTimeStep(HOST_STEP);
            }
            else if (Time.unscaledTime - lastBusyTime > CALM_DURATION)
            {
                UpdateTimeStep(gameStep.Value);
            }
        }

        public static void Restore()
        {
            if (gameStep.HasValue)
            {
                Time.fixedDeltaTime = gameStep.Value;
                gameStep = null;
            }
        }

        private static void UpdateTimeStep(float step)
        {
            if (Mathf.Approximately(Time.fixedDeltaTime, step))
            {
                return;
            }

            Time.fixedDeltaTime = step;

            var player = GameManager.Instance?.player;
            if (player != null && player.playerMovement != null)
            {
                player.playerMovement.UpdateTickRate(Mathf.RoundToInt(1f / step));
            }
        }
    }
}
