using System;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Audio;

namespace PaperPushers.Tests
{
    /// <summary>P7.3: every synthesised sound is audible, short enough, and never clips.</summary>
    public class SfxTests
    {
        [Test]
        public void EverySoundIsAudibleShortAndClean()
        {
            foreach (SfxId id in Enum.GetValues(typeof(SfxId)))
            {
                float[] s = SfxSynth.Make(id);
                float seconds = s.Length / (float)SfxSynth.SampleRate;
                float peak = s.Max(Math.Abs);
                Assert.That(seconds, Is.InRange(0.05f, 3f), $"{id} length {seconds:F2} s");
                Assert.That(peak, Is.GreaterThan(0.1f), $"{id} is audible");
                Assert.That(peak, Is.LessThanOrEqualTo(1f), $"{id} doesn't clip");
                Assert.That(s.All(x => !float.IsNaN(x)), Is.True, $"{id} has no NaNs");
            }
        }

        [Test]
        public void FootstepsAreShortAndFanfareIsLong()
        {
            Assert.That(SfxSynth.Make(SfxId.Footstep).Length, Is.LessThan(SfxSynth.Make(SfxId.Fanfare).Length));
            Assert.That(SfxSynth.Make(SfxId.Footstep).Length / (float)SfxSynth.SampleRate, Is.LessThan(0.2f));
        }
    }
}
