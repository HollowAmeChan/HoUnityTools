namespace Hollow.HoUnityTools.Playback
{
    /// <summary>A director may override an underlying camera track without affecting the performance clock.</summary>
    public enum HoShotTransition { Automatic, Continuous, Cut }

    public struct HoShotHistory
    {
        public bool HasSample { get; private set; }
        public HoPlaybackTime Previous { get; private set; }

        /// <summary>Only a discontinuity invalidates history. Repeating a time or crossing zero in preroll does not.</summary>
        public bool Advance(HoPlaybackTime time, HoShotTransition shot, bool crossedCameraCut)
        {
            bool reset = !HasSample || time.Revision != Previous.Revision || time.Seconds < Previous.Seconds ||
                         shot == HoShotTransition.Cut ||
                         (shot == HoShotTransition.Automatic && crossedCameraCut && time.Seconds > Previous.Seconds);
            Previous = time;
            HasSample = true;
            return reset;
        }
    }
}
