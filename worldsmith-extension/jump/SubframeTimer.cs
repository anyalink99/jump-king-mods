using System;

namespace WorldsmithExtension.JumpPreview
{
    internal static class SubframeTimer
    {
        // the native release step adds one more increment after the correction
        internal static float BeforeRelease(double seconds, float multiplier, double increment)
        {
            double maximum = Math.Max(1, Math.Ceiling(36 / (double)multiplier) - 1);
            int frames = (int)Math.Min(maximum, Math.Max(1, Math.Floor(seconds / .017 + .5)));
            return FromFrames(frames, multiplier, increment);
        }
        internal static float FromFrames(double frames, float multiplier, double increment)
        {
            float timer = (float)Math.Min(.6, (frames + 1.0) * multiplier / 60);
            return (float)Math.Max(0, timer - increment);
        }
    }
}
