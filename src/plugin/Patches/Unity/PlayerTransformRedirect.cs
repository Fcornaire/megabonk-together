using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using MegabonkTogether.Helpers;
using MegabonkTogether.Services;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace MegabonkTogether.Patches.Unity
{
    internal static unsafe class PlayerTransformRedirect
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetTransformFn(IntPtr self, IntPtr method);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr GetStructFn(IntPtr result, IntPtr self, IntPtr method);

        private const int CachedPtrOffset = 0x10; // UnityEngine.Object.m_CachedPtr

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();

        private static readonly NativeDetour<GetTransformFn> transformDetour = new(GetTransform);
        private static readonly NativeDetour<GetStructFn> positionDetour = new(GetPosition);
        private static readonly NativeDetour<GetStructFn> rotationDetour = new(GetRotation);
        private static readonly NativeDetour<GetStructFn> forwardDetour = new(GetForward);
        private static readonly NativeDetour<GetStructFn> bodyPositionDetour = new(GetBodyPosition);

        public static void Install()
        {
            transformDetour.Install(AccessTools.PropertyGetter(typeof(Component), nameof(Component.transform)));
            positionDetour.Install(AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.position)));
            rotationDetour.Install(AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.rotation)));
            forwardDetour.Install(AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.forward)));
            bodyPositionDetour.Install(AccessTools.PropertyGetter(typeof(Rigidbody), nameof(Rigidbody.position)));
        }

        private static bool IsAlive(IntPtr self) => self != IntPtr.Zero && *(IntPtr*)(self + CachedPtrOffset) != IntPtr.Zero;

        private static IntPtr GetTransform(IntPtr self, IntPtr method)
        {
            var alive = IsAlive(self);
            if (alive && !playerManagerService.HasNetplayerPositionRequest)
            {
                return transformDetour.Original(self, method);
            }

            try
            {
                var target = alive ? GetProperTransform(self, "Player") : LocalPlayer();
                if (target != null)
                {
                    return ((Il2CppObjectBase)(object)target).Pointer;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(ex);
            }

            return alive ? transformDetour.Original(self, method) : IntPtr.Zero;
        }

        private static IntPtr GetPosition(IntPtr result, IntPtr self, IntPtr method)
        {
            var alive = IsAlive(self);
            if (alive && !playerManagerService.HasNetplayerPositionRequest)
            {
                return positionDetour.Original(result, self, method);
            }

            try
            {
                var target = alive ? GetProperTransform(self, "Hips") : LocalPlayer();
                if (target != null)
                {
                    var position = target.position;
                    if (alive)
                    {
                        position.y += Plugin.PLAYER_FEET_OFFSET_Y;
                    }

                    *(Vector3*)result = position;
                    return result;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(ex);
            }

            if (alive)
            {
                return positionDetour.Original(result, self, method);
            }

            *(Vector3*)result = default;
            return result;
        }

        private static IntPtr GetRotation(IntPtr result, IntPtr self, IntPtr method)
        {
            var alive = IsAlive(self);
            if (alive && !playerManagerService.HasNetplayerPositionRequest)
            {
                return rotationDetour.Original(result, self, method);
            }

            try
            {
                var target = alive ? GetProperTransform(self, "Renderer") : LocalPlayer();
                if (target != null)
                {
                    *(Quaternion*)result = target.rotation;
                    return result;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(ex);
            }

            if (alive)
            {
                return rotationDetour.Original(result, self, method);
            }

            *(Quaternion*)result = Quaternion.identity;
            return result;
        }

        private static IntPtr GetForward(IntPtr result, IntPtr self, IntPtr method)
        {
            var alive = IsAlive(self);
            if (alive && !playerManagerService.HasNetplayerPositionRequest)
            {
                return forwardDetour.Original(result, self, method);
            }

            try
            {
                var target = alive ? GetProperTransform(self, "Renderer") : LocalPlayer();
                if (target != null)
                {
                    *(Vector3*)result = target.forward;
                    return result;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError(ex);
            }

            if (alive)
            {
                return forwardDetour.Original(result, self, method);
            }

            *(Vector3*)result = Vector3.forward;
            return result;
        }

        private static IntPtr GetBodyPosition(IntPtr result, IntPtr self, IntPtr method)
        {
            var ownerId = playerManagerService.BodyPositionOwnerId;
            if (ownerId.HasValue && synchronizationService.HasNetplaySessionStarted())
            {
                try
                {
                    var netPlayer = playerManagerService.GetNetPlayerByNetplayId(ownerId.Value);
                    if (netPlayer != null)
                    {
                        *(Vector3*)result = netPlayer.Model.transform.position;
                        return result;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogError(ex);
                }
            }

            return bodyPositionDetour.Original(result, self, method);
        }

        private static Transform LocalPlayer() => synchronizationService.HasNetplaySessionStarted() ? GameManager.Instance.player.transform : null;

        private static Transform GetProperTransform(IntPtr self, string partName)
        {
            if (!synchronizationService.HasNetplaySessionStarted())
            {
                return null;
            }

            var requested = playerManagerService.PeakNetplayerPositionRequest();
            if (!requested.HasValue || playerManagerService.IsLocalConnectionId(requested.Value))
            {
                return null;
            }

            if (IL2CPP.PointerToValueGeneric<UnityEngine.Object>(self, false, false).name != partName)
            {
                return null;
            }

            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(requested.Value);
            return netPlayer?.Model.transform;
        }
    }
}
