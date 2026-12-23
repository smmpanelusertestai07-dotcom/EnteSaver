// last-parts lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineFragTurnTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// The turn of a frag in an online match (OnlineFragSounds.Turn; grenade.gd _ready: angular_velocity, each axis
// randf_range(-8, 8)), on a MatchSession whose client hears the room's word from the test (a SNAPSHOT a frame, the frag's
// flight as the room flies it):
// - in the air it turns about its throw's own spin, from upright, as a Godot body does (its angular damping);
// - from its first touch of the floor it rolls with the way it is drawn going (0.07 m of it a radian) and keeps only the
//   spin about the upright, so it rolls no more where it lies;
// - every throw has a spin of its own, the next frag under the same id too;
// - a frame allocating nothing.
// Nothing here leaves the machine (no socket: the room's word is the test's).
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineFragTurnTests
    {
        const double TickMs = 1000.0 / MatchProtocol.TickHz;
        const float Dt = 1f / 30f;              // a frame a snapshot
        const float Radius = 0.07f;             // grenade.gd: the ball's
        const double Spin = 8.0;                // grenade.gd: randf_range(-8, 8)
        const float Damp = 1f - 0.1f * Dt;      // the world's angular damping (0.1 a second)

        double now;
        uint snapTick;
        MatchSession session;
        OnlineFragSounds sounds;
        OnlineArenaViewTests.HeardAudio audio;
        readonly MatchSnapshot snap = new MatchSnapshot();

        // the frag's flight, as the room flies it
        double y, z, vy, vz;

        [SetUp]
        public void ASessionThatHearsTheTest()
        {
            Services.Reset();
            audio = new OnlineArenaViewTests.HeardAudio();
            Services.Register<IAudio>(audio);
            now = 0;
            snapTick = 0;
            sounds = new OnlineFragSounds();
            session = new GameObject("Online frags (test)").AddComponent<MatchSession>();
            session.Clock = () => now;
            Assert.That(session.Begin(new LoopbackNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));     // (a client, no socket)
            session.enabled = false;
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Duo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 8,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100,
                Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(View.OnWelcome(in w, now), Is.True);
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null)
                Object.DestroyImmediate(session.gameObject);
            Services.Reset();
        }

        MatchView View => session.Client.View;

        void Throw(double height, double up, double ahead)
        {
            y = height;
            z = 0;
            vy = up;
            vz = ahead;
        }

        // one snapshot with the frag `id` where its flight has it (-1: no frag), then a phone's frame: drawn, heard, turned
        void Frame(int id)
        {
            snapTick += 2;
            now += 2 * TickMs;
            snap.Clear();
            snap.Tick = snapTick;
            snap.Phase = (byte)MatchPhase.Fight;
            snap.Me = new MatchMe { Flags = MeFlags.Alive | MeFlags.OnFloor, Hp = MatchQuant.Hp10(200), Partner = MatchProtocol.None };
            snap.FragCount = id >= 0 ? 1 : 0;
            if (id >= 0)
                snap.Frags[0] = new MatchFrag { Id = (byte)id, X = MatchQuant.Pos16(1), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) };
            Assert.That(View.OnSnapshot(snap, now), Is.True);
            View.Advance(now);
            session.Draw();
            sounds.Step(View.Others);
            sounds.Turn(View.Others, session, Dt);
            for (int k = 0; k < 2; k++)         // (the room's two ticks to the next snapshot)
            {
                vy -= 9.8 / MatchProtocol.TickHz;
                y += vy / MatchProtocol.TickHz;
                z += vz / MatchProtocol.TickHz;
                if (y < Radius)
                {
                    y = Radius;
                    vy *= -0.35;
                    vz *= 0.6;
                }
            }
        }

        bool Drawn(int id) => session.FragOf(id) != null && session.FragOf(id).gameObject.activeSelf;

        /// The spin a throw takes from the game's random numbers after `seed`.
        static Vector3 SpinAfter(ulong seed)
        {
            Pcg32.Global.Seed = seed;
            var spin = new Vector3((float)Pcg32.Global.RandfRange(-Spin, Spin), (float)Pcg32.Global.RandfRange(-Spin, Spin),
                (float)Pcg32.Global.RandfRange(-Spin, Spin));
            Pcg32.Global.Seed = seed;
            return spin;
        }

        static Quaternion Turned(Vector3 radians, Quaternion from) =>
            Quaternion.AngleAxis(radians.magnitude * Mathf.Rad2Deg, radians) * from;

        [Test]
        public void InTheAirItTurnsAboutItsThrowsSpin_FromUpright()
        {
            Vector3 spin = SpinAfter(20261223);
            Assert.That(spin.magnitude, Is.GreaterThan(3f), "(a spin to see)");
            Throw(1.5, 4, -12);
            Quaternion want = Quaternion.identity;
            int frames = 0;
            for (int i = 0; i < 25; i++)        // (it touches the floor after 33 snapshots)
            {
                Frame(7);
                if (!Drawn(7))
                    continue;
                spin *= Damp;
                want = Turned(spin * Dt, want);
                frames++;
                Assert.That(Quaternion.Angle(session.FragOf(7).rotation, want), Is.LessThan(0.1f), "frame " + frames);
            }
            Assert.That(frames, Is.GreaterThan(15));
            Assert.That(audio.Calls, Is.Empty, "(still in the air)");
        }

        [Test]
        public void FromItsFirstTouchItRollsWithItsWay_AndNoMoreWhereItLies()
        {
            Vector3 spin = SpinAfter(4);
            Throw(1.5, 4, -12);
            while (audio.Calls.Count == 0)
            {
                Frame(7);
                Assert.That(snapTick, Is.LessThan(200), "(it lands)");
                if (Drawn(7))
                    spin *= Damp;
            }
            Transform frag = session.FragOf(7);
            Vector3 at = frag.position;
            Quaternion was = frag.rotation;
            float rolled = 0f, still = 0f;
            for (int i = 0; i < 80; i++)
            {
                Frame(7);
                spin *= Damp;
                float way = frag.position.z - at.z;             // (thrown along Godot's -Z: Unity's +Z, its top goes with it)
                Quaternion want = Turned(new Vector3(way / Radius, spin.y * Dt, 0f), was);
                Assert.That(Quaternion.Angle(frag.rotation, want), Is.LessThan(0.2f), "frame " + i + ": " + way + " m on");
                rolled += way / Radius;
                if (way < 1e-4f)
                {
                    still += Dt;
                    Assert.That((frag.rotation * Vector3.up).y, Is.EqualTo((was * Vector3.up).y).Within(1e-3f), "it lies as it is");
                }
                at = frag.position;
                was = frag.rotation;
            }
            Assert.That(rolled, Is.GreaterThan(6.3f), "round and round");
            Assert.That(still, Is.GreaterThan(0.5f), "(and it stopped)");
        }

        [Test]
        public void EveryThrowHasItsOwnSpin_TheNextUnderTheSameIdToo()
        {
            var turns = new Quaternion[3];
            for (int n = 0; n < 3; n++)
            {
                int id = n == 1 ? 8 : 7;                        // (the room counts its ids round)
                Vector3 spin = SpinAfter(99 + (ulong)n);
                Quaternion want = Quaternion.identity;
                Throw(1.5, 4, -12);
                for (int i = 0; i < 12; i++)
                {
                    Frame(id);
                    if (!Drawn(id))
                        continue;
                    spin *= Damp;
                    want = Turned(spin * Dt, want);
                }
                turns[n] = session.FragOf(id).rotation;
                Assert.That(Quaternion.Angle(turns[n], Quaternion.identity), Is.GreaterThan(5f), "throw " + n + " turns");
                Assert.That(Quaternion.Angle(turns[n], want), Is.LessThan(0.1f), "about its own spin, from upright");
                for (int i = 0; i < 12; i++)
                    Frame(-1);
                Assert.That(Drawn(id), Is.False, "(gone)");
            }
            Assert.That(Quaternion.Angle(turns[0], turns[1]), Is.GreaterThan(5f));
            Assert.That(Quaternion.Angle(turns[0], turns[2]), Is.GreaterThan(5f));
            Assert.That(Quaternion.Angle(turns[1], turns[2]), Is.GreaterThan(5f));
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            Throw(1.5, 4, -12);
            for (int i = 0; i < 20; i++)
                Frame(7);
            Assert.That(() => sounds.Turn(View.Others, session, Dt), Is.Not.AllocatingGCMemory(), "in the air");
            for (int i = 0; i < 40; i++)
                Frame(7);
            Assert.That(audio.Calls.Count, Is.EqualTo(1), "(it landed)");
            Assert.That(() => sounds.Turn(View.Others, session, Dt), Is.Not.AllocatingGCMemory(), "on the floor");
        }
    }
}
