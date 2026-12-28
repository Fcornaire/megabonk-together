using HarmonyLib;
using static FianlBossCinematic;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(_AnimateCinematic_d__14))]
    internal static class FianlBossCinematicPatches
    {
        /// <summary>
        /// Hold the cinematic until every player is there
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(_AnimateCinematic_d__14.MoveNext))]
        public static bool MoveNext_Prefix(_AnimateCinematic_d__14 __instance, ref bool __result)
        {
            if (SpawnPlayerPortalPatches.WaitForLobbyCoroutine == null)
            {
                return true;
            }

            __instance.__2__current = null;
            __result = true;
            return false;
        }
    }
}
