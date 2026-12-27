using HarmonyLib;
using MegabonkTogether.Scripts.Modal;

namespace MegabonkTogether.Patches
{
    [HarmonyPatch(typeof(MyInputManager))]
    internal static class MyInputManagerPatches
    {
        /// <summary>
        /// Prevent input while the update window is open
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyInputManager.GetButtonDown))]
        public static bool GetButtonDown_Prefix(ref bool __result)
        {
            if (UpdateAvailableModal.IsOpen)
            {
                __result = false;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Prevent input while the update window is open
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyInputManager.GetButtonUp))]
        public static bool GetButtonUp_Prefix(ref bool __result)
        {
            if (UpdateAvailableModal.IsOpen)
            {
                __result = false;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Prevent input while the update window is open
        /// </summary>
        [HarmonyPrefix]
        [HarmonyPatch(nameof(MyInputManager.GetButton))]
        public static bool GetButton_Prefix(ref bool __result)
        {
            if (UpdateAvailableModal.IsOpen)
            {
                __result = false;
                return false;
            }
            return true;
        }

    }


}
