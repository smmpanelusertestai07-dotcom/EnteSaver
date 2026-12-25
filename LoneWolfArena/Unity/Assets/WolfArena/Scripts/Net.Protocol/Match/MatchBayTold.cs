// Assets/WolfArena/Scripts/Net.Protocol/Match/MatchBayTold.cs, assembly WolfArena.Net.Protocol (engine-free).
// WHAT THE ROOM TOLD THIS PHONE OF A MATCH ON THE BIG MAP (BAY 0x8a and THINGS 0x8b; the server's core/bay/told.js), kept
// ready for the screen: how many are still in, the own place and kills, the places the water takes in their order as far as
// it was told, every slot's place at the end, and the things that lie near. MatchView gives it each message. A phone that comes
// back is told everything again, so a WELCOME clears it. Nothing here is decided by the phone, and nothing is allocated after
// the constructor.
using System;

namespace WolfArena.Net.Protocol.Match
{
    public sealed class MatchBayTold
    {
        /// The most things one match holds (THINGS_MAX of the server's core/bay/loot.js); a number from there on is none.
        public const int MaxThings = 640;

        /// A gun lying this near can be asked for (TAKE 0x08), and so much higher or lower (LIST and HIGH of loot.js).
        public const float TakeReach = 2.2f, TakeHeight = 1.4f;

        readonly MatchThing[] things = new MatchThing[MaxThings];
        readonly short[] placeOf = new short[MaxThings];            // by number: where it is in things, plus 1; 0: not there
        readonly byte[] order = new byte[MatchProtocol.BayFields];
        readonly byte[] places = new byte[MatchProtocol.MaxItems];
        int orderCount, placeCount;

        /// True once a BAY came: a match on the big map.
        public bool Told { get; private set; }

        /// How many are still in; the own place, counted from the end (0: still in); how many this phone's fighter put out.
        public int Alive { get; private set; }
        public int Place { get; private set; }
        public int Kills { get; private set; }

        /// The gun in the second hand (MatchProtocol.None: none; its rounds are in YOUR STATE: SideMag, SideReserve), and what
        /// the fighter wears: 0 nothing, 1 or 2 the level.
        public byte Side { get; private set; } = MatchProtocol.None;
        public int Vest { get; private set; }
        public int Helmet { get; private set; }

        /// The places (0 .. 8) that are under water or told to go, in their order.
        public ReadOnlySpan<byte> Order => new ReadOnlySpan<byte>(order, 0, orderCount);

        /// Every slot's place, once the match is over (empty before).
        public ReadOnlySpan<byte> Places => new ReadOnlySpan<byte>(places, 0, placeCount);

        /// The things near: Thing(0 .. ThingCount - 1), in no order.
        public int ThingCount { get; private set; }

        /// One up with every message taken: a list on the screen is drawn again only when this has changed.
        public int Changes { get; private set; }

        public ref readonly MatchThing Thing(int i)
        {
            if ((uint)i >= (uint)ThingCount) throw new ArgumentOutOfRangeException(nameof(i));
            return ref things[i];
        }

        public bool Has(int id) => (uint)id < MaxThings && placeOf[id] != 0;

        /// The gun nearest to the fighter's feet (metres) that it may ask for; -1 when none lies there.
        public int NearestGun(float x, float y, float z)
        {
            int best = -1;
            float least = TakeReach * TakeReach;
            for (int i = 0; i < ThingCount; i++)
            {
                ref readonly MatchThing t = ref things[i];
                if (t.Kind != (byte)MatchThingKind.Gun) continue;
                float dx = t.X / 64f - x, dy = t.Y / 64f - y, dz = t.Z / 64f - z, d = dx * dx + dz * dz;
                if (d >= least || dy <= -TakeHeight || dy >= TakeHeight) continue;
                least = d;
                best = t.Id;
            }
            return best;
        }

        public void OnBay(MatchBay m)
        {
            Told = true;
            Alive = m.Alive;
            Place = m.Place;
            Kills = m.Kills;
            Side = m.Side;
            Vest = m.Vest;
            Helmet = m.Helmet;
            orderCount = m.OrderCount;
            Array.Copy(m.Order, order, orderCount);
            placeCount = m.PlaceCount;
            Array.Copy(m.Places, places, placeCount);
            Changes++;
        }

        public void OnThings(MatchThings m)
        {
            for (int i = 0; i < m.GoneCount; i++) Remove(m.Gone[i]);
            for (int i = 0; i < m.HereCount; i++)
            {
                ref readonly MatchThing t = ref m.Here[i];
                if (t.Id >= MaxThings) continue;
                if (placeOf[t.Id] == 0) placeOf[t.Id] = (short)++ThingCount;
                things[placeOf[t.Id] - 1] = t;
            }
            Changes++;
        }

        void Remove(int id)
        {
            if (!Has(id)) return;
            int at = placeOf[id] - 1, last = --ThingCount;
            placeOf[id] = 0;
            if (at == last) return;
            things[at] = things[last];
            placeOf[things[at].Id] = (short)(at + 1);
        }

        /// Nothing told: a new match, or a WELCOME (the room then tells everything again).
        public void Clear()
        {
            Told = false;
            Alive = Place = Kills = Vest = Helmet = orderCount = placeCount = 0;
            Side = MatchProtocol.None;
            for (int i = 0; i < ThingCount; i++) placeOf[things[i].Id] = 0;
            ThingCount = 0;
            Changes++;
        }
    }
}
