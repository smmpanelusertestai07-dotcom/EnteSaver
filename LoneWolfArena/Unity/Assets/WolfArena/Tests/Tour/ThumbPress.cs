// The qa lane (STEP 3): tests/thumb.gd's press, the plan make() and gesture() give (pin 0f78631): when FIRE is down
// ("fires": [down, up) pairs), the strokes ([start tick, on FIRE (else the look area), the per-tick moves]; a flick's
// moves are made when it starts: [start, true, [], size factor, ticks]), the pull against the climb ("comp"), the
// drag's size ("size", screen heights; a flick's once it starts), the press's ticks ("len") and, for a gesture,
// "plain". ToVariant() is the Dictionary thumb.gd plays (and aim_lab.gd fingerprints: var_to_str(press).hash()).
// Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests.
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    /// <summary>One stroke of a press: [start, onFire, moves] (a flick: [start, true, moves, factor, ticks]).</summary>
    public sealed class ThumbStroke
    {
        /// <summary>st[0]: the tick it starts on.</summary>
        public long Start;

        /// <summary>st[1]: a drag on FIRE (true) or on the look area.</summary>
        public bool OnFire;

        /// <summary>st[2]: the per-tick moves (screen heights, +y up), an Array[Vector2]; a flick's are made when it
        /// starts (empty until then: an untyped []).</summary>
        public List<GVec2> Moves = new List<GVec2>();

        /// <summary>A flick's stroke (st.size() > 4): sized when it starts.</summary>
        public bool Flick;

        /// <summary>st[3]: a flick's size factor (x the drag to the head's middle).</summary>
        public double Factor;

        /// <summary>st[4]: a flick's ticks.</summary>
        public long Ticks;

        /// <summary>The stroke's length in ticks: a flick's own ticks while it is not made yet (st[4] when st.size() > 4,
        /// as make()'s scope step reads it), else its moves.</summary>
        public long Length => Flick ? Ticks : Moves.Count;

        public List<object> ToVariant()
        {
            object moves = Flick && Moves.Count == 0 ? (object)new List<object>() : new List<GVec2>(Moves);
            var st = new List<object> { Start, OnFire, moves };
            if (Flick)
            {
                st.Add(Factor);
                st.Add(Ticks);
            }
            return st;
        }
    }

    public sealed class ThumbPress
    {
        public string Family = "";

        /// <summary>"fires": [down, up) pairs (ticks).</summary>
        public readonly List<long[]> Fires = new List<long[]>();

        public readonly List<ThumbStroke> Strokes = new List<ThumbStroke>();

        /// <summary>"comp": the pull against the climb (0: none).</summary>
        public double Comp;

        /// <summary>"size": screen heights the drag goes up (a flick's once it starts; 0: no drag).</summary>
        public double Size;

        /// <summary>"len": the press's ticks.</summary>
        public long Len;

        /// <summary>"plain": a gesture's (played exactly: no tremor, no tracking); make()'s presses have no such key.</summary>
        public bool Plain;

        /// <summary>The press as thumb.gd's Dictionary.</summary>
        public GDict ToVariant()
        {
            var fires = new List<object>();
            foreach (long[] f in Fires)
                fires.Add(new List<object> { f[0], f[1] });
            var strokes = new List<object>();
            foreach (ThumbStroke st in Strokes)
                strokes.Add(st.ToVariant());
            var d = new GDict
            {
                { "family", Family },
                { "fires", fires },
                { "strokes", strokes },
                { "comp", Comp },
                { "size", Size },
                { "len", Len },
            };
            if (Plain)
                d.Add("plain", true);
            return d;
        }

        /// <summary>var_to_str(press).</summary>
        public string Text() => GodotVariant.VarToStr(ToVariant());

        /// <summary>var_to_str(press).hash(): aim_lab.gd's fingerprint of the plan.</summary>
        public long Hash() => GStr.Hash(Text());
    }
}
