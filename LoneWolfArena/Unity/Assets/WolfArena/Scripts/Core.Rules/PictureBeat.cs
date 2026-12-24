// speed lane: what the size of the 3D picture can do about slow pictures, without an engine. Unity's own: the Godot game's
// governor goes by the length of the pictures alone (Tools/ported_from/world.txt has the reasons). PerfGovernor asks.
//
// Android shows a picture only at a whole refresh of the screen: at 60 Hz pictures come 60, 30 or 20 times a second, at 90 Hz
// 90, 45 or 30 times. A picture that is a little too dear for one refresh takes two, and one drawn 5 % smaller mostly takes two
// as well. So a size is worked out from the graphics chip's own time for the beat it is meant to reach, not felt for.
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>What a picture (frame) costs the processor and the graphics chip, and what follows from it. A size is a share of
    /// the graphics level's own size, along each side; a beat is a number of refreshes of the screen; times are in ms.</summary>
    public static class PictureBeat
    {
        /// <summary>A plan's sizes are this far apart.</summary>
        public const double STEP = 0.05;

        /// <summary>How much of a beat the graphics chip and the processor may fill, or some of the pictures come a refresh late.</summary>
        public const double CHIP_ROOM = 0.90, MAIN_ROOM = 0.96;

        /// <summary>... and the chip where a picture is to become bigger or faster again: some to spare, or it is taken back soon ...</summary>
        public const double CHIP_ROOM_TO_RISE = 0.80;

        /// <summary>... and where the pictures come at a beat already that a smaller size was made for: it is not given up for a scene
        /// that costs a little more.</summary>
        public const double CHIP_ROOM_TO_STAY = 0.97;

        const double A_BIT = 1e-6;

        /// <summary>The main thread's own work for a picture, in ms, out of what Unity's FrameTimingManager tells: the whole picture
        /// (`total`, from its start to the next one's; 0: not told), the main thread's time (`main`) and its wait for the screen
        /// (`wait`). Unity tells the main thread's time without that wait: on a phone the two add up to the whole. Should a phone
        /// count the wait inside, the two together are much longer than the picture itself: then it is taken off.</summary>
        public static double MainWork(double total, double main, double wait) =>
            total > 0.0 && main >= wait && main + wait > 1.25 * total ? main - wait : main;

        /// <summary>The part of a picture's price for the graphics chip that stays however small the 3D picture is: the interface over
        /// it, the last step at the screen's size, the shadow's own picture. The simpler a level, the larger the part. (An
        /// estimate: one that is off by a fifth ends at the same beat, with one change more at the most.)</summary>
        public static double Stays(int level) => level <= 0 ? 0.6 : level == 1 ? 0.5 : level == 2 ? 0.4 : 0.3;

        /// <summary>What the chip will need at `size`, when it needs `ms` at the size `at`.</summary>
        public static double ChipAt(double ms, double at, double size, double stays) =>
            ms * (stays + (1.0 - stays) * size * size) / (stays + (1.0 - stays) * at * at);

        /// <summary>The refreshes a picture takes whose work is `ms`, when it may fill `room` of them.</summary>
        public static int Beats(double ms, double tick, double room) => Math.Max(1, (int)Math.Ceiling(ms / (tick * room) - A_BIT));

        /// <summary>The refreshes a picture may take at the frame rate asked for (`target` ms a picture): 60 on a screen of 90 Hz are
        /// two, 45 a second.</summary>
        public static int Asked(double target, double tick) => Math.Max(1, (int)Math.Ceiling(target / tick - 0.1));

        /// <summary>The refreshes that pictures of `average` ms take, up to a twentieth of them late.</summary>
        public static int Shown(double average, double tick) => Math.Max(1, (int)Math.Ceiling(average / (tick * LATE) - A_BIT));

        /// <summary>Pictures whose average is over this many times their beat come late.</summary>
        public const double LATE = 1.05;

        /// <summary>The fastest beat that the phone can hold at all, and the biggest size at which it does. The screen refreshes every
        /// `tick` ms, `target` ms a picture are asked for, the processor needs `main` ms for one, and the chip `chip` ms at the
        /// size `at`; no size is under `least`, no beat under `fastest` (one that was tried and did not come); `held` is the beat the
        /// picture is small for already (0: none). Where even the least size does not reach a beat, the picture keeps what the
        /// next one allows: small for nothing is only blurred.</summary>
        public static (int beats, double size) Plan(double tick, double target, double main, double chip, double at, double least,
            double stays, int fastest = 1, int held = 0)
        {
            double smallest = ChipAt(chip, at, least, stays);
            int byChip = Beats(smallest, tick, CHIP_ROOM);
            if (held > 0 && byChip > held && smallest <= held * tick * CHIP_ROOM_TO_STAY)
                byChip = held;
            int beats = Math.Max(Math.Max(Asked(target, tick), fastest), Math.Max(Beats(main, tick, MAIN_ROOM), byChip));
            return (beats, Biggest(chip, at, least, stays, beats * tick * CHIP_ROOM));
        }

        /// <summary>The biggest of the sizes 1.00, 0.95, ... that costs the chip no more than `limit` ms; `least` if none does.</summary>
        public static double Biggest(double chip, double at, double least, double stays, double limit)
        {
            for (int down = 0; ; down++)
            {
                double size = 1.0 - down * STEP;
                if (size <= least + 0.001)
                    return least;
                if (ChipAt(chip, at, size, stays) <= limit + A_BIT)
                    return size;
            }
        }
    }
}
