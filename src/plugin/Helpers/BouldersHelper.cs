using MegabonkTogether.Common.Models;
using MegabonkTogether.Extensions;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MegabonkTogether.Helpers
{
    internal static class BouldersHelper
    {
        private const float MIN_MOVE = 0.05f;
        private const float MIN_ANGLE = 1f;
        private const float MIN_HEIGHT = -500f;
        private const float FOLLOW_DURATION = 0.1f;
        private const float MAX_DISTANCE = 10f;

        private static readonly Dictionary<uint, Rigidbody> bodies = [];
        private static readonly Dictionary<uint, (Vector3 position, Quaternion rotation)> sent = [];
        private static readonly Dictionary<uint, (Vector3 position, Quaternion rotation, float arrivalTime)> targets = [];

        public static void Clear()
        {
            bodies.Clear();
            sent.Clear();
            targets.Clear();
        }

        public static void RegisterOnHost(uint id, Boulder boulder)
        {
            bodies[id] = boulder.rb;
            sent[id] = (boulder.rb.position, boulder.transform.rotation);
        }

        public static void RegisterOnClient(uint id, Boulder boulder)
        {
            boulder.rb.isKinematic = true;
            bodies[id] = boulder.rb;
        }

        public static List<BoulderModel> GetUpdates()
        {
            var updates = new List<BoulderModel>();

            foreach (var (id, body) in bodies)
            {
                if (body == null)
                {
                    continue;
                }

                var position = body.position;
                var rotation = body.transform.rotation;
                var (sentPosition, sentRotation) = sent[id];
                var hasMoved = Vector3.Distance(position, sentPosition) > MIN_MOVE || Quaternion.Angle(rotation, sentRotation) > MIN_ANGLE;
                if (position.y < MIN_HEIGHT || !hasMoved)
                {
                    continue;
                }

                sent[id] = (position, rotation);
                updates.Add(new BoulderModel
                {
                    NetplayId = id,
                    Position = position.ToNumericsVector3(),
                    Rotation = Quantizer.QuantizeAngles(rotation.eulerAngles)
                });
            }

            return updates;
        }

        public static void SetTarget(BoulderModel update)
        {
            var rotation = Quaternion.Euler(Quantizer.Dequantize(update.Rotation));
            targets[update.NetplayId] = (update.Position.ToUnityVector3(), rotation, Time.fixedTime + FOLLOW_DURATION);
        }

        public static void Follow()
        {
            if (targets.Count == 0)
            {
                return;
            }

            foreach (var (id, (position, rotation, arrivalTime)) in targets.ToList())
            {
                if (!bodies.TryGetValue(id, out var body))
                {
                    continue;
                }

                var stepsLeft = (arrivalTime - Time.fixedTime) / Time.fixedDeltaTime;
                if (stepsLeft <= 1f || body == null)
                {
                    targets.Remove(id);
                }

                if (body == null)
                {
                    continue;
                }

                var current = body.position;
                if (Vector3.Distance(current, position) > MAX_DISTANCE)
                {
                    body.position = position;
                    body.rotation = rotation;
                    continue;
                }

                var progress = 1f / Mathf.Max(stepsLeft, 1f);
                body.MovePosition(Vector3.Lerp(current, position, progress));
                body.MoveRotation(Quaternion.Slerp(body.transform.rotation, rotation, progress));
            }
        }
    }
}
