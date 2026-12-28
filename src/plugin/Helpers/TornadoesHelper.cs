using Assets.Scripts.Utility;
using MegabonkTogether.Common.Models;
using MegabonkTogether.Extensions;
using System.Collections.Generic;
using UnityEngine;

namespace MegabonkTogether.Helpers
{
    internal static class TornadoesHelper
    {
        private const float REFRESH_INTERVAL = 0.5f;
        private const float SEND_DELAY = 0.1f;
        private const float CORRECTION_DURATION = 1f;
        private const float MAX_DISTANCE = 10f;
        private const float NEW_LIFE_MIN_GAIN = 5f;

        private static readonly List<Tornado> tornadoes = [];
        private static readonly List<(Vector3 velocity, float nextSend)> sent = [];

        public static void Clear()
        {
            tornadoes.Clear();
            sent.Clear();
        }

        public static void Register(Tornado tornado)
        {
            tornadoes.Add(tornado);
            sent.Add((Vector3.zero, 0f));
        }

        public static List<TornadoModel> GetUpdates()
        {
            var updates = new List<TornadoModel>();

            for (var i = 0; i < tornadoes.Count; i++)
            {
                var tornado = tornadoes[i];
                if (tornado == null || tornado.rb.isKinematic)
                {
                    continue;
                }

                var velocity = tornado.desiredVelocity;
                var (sentVelocity, nextSend) = sent[i];
                if (velocity != sentVelocity)
                {
                    nextSend = Mathf.Min(nextSend, Time.time + SEND_DELAY);
                }

                var mustSend = Time.time >= nextSend;
                sent[i] = (velocity, mustSend ? Time.time + REFRESH_INTERVAL : nextSend);
                if (!mustSend)
                {
                    continue;
                }

                updates.Add(new TornadoModel
                {
                    Index = (byte)i,
                    Position = tornado.rb.position.ToNumericsVector3(),
                    Velocity = new System.Numerics.Vector2(velocity.x, velocity.z),
                    Size = tornado.scaleMultiplier,
                    TimeLeft = tornado.stopTime - MyTime.time
                });
            }

            return updates;
        }

        public static void Follow(TornadoModel update)
        {
            var tornado = update.Index < tornadoes.Count ? tornadoes[update.Index] : null;
            if (tornado == null || tornado.rb.isKinematic)
            {
                return;
            }

            var stopTime = MyTime.time + update.TimeLeft;
            if (stopTime - tornado.stopTime > NEW_LIFE_MIN_GAIN || tornado.scaleMultiplier != update.Size)
            {
                tornado.startTime = MyTime.time;
            }
            tornado.stopTime = stopTime;

            if (tornado.scaleMultiplier != update.Size)
            {
                tornado.defaultScale *= update.Size / tornado.scaleMultiplier;
                tornado.scaleMultiplier = update.Size;
            }

            var position = update.Position.ToUnityVector3();
            var offset = position - tornado.rb.position;
            if (offset.magnitude > MAX_DISTANCE)
            {
                tornado.rb.position = position;
                offset = Vector3.zero;
            }

            tornado.desiredVelocity = new Vector3(update.Velocity.X + offset.x / CORRECTION_DURATION, 0f, update.Velocity.Y + offset.z / CORRECTION_DURATION);
        }
    }
}
