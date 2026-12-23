using UnityEngine;

namespace WolfArena.App
{
    /// <summary>
    /// How long the last pictures (frames) kept the processor and the graphics chip, as Unity's FrameTimingManager tells it:
    /// some pictures later, and on some phones without the chip's part. One reader for a test build's plate (DebugOverlay),
    /// its watch over long pictures (SlowFrames) and the speed test (SpeedTest): the first of them to ask in a picture reads,
    /// the others get the same. Reading allocates nothing.
    /// </summary>
    public static class FrameTimes
    {
        /// <summary>A picture's ms: the whole (from its start to the next one's), the game's thread without its wait for the
        /// screen, that wait, the drawing thread's work, the graphics chip's (0: not known).</summary>
        public struct Parts
        {
            public double Total, Main, Wait, Draw, Gpu;

            /// <summary>The longer of the processor's two parts: they work side by side.</summary>
            public double Cpu => Main > Draw ? Main : Draw;
        }

        /// <summary>The most answers that can come in one picture.</summary>
        public const int MOST = 8;

        /// <summary>The engine's latest answers into `into`; how many there are. Tests put a phone's in.</summary>
        public delegate int Source(FrameTiming[] into);
        public static Source Latest = Ask;

        static readonly FrameTiming[] raw = new FrameTiming[MOST];
        static readonly Parts[] parts = new Parts[MOST];
        static ulong last;              // the start of the latest picture told
        static int readIn = -1;         // the picture (Time.frameCount) they were read in

        /// <summary>How many pictures' answers came in this picture (often one, none or several).</summary>
        public static int Count { get; private set; }

        /// <summary>The i-th of them, the oldest first.</summary>
        public static ref readonly Parts At(int i) => ref parts[i];

        static int Ask(FrameTiming[] into)
        {
            FrameTimingManager.CaptureFrameTimings();
            return (int)FrameTimingManager.GetLatestTimings((uint)into.Length, into);
        }

        /// <summary>The new answers of this picture (once a picture, whoever asks first).</summary>
        public static void Read()
        {
            if (readIn == Time.frameCount)
                return;
            readIn = Time.frameCount;
            Take();
        }

        /// <summary>What Latest has that was not told yet, in the order the pictures were made.</summary>
        public static void Take()
        {
            Count = 0;
            int n = Latest(raw);
            while (Count < MOST)
            {
                int first = -1;
                for (int i = 0; i < n; i++)
                {
                    if (raw[i].frameStartTimestamp > last && (first < 0 || raw[i].frameStartTimestamp < raw[first].frameStartTimestamp))
                        first = i;
                }
                if (first < 0)
                    return;
                last = raw[first].frameStartTimestamp;
                parts[Count++] = Of(raw[first]);
            }
        }

        /// <summary>
        /// A picture's parts from the engine's answer. The wait for the screen (Present) is not work. The engine's own panels
        /// read the game thread's time as one without that wait (and the Editor's has none in it); should a phone's have it
        /// inside, the two together are much longer than the picture itself: then it is taken off.
        /// </summary>
        public static Parts Of(in FrameTiming t)
        {
            double main = t.cpuMainThreadFrameTime, wait = t.cpuMainThreadPresentWaitTime;
            bool inside = t.cpuFrameTime > 0.0 && main >= wait && main + wait > 1.25 * t.cpuFrameTime;
            return new Parts
            {
                Total = t.cpuFrameTime,
                Main = inside ? main - wait : main,
                Wait = wait,
                Draw = t.cpuRenderThreadFrameTime,
                Gpu = t.gpuFrameTime,
            };
        }

        /// <summary>Tests only: nothing told yet, the engine's own answers.</summary>
        public static void ResetForTests()
        {
            Latest = Ask;
            last = 0;
            readIn = -1;
            Count = 0;
        }
    }
}
