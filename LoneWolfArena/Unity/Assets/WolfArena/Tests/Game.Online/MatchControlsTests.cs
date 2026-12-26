// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/MatchControlsTests.cs, assembly
// WolfArena.Game.Online.Tests (PlayMode). MatchControls, the HUD's controls in an online match, on a session with no room
// (MatchSession's Step and Draw do nothing without one, so a press reaches only the controls' Pressed), with YOUR STATE
// as each case gives it (StateOverride) and a new install's settings (no GameState: hold_fire_scope and wall_quick on,
// run mode MIXED, the sensitivities' defaults). Each case is player.gd's input rule as the room hears it: the stick and
// the controls' switch, FIRE's hold and tap, the empty magazine's click, the sniper's hold to scope and the bolt action,
// the sight's refusals, the stance and the hand asked until the room took them, the pick's fists, a grenade held on FIRE
// and thrown on its release, QUICK WALL, the heal's start and stop, a knock and the end, the kept share of the kick, the
// look and the free look, the revive let go by FIRE, the kit, the reload and heal rings, current_spread, the state before
// YOUR STATE, the online aim assist (the red crosshair, the friction, the first shot's wait, the drag headshot's ASSIST
// once per flick; the training ground's player beside it turns the same) and the HUD's per-frame calls allocating nothing.
// A new round's reset needs a room: not here.
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Match;
using AimHelp = WolfArena.Core.Rules.Combat.AimHelp;
using Feel = WolfArena.Core.Rules.Combat.Feel;
using Is = UnityEngine.TestTools.Constraints.Is;
using LookTurn = WolfArena.Core.Rules.Combat.LookTurn;
using Weapons = WolfArena.Core.Rules.Combat.Weapons;

namespace WolfArena.Game.Online.Tests
{
    public class MatchControlsTests
    {
        const double Deg = System.Math.PI / 180.0;
        const float Frame = 1f / 60f;
        const float ViewHeight = 1080f;

        MatchSession session;
        MatchControls controls;
        HeardSounds audio;
        readonly List<ushort> presses = new List<ushort>();

        readonly OtherColliders others = new OtherColliders();

        [SetUp]
        public void TheControlsOnASessionWithNoRoom()
        {
            Services.Reset();      // no GameState: a new install's settings
            others.PutAside();
            audio = new HeardSounds();
            Services.Register<IAudio>(audio);
            var go = new GameObject("Match controls (test)");
            session = go.AddComponent<MatchSession>();
            session.enabled = false;
            controls = go.AddComponent<MatchControls>();
            controls.Session = session;
            presses.Clear();
            controls.Pressed += presses.Add;
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null) Object.DestroyImmediate(session.gameObject);
            others.PutBack();
            Services.Reset();
            Feel.All(false);
        }

        // YOUR STATE of a fighter up on the floor: kit gun `gun` (a weapon index), `hand` in hand, `stance`, full HP, the
        // M4A1's magazine and reserve, the sidearm's, nobody to revive, no shot for long
        static MatchSelf Up(byte gun = 0, MatchKit hand = MatchKit.Gun, MatchStance stance = MatchStance.Stand) => new MatchSelf
        {
            Flags = MeFlags.Alive | MeFlags.OnFloor,
            Hp = 200.0,
            Gun = gun,
            Hand = hand,
            Stance = stance,
            GunMag = 30,
            GunReserve = 120,
            SideMag = 17,
            SideReserve = 34,
            Partner = MatchProtocol.None,
            SinceShotS = double.NaN,
        };

        // the room says `me`; a frame goes by (the hand and the stance follow YOUR STATE when no ask waits)
        void Have(MatchSelf me)
        {
            controls.StateOverride = me;
            controls.Step(Frame);
        }

        bool Held(ushort button) => (session.Wish.Held & button) != 0;

        // ------------------------------------------------------------------ the stick and the switch

