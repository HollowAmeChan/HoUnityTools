using System;

namespace Hollow.HoUnityTools.Playback
{
    /// <summary>Absolute performance time. A revision marks a new take, an explicit seek or a loop.</summary>
    public readonly struct HoPlaybackTime
    {
        public double Seconds { get; }
        public uint Revision { get; }
        public bool Preparing => Seconds < 0;
        public double VisibleSeconds => Math.Max(0, Seconds);

        public HoPlaybackTime(double seconds, uint revision = 0)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || Math.Abs(seconds) > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            Seconds = seconds;
            Revision = revision;
        }

        // Input frame rate belongs to the recording, not to the animation or post tracks.
        public static double ToSeconds(long frame, int fpsNumerator, int fpsDenominator = 1)
        {
            if (fpsNumerator <= 0) throw new ArgumentOutOfRangeException(nameof(fpsNumerator));
            if (fpsDenominator <= 0) throw new ArgumentOutOfRangeException(nameof(fpsDenominator));
            return frame * (double)fpsDenominator / fpsNumerator;
        }
    }
}
