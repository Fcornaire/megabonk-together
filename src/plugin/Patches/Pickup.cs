using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(Pickup))]
    internal static class PickupPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// Only the owner applies a pickup
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Pickup.ApplyPickup))]
        public static bool ApplyPickup_Prefix(Pickup __instance, out bool __state)
        {
            __state = true;

            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            var ownerId = DynamicData.For(__instance).Get<uint?>("ownerId");
            __state = !ownerId.HasValue || !playerManagerService.IsRemoteConnectionId(ownerId.Value);

            return __state;
        }


        /// <summary>
        /// Send pickup applied event so other clients can acknowledge pickup consumption
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Pickup.ApplyPickup))]
        public static void ApplyPickup_Postfix(Pickup __instance, bool __state)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return;
            }

            if (!__state || !Plugin.CAN_SEND_MESSAGES)
            {
                return;
            }

            synchronizationService.OnPickupApplied(__instance);
        }

        /// <summary>
        /// The game merges the oldest xp into the next one when there is too much of them
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Pickup.AddValue), typeof(Pickup))]
        public static void AddValue_Postfix(Pickup __instance, Pickup other)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || synchronizationService.IsServerMode() != true)
            {
                return;
            }

            synchronizationService.OnPickupsMerged(other, __instance);
        }

        /// <summary>
        /// Start following the player if the pickup is owned 
        /// If not ask the server to start following
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(Pickup.StartFollowingPlayer))]
        public static bool StartFollowingPlayer_Prefix(Pickup __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            __instance.pickedUp = false;

            var dynInstance = DynamicData.For(__instance);

            var ownerId = dynInstance.Get<uint?>("ownerId");
            if (ownerId.HasValue)
            {
                return true;
            }

            var hasSent = dynInstance.Get<bool?>("hasSentAlready");
            if (hasSent.HasValue && hasSent.Value)
            {
                return false;
            }

            synchronizationService.OnWantToStartFollowingPickup(__instance);
            return false;
        }
    }
}
