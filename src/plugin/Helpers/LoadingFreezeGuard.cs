using System;
using System.Runtime.InteropServices;

namespace MegabonkTogether.Helpers
{
    /// <summary>
    /// This is super annoying
    /// Prevent .net cleanup running at the moment the game pauses its threads
    /// </summary>
    internal static class LoadingFreezeGuard
    {
        private const long MEMORY_BUDGET_BYTES = 32 * 1024 * 1024; //How much memory C# code can use while cleanup is blocked

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void PauseThreadsFn();

        private static readonly NativeDetour<PauseThreadsFn> pauseThreadsDetour = new(PauseThreads);
        private static bool isCollectionBlocked;

        public static void Install()
        {
            pauseThreadsDetour.Install("il2cpp_stop_gc_world");
        }

        private static void PauseThreads()
        {
            try
            {
                AllowCollection();
                isCollectionBlocked = true;
                GC.TryStartNoGCRegion(MEMORY_BUDGET_BYTES);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Could not block the garbage collection during the loading: {ex.Message}");
            }

            pauseThreadsDetour.Original();
        }

        public static void AllowCollection()
        {
            if (!isCollectionBlocked)
            {
                return;
            }

            isCollectionBlocked = false;

            try
            {
                GC.EndNoGCRegion();
            }
            catch (InvalidOperationException) { }
        }
    }
}