        [Test]
        public void TheStickGoesIntoTheWishOnlyWhileTheControlsAreOn()
        {
            Have(Up());
            Assert.That(controls.On, Is.True);
            controls.MoveDir = new Vector2(0.5f, -1f);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.5).Within(1e-9));
            Assert.That(session.Wish.MoveY, Is.EqualTo(-1.0).Within(1e-9));
            Assert.That(controls.MoveDir.x, Is.EqualTo(0.5f).Within(1e-6));

            controls.Deaf = true;               // the pause menu is open
            Assert.That(controls.On, Is.False);
            controls.MoveDir = Vector2.one;
            controls.SetSprint(true);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.5).Within(1e-9), "deaf: nothing taken");
            Assert.That(controls.Sprinting, Is.False);
            controls.Deaf = false;

            var hand = session.gameObject.AddComponent<OnlineControls>();
            hand.enabled = false;               // the tests' hand on Wish: the switch is off
            controls.Switch = hand;
            Assert.That(controls.On, Is.False);
            controls.MoveDir = Vector2.one;
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.5).Within(1e-9), "switched off: nothing taken");
            controls.Switch = null;
            Assert.That(controls.On, Is.True);

            controls.Session = null;
            Assert.That(controls.On, Is.False, "no match");
            Assert.That(controls.MoveDir, Is.EqualTo(Vector2.zero));
        }

        // ------------------------------------------------------------------ FIRE

        [Test]
        public void FireHeldIsTheFireBitAndANewPressAlsoATap()
        {
            Have(Up());                         // the M4A1 in hand, 30 in the magazine
            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.True);
            controls.SetFiring(true);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "a quick tap still fires");
            Assert.That(Held(MatchButtons.Fire), Is.True);
            Assert.That(controls.Firing, Is.True);
            Assert.That(controls.Sprinting, Is.False, "firing ends the sprint");
            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.False, "and there is none while firing");

            controls.SetFiring(true);
            controls.Step(Frame);
            Assert.That(presses.Count, Is.EqualTo(1), "held: no new tap");
            Assert.That(Held(MatchButtons.Fire), Is.True);

            controls.SetFiring(false);
            Assert.That(Held(MatchButtons.Fire), Is.False);
            Assert.That(controls.Firing, Is.False);
            Assert.That(presses.Count, Is.EqualTo(1), "a gun's release fires nothing");
            Assert.That(audio.Calls, Is.Empty, "a full magazine: no click");
        }

        [Test]
        public void AnEmptyMagazineClicksAndAKnockedOrOutFighterFiresNothing()
        {
            MatchSelf me = Up();
            me.GunMag = 0;
            Have(me);
            controls.SetFiring(true);
            Assert.That(audio.Calls, Is.EqualTo(new[] { "Play dry_click -6" }));
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "the room reloads: the press goes all the same");
            controls.SetFiring(false);

            Have(Up(hand: MatchKit.Fists));
            controls.SetFiring(true);
            controls.SetFiring(false);
            Assert.That(audio.Calls.Count, Is.EqualTo(1), "the fists never click");
            Assert.That(presses.Count, Is.EqualTo(2));

            presses.Clear();
            me = Up();
            me.Flags |= MeFlags.Knocked;
            Have(me);
            controls.SetFiring(true);
            Assert.That(controls.Firing, Is.False, "knocked");
            Assert.That(Held(MatchButtons.Fire), Is.False);
            controls.SetFiring(false);

            me.Flags = MeFlags.OnFloor;         // out
            Have(me);
            controls.SetFiring(true);
            Assert.That(controls.Firing, Is.False, "out");
            Assert.That(presses, Is.Empty);
        }

        [Test]
        public void TheSnipersHoldRaisesTheScopeAndItsReleaseFires()
        {
            Have(Up(gun: 5));                   // the FALCON SR; hold_fire_scope is on at a new install
            controls.SetFiring(true);
            Assert.That(presses, Is.Empty, "the press raises the scope");
            Assert.That(controls.Ads, Is.True);
            Assert.That(controls.IsScoped(), Is.True);
            Assert.That(Held(MatchButtons.Ads), Is.True);
            Assert.That(Held(MatchButtons.Fire), Is.False);

            controls.SetFiring(false);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "the release fires once");
            Assert.That(Held(MatchButtons.Ads), Is.True, "the sight stays up until the tap went");
            controls.Step(Frame);               // no room: no tap waits
            Assert.That(controls.Ads, Is.True, "a moment more: the shot's end is seen in the lens");
            Assert.That(Held(MatchButtons.Ads), Is.True);
            Pass(0.71);
            Assert.That(controls.Ads, Is.False, "then the scope comes down");
            Assert.That(Held(MatchButtons.Ads), Is.False);
            Pass(2.0);
            Assert.That(controls.Ads, Is.False, "FIRE had opened it: it stays down");

            presses.Clear();
            controls.SetFiring(true);
            controls.CancelInput();
            Assert.That(controls.Ads, Is.False, "cancel_input: a held scope closes");
            Assert.That(Held(MatchButtons.Ads), Is.False);
            controls.SetFiring(false);
            Assert.That(presses, Is.Empty, "and its release fires nothing");

            controls.ToggleAds();
            Assert.That(controls.Ads, Is.True);
            controls.OwnShot(5, 1.0);
            Assert.That(controls.Ads, Is.True, "a moment more");
            Pass(0.71);
            Assert.That(controls.Ads, Is.False, "the bolt action: the scope comes down");
            Assert.That(Held(MatchButtons.Ads), Is.False);
            Pass(0.75);
            Assert.That(controls.Ads, Is.False);
            Pass(0.08);
            Assert.That(controls.Ads, Is.True, "SCOPE had opened it: it goes up again as the gun gets ready");
            Assert.That(Held(MatchButtons.Ads), Is.True);
        }

        void Pass(double seconds)
        {
            for (int i = 0; i < (int)(seconds / Frame) + 1; i++)
                controls.Step(Frame);
        }

        /// Whatever the thumb begins while the scope stays up after a shot takes it down at once; begun before it goes up again, it does not.
        [TestCase("scope")]
        [TestCase("run")]
        [TestCase("jump")]
        [TestCase("weapon")]
        [TestCase("reload")]
        [TestCase("item")]
        [TestCase("knock")]
        [TestCase("out")]
        public void WhatTheThumbBeginsEndsTheScopesStay(string what)
        {
            void Begin()
            {
                switch (what)
                {
                    case "scope": controls.ToggleAds(); break;
                    case "run": controls.SetSprint(true); break;
                    case "jump": controls.DoJump(); break;
                    case "weapon": controls.SelectWeapon(OnlineGuns.SIDE); break;
                    case "reload": controls.DoReload(); break;
                    case "item": controls.UseGrenade(); break;
                    case "knock":
                    case "out":
                        MatchSelf me = Up(gun: 5);
                        me.Flags = (byte)(what == "knock" ? me.Flags | MeFlags.Knocked : me.Flags & ~MeFlags.Alive);
                        Have(me);
                        break;
                }
            }

            foreach (double after in new[] { 0.1, 0.9 })
            {
                MatchSelf up = Up(gun: 5);
                up.Frags = 2;
                Have(up);
                controls.SetSprint(false);
                if (controls.Current != OnlineGuns.GUN)
                    controls.SelectWeapon(OnlineGuns.GUN);
                controls.PutAwayItem();
                if (!controls.Ads)
                    controls.ToggleAds();
                controls.OwnShot(5, 1.0);
                Pass(after);
                Assert.That(controls.Ads, Is.EqualTo(after < 0.7), what);
                if (what == "scope" && after > 0.7)
                    continue;                       // (a tap on SCOPE while it is down opens it)
                Begin();
                Assert.That(controls.Ads, Is.False, what + ": at once");
                Pass(2.5);
                Assert.That(controls.Ads, Is.False, what + ": and it does not come back");
            }
        }

        /// FIRE held on a sniper while a med kit runs: the heal stops (HEAL asked once) and the scope stays up; a kit asked for
        /// closes the held scope; a heal about to end is let run out.
        [Test]
        public void TheSnipersHoldStopsAHealAndKeepsTheScope()
        {
            MatchSelf me = Up(gun: 5);
            me.Hp = 100.0;
            me.Medkits = 2;
            me.HealS = 3.0;
            Have(me);
            controls.SetFiring(true);
            controls.Step(Frame);
            controls.Step(Frame);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Heal }), "the heal stops, asked once");
            Assert.That(controls.IsScoped(), Is.True, "the scope is up while the room answers");
            Assert.That(Held(MatchButtons.Ads), Is.True);
            controls.SetFiring(false);
            controls.Step(Frame);
            controls.SetFiring(true);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Heal, MatchButtons.Fire }), "again before the answer: no second HEAL, which would begin a new one");
            me.HealS = 0.0;
            Have(me);
            Assert.That(controls.IsScoped(), Is.True, "the heal is over: still up");

            controls.UseMedkit();
            Assert.That(controls.Ads, Is.False, "a kit asked for closes the held scope");
            presses.Clear();
            controls.SetFiring(false);
            Assert.That(presses, Is.Empty, "and its release fires nothing");

            me.HealS = 0.1;
            Have(me);
            controls.SetFiring(true);
            controls.Step(Frame);
            Assert.That(presses, Is.Empty, "about to end: no HEAL");
            Assert.That(controls.IsScoped(), Is.True);
        }

        // ------------------------------------------------------------------ the sight

        [Test]
        public void TheSightIsRefusedWithTheFistsAndWhileHealingAndEndsTheSprint()
        {
            Have(Up(hand: MatchKit.Fists));
            controls.ToggleAds();
            Assert.That(controls.Ads, Is.False, "the fists have no sight");
            Assert.That(audio.Calls, Is.Empty);

            Have(Up());
            controls.SetSprint(true);
            controls.ToggleAds();
            Assert.That(controls.Ads, Is.True);
            Assert.That(Held(MatchButtons.Ads), Is.True);
            Assert.That(controls.Sprinting, Is.False, "the sight ends the sprint");
            Assert.That(audio.Calls, Is.EqualTo(new[] { "Play ui_select -10" }));
            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.False, "and there is none while aiming");

            MatchSelf healing = Up();
            healing.Medkits = 1;
            healing.HealS = 3.0;
            Have(healing);
            Assert.That(controls.Ads, Is.False, "start_heal: the sight comes down");
            Assert.That(Held(MatchButtons.Ads), Is.False);
            controls.ToggleAds();
            Assert.That(controls.Ads, Is.False, "and stays down while healing");
            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.False, "no sprint while healing");
        }

        // ------------------------------------------------------------------ the stance and the hand

        /// NO ROOM (hud.gd _no_room on Fighter.stance_refused and a stance button's false): the room took the ask's tick and
        /// the fighter is in another stance than asked: told once, as soon as YOUR STATE says so; a stance taken, a jump
        /// that stood up, one while standing and one asked while knocked tell nothing.
        [UnityTest]
        public IEnumerator AStanceTheRoomRefusesIsToldOnceSoonAndATakenOneIsNot()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    yield return null;
                }
            }
            yield return Go(90);
            Assert.That(controls.HasMe && controls.Alive, Is.True);

            controls.ToggleCrouch();            // (the loopback room's fighter keeps the stance the test gives it)
            yield return Go(4);
            room.MeStance = MatchStance.Crouch;
            yield return Go(40);
            Assert.That(told, Is.Empty, "taken");
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch));

            controls.ToggleCrouch();            // under a roof
            int frames = 0;
            while (told.Count == 0 && frames++ < 60)
                yield return Go(1);
            Assert.That(told, Is.EqualTo(new[] { (int)MatchStance.Stand }), "no room to stand up");
            Assert.That(frames, Is.LessThan(12), "with the first word after the room took it");
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch), "the wish follows YOUR STATE again");
            yield return Go(60);
            Assert.That(told.Count, Is.EqualTo(1), "once");

            controls.DoJump();                  // a jump there
            yield return Go(60);
            Assert.That(told, Is.EqualTo(new[] { (int)MatchStance.Stand, (int)MatchStance.Stand }), "the jump's stand-up too");

            controls.DoJump();                  // a jump in the open
            room.MeStance = MatchStance.Stand;
            yield return Go(60);
            controls.DoJump();
            yield return Go(60);
            Assert.That(told.Count, Is.EqualTo(2), "it stood up, and jumped");

            controls.ToggleProne();             // lying down, then a jump at once: the room lies it down and stands it up
            yield return Go(1);
            controls.DoJump();
            yield return Go(60);
            Assert.That(told.Count, Is.EqualTo(2), "both taken");
            controls.ToggleProne();
            yield return Go(60);
            Assert.That(told, Is.EqualTo(new[] { 0, 0, (int)MatchStance.Prone }), "no room to lie down");
        }

        /// On a line that holds the phone's messages for a moment the room's ack goes on without them (it steps a missing tick
        /// with the last one it has: design TIMING), so an ack past the ask is no answer to it: the crouch is not called
        /// refused, stays asked, and is taken once the line runs again.
        [UnityTest]
        public IEnumerator AStanceAskedWhileTheLineHoldsIsNotCalledRefused()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    room.MeStance = (MatchStance)room.Stepped.Stance;      // (there is room for every stance)
                    yield return null;
                }
            }
            yield return Go(120);
            Assert.That(controls.HasMe && controls.Alive, Is.True);
            Assert.That(room.Late, Is.EqualTo(0));

            room.Hold = true;
            controls.ToggleCrouch();
            yield return Go(9);                 // (150 ms: a swing of a mobile line)
            Assert.That(told, Is.Empty, "the room has not heard of it yet");
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch), "still asked");
            room.Hold = false;
            yield return Go(40);
            Assert.That(room.Late, Is.GreaterThan(4), "the ask's own tick came late");
            Assert.That(told, Is.Empty);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch), "the room took it");
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch));

            room.Hold = true;                   // (longer than ASK_TICKS: a worse one)
            controls.ToggleCrouch();
            yield return Go(25);
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Stand), "still asked");
            room.Hold = false;
            yield return Go(60);
            Assert.That(told, Is.Empty);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Stand), "it stood up all the same");
        }

        /// CROUCH tapped twice before the first one's word is back (a round trip and the lead): YOUR STATE, still from before
        /// both, is no answer to the second, or the wish would follow the first one's crouch as it comes back, the room that
        /// wish, and the fighter would bob up and down by itself.
        [UnityTest]
        public IEnumerator TwoQuickTapsEndWhereTheSecondLeavesIt()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            int crouched = 0, asked = 0;
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    room.MeStance = (MatchStance)room.Stepped.Stance;
                    room.MeHand = (MatchKit)room.Stepped.Hand;
                    yield return null;
                    if (room.MeStance == MatchStance.Crouch)
                        crouched++;
                    if (controls.Stance == (int)MatchStance.Crouch)
                        asked++;
                }
            }
            yield return Go(120);
            Assert.That(controls.HasMe && controls.Alive, Is.True);

            controls.ToggleCrouch();
            yield return Go(2);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Stand), "its word is not back yet");
            controls.ToggleCrouch();
            crouched = asked = 0;
            yield return Go(120);
            Assert.That(crouched, Is.InRange(1, 4), "down and up once");
            Assert.That(asked, Is.EqualTo(0), "the stand asked last stays asked");
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Stand));
            Assert.That(told, Is.Empty);

            // the fists and back to the gun, as quickly
            controls.SelectWeapon(OnlineGuns.FISTS);
            yield return Go(2);
            controls.SelectWeapon(0);
            int fists = 0;
            for (int i = 0; i < 120; i++)
            {
                yield return Go(1);
                if (room.MeHand != MatchKit.Gun)
                    fists++;
                Assert.That(session.Wish.Hand, Is.EqualTo((byte)MatchKit.Gun), "the gun asked last stays asked");
            }
            Assert.That(fists, Is.InRange(1, 4), "out and back once");
        }

        // The room changes the hand and the stance itself too: the pick's gun, a new round's fighter, a revived one. The wish
        // follows YOUR STATE while nothing is asked, and the inputs of the moment before are still on their way
        [UnityTest]
        public IEnumerator ThePickedGunAndTheFighterTheRoomStandsUpStayAsTheRoomHasThem()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, OwnHands = true, PickFirst = true };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    yield return null;
                }
            }
            IEnumerator Stays(string why, MatchKit hand)
            {
                room.HandsTaken = room.StancesTaken = 0;
                yield return Go(120);
                Assert.That(room.HandsTaken + room.StancesTaken, Is.EqualTo(0), why + ": the inputs of before take nothing back");
                Assert.That(room.MeStance, Is.EqualTo(MatchStance.Stand), why);
                Assert.That(room.MeHand, Is.EqualTo(hand), why);
                Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Stand), why + ": the HUD's stance");
                Assert.That(controls.Current, Is.EqualTo((int)hand), why + ": the HUD's weapon");
            }

            yield return Go(40);
            Assert.That(controls.AwaitingPick, Is.True);
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.FISTS), "the fists until the pick");
            room.GiveGun();
            yield return Stays("the pick", MatchKit.Gun);

            // the round ends with the player crouched, the sidearm in hand
            controls.ToggleCrouch();
            controls.SelectWeapon(OnlineGuns.SIDE);
            yield return Go(60);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch));
            Assert.That(room.MeHand, Is.EqualTo(MatchKit.Side));
            room.EndRound();
            yield return Go(60);
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch), "crouched through the break");
            room.StartRound();
            yield return Stays("a new round", MatchKit.Gun);

            // knocked, then a teammate's revive
            controls.ToggleProne();
            yield return Go(60);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Prone));
            room.Knock();
            yield return Go(60);
            Assert.That(controls.Knocked, Is.True);
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Prone));
            room.Revive();
            yield return Stays("a revive", MatchKit.Gun);
            Assert.That(told, Is.Empty, "no NO ROOM in all of it");
            Assert.That(room.Kicks, Is.Empty);
        }

        // A room whose host restarted goes on from its save, some seconds back: what the room before had taken by then answers
        // no ask of the new socket's
        [UnityTest]
        public IEnumerator AStanceAskedOnceTheRoomRestartedIsWaitedForAndNotCalledRefused()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, OwnHands = true };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    yield return null;
                }
            }
            yield return Go(300);
            Assert.That(controls.HasMe && controls.Alive, Is.True);
            long took = session.Client.Clock.TookSeq;

            room.RestartFromSave(200);
            yield return Go(10);
            Assert.That(session.Client.Socket.End, Is.EqualTo(MatchSocketEnd.Restart));
            Assert.That(session.Client.Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok));
            yield return Go(60);
            Assert.That(session.Client.Clock.Running, Is.True);
            Assert.That(room.NextSeq, Is.LessThan(took - 60), "the room steps seqs again that it stepped before");

            controls.ToggleCrouch();
            yield return Go(3);
            Assert.That(session.Wish.Stance, Is.EqualTo((byte)MatchStance.Crouch), "the ask waits for this room's word");
            yield return Go(60);
            Assert.That(told, Is.Empty, "no NO ROOM");
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch), "and the room took it");
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch));
        }

        // Away while a round began: the room stood the fighter up with its gun in hand, then went on with the last input it had
        // of the player (a crouch, the fists). Back in it the player begins it as every round begins
        [UnityTest]
        public IEnumerator BackInARoundThatBeganMeanwhileTheFighterStandsWithItsGun()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, OwnHands = true, FreshMoves = true };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    yield return null;
                }
            }
            yield return Go(120);
            controls.ToggleCrouch();
            controls.SelectWeapon(OnlineGuns.FISTS);
            yield return Go(60);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch));

            net.Last.Cut();
            room.EndRound();
            yield return Go(120);
            room.StartRound();
            yield return Go(30);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch), "the room goes on with the last input it had");
            Assert.That(room.MeHand, Is.EqualTo(MatchKit.Fists));
            Assert.That(session.Client.Socket.Connect(LoopbackRoom.Url, LoopbackRoom.Ticket, now), Is.EqualTo(MatchConnect.Ok));
            yield return Go(90);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Stand), "standing, as a round begins");
            Assert.That(room.MeHand, Is.EqualTo(MatchKit.Gun), "the gun in hand");
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Stand));
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.GUN));
            Assert.That(told, Is.Empty);

            // and the player's own word counts at once after it
            controls.ToggleCrouch();
            yield return Go(60);
            Assert.That(room.MeStance, Is.EqualTo(MatchStance.Crouch));
        }

        // A jump does nothing while a med kit goes on or in the air (fighter.gd: no jump, and no word about it): a fighter that
        // stays crouched then has been refused nothing
        [UnityTest]
        public IEnumerator AJumpFromACrouchThatAMedKitKeepsDownIsNoRefusal()
        {
            double now = 0;
            var net = new LoopbackNet();
            var room = new LoopbackRoom(net) { StartOnReady = true, MeStance = MatchStance.Crouch };
            session.enabled = true;
            session.Clock = () => now;
            session.AllowLocalWs = true;
            session.Predict = false;
            var told = new List<int>();
            controls.StanceRefused += told.Add;
            Assert.That(session.Begin(net, LoopbackRoom.Url, LoopbackRoom.Ticket), Is.EqualTo(MatchConnect.Ok));
            session.Ready(true);
            IEnumerator Go(int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    now += 1000.0 / 60;
                    room.Pump(now);
                    yield return null;
                }
            }
            yield return Go(120);
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch));
            // HEAL, and JUMP before the room's word on it is back
            controls.DoJump();
            room.MeHealMs = 4000;
            yield return Go(60);
            Assert.That(controls.Healing, Is.True);
            Assert.That(told, Is.Empty, "the room took no jump: a med kit goes on");

            room.MeHealMs = 0;
            yield return Go(60);
            controls.DoJump();
            yield return Go(60);
            Assert.That(told, Is.EqualTo(new[] { (int)MatchStance.Stand }), "a jump that found no room to stand up says so");
        }

        [Test]
        public void TheStanceAskedWaitsForTheRoomThenFollowsYourState()
        {
            Have(Up());
            controls.ToggleCrouch();
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch));
            Have(Up());                         // the room has not taken it yet
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch), "the ask waits");
            Have(Up(stance: MatchStance.Crouch));
            Have(Up());                         // a jump from the crouch stood the fighter up
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Stand), "the wish follows YOUR STATE again");
            controls.ToggleCrouch();
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Crouch), "so the next ask is a change");

            controls.ToggleProne();
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Prone), "from a crouch too");
            controls.ToggleProne();
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Stand));

            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.True);
            controls.ToggleCrouch();
            Assert.That(controls.Sprinting, Is.False, "a crouch ends the sprint");
            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.False, "and there is none crouched");
        }

        [Test]
        public void TheHandAskedWaitsForTheRoomAndThePickAllowsOnlyTheFists()
        {
            Have(Up(gun: 6));                   // the AK47 in hand
            Assert.That(controls.Gun.Id, Is.EqualTo("ak"));
            controls.ToggleAds();
            controls.SelectWeapon(OnlineGuns.SIDE);
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.SIDE));
            Assert.That(controls.Gun.Id, Is.EqualTo("sidearm"));
            Assert.That(controls.Ads, Is.False, "a switch lowers the sight");
            Assert.That(Held(MatchButtons.Ads), Is.False);

            Have(Up(gun: 6));                   // the room has not taken it yet
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.SIDE), "the ask waits");
            Have(Up(gun: 6, hand: MatchKit.Side));
            Have(Up(gun: 6));                   // the room put the gun back in hand since
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.GUN), "the hand follows YOUR STATE again");

            MatchSelf picking = Up(gun: MatchProtocol.None, hand: MatchKit.Fists);
            picking.Flags |= MeFlags.AwaitingPick;
            Have(picking);
            Assert.That(controls.AwaitingPick, Is.True);
            controls.SelectWeapon(OnlineGuns.GUN);
            controls.SelectWeapon(OnlineGuns.SIDE);
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.FISTS), "can_draw: only the fists while the pick is awaited");
            Assert.That(controls.WeaponId(OnlineGuns.GUN), Is.EqualTo(""), "no gun yet");
            Assert.That(controls.WeaponId(OnlineGuns.FISTS), Is.EqualTo("fists"));
            Assert.That(controls.WeaponId(OnlineGuns.SIDE), Is.EqualTo("sidearm"));
            Assert.That(controls.Gun.Id, Is.EqualTo("fists"));
        }

        // ------------------------------------------------------------------ the items, the heal, the presses

        [Test]
        public void AGrenadeInHandIsHeldOnFireAndThrownOnItsRelease()
        {
            MatchSelf me = Up();
            me.Frags = 1;
            Have(me);
            controls.UseGrenade();
            Assert.That(controls.ReadyItem, Is.EqualTo("grenade"));
            Assert.That(audio.Calls, Is.EqualTo(new[] { "Play ui_select -10" }));
            controls.SetFiring(true);
            Assert.That(controls.ItemHeld, Is.True);
            Assert.That(presses, Is.Empty, "FIRE holds it");
            Assert.That(Held(MatchButtons.Fire), Is.False);
            controls.SetFiring(false);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Throw }), "its release throws it");
            Assert.That(controls.ReadyItem, Is.EqualTo(""));
            Assert.That(controls.ItemHeld, Is.False);

            controls.UseGrenade();
            controls.UseGrenade();
            Assert.That(controls.ReadyItem, Is.EqualTo(""), "the same again puts it away");

            me.ThrowS = 0.4;
            Have(me);
            controls.UseGrenade();
            Assert.That(controls.ReadyItem, Is.EqualTo(""), "not while a throw is on its way");

            me.ThrowS = 0.0;
            Have(me);
            controls.UseGrenade();
            Assert.That(controls.ReadyItem, Is.EqualTo("grenade"));
            me.Frags = 0;
            Have(me);
            Assert.That(controls.ReadyItem, Is.EqualTo(""), "none left: it goes away");
            controls.UseGrenade();
            Assert.That(controls.ReadyItem, Is.EqualTo(""), "and none is taken");
        }

        /// The X beside the left throw button: put away while FIRE is held, the grenade stays in the bag, whatever finger lets go then.
        [Test]
        public void AnItemPutAwayWhileFireIsHeldIsNotThrown()
        {
            MatchSelf me = Up();
            me.Frags = 1;
            Have(me);
            controls.UseGrenade();
            controls.SetFiring(true);
            controls.PutAwayItem();
            Assert.That(controls.ReadyItem, Is.EqualTo(""));
            Assert.That(controls.ItemHeld, Is.False);
            controls.SetFiring(false);
            Assert.That(presses, Is.Empty, "nothing is thrown");
            Assert.That(Held(MatchButtons.Fire), Is.False);
            Assert.That(controls.Grenades, Is.EqualTo(1));
            controls.SetFiring(true);
            Assert.That(Held(MatchButtons.Fire), Is.True, "the next press fires the gun");
        }

        [Test]
        public void QuickWallTheHealReloadAndJumpArePresses()
        {
            MatchSelf me = Up();
            me.Walls = 1;
            me.Medkits = 1;
            me.Hp = 150.0;
            Have(me);
            controls.UseShield();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Wall }), "QUICK WALL (on at a new install): one tap puts it down");
            Assert.That(controls.ReadyItem, Is.EqualTo(""));

            controls.ToggleAds();
            controls.UseMedkit();
            Assert.That(controls.Ads, Is.False, "start_heal: the sight comes down");
            controls.DoReload();
            controls.DoJump();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Wall, MatchButtons.Heal, MatchButtons.Reload, MatchButtons.Jump }));

            presses.Clear();
            me.Hp = 200.0;
            Have(me);
            controls.UseMedkit();
            Assert.That(presses, Is.Empty, "full HP: nothing to heal");
            me.HealS = 2.0;
            Have(me);
            controls.UseMedkit();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Heal }), "a heal going on: HEAL stops it");

            presses.Clear();
            me.HealS = 0.0;
            me.Walls = 0;
            Have(me);
            controls.UseShield();
            Assert.That(presses, Is.Empty, "no wall left");
            me.Walls = 1;
            me.Flags |= MeFlags.HoldFire;
            Have(me);
            controls.UseShield();
            Assert.That(presses, Is.Empty, "the PREP holds fire and the items");
        }

        [Test]
        public void AJumpPressedJustBeforeTheLandingGoesOnceAsTheFeetAreDown([Values(20, 30, 60, 120)] int pictures)
        {
            MatchSelf down = Up(), air = down, knocked = down;
            air.Flags = MeFlags.Alive;
            knocked.Flags |= MeFlags.Knocked;
            float step = 1f / pictures;
            // JUMP in the air, `before` s before the feet are down: the presses `after` a while
            void Lands(double before, MatchSelf then, int goes, string why)
            {
                presses.Clear();
                controls.StateOverride = air;
                controls.Step(step);
                controls.DoJump();
                Assert.That(presses, Is.Empty, "in the air it waits");
                int landing = (int)System.Math.Ceiling(before * pictures - 1e-9);
                for (int i = 1; i <= landing + 3; i++)
                {
                    if (i == landing)
                        controls.StateOverride = then;
                    controls.Step(step);
                    Assert.That(presses.Count, Is.EqualTo(i < landing ? 0 : goes), why + ": picture " + i + " of " + landing);
                }
            }
            Lands(0.10, down, 1, "0.10 s early");
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Jump }));
            Lands(0.14, down, 0, "0.14 s early");
            Lands(0.10, knocked, 0, "knocked meanwhile");
            Lands(0.10, down, 1, "and up again");

            presses.Clear();
            controls.DoJump();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Jump }), "on the floor at once");

            Feel.OldJump = true;
            presses.Clear();
            controls.StateOverride = air;
            controls.Step(step);
            controls.DoJump();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Jump }), "the old way: sent in the air, where the room takes none");
            controls.StateOverride = down;
            controls.Step(step);
            Assert.That(presses.Count, Is.EqualTo(1), "and lost");
        }

        [Test]
        public void KnockedTheControlsTakeOnlyTheStickAndTheLook()
        {
            MatchSelf me = Up();
            me.Flags |= MeFlags.Knocked;
            me.Walls = 1;
            me.Frags = 1;
            me.Medkits = 1;
            me.Hp = 100.0;
            Have(me);
            controls.DoJump();
            controls.ToggleCrouch();
            controls.ToggleProne();
            controls.SelectWeapon(OnlineGuns.SIDE);
            controls.UseShield();
            controls.UseGrenade();
            controls.UseMedkit();
            controls.ToggleAds();
            controls.SetFiring(true);
            controls.SetReviving(true);
            Assert.That(presses, Is.Empty);
            Assert.That(controls.Stance, Is.EqualTo((int)MatchStance.Stand));
            Assert.That(controls.Current, Is.EqualTo(OnlineGuns.GUN));
            Assert.That(controls.ReadyItem, Is.EqualTo(""));
            Assert.That(controls.Ads, Is.False);
            Assert.That((int)session.Wish.Held, Is.EqualTo(0));

            controls.MoveDir = new Vector2(0f, 1f);
            Assert.That(session.Wish.MoveY, Is.EqualTo(1.0).Within(1e-9), "the crawl");
            controls.LookBegin(false, true);
            controls.AddLook(new Vector2(108f, 0f), false, ViewHeight);
            Assert.That(session.Wish.Yaw, Is.Not.EqualTo(0.0), "and the look");
        }

        [Test]
        public void AKnockLetsFireGoAndTheEndKeepsTheKitAtDeath()
        {
            MatchSelf me = Up();
            me.Walls = 2;
            me.Frags = 1;
            me.Medkits = 3;
            Have(me);
            Assert.That(controls.KitAtDeath.Count, Is.EqualTo(0), "{} before");
            controls.SetFiring(true);
            MatchSelf knocked = me;
            knocked.Flags |= MeFlags.Knocked;
            Have(knocked);
            Assert.That(controls.Knocked, Is.True);
            Assert.That(controls.Firing, Is.False, "knock(): FIRE let go");
            Assert.That(Held(MatchButtons.Fire), Is.False);

            Have(me);                           // revived
            controls.UseGrenade();
            Assert.That(controls.ReadyItem, Is.EqualTo("grenade"));
            MatchSelf gone = me;
            gone.Flags = MeFlags.OnFloor;
            gone.Walls = 0;
            gone.Frags = 0;
            gone.Medkits = 0;
            Have(gone);
            Assert.That(controls.Alive, Is.False);
            Assert.That(controls.ReadyItem, Is.EqualTo(""), "the item away");
            Assert.That(controls.KitAtDeath["walls"], Is.EqualTo(2L), "what was carried when the player went out");
            Assert.That(controls.KitAtDeath["frags"], Is.EqualTo(1L));
            Assert.That(controls.KitAtDeath["medkits"], Is.EqualTo(3L));
        }

        // ------------------------------------------------------------------ the kick and the look

        [Test]
        public void TheOwnShotsKeepTheirShareOfTheKickInTheAim()
        {
            Have(Up(7));                        // the GROZA: 0.6 degrees a shot, the same each shot of a burst
            controls.OwnShot(7, 10.0);
            double first = 0.6 * OnlineGuns.RECOIL_KEEP * Deg;
            Assert.That(session.Wish.Pitch, Is.EqualTo(first).Within(1e-12));
            Assert.That(controls.LastShotTime, Is.EqualTo(10.0));
            controls.OwnShot(7, 10.1);          // within 0.3 s: the burst's second
            Assert.That(session.Wish.Pitch, Is.EqualTo(first * 2).Within(1e-12));
            controls.OwnShot(7, 11.0);          // after a pause: a new burst
            Assert.That(session.Wish.Pitch, Is.EqualTo(first * 3).Within(1e-12));

            Have(Up(7, stance: MatchStance.Crouch));
            controls.ToggleAds();
            session.Wish.Pitch = 0.0;
            controls.OwnShot(7, 20.0);
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.6 * 0.8 * 0.75 * OnlineGuns.RECOIL_KEEP * Deg).Within(1e-12),
                "the sight and the crouch steady it");

            session.Wish.Pitch = PlayerCamera.PITCH_MAX * Deg;
            controls.OwnShot(7, 30.0);
            Assert.That(session.Wish.Pitch, Is.EqualTo(PlayerCamera.PITCH_MAX * Deg).Within(1e-12), "kept to PITCH_MAX");

            session.Wish.Pitch = 0.0;
            controls.OwnShot(OnlineGuns.FistsIndex, 40.0);
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.0), "the fists kick nothing");
            Assert.That(controls.LastShotTime, Is.EqualTo(40.0), "but the shot is the player's own");
        }

        [Test]
        public void TheLookTurnsTheAimAndTheFreeLookOnlyTheCamera()
        {
            Have(Up());
            double degPerPx = Player.LookDegPerPx(ViewHeight, 65.0);       // a new install's General sensitivity
            controls.LookBegin(false, true);    // a plain stroke: the full rate all along
            controls.AddLook(new Vector2(108f, 54f), false, ViewHeight);
            Assert.That(session.Wish.Yaw, Is.EqualTo(-108.0 * degPerPx * Deg).Within(1e-9));
            Assert.That(session.Wish.Pitch, Is.EqualTo(-54.0 * degPerPx * Player.LOOK_PITCH * Deg).Within(1e-9));

            double yaw = session.Wish.Yaw;
            controls.Deaf = true;
            controls.AddLook(new Vector2(108f, 0f), false, ViewHeight);
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "deaf: no look");
            controls.Deaf = false;

            controls.StartFreeLook();
            controls.AddFreeLook(new Vector2(-108f, 0f), ViewHeight);       // sens_freelook: 65 at a new install too
            Assert.That(controls.FreeYaw, Is.EqualTo((float)(108.0 * degPerPx * Deg)).Within(1e-5), "the eye button's drag");
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "turns only the camera");
            Assert.That(controls.IsFreeLooking(), Is.True);
            controls.EndFreeLook();
            float off = controls.FreeYaw;
            controls.Step(0.1f);
            Assert.That(controls.FreeYaw, Is.EqualTo(off * Mathf.Exp(-1.2f)).Within(1e-4), "then eases back");

            controls.SetFiring(true);
            Assert.That(controls.FreeYaw, Is.EqualTo(0f), "a shot goes where the aim is: the camera snaps back first");
            Assert.That(controls.IsFreeLooking(), Is.False);
            controls.StartFreeLook();
            Assert.That(controls.IsFreeLooking(), Is.False, "no free look while firing");

            session.Wish.Yaw = 0.0;
            session.Wish.Pitch = 0.0;
            controls.AddLook(new Vector2(216f, 0f), true, ViewHeight);       // FIRE's drag: its own stroke (LookTurn)
            Assert.That(session.Wish.Yaw,
                Is.EqualTo(-Player.LOOK_YAW * Player.SensGain(65.0) * LookTurn.Side(216.0 / ViewHeight) * Deg).Within(1e-6));
            controls.SetFiring(false);

            controls.LookBegin(false, true);
            controls.AddLook(new Vector2(0f, -100000f), false, ViewHeight);
            Assert.That(session.Wish.Pitch, Is.EqualTo(PlayerCamera.PITCH_MAX * Deg).Within(1e-9), "kept to PITCH_MAX");

            MatchSelf gone = Up();
            gone.Flags = MeFlags.OnFloor;
            Have(gone);
            yaw = session.Wish.Yaw;
            controls.AddLook(new Vector2(108f, 0f), false, ViewHeight);
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "out: no look");
        }

        [Test]
        public void TheReviveIsHeldAndFireLetsItGo()
        {
            Have(Up());
            controls.SetReviving(true);
            Assert.That(Held(MatchButtons.Revive), Is.True);
            MatchSelf reviving = Up();
            reviving.ReviveS = 2.0;
            reviving.Partner = 1;
            Have(reviving);
            Assert.That(Held(MatchButtons.Revive), Is.True, "held while the HUD's REVIVE is");
            controls.SetFiring(true);
            Assert.That(Held(MatchButtons.Revive), Is.False, "a press of FIRE ends it");
            controls.SetFiring(false);
            controls.SetReviving(true);
            controls.SetReviving(false);
            Assert.That(Held(MatchButtons.Revive), Is.False);
        }

        // ------------------------------------------------------------------ what the HUD reads

        [Test]
        public void TheKitIsYourStateAndTheRoomsEndlessReserveShowsAsTheArenas999()
        {
            MatchSelf me = Up();
            me.GunMag = 12;
            me.GunReserve = -1;
            me.SideMag = 5;
            me.SideReserve = 34;
            Have(me);
            Assert.That(controls.KitSize, Is.EqualTo(3));
            Assert.That(controls.AmmoOf(OnlineGuns.GUN), Is.EqualTo(12));
            Assert.That(controls.ReserveOf(OnlineGuns.GUN), Is.EqualTo(999));
            Assert.That(controls.AmmoOf(OnlineGuns.FISTS), Is.EqualTo(-1));
            Assert.That(controls.ReserveOf(OnlineGuns.FISTS), Is.EqualTo(-1));
            Assert.That(controls.AmmoOf(OnlineGuns.SIDE), Is.EqualTo(5));
            Assert.That(controls.ReserveOf(OnlineGuns.SIDE), Is.EqualTo(34));
            Assert.That(controls.Ammo, Is.EqualTo(12));
            Assert.That(controls.Mag, Is.EqualTo(30), "the M4A1's magazine");
            Assert.That(controls.Reserve, Is.EqualTo(999));
            Assert.That(controls.Infinite, Is.False);
            Assert.That(controls.WeaponId(OnlineGuns.GUN), Is.EqualTo("ar"));

            me.GunMag = 40;
            Have(me);
            Assert.That(controls.Mag, Is.EqualTo(40), "a magazine the room holds bigger shows whole");

            Have(Up(hand: MatchKit.Fists));
            Assert.That(controls.Infinite, Is.True);
            Assert.That(controls.Mag, Is.EqualTo(-1));
            Assert.That(controls.Ammo, Is.EqualTo(-1));
        }

        [Test]
        public void TheReloadAndHealRingsFollowTheRoomsTimers()
        {
            MatchSelf me = Up();
            me.ReloadS = 2.0;
            Have(me);
            Assert.That(controls.Reloading, Is.True);
            Assert.That(controls.ReloadProgress(), Is.EqualTo(0f).Within(1e-6));
            me.ReloadS = 0.5;
            Have(me);
            Assert.That(controls.ReloadProgress(), Is.EqualTo(0.75f).Within(1e-6), "1 - left / the most left seen");
            me.ReloadS = 0.0;
            Have(me);
            Assert.That(controls.ReloadProgress(), Is.EqualTo(0f));
            me.ReloadS = 0.8;
            controls.StateOverride = me;        // first seen part way, no frame yet: the gun's own 1.6 s
            Assert.That(controls.ReloadProgress(), Is.EqualTo(0.5f).Within(1e-6));

            me.ReloadS = 0.0;
            me.HealS = 1.0;
            Have(me);
            Assert.That(controls.Healing, Is.True);
            Assert.That(controls.HealProgress(), Is.EqualTo(0.75f).Within(1e-6), "HEAL_TIME 4 s, 1 s left");
        }

        [Test]
        public void TheSpreadIsCurrentSpreadsWithTheRoomsBloom()
        {
            MatchSelf me = Up();                // the M4A1 standing still on the floor, no shot for long
            Have(me);
            Assert.That(controls.CurrentSpread(), Is.EqualTo(0.35f * 0.5f).Within(1e-5), "a first bullet after a pause: half");
            me.SinceShotS = 0.1;
            me.Vx = 4.05;
            me.BloomDeg = 0.5;
            Have(me);
            Assert.That(controls.CurrentSpread(), Is.EqualTo(0.35f + 0.35f + 0.5f).Within(1e-5), "the run's whole move share");
            me.Flags = MeFlags.Alive;           // in the air
            Have(me);
            Assert.That(controls.CurrentSpread(), Is.EqualTo(0.35f + 0.35f + 0.4f + 0.5f).Within(1e-5));
            me.Stance = MatchStance.Crouch;
            Have(me);
            Assert.That(controls.CurrentSpread(), Is.EqualTo((0.35f + 0.35f + 0.4f) * 0.75f + 0.5f).Within(1e-5));
            me = Up();
            me.SinceShotS = 0.1;
            Have(me);
            controls.ToggleAds();
            Assert.That(controls.CurrentSpread(), Is.EqualTo(0.25f).Within(1e-5), "through the sight");
        }

        [Test]
        public void BeforeYourStateTheFighterIsUpWithTheFistsAndTheArenasHp()
        {
            Assert.That(controls.HasMe, Is.False);
            Assert.That(controls.Alive, Is.True);
            Assert.That(controls.Knocked, Is.False);
            Assert.That(controls.Hp, Is.EqualTo(200f));
            Assert.That(controls.Gun.Id, Is.EqualTo("fists"), "no gun before the room gives one");
            Assert.That(controls.WeaponId(OnlineGuns.GUN), Is.EqualTo(""));
            Assert.That(controls.Medkits, Is.EqualTo(0));
            Assert.That(controls.KitAtDeath.Count, Is.EqualTo(0));
            Assert.That(controls.GrenadeArc(), Is.Empty);
            Assert.That(controls.SpectatingNow(), Is.Null);
            Assert.That(controls.CrosshairOnTarget, Is.False);
        }

        [Test]
        public void AFrameAndTheHudsPerFrameCallsAllocateNothing()
        {
            Have(Up());
            controls.LookBegin(false, false);
            for (int i = 0; i < 2; i++)
            {
                controls.MoveDir = new Vector2(0.3f, 0.9f);
                controls.SetSprint(true);
                controls.AddLook(new Vector2(3f, -2f), false, ViewHeight);
                controls.Step(Frame);
            }
            QuietFrame.AllocatesNothing(() =>
            {
                controls.MoveDir = new Vector2(0.3f, 0.9f);
                controls.SetSprint(true);
                controls.AddLook(new Vector2(3f, -2f), false, ViewHeight);
                controls.Step(Frame);
            }, "a frame of the stick, SPRINT and the look");
        }

        /// In the water outside the zone the room gives no med kit: MEDKIT sends nothing there; one going on it still stops; on dry
        /// ground it is asked for as ever.
        [Test]
        public void NoMedKitIsAskedForInTheWater()
        {
            var view = new MatchView();
            var msg = new MatchRoomMessage { Type = RoomMsg.Round };
            msg.Round.Phase = (byte)MatchPhase.Fight;
            msg.Round.Round = 1;
            msg.Round.PhaseStart = msg.Round.FightStart = 600;
            msg.Round.PhaseEnd = 600 + 110 * 60;
            msg.Round.Teams = 2;
            msg.Round.LastWinner = msg.Round.Gun = msg.Round.Picker = MatchProtocol.None;
            msg.Round.Flags = RoundFlags.Zone;
            msg.Round.ZoneStartR = MatchQuant.ZoneR16(29);
            msg.Round.Stage2 = 90;
            Assert.That(view.OnMessage(msg, 0.0), Is.True);
            controls.View = view;
            MatchSelf me = Up();
            me.Medkits = 1;
            me.Hp = 100.0;
            me.X = 20.0;
            me.Z = 0.0;
            me.Tick = 600 + 19 * 60;                // (the last second before the horn)
            Have(me);
            controls.UseMedkit();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Heal }), "the hall is dry");
            presses.Clear();
            me.Tick = 600 + 80 * 60;                // (the circle has closed to 10 m)
            Have(me);
            controls.UseMedkit();
            Assert.That(presses, Is.Empty, "in the water");
            me.HealS = 2.0;
            Have(me);
            controls.UseMedkit();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Heal }), "a heal going on is stopped there too");
            presses.Clear();
            me.HealS = 0.0;
            me.X = 5.0;
            Have(me);
            controls.UseMedkit();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Heal }), "on dry ground");
        }

        /// <summary>What the test above demands: a frame that allocates every time fails, however often it is measured.</summary>
        [Test]
        public void AFrameThatAllocatesEveryTimeIsStillCaught()
        {
            int frames = 0;
            object kept = null;
            Assert.That(() => QuietFrame.AllocatesNothing(() => { frames++; kept = new object(); }, "it"), Throws.TypeOf<AssertionException>());
            Assert.That(kept, Is.Not.Null);
            Assert.That(frames, Is.EqualTo(1 + QuietFrame.TRIES), "run once, then measured to the last window");
        }

        // ------------------------------------------------------------------ the aim assist (MatchControls.Assist.cs)

        Camera eye;
        Body foe;

        // A match whose room allows the assist (WELCOME's RuleFlags.Aim, a 1 v 1), the player up with the M4A1 at the
        // middle of the map, its camera at the eyes, and one enemy standing `ahead` m in front of it (Unity +Z).
        void AssistMatch(float ahead = 10f, bool roomAllows = true)
        {
            var view = new MatchView();
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Solo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 2,
                Tick = 0, NextSeq = 0, Rounds = 5, RuleFlags = (byte)(RuleFlags.Throw | (roomAllows ? RuleFlags.Aim : 0)),
                Hp = 200, Speed = 100, Jump = 100, GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(view.OnWelcome(in w, 0.0), Is.True);
            controls.View = view;
            eye = new GameObject("eye (test)").AddComponent<Camera>();
            eye.transform.SetParent(session.transform, false);
            eye.transform.position = new Vector3(0f, 1.55f, 0f);
            foe = new Body { Position = new Vector3(0f, 0f, ahead) };
            controls.ViewCamera = eye;
            controls.AssistFighters = new IFighterView[] { foe };
            Have(Up());
        }

        // the aim (and the camera, as the scene's LateUpdate turns it) on point `p`
        void AimAt(Vector3 p)
        {
            Vector3 d = (p - eye.transform.position).normalized;
            session.Wish.Yaw = System.Math.Atan2(-d.x, d.z);
            session.Wish.Pitch = System.Math.Asin(d.y);
            Turn();
        }

        void Turn()
        {
            double yaw = session.Wish.Yaw, pitch = session.Wish.Pitch;
            eye.transform.rotation = Quaternion.LookRotation(new Vector3((float)(-System.Math.Sin(yaw) * System.Math.Cos(pitch)),
                (float)System.Math.Sin(pitch), (float)(System.Math.Cos(yaw) * System.Math.Cos(pitch))));
        }

        // a frame with the look's drag `rel` (pixels, y down) on FIRE
        void Drag(Vector2 rel)
        {
            controls.AddLook(rel, true, ViewHeight);
            Turn();
            controls.Step(Frame);
        }

        [Test]
        public void TheCrosshairIsRedWhenFireWouldCatchAnEnemyAndTheRoomsOwnRedIsOnHisBody([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            AssistMatch();
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.True, "red on the chest");
            Assert.That(controls.OnTarget, Is.True);
            Assert.That(controls.AssistTarget, Is.SameAs(foe));
            Assert.That(controls.AimZone, Is.EqualTo("body"));
            AimAt(foe.HeadPosition);
            controls.Step(Frame);
            Assert.That(controls.AimZone, Is.EqualTo("head"));
            AimAt(foe.ChestPosition + Vector3.right * 1f);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.EqualTo(!oldHelp), "a metre beside him: FIRE would turn onto him");
            Assert.That(controls.OnTarget, Is.False, "a bullet of now would miss him: the spread stays wide");
            AimAt(foe.ChestPosition + Vector3.right * 1.5f);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.False, "1.5 m beside it");
            foe.Up = false;
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.False, "nobody there once it is out");
            Assert.That(controls.AssistTarget, Is.Null);
        }

        // how far a plain stroke of `frames` frames, `px` pixels to the side each, turns the aim
        double Turned(float px, int frames)
        {
            double yaw = session.Wish.Yaw;
            controls.LookBegin(false, true);            // (plain strokes: the full rate)
            for (int i = 0; i < frames; i++)
            {
                controls.AddLook(new Vector2(px, 0f), false, ViewHeight);
                controls.Step(Frame);
            }
            return System.Math.Abs(session.Wish.Yaw - yaw);
        }

        [Test]
        public void ASlowThumbTurnsLessOnAnEnemyWhileTheRoomAllowsTheAssist()
        {
            AssistMatch();
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            double slow = Turned(1f, 10);               // 0.06 of the screen a second
            controls.AssistOn = false;
            controls.Step(Frame);
            double plain = Turned(1f, 10);
            Assert.That(plain, Is.GreaterThan(0.0));
            Assert.That(slow / plain, Is.EqualTo(0.6).Within(0.01), "a slow thumb");
            controls.AssistOn = true;
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            for (int i = 0; i < 12; i++)
                controls.Step(Frame);
            double quick = Turned(20f, 6);              // 1.1 of it
            controls.AssistOn = false;
            controls.Step(Frame);
            Assert.That(quick / Turned(20f, 6), Is.EqualTo(1.0).Within(0.02), "a quick one turns all its way");
        }

        [Test]
        public void TheOldHelpSlowsEveryDragOnATarget()
        {
            Feel.OldHelp = true;
            AssistMatch();
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            double yaw = session.Wish.Yaw;
            controls.LookBegin(false, true);
            controls.AddLook(new Vector2(10f, 0f), false, ViewHeight);
            double slowed = System.Math.Abs(session.Wish.Yaw - yaw);
            controls.AssistOn = false;
            yaw = session.Wish.Yaw;
            controls.LookBegin(false, true);
            controls.AddLook(new Vector2(10f, 0f), false, ViewHeight);
            Assert.That(slowed / System.Math.Abs(session.Wish.Yaw - yaw), Is.EqualTo(1.0 - 0.9 * (1.0 - 0.4)).Within(0.02), "lerp(1, FRICTION, strength)");
        }

        [Test]
        public void BeforeFireNothingTurnsTheViewAndFireTurnsItOntoHimAndHoldsHim()
        {
            AssistMatch();
            foe.Position = new Vector3(-2.5f, 0f, 10f);
            AimAt(new Vector3(0f, foe.ChestPosition.y, 10f));
            double yaw = session.Wish.Yaw, pitch = session.Wish.Pitch;
            bool red = false;
            for (int i = 0; i < 60; i++)
            {
                foe.Position += Vector3.right * (5f / 60f);         // he walks through the crosshair
                controls.Step(Frame);
                red |= controls.CrosshairOnTarget;
            }
            Assert.That(red, Is.True);
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "not by a hair");
            Assert.That(session.Wish.Pitch, Is.EqualTo(pitch));

            foe.Position = new Vector3(0.9f, 0f, 10f);
            controls.Step(Frame);
            double off = Beside();
            Assert.That(off, Is.InRange(4.5, 5.5));
            controls.SetFiring(true);
            for (int i = 0; i < 2; i++)
                FrameOn();
            Assert.That(1.0 - Beside() / off, Is.EqualTo(1.0 - System.Math.Exp(-57.0 / 30.0)).Within(0.02), "85 % of the way in a thirtieth of a second");
            for (int i = 0; i < 20; i++)
                FrameOn();
            Assert.That(Beside(), Is.LessThan(0.02));
            Assert.That(controls.Anchor, Is.EqualTo("body"));
            for (int i = 0; i < 60; i++)
            {
                foe.Position += Vector3.right * (4.6f / 60f);
                FrameOn();
            }
            Assert.That(Beside(), Is.InRange(0.3, 1.5), "it runs along with him by itself");
            controls.SetFiring(false);
            controls.Step(Frame);
            yaw = session.Wish.Yaw;
            for (int i = 0; i < 20; i++)
            {
                foe.Position += Vector3.right * (4.6f / 60f);
                controls.Step(Frame);
            }
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "FIRE up: free again");
        }

        // The room takes a picture's look with everybody a picture further on than the help saw them.
        [Test]
        public void SomebodyRunningIsHeldAsNearAtEveryPictureRateAlsoWhileThePlayerRuns([Values(20f, 30f, 60f, 120f)] float rate)
        {
            const float Run = 4.6f;
            float dt = 1f / rate;
            AssistMatch();
            foe.Velocity = Vector3.right * Run;
            MatchSelf me = Up();
            me.Vx = -Run;                                           // (he one way, the player the other)
            controls.StateOverride = me;
            AimAt(foe.ChestPosition);
            controls.SetFiring(true);
            for (int i = 0; i < Mathf.RoundToInt(rate * 0.5f); i++)
            {
                controls.Step(dt);
                me.X -= Run * dt;
                controls.StateOverride = me;
                eye.transform.position += Vector3.left * (Run * dt);
                foe.Position += Vector3.right * (Run * dt);
                Turn();
            }
            Assert.That(controls.Anchor, Is.EqualTo("body"));
            double at = eye.transform.position.x - System.Math.Tan(session.Wish.Yaw) * (foe.Position.z - eye.transform.position.z);
            Assert.That(foe.Position.x - at, Is.EqualTo(2.0 * Run / AimHelp.HOLD).Within(0.015), "m, just behind him");
        }

        [Test]
        public void SomebodyPutElsewhereInOnePictureIsNotRunAfter()
        {
            const float Dt = 0.05f;                                 // (few pictures a second: most of the way in one)
            AssistMatch();
            AimAt(foe.ChestPosition);
            controls.SetFiring(true);
            controls.Step(Dt);
            Turn();
            foe.Position += Vector3.right;                          // his place came late: a metre in one picture
            foe.Velocity = Vector3.right / Dt;
            controls.Step(Dt);
            Turn();
            foe.Velocity = Vector3.zero;
            Assert.That(Right(), Is.LessThan(0.01), "not past him");
            for (int i = 0; i < 10; i++)
            {
                controls.Step(Dt);
                Turn();
                Assert.That(Right(), Is.LessThan(0.01), "never past him");
            }
            Assert.That(Beside(), Is.LessThan(0.02), "on him again");
        }

        [Test]
        public void WhileThePrepHoldsFireBackItTurnsNothing()
        {
            AssistMatch();
            foe.Position = new Vector3(0.9f, 0f, 10f);
            MatchSelf prep = Up();
            prep.Flags |= MeFlags.HoldFire;
            Have(prep);
            AimAt(new Vector3(0f, foe.ChestPosition.y, 10f));
            controls.Step(Frame);
            double yaw = session.Wish.Yaw;
            controls.SetFiring(true);
            for (int i = 0; i < 20; i++)
                FrameOn();
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw));
            Assert.That(controls.CrosshairOnTarget, Is.False, "FIRE catches nobody yet");
            Have(Up());                                             // the fight begins with FIRE down
            for (int i = 0; i < 20; i++)
                FrameOn();
            Assert.That(Beside(), Is.LessThan(0.02), "and he is caught");
        }

        // Somebody 5 degrees beside the crosshair, a wall between, FIRE down for half a second: then the wall goes.
        double ComesOutWithFireDown()
        {
            AssistMatch();
            foe.Position = new Vector3(0.9f, 0f, 10f);
            var wall = new GameObject("wall (test)") { layer = Layers.World };
            wall.transform.SetParent(session.transform, false);
            wall.transform.position = new Vector3(0.45f, 1.5f, 5f);
            wall.AddComponent<BoxCollider>().size = new Vector3(0.8f, 3f, 0.2f);
            Physics.SyncTransforms();
            AimAt(new Vector3(0f, foe.ChestPosition.y, 10f));
            double yaw = session.Wish.Yaw;
            controls.SetFiring(true);
            for (int i = 0; i < 30; i++)
                FrameOn();
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "behind the wall");
            Object.DestroyImmediate(wall);
            Physics.SyncTransforms();
            return yaw;
        }

        [Test]
        public void WithFireDownSomebodyWhoComesOutBesideTheCrosshairIsCaughtAMomentLater()
        {
            double yaw = ComesOutWithFireDown();
            for (int i = 0; i < 9; i++)
            {
                FrameOn();
                Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "nobody has seen him yet");
                Assert.That(controls.CrosshairOnTarget, Is.False);
            }
            for (int i = 0; i < 12; i++)
                FrameOn();
            Assert.That(controls.Help.Caught, Is.SameAs(foe));
            Assert.That(Beside(), Is.LessThan(0.02));
        }

        [Test]
        public void ANewPressCatchesSomebodyWhoHasJustComeOutAtOnce()
        {
            ComesOutWithFireDown();
            FrameOn();
            Assert.That(controls.Help.Caught, Is.Null);
            controls.SetFiring(false);
            controls.SetFiring(true);
            FrameOn();
            Assert.That(controls.Help.Caught, Is.SameAs(foe));
        }

        // a frame with the camera where the aim is, before and after
        void FrameOn()
        {
            Turn();
            controls.Step(Frame);
            Turn();
        }

        // degrees between the crosshair and the enemy's middle, to the side
        double Beside() => System.Math.Abs(Right());

        // ... to the right of him
        double Right()
        {
            Vector3 d = foe.ChestPosition - eye.transform.position;
            return GMath.Wrapf(System.Math.Atan2(-d.x, d.z) - session.Wish.Yaw, -System.Math.PI, System.Math.PI) / Deg;
        }

        [Test]
        public void ACrosshairOnTheHeadStaysThereWhileFiringUnderTheRoomsRecoil()
        {
            AssistMatch(12f);
            AimAt(foe.HeadPosition);
            controls.Step(Frame);
            controls.SetFiring(true);
            int on = 0;
            for (int i = 0; i < 60; i++)
            {
                foe.Position += Vector3.right * (1.5f / 60f);       // he walks
                Kicked(0.22 * System.Math.Min(i / 6, 10));
                on += Player.ZoneAt(foe.HeadPosition, 0.0, eye.transform.position, eye.transform.forward) == "head" ? 1 : 0;
            }
            Assert.That(controls.Anchor, Is.EqualTo("head"));
            Assert.That(on, Is.GreaterThanOrEqualTo(57), "of 60 frames");
        }

        [Test]
        public void ATapBesideHimFiresItsOneShotOnceTheCrosshairIsOnHim()
        {
            AssistMatch();
            AimAt(foe.ChestPosition + Vector3.right * 1.1f);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.True);
            controls.SetFiring(true);
            FrameOn();
            controls.SetFiring(false);
            Assert.That(presses, Is.Empty, "the crosshair is not on him yet");
            int frames = 1;
            for (; frames < 7 && presses.Count == 0; frames++)
                FrameOn();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }));
            Assert.That(frames, Is.LessThanOrEqualTo(6), "a tenth of a second at most");
            Assert.That(controls.OnTarget || Beside() < AimHelp.Width(10.0) / Deg, Is.True);
            for (int i = 0; i < 20; i++)
                FrameOn();
            Assert.That(presses.Count, Is.EqualTo(1), "one tap, one shot");
            Assert.That(controls.ShotWait, Is.EqualTo(-1.0));

            // two taps in a row: two shots
            presses.Clear();
            AimAt(foe.ChestPosition + Vector3.right * 1.1f);
            controls.Step(Frame);
            controls.SetFiring(true);
            controls.SetFiring(false);
            controls.SetFiring(true);
            controls.SetFiring(false);
            for (int i = 0; i < 10; i++)
                FrameOn();
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire, MatchButtons.Fire }));
        }

        [Test]
        public void ASightThatOpensTurnsOntoHimOnceAndIsFreeThen()
        {
            AssistMatch();
            AimAt(foe.ChestPosition + Vector3.right * 0.8f);
            controls.Step(Frame);
            controls.ToggleAds();
            for (int i = 0; i < 9; i++)
                FrameOn();
            Assert.That(Beside(), Is.LessThan(0.2));
            double yaw = session.Wish.Yaw;
            for (int i = 0; i < 20; i++)
            {
                foe.Position += Vector3.right * 0.03f;
                FrameOn();
            }
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw), "he walks on, the view stays");
        }

        [Test]
        public void AFrameOfTheHelpAllocatesNothing()
        {
            AssistMatch();
            AimAt(foe.ChestPosition + Vector3.right * 0.8f);
            controls.Step(Frame);
            controls.SetFiring(true);
            for (int i = 0; i < 20; i++)
                Drag(new Vector2(0.5f, -0.5f));
            QuietFrame.AllocatesNothing(() =>
            {
                controls.AddLook(new Vector2(0.5f, -0.5f), true, ViewHeight);
                controls.Step(Frame);
            }, "a frame of the help holding an enemy");
        }

        [Test]
        public void TheTrainingGroundTurnsTheViewAsAMatchDoes()
        {
            // the training ground's player and these controls through the same pictures: the same man seen by the same camera, the
            // same thumb on FIRE (no gun fires: the kick has tests of its own)
            AssistMatch();
            float scale3D = GraphicsLevels.Scale3D;
            var ground = new GameObject("training ground (test)");
            var its = new GameObject("its camera (test)", typeof(Camera)).GetComponent<Camera>();
            its.enabled = false;
            try
            {
                var map = new GreyboxMap();
                Arena arena = Arena.Create(ground.transform, map, GreyboxMap.NewMotionWorld(), its, null, false);
                arena.OnWeaponPicked(Weapons.DEFAULT_PICK);
                Player p = arena.Player;
                Bot b = arena.Bot;
                p.HoldFire = false;
                p.Weapon().Cooldown = 99.0;
                Vector3 home = map.SpawnA + Vector3.right * 12f;
                b.AimYaw = System.Math.PI * 0.5;
                b.Place(home);
                Physics.SyncTransforms();
                for (int k = 0; k < 4; k++)
                {
                    p.SpringTick();
                    p.Rig.CameraRay(out Vector3 from, out _);
                    Vector3 to = (b.ChestPosition() + Vector3.forward * 0.8f - from).normalized;
                    p.AimYaw = System.Math.Atan2(-to.x, to.z);
                    p.AimPitch = System.Math.Asin(to.y);
                    p.ForgetAimHold();
                    p.Tick();
                }
                MatchSelf me = Up();
                me.X = p.Motion.Position.x;
                me.Y = p.Motion.Position.y;
                me.Z = p.Motion.Position.z;
                controls.AssistFighters = new IFighterView[] { b };
                session.Wish.Yaw = p.AimYaw;
                session.Wish.Pitch = p.AimPitch;
                Have(me);
                double most = 0.0, turned = 0.0, walked = 0.0;

                // `pictures` pictures of the thumb moving (x, y) of the screen's height in all while he walks `speed` m/s across
                void Both(string what, int pictures, double x, double y, double speed)
                {
                    var step = new Vector2((float)(x * ViewHeight / pictures), (float)(y * ViewHeight / pictures));
                    for (int i = 0; i < pictures; i++)
                    {
                        walked += speed * Frame;
                        b.Place(home + Vector3.forward * (float)walked);
                        if (step != Vector2.zero)
                        {
                            p.AddLook(step, true, ViewHeight);
                            controls.AddLook(step, true, ViewHeight);
                        }
                        double yaw = p.AimYaw;
                        p.SpringTick();
                        p.Rig.CameraRay(out Vector3 at, out Vector3 along);
                        eye.transform.SetPositionAndRotation(at, Quaternion.LookRotation(along));
                        eye.fieldOfView = (float)p.Rig.Fov;
                        controls.Step(Frame);
                        p.Tick();
                        turned += System.Math.Abs(p.AimYaw - yaw) / Deg;
                        double off = System.Math.Max(System.Math.Abs(GMath.Wrapf(p.AimYaw - session.Wish.Yaw, -System.Math.PI, System.Math.PI)),
                            System.Math.Abs(p.AimPitch - session.Wish.Pitch)) / Deg;
                        most = System.Math.Max(most, off);
                        Assert.That(off, Is.LessThan(0.05), what + ", picture " + i);
                        Assert.That(controls.Help.Caught, Is.SameAs(p.Help.Caught), what + ", picture " + i);
                    }
                }

                void Fire(bool on)
                {
                    p.SetFiring(on);
                    controls.SetFiring(on);
                }

                Both("nothing before FIRE", 30, 0.0, 0.0, -0.6);
                Assert.That(turned, Is.Zero);
                Both("a slow thumb", 30, 0.03, 0.02, 0.0);
                Both("a quick one", 6, -0.06, -0.01, 0.0);
                Fire(true);
                Both("the snap", 8, 0.0, 0.0, 1.0);
                Assert.That(p.Help.Caught, Is.SameAs(b));
                Assert.That(turned, Is.GreaterThan(1.0));
                Both("held as he walks", 40, 0.0, 0.0, 2.5);
                Both("the thumb pulls aside", 20, 0.12, 0.05, 2.5);
                Both("and leaves him", 40, 0.0, 0.0, -2.5);
                Fire(false);
                Both("free, a slow thumb on him", 30, -0.05, 0.03, -1.0);
                Fire(true);
                Both("held again", 30, 0.0, 0.0, 0.0);
                Both("a flick up", 5, 0.0, -0.12, 0.0);
                TestContext.WriteLine("at most " + most.ToString("0.0000", CultureInfo.InvariantCulture) + " degrees apart, "
                    + turned.ToString("0.0", CultureInfo.InvariantCulture) + " turned by the help");
            }
            finally
            {
                controls.AssistFighters = null;
                foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    r.Release();
                    Object.DestroyImmediate(r.gameObject);
                }
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(its.gameObject);
                Physics.SyncTransforms();
                GraphicsLevels.Scale3D = scale3D;
            }
        }

        [Test]
        public void InASnipersScopeTheSignIsRedWhereTheBulletHits([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            AssistMatch(40f);
            Have(Up((byte)OnlineGuns.IndexOf("sniper")));
            Vector3 beside = foe.ChestPosition + Vector3.right * 0.7f;
            AimAt(beside);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.True, "from the hip: the room's own margin");
            controls.ToggleAds();
            for (int i = 0; i < 20; i++)
                FrameOn();
            Assert.That(controls.IsScoped(), Is.True);
            AimAt(beside);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.False, "0.7 m beside him the bullet misses");
            Assert.That(controls.OnTarget, Is.True, "(the spread asks the room's own)");
            foreach (Vector3 at in new[] { foe.ChestPosition, foe.HeadPosition, foe.Position + Vector3.up * 0.4f })
            {
                AimAt(at);
                controls.Step(Frame);
                Assert.That(controls.CrosshairOnTarget, Is.True, "on him, " + at.y + " m up");
            }
            var wall = new GameObject("a low wall (test)", typeof(BoxCollider)) { layer = Layers.World };
            try
            {
                wall.transform.position = foe.Position + new Vector3(0f, 0.4f, -2f);
                wall.transform.localScale = new Vector3(4f, 0.8f, 0.4f);
                Physics.SyncTransforms();
                controls.Step(Frame);
                Assert.That(controls.CrosshairOnTarget, Is.False, "his legs are behind it");
                AimAt(foe.ChestPosition);
                controls.Step(Frame);
                Assert.That(controls.CrosshairOnTarget, Is.True, "over it");
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Physics.SyncTransforms();
            }
        }

        [Test]
        public void ASniperRifleTurnsOntoNobody()
        {
            AssistMatch();
            Have(Up((byte)OnlineGuns.IndexOf("sniper")));
            AimAt(foe.ChestPosition + Vector3.right * 0.8f);
            double yaw = session.Wish.Yaw;
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.False, "red only on him");
            controls.ToggleAds();
            for (int i = 0; i < 20; i++)
                FrameOn();
            controls.ToggleAds();
            controls.SetFiring(true);
            for (int i = 0; i < 20; i++)
                FrameOn();
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw));
        }

        [Test]
        public void WithoutTheRoomsAimRuleTheFirstShotGoesAtOnceAndNoAssistIsAsked()
        {
            AssistMatch(roomAllows: false);
            AimAt(foe.HeadPosition);
            controls.Step(Frame);
            Assert.That(controls.CrosshairOnTarget, Is.True, "the red crosshair shows either way");
            controls.SetFiring(true);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }));
            Assert.That(Held(MatchButtons.Fire), Is.True);
            for (int i = 0; i < 4; i++)
                Drag(new Vector2(0f, -25f));
            Assert.That(Held(MatchButtons.Assist), Is.False);
            Assert.That(controls.DragHeadLeft, Is.EqualTo(0.0));
        }

        [Test]
        public void TheFirstShotWaitsForTheDragThatBeganWithThePressAndAQuickTapStillFires()
        {
            AssistMatch();
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            controls.SetFiring(true);
            Assert.That(controls.ShotWait, Is.EqualTo(0.0));
            Assert.That(presses, Is.Empty, "the first shot waits");
            Assert.That(Held(MatchButtons.Fire), Is.False);
            controls.SetFiring(false);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "released while it waited: the tap fires it");
            presses.Clear();
            controls.SetFiring(true);
            controls.Step(Frame);
            controls.Step(Frame);
            Assert.That(presses, Is.Empty, "0.033 s: under DRAG_SHOT_START");
            controls.Step(Frame);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "no drag: it leaves after DRAG_SHOT_START");
            Assert.That(Held(MatchButtons.Fire), Is.True);
        }

        [Test]
        public void AFlickUpTheHeadArmsTheDragHeadshotAndAsksAssistOncePerFlick()
        {
            AssistMatch();
            AimAt(foe.HeadPosition);
            controls.Step(Frame);
            controls.SetFiring(true);
            for (int i = 0; i < 4; i++)
                Drag(new Vector2(0f, -22f));             // 0.08 of the screen up in 1/15 s
            Assert.That(controls.DragHeadLeft, Is.GreaterThan(0.0), "armed");
            Assert.That(presses, Is.Empty, "the shot waits while the thumb moves");
            for (int i = 0; i < 3 && presses.Count == 0; i++)
                controls.Step(Frame);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "the thumb stopped: the shot leaves");
            Assert.That(Held(MatchButtons.Assist), Is.True, "asked as the drag headshot");

            // the room told the shot: the flick is spent; a rise without the pause asks nothing
            controls.OwnShot(0, 10.0);
            Assert.That(Held(MatchButtons.Assist), Is.False);
            Assert.That(controls.FlickSpentHere, Is.True);
            Drag(new Vector2(0f, -22f));
            Assert.That(Held(MatchButtons.Assist), Is.False, "the same flick");

            // the look still for FLICK_PAUSE ticks, then a new flick: fresh again
            AimAt(foe.HeadPosition);
            controls.ForgetAimHold();
            for (int i = 0; i < MatchControls.FLICK_PAUSE + 1; i++)
                controls.Step(Frame);
            Drag(new Vector2(0f, -22f));
            Assert.That(controls.FlickSpentHere, Is.False, "the pause and a rise: a new flick");
        }

        [Test]
        public void NoAssistIsAskedWhileYourStateSaysTheFlickIsSpent()
        {
            AssistMatch();
            MatchSelf me = Up();
            me.Extra = MeFlags.ExtraFlickSpent;
            Have(me);
            AimAt(foe.HeadPosition);
            controls.Step(Frame);
            controls.SetFiring(true);
            for (int i = 0; i < 4; i++)
                Drag(new Vector2(0f, -22f));
            for (int i = 0; i < 3 && presses.Count == 0; i++)
                controls.Step(Frame);
            Assert.That(presses, Is.EqualTo(new[] { MatchButtons.Fire }), "the shot left");
            Assert.That(Held(MatchButtons.Assist), Is.False, "YOUR STATE +71 bit 1");
        }

        // the crosshair's height over the enemy's chest, degrees: the aim with the room's recoil on it, seen from the camera
        double OverTheChest()
        {
            Vector3 d = (foe.ChestPosition - eye.transform.position).normalized;
            return (session.Wish.Pitch - System.Math.Asin(d.y)) / Deg + controls.Me.RecoilPitchDeg;
        }

        // YOUR STATE with the room's recoil at `pitch` degrees, a frame on
        void Kicked(double pitch)
        {
            MatchSelf me = Up();
            me.RecoilPitchDeg = pitch;
            me.SinceShotS = 0.05;
            controls.StateOverride = me;
            Recoiled(pitch);
            controls.Step(Frame);
            Recoiled(pitch);
        }

        void Recoiled(double pitch)
        {
            session.Wish.Pitch += pitch * Deg;
            Turn();
            session.Wish.Pitch -= pitch * Deg;
        }

        /// Firing on a target the hold takes the room's recoil out of the aim as player.gd's _apply_recoil does the gun's climb
        /// (all but RECOIL_SHOW, never over the climb's top): the crosshair stays on the body, where the room shoots; between
        /// two shots the aim does not rise (the room's flick rule would take it for the thumb); after the burst it comes back
        /// to the hold with the recoil and does not sink under it.
        [Test]
        public void TheHoldOnATargetTakesTheRoomsRecoilOutOfTheAimAndGivesItBack([Values] bool oldHelp)
        {
            Feel.OldHelp = oldHelp;
            AssistMatch(15f);
            AimAt(foe.ChestPosition);
            controls.Step(Frame);
            controls.SetFiring(true);
            for (int i = 0; i < 12; i++)
                Kicked(0.0);
            Assert.That(presses.Count, Is.EqualTo(1), "the first shot left");
            Assert.That(OverTheChest(), Is.EqualTo(0.0).Within(0.01), "held on the chest");
            double neck = (System.Math.Asin((foe.HeadPosition - Vector3.up * 0.13f - eye.transform.position).normalized.y)
                - System.Math.Asin((foe.ChestPosition - eye.transform.position).normalized.y)) / Deg;

            // a burst's recoil growing shot by shot: at each the crosshair is still on the body
            double highest = 0.0;
            for (int shot = 1; shot <= 10; shot++)
            {
                double recoil = 0.22 * shot;
                for (int i = 0; i < 6; i++)
                {
                    double pitch = session.Wish.Pitch;
                    Kicked(recoil);
                    highest = System.Math.Max(highest, OverTheChest());
                    if (i > 0)
                        Assert.That(session.Wish.Pitch, Is.LessThanOrEqualTo(pitch + 1e-5), "shot " + shot + ": the aim rises between two shots");
                }
                Assert.That(OverTheChest(), Is.LessThanOrEqualTo(0.6 * recoil + 0.02), "at most RECOIL_SHOW of it shows");
                Assert.That(controls.CrosshairOnTarget, Is.True, "shot " + shot);
            }
            TestContext.WriteLine("2.2 degrees of recoil, the crosshair at most " + highest + " over the chest; the head band " + neck + " over it");
            Assert.That(highest, Is.InRange(0.1, 0.8 * neck + 0.05), "it climbs, and not over the climb's top");

            controls.SetFiring(false);
            double lowest = 0.0, last = 0.0;
            for (double recoil = 2.2; recoil > 1e-4; recoil *= System.Math.Exp(-9.0 / 60.0))
            {
                Kicked(recoil);
                lowest = System.Math.Min(lowest, OverTheChest());
                last = OverTheChest();
            }
            Assert.That(lowest, Is.GreaterThan(-0.1), "it settles onto the hold and not under it");
            Assert.That(last, Is.EqualTo(0.0).Within(0.1));
        }

        /// With no target the room's climb shows whole, and nothing is taken out of the aim.
        [Test]
        public void WithNoTargetTheAimIsLeftToTheThumbUnderTheRoomsRecoil()
        {
            AssistMatch(15f);
            foe.Up = false;
            AimAt(foe.ChestPosition);
            double pitch = session.Wish.Pitch;
            controls.Step(Frame);
            controls.SetFiring(true);
            foreach (double recoil in new[] { 0.5, 1.0, 1.5, 1.2, 0.6, 0.0 })
                Kicked(recoil);
            Assert.That(session.Wish.Pitch, Is.EqualTo(pitch));
            Assert.That(controls.ClimbShown, Is.EqualTo(0.0));
        }

        /// A shown fighter for the assist: its feet, the head and chest at a standing fighter's heights.
        sealed class Body : IFighterView, IHudFighterView
        {
            public bool Up = true;
            public string DisplayName => "FOE";
            public bool IsPlayer => false;
            public bool Alive => Up;
            public float Hp => 200f;
            public int Team => -1;
            public string PlayerId => "";
            public Vector3 Position { get; set; }
            public float DrawnYawGodot => 0f;
            public float HpMax => 200f;
            public bool Healing => false;
            public float HealLeft => 0f;
            public Vector3 HeadPosition => Position + Vector3.up * OnlineFighterView.HEAD_Y;
            public Vector3 ChestPosition => Position + Vector3.up * OnlineFighterView.CHEST_Y;
            public float AimYawGodot => 0f;
            public Vector3 Velocity { get; set; }
        }

        /// autoload/audio.gd as the controls call it: "Play name db".
        sealed class HeardSounds : IAudio
        {
            public readonly List<string> Calls = new List<string>();

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) =>
                Calls.Add("Play " + soundName + " " + volumeDb.ToString(CultureInfo.InvariantCulture));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Calls.Add("PlayAt " + soundName + " " + volumeDb.ToString(CultureInfo.InvariantCulture));

            public void PlayMusic(string soundName, double volumeDb = -3.0) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
            public void StopAmbience() { }
        }
    }
}
