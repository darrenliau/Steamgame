using System;
using System.Globalization;
using UnityEngine;

namespace PaperPushers.AI
{
    public enum NoiseType { Snore, Ding, Flash, Chatter, Crash, Smell }

    public readonly struct NoiseEvent
    {
        public readonly Vector3 Position;
        public readonly float Loudness;
        public readonly NoiseType Type;
        public readonly int SourceClientId;

        public NoiseEvent(Vector3 position, float loudness, NoiseType type, int sourceClientId)
        {
            Position = position;
            Loudness = loudness;
            Type = type;
            SourceClientId = sourceClientId;
        }
    }

    /// <summary>
    /// Host-side noise bus (ARCHITECTURE.md §6.5). Tasks/items emit; the Boss (P4.2) will listen.
    /// Until then noises are just logged.
    /// </summary>
    public static class NoiseSystem
    {
        public static event Action<NoiseEvent> NoiseEmitted;

        public static void Emit(Vector3 position, float loudness, NoiseType type, int sourceClientId)
        {
            var e = new NoiseEvent(position, loudness, type, sourceClientId);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Noise] {0} loudness {1:F2} at ({2:F1}, {3:F1}, {4:F1}) from client {5}",
                type, loudness, position.x, position.y, position.z, sourceClientId));
            NoiseEmitted?.Invoke(e);
        }
    }
}
