// speed lane: what the size of the 3D picture can do about slow pictures, without an engine. Unity's own: the Godot game's
// governor goes by the length of the pictures alone (Tools/ported_from/world.txt has the reasons). PerfGovernor asks.

namespace WolfArena.Core.Rules
{
    /// <summary>What a picture (frame) costs the processor and the graphics chip, and what follows from it.</summary>
    public static class PictureBeat
    {
        /// <summary>The main thread's own work for a picture, in ms, out of what Unity's FrameTimingManager tells: the whole picture
        /// (`total`, from its start to the next one's; 0: not told), the main thread's time (`main`) and its wait for the screen
        /// (`wait`). Unity tells the main thread's time without that wait: on a phone the two add up to the whole. Should a phone
        /// count the wait inside, the two together are much longer than the picture itself: then it is taken off.</summary>
        public static double MainWork(double total, double main, double wait) =>
            total > 0.0 && main >= wait && main + wait > 1.25 * total ? main - wait : main;
    }
}
