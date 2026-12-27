using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Common;
using System;
using System.Reflection;

namespace MegabonkTogether.Helpers
{
    /// <summary>
    /// Native detour for a method called too often for a Harmony patch
    /// </summary>
    internal unsafe class NativeDetour<T>(T hook) where T : Delegate
    {
        private readonly T hook = hook;
        private INativeDetour detour;
        private T original;

        public T Original => original;

        public void Install(MethodBase method)
        {
            if (detour != null)
            {
                return;
            }

            try
            {
                var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
                var address = *(IntPtr*)(IntPtr)field.GetValue(null);
                detour = INativeDetour.CreateAndApply(address, hook, out original);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to install the detour on {method?.DeclaringType?.Name}.{method?.Name}: {ex}");
            }
        }
    }
}
