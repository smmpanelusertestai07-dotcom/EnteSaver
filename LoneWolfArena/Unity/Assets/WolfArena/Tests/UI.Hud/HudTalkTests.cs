// sp-voice lane, tests only (EditMode, WolfArena.UI.Hud.Tests): the speaking indicator in the match HUD (UNITY ONLY,
// an owner change: whoever talks on voice shows it with a vibration-like look). The online HUD's mic button buzzes with
// sound rings while this phone's voice goes out; the rows of the players speaking under the voice buttons buzz with
// theirs (Godot's rows and bars as ported while nobody talks); the team list's row of a member talking buzzes (its
// number box and name, rings round the box). Android's animation scale 0: nothing moves. A frame allocates nothing (the
// frames of HudNetTests' and HudTeamTests' fixtures, with the voice going).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudTalkTests
    {
        const float FRAME = 1f / 60f;

        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        HUD hud;
        GameState game;
        FakeVoice voice;
        FakeNetLink link;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Services.Register<IUiFonts>(new UiFonts());
            HudLayout.Inset = GVec2.ZERO;
            CalmMotion.Forced = false;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            CalmMotion.Forced = null;
            HudLayout.Inset = GVec2.ZERO;
            Services.Reset();
        }

        /// The online HUD of a squad match: this phone "me", a mate "m2" (Ann) and an enemy "e1" (Zed) on the voice.
        HudNet OnlineHud()
        {
            voice = new FakeVoice(game);
            link = new FakeNetLink { VoiceNow = voice, Multi = true };
            link.Roster.Add(new GDict { ["id"] = "me", ["name"] = "Me", ["team"] = 0L });
            link.Roster.Add(new GDict { ["id"] = "m2", ["name"] = "Ann", ["team"] = 0L });
            link.Roster.Add(new GDict { ["id"] = "e1", ["name"] = "Zed", ["team"] = 1L });
            hud.NetLink = link;
            hud.Bind(new FakeControls(), new FakeArena { OnlineNow = true });
            hud.Net.Metrics = new RecordingCanvas(new HalfEm());
            return hud.Net;
        }

        static RecordingCanvas Drawn(Action<ICanvas2D> draw)
        {
            var rc = new RecordingCanvas(new HalfEm());
            draw(rc);
            return rc;
        }

        static int Count(RecordingCanvas rc, string op) => rc.Calls.Count(c => c.Op == op);

        /// What the speaking indicators draw of a picture: its rings and shaken icons (the rest of the HUD has its own
        /// clocks).
        static string Indicators(RecordingCanvas rc) =>
            string.Join("|", rc.Calls.Where(c => c.Op == "draw_arc" || c.Op == "draw_set_transform").Select(c => c.ToString()));

        static void Run(HudNet net, double seconds)
        {
            int n = (int)Math.Round(seconds / FRAME);
            for (int i = 0; i < n; i++)
                net.Tick(FRAME);
        }

        [Test]
        public void TheMicButtonBuzzesWithMyVoiceAndSettles()
        {
            HudNet net = OnlineHud();
            Run(net, 0.2);
            RecordingCanvas silent = Drawn(net.DrawOn);
            Assert.That(net.TalkOf(HudNetRules.ME)?.Active ?? false, Is.False);
            voice.Talking.Add(HudNetRules.ME);
            Run(net, 0.2);
            Assert.That(net.TalkOf(HudNetRules.ME).Active, Is.True, "this phone's voice goes out (a voice without levels: speaking)");
            RecordingCanvas talking = Drawn(net.DrawOn);
            Assert.That(Count(talking, "draw_set_transform"), Is.GreaterThan(Count(silent, "draw_set_transform")), "the mic drawn buzzing");
            Assert.That(Count(talking, "draw_arc"), Is.GreaterThan(Count(silent, "draw_arc")), "sound rings round it (and the YOU row's)");
            Assert.That(Drawn(net.DrawOn).Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]), Does.Contain("YOU"),
                "Godot's row of the players speaking: YOU first");
            voice.Talking.Clear();
            Run(net, 0.35);
            Assert.That(net.TalkOf(HudNetRules.ME).Active, Is.False, "settled 0.3 s after the voice stopped");
            Assert.That(Count(Drawn(net.DrawOn), "draw_set_transform"), Is.EqualTo(Count(silent, "draw_set_transform")));
        }

        [Test]
        public void ASpeakersRowBuzzesAndNobodysLooksAsPorted()
        {
            HudNet net = OnlineHud();
            Run(net, 0.1);
            string still = Indicators(Drawn(net.DrawOn));
            voice.Talking.Add("m2");
            Run(net, 0.2);
            Assert.That(net.TalkOf("m2").Active, Is.True);
            Assert.That(net.TalkOf("e1").Active, Is.False, "only who talks");
            RecordingCanvas rc = Drawn(net.DrawOn);
            Assert.That(rc.Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]), Does.Contain("Ann"));
            Assert.That(Count(rc, "draw_arc"), Is.GreaterThanOrEqualTo(1), "a sound ring round the row's mark");
            voice.Talking.Clear();
            Run(net, 0.35);
            Assert.That(Indicators(Drawn(net.DrawOn)), Is.EqualTo(still), "nobody talking: the HUD as before (hud_net.gd's rows, the mic button)");
        }

        [Test]
        public void CalmKeepsTheHudStill()
        {
            CalmMotion.Forced = true;
            HudNet net = OnlineHud();
            voice.Talking.Add(HudNetRules.ME);
            voice.Talking.Add("m2");
            Run(net, 0.2);
            string first = Indicators(Drawn(net.DrawOn));
            Assert.That(first, Is.Not.Empty, "(they show)");
            for (int i = 0; i < 30; i++)
            {
                net.Tick(FRAME);
                Assert.That(Indicators(Drawn(net.DrawOn)), Is.EqualTo(first), "the animation scale at 0: the same picture every frame (a steady ring, nothing shaken)");
            }
        }

        [Test]
        public void MyTeamRowBuzzesWhileMyVoiceGoesOut()
        {
            var arena = new FakeTeamArena { TeamSizeNow = 4 };
            var me = new FakeTeamFighter { Name = "P0", TeamNow = 0, Me = true, HpNow = 100f };
            arena.Blue.Add(me);
            arena.Blue.Add(new FakeTeamFighter { Name = "P1", TeamNow = 0 });
            hud.Bind(new FakeKitControls { FighterNow = me }, arena);
            hud.Team.Metrics = new RecordingCanvas(new HalfEm());
            hud.Team.Tick(FRAME);
            string before = string.Join("|", Drawn(hud.Team.DrawOn).Calls.Select(c => c.ToString()));
            voice = new FakeVoice(game);
            hud.NetLink = new FakeNetLink { VoiceNow = voice };
            hud.Team.Tick(FRAME);
            Assert.That(string.Join("|", Drawn(hud.Team.DrawOn).Calls.Select(c => c.ToString())), Is.EqualTo(before),
                "with the voice on and nobody talking: the list as before");
            voice.Talking.Add(HudNetRules.ME);              // (a bot's row, P1, never: no player id)
            int arcs = 0, moved = 0;
            for (int i = 0; i < 20; i++)
            {
                hud.Team.Tick(FRAME);
                RecordingCanvas rc = Drawn(hud.Team.DrawOn);
                arcs = Math.Max(arcs, Count(rc, "draw_arc"));
                if (string.Join("|", rc.Calls.Select(c => c.ToString())) != before)
                    moved++;
            }
            Assert.That(arcs, Is.GreaterThanOrEqualTo(1), "sound rings round the number box");
            Assert.That(moved, Is.GreaterThan(10), "the row buzzes");
            voice.Talking.Clear();
            for (int i = 0; i < 25; i++)
                hud.Team.Tick(FRAME);
            Drawn(hud.Team.DrawOn);
            Assert.That(string.Join("|", Drawn(hud.Team.DrawOn).Calls.Select(c => c.ToString())), Is.EqualTo(before), "settled");
        }

        [Test]
        public void AFrameWithTheVoiceGoingAllocatesNothing()
        {
            HudNet net = OnlineHud();
            voice.Talking.Add(HudNetRules.ME);
            voice.Talking.Add("m2");
            var canvas = new RecordingCanvas(new HalfEm());
            Run(net, 0.2);
            net.DrawOn(canvas);
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                    net.Tick(FRAME);
            }, Is.Not.AllocatingGCMemory(), "60 frames of the online HUD's speaking indicators (the drawing is the canvas's)");
            Assert.That(net.TalkOf("m2").Active && net.TalkOf(HudNetRules.ME).Active, Is.True);
        }
    }
}
