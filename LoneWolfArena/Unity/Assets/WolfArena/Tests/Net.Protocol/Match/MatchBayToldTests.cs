// The big map's part of the view: BAY and THINGS as the room's own bytes (Goldens/Match/protocol_v1.json) and as made here.
using System;
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [TestFixture]
    public sealed class MatchBayToldTests
    {
        static MatchThing Thing(int id, MatchThingKind kind, float x, float y, float z, byte count = 1) => new MatchThing {
            Id = (ushort)id, Kind = (byte)kind, Gun = kind == MatchThingKind.Gun ? (byte)1 : (byte)255, Count = count,
            X = (short)(x * 64), Y = (short)(y * 64), Z = (short)(z * 64),
        };

        static MatchRoomMessage Here(params MatchThing[] list)
        {
            var m = new MatchRoomMessage { Type = RoomMsg.Things };
            foreach (MatchThing t in list) m.Things.Here[m.Things.HereCount++] = t;
            return m;
        }

        static MatchRoomMessage Gone(params int[] ids)
        {
            var m = new MatchRoomMessage { Type = RoomMsg.Things };
            foreach (int id in ids) m.Things.Gone[m.Things.GoneCount++] = (ushort)id;
            return m;
        }

        [Test]
        public void WhatTheRoomWritesIsWhatTheViewHolds()
        {
            var view = new MatchView();
            var m = new MatchRoomMessage();
            int n = 0;
            foreach (MatchVector v in MatchVectors.Messages)
            {
                if (v.Name != "bay" && v.Name != "bay_over" && v.Name != "things") continue;
                Assert.That(MatchCodec.DecodeRoom(v.Bytes, m), Is.EqualTo(MatchDecodeError.None), v.Name);
                Assert.That(view.OnMessage(m, 0), Is.True, v.Name);
                n++;
                if (v.Name != "bay") continue;
                Assert.That(view.Bay.Told, Is.True);
                Assert.That((view.Bay.Alive, view.Bay.Place, view.Bay.Kills), Is.EqualTo((17, 0, 2)));
                Assert.That((view.Bay.Side, view.Bay.Vest, view.Bay.Helmet), Is.EqualTo(((byte)6, 1, 2)));
                Assert.That(view.Bay.Order.ToArray(), Is.EqualTo(new byte[] { 3, 8, 5 }));
                Assert.That(view.Bay.Places.Length, Is.EqualTo(0));
            }
            Assert.That(n, Is.EqualTo(3));
            Assert.That(view.Bay.Places.ToArray(), Is.EqualTo(new byte[] { 3, 1, 0, 2 }));
            Assert.That((view.Bay.Side, view.Bay.Vest, view.Bay.Helmet), Is.EqualTo((MatchProtocol.None, 0, 0)));
            Assert.That(view.Bay.ThingCount, Is.EqualTo(2));
            Assert.That(view.Bay.Has(7) && view.Bay.Has(300), Is.True);
        }

        [Test]
        public void ThingsComeChangeAndGoAndANewWelcomeForgetsThem()
        {
            var view = new MatchView();
            view.OnMessage(Here(Thing(5, MatchThingKind.Medkit, 1, 0, 1, 3), Thing(9, MatchThingKind.Gun, 2, 0, 2), Thing(639, MatchThingKind.Wall, 3, 0, 3)), 0);
            view.OnMessage(Here(Thing(5, MatchThingKind.Medkit, 1, 0, 1, 2)), 0);
            Assert.That(view.Bay.ThingCount, Is.EqualTo(3));
            view.OnMessage(Gone(9, 9, 77), 0);
            Assert.That(view.Bay.ThingCount, Is.EqualTo(2));
            Assert.That((view.Bay.Has(5), view.Bay.Has(9), view.Bay.Has(639), view.Bay.Has(77), view.Bay.Has(-1), view.Bay.Has(640)), Is.EqualTo((true, false, true, false, false, false)));
            for (int i = 0; i < view.Bay.ThingCount; i++)
                if (view.Bay.Thing(i).Id == 5) Assert.That(view.Bay.Thing(i).Count, Is.EqualTo(2));
            Assert.Catch<ArgumentOutOfRangeException>(() => view.Bay.Thing(2));
            int before = view.Bay.Changes;
            view.OnMessage(Here(Thing(9, MatchThingKind.Gun, 2, 0, 2), new MatchThing { Id = 640 }), 0);
            Assert.That(view.Bay.ThingCount, Is.EqualTo(3), "a number that is none is not kept");
            Assert.That(view.Bay.Changes, Is.GreaterThan(before));
            var w = new MatchRoomMessage();
            Assert.That(MatchCodec.DecodeRoom(MatchVectors.Message("welcome").Bytes, w), Is.EqualTo(MatchDecodeError.None));
            Assert.That(view.OnMessage(w, 0), Is.True);
            Assert.That((view.Bay.ThingCount, view.Bay.Told, view.Bay.Has(5)), Is.EqualTo((0, false, false)));
        }

        [Test]
        public void TheGunToAskForIsTheNearestOneInReach()
        {
            var view = new MatchView();
            view.OnMessage(Here(Thing(1, MatchThingKind.Gun, 10, 4, 0), Thing(2, MatchThingKind.Gun, 11.5f, 4, 0), Thing(3, MatchThingKind.Medkit, 10.2f, 4, 0), Thing(4, MatchThingKind.Gun, 10.3f, 7, 0)), 0);
            Assert.That(view.Bay.NearestGun(10.4f, 4, 0), Is.EqualTo(1));
            Assert.That(view.Bay.NearestGun(11.2f, 4, 0), Is.EqualTo(2));
            Assert.That(view.Bay.NearestGun(10.3f, 6.9f, 0), Is.EqualTo(4), "the one upstairs");
            Assert.That(view.Bay.NearestGun(14, 4, 0), Is.EqualTo(-1));
        }
    }
}
