using HarmonyLib;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using System.Linq;
using UnityEngine;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(BossLamp))]
    internal static class BossLampPatches
    {
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IGameBalanceService gameBalanceService = Plugin.Services.GetService<IGameBalanceService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>
        /// Update charge time based on game balance settings (number of players)
        /// </summary>
        /// <param name="__instance"></param>
        [HarmonyPostfix]
        [HarmonyPatch(nameof(BossLamp.Awake))]
        public static void Awake_Postfix(BossLamp __instance)
        {
            if (!synchronizationService.HasNetplaySessionInitialized())
            {
                return;
            }

            __instance.chargeTime = gameBalanceService.GetBossLampRequiredCharge();
        }

        /// <summary>
        /// Synchronize starting to charge lamp
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(BossLamp.OnTriggerEnter))]
        public static bool OnTriggerEnter_Prefix(BossLamp __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }

            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return true;
            }

            var lampNetplayId = DynamicData.For(__instance.gameObject).Get<uint?>("netplayId");

            if (lampNetplayId.HasValue)
            {
                return synchronizationService.OnStartingToChargingLamp(lampNetplayId.Value);
            }
            else
            {
                Plugin.Log.LogWarning("Lamp has no netplay id set!");
            }

            return true;
        }

        /// <summary>
        /// Synchronize stopping charging lamp
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(BossLamp.OnTriggerExit))]
        public static bool OnTriggerExit_Prefix(BossLamp __instance)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return true;
            }
            if (!Plugin.CAN_SEND_MESSAGES)
            {
                return true;
            }
            var lampNetplayId = DynamicData.For(__instance.gameObject).Get<uint?>("netplayId");
            if (lampNetplayId.HasValue)
            {
                return synchronizationService.OnStoppingChargingLamp(lampNetplayId.Value);
            }
            else
            {
                Plugin.Log.LogWarning("Lamp has no netplay id set!");
            }
            return true;
        }

        /// <summary>
        /// The host decides when a lamp turns on
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(BossLamp.Complete))]
        public static bool Complete_Prefix(BossLamp __instance)
        {
            if (!IsWaitingForHost())
            {
                return true;
            }

            __instance.chargeProgress = 0.99f;
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(BossLamp.Complete))]
        public static void Complete_Postfix(BossLamp __instance)
        {
            if (IsHosting())
            {
                SendState(__instance);
            }
        }

        /// <summary>
        /// The host decides when a lamp turns off
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(BossLamp.Deactivate))]
        public static bool Deactivate_Prefix(BossLamp __instance, ref bool __state)
        {
            __state = __instance.isTurnedOn;

            if (IsWaitingForHost())
            {
                return false;
            }

            if (IsHosting() && __instance.isTurnedOn && HasRemotePlayer(__instance))
            {
                __instance.ExtendRandomDeactivateTime();
                return false;
            }

            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(BossLamp.Deactivate))]
        public static void Deactivate_Postfix(BossLamp __instance, bool __state)
        {
            if (IsHosting() && __state && !__instance.isTurnedOn)
            {
                SendState(__instance);
            }
        }

        private static bool IsHosting()
        {
            return synchronizationService.HasNetplaySessionStarted() && (synchronizationService.IsServerMode() ?? false);
        }

        private static bool IsWaitingForHost()
        {
            return synchronizationService.HasNetplaySessionStarted() && !IsHosting() && Plugin.CAN_SEND_MESSAGES;
        }

        private static bool HasRemotePlayer(BossLamp lamp)
        {
            var center = lamp.zoneRenderer.transform.position;
            return playerManagerService.GetAllSpawnedNetPlayers().Any(netPlayer =>
                !netPlayer.IsDead &&
                Vector3.Distance(netPlayer.Model.transform.position + Vector3.up * Plugin.PLAYER_FEET_OFFSET_Y, center) < lamp.zoneRadius);
        }

        private static void SendState(BossLamp lamp)
        {
            var lampNetplayId = DynamicData.For(lamp.gameObject).Get<uint?>("netplayId");
            if (lampNetplayId.HasValue)
            {
                synchronizationService.OnLampStateChanged(lampNetplayId.Value, lamp.isTurnedOn);
            }
        }

    }
}
