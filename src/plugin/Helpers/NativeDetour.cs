using BepInEx.Unity.IL2CPP.Hook;
using Il2CppInterop.Common;
using System;
using System.Reflection;
using System.Runtime.InteropServices;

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
            Install($"{method?.DeclaringType?.Name}.{method?.Name}", () =>
            {
                var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
                return *(IntPtr*)(IntPtr)field.GetValue(null);
            });
        }

        public void Install(string exportName)
        {
            Install(exportName, () => NativeLibrary.GetExport(NativeLibrary.Load("GameAssembly"), exportName));
        }

        private void Install(string name, Func<IntPtr> findAddress)
        {
            if (detour != null)
            {
                return;
            }

            try
            {
                detour = INativeDetour.CreateAndApply(findAddress(), hook, out original);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to install the detour on {name}: {ex}");
            }
        }
    }
}
