namespace PaperPushers.Voice
{
    /// <summary>How you hear someone (PLAN P5.2/P5.3).</summary>
    public enum VoiceRoute
    {
        /// <summary>3D from their head: quieter with distance, muffled through walls.</summary>
        Positional,
        /// <summary>On the PA: everyone hears them, full volume, no position.</summary>
        Broadcast,
        /// <summary>On a call with you: in your ear, full volume.</summary>
        Phone,
    }

    /// <summary>Proximity voice rules as pure functions (unit-tested).</summary>
    public static class VoiceRules
    {
        public const float MinDistance = 1f;
        public const float MaxDistance = 15f;
        public const float OpenCutoffHz = 22000f;
        public const float MuffledCutoffHz = 1000f;
        public const float MuffledGain = 0.55f;

        public static VoiceRoute Route(bool speakerOnPa, int speakerLine, int listenerLine)
        {
            if (speakerOnPa)
                return VoiceRoute.Broadcast;
            if (speakerLine != 0 && speakerLine == listenerLine)
                return VoiceRoute.Phone;
            return VoiceRoute.Positional;
        }

        /// <summary>Linear rolloff (matches the AudioSource's): full up to 1 m, silent from 15 m.</summary>
        public static float DistanceGain(float distance, float min = MinDistance, float max = MaxDistance)
        {
            if (distance <= min)
                return 1f;
            if (distance >= max)
                return 0f;
            return 1f - (distance - min) / (max - min);
        }

        /// <summary>What the listener actually gets (0–1), before their volume setting.</summary>
        public static float Gain(VoiceRoute route, float distance, bool wallBetween)
        {
            if (route != VoiceRoute.Positional)
                return 1f;
            return DistanceGain(distance) * (wallBetween ? MuffledGain : 1f);
        }
    }
}
