using UnityEngine;

namespace MegabonkTogether.Helpers
{
    internal static class PhysicsBodies
    {
        public static void AlignWithTransform(GameObject obj)
        {
            foreach (var body in Il2CppFindHelper.RuntimeGetComponentsInChildren<Rigidbody>(obj, true))
            {
                AlignWithTransform(body);
            }
        }

        public static void AlignWithTransform(Rigidbody body)
        {
            body.position = body.transform.position;
            body.rotation = body.transform.rotation;
        }
    }
}
