using Assets.Scripts.Game.Spawning;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace MegabonkTogether.Helpers
{
    internal static class PlayerSpawnArea
    {
        private static readonly ISpawnedObjectManagerService spawnedObjectManagerService = Plugin.Services.GetService<ISpawnedObjectManagerService>();

        private const float CHECK_DURATION = 10f;
        private const float CHECK_RADIUS = 4f;
        private const float CHECK_HEIGHT = 500f;
        private const float MIN_COVER_HEIGHT = 1f;

        private const float SEARCH_HEIGHT = 1000f;
        private const float SEARCH_RADIUS = 5f;
        private const float SEARCH_MAX_SLOPE = 10f;
        private const int SEARCH_ATTEMPTS = 9999;
        private const float PLATFORM_HEIGHT = 2f;

        private static Vector3 worldCenter;
        private static Vector3 worldSize;
        private static Vector3 generatedPosition;
        private static Vector3 spawnPosition;
        private static SpawnPlayerPortal portal;
        private static GameObject platform;
        private static float? checkUntil;
        private static bool isActive;

        public static void Register(Vector3 center, Vector3 size, Vector3 position)
        {
            if (position == generatedPosition)
            {
                return;
            }

            generatedPosition = position;
            if (position == Vector3.zero)
            {
                isActive = false;
                return;
            }

            worldCenter = center;
            worldSize = size;
            spawnPosition = position;
            portal = Object.FindFirstObjectByType<SpawnPlayerPortal>();
            platform = GameObject.Find("SpawnPlatform(Clone)");
            checkUntil = null;
            isActive = true;
        }

        public static void MoveIfCovered()
        {
            if (!isActive)
            {
                return;
            }

            checkUntil ??= Time.time + CHECK_DURATION;
            if (Time.time > checkUntil || HasPlayerLeft())
            {
                isActive = false;
                return;
            }

            Physics.SyncTransforms();
            if (!IsCovered(spawnPosition))
            {
                return;
            }

            var center = worldCenter + Vector3.up * SEARCH_HEIGHT;
            var ground = SpawnPositions.GetObjectSpawnPosition(center, worldSize, SEARCH_RADIUS, GameManager.Instance.whatIsGround, out _, SEARCH_ATTEMPTS, true, false, false, SEARCH_MAX_SLOPE, 0f);
            if (ground == Vector3.zero)
            {
                Plugin.Log.LogWarning("Player start is covered but no free position was found");
                return;
            }

            MoveTo(ground + Vector3.up * PLATFORM_HEIGHT);
        }

        private static bool HasPlayerLeft()
        {
            return portal == null && Vector3.Distance(GameManager.Instance.player.transform.position, spawnPosition) > SEARCH_RADIUS * 2;
        }

        internal static bool IsCovered(Vector3 position)
        {
            var ray = new Ray(position + Vector3.up * CHECK_HEIGHT, Vector3.down);
            foreach (var hit in Il2CppFindHelper.RuntimeSphereCastAll(ray, CHECK_RADIUS, CHECK_HEIGHT, GameManager.Instance.whatIsGround))
            {
                if (hit.point.y > position.y + MIN_COVER_HEIGHT && IsFromHost(hit.transform))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsFromHost(Transform transform)
        {
            return spawnedObjectManagerService.GetByReference(transform.root.gameObject).HasValue;
        }

        private static void MoveTo(Vector3 position)
        {
            Plugin.Log.LogInfo($"Moving player start from {spawnPosition} to {position}");

            var offset = position - spawnPosition;
            spawnPosition = position;

            platform?.transform.position += offset;

            if (portal != null)
            {
                portal.transform.position += offset;
                portal.playerStartPosition += offset;
                portal.desiredPosition += offset;
                PlayerCamera.Instance.transform.position += offset;
            }

            var player = GameManager.Instance.player;
            var playerPosition = player.transform.position + offset;
            player.transform.position = playerPosition;
            player.playerMovement.TeleportPlayer(playerPosition);
        }
    }
}
