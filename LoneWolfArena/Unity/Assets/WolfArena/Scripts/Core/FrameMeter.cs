using System;

namespace WolfArena.Core
{
    /// <summary>
    /// Frames per second and the mean frame time over a short window, from the frames' real durations
    /// (unscaled seconds). The numbers change once per window, so they can be read on a phone.
    /// </summary>
    public sealed class FrameMeter
    {
        readonly double window;
        double time;
        int frames;
        double worst;

        public FrameMeter(double windowSeconds = 0.5)
        {
            if (!(windowSeconds > 0.0))
                throw new ArgumentOutOfRangeException(nameof(windowSeconds), "the window must be longer than 0 s");
            window = windowSeconds;
        }

        /// <summary>Frames per second over the last complete window (0 until one is complete).</summary>
        public double Fps { get; private set; }

        /// <summary>The mean frame time over the last complete window, in milliseconds.</summary>
        public double FrameMs { get; private set; }

        /// <summary>The longest frame of the last complete window, in milliseconds.</summary>
        public double WorstMs { get; private set; }

        /// <summary>Adds one frame; true when a window just completed (the numbers changed).</summary>
        public bool Add(double frameSeconds)
        {
            if (double.IsNaN(frameSeconds) || frameSeconds < 0.0)
                return false;
            time += frameSeconds;
            frames++;
            if (frameSeconds > worst)
                worst = frameSeconds;
            if (time < window)
                return false;
            Fps = frames / time;
            FrameMs = time * 1000.0 / frames;
            WorstMs = worst * 1000.0;
            time = 0.0;
            frames = 0;
            worst = 0.0;
            return true;
        }
    }
}
