using UnityEngine;

namespace MegabonkTogether.Helpers
{
    internal static class PhysicsRate
    {
        private const float HOST_STEP = 1f / 30f;

        private static float? gameStep;

        public static void UseHostRate()
        {
            gameStep ??= Time.fixedDeltaTime;
            Time.fixedDeltaTime = HOST_STEP;
        }

        public static void Restore()
        {
            if (gameStep.HasValue)
            {
                Time.fixedDeltaTime = gameStep.Value;
                gameStep = null;
            }
        }
    }
}
