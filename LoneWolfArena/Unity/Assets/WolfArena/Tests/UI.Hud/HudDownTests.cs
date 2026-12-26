// HUD, the player knocked down in DUO and SQUAD (HUD.Down.cs): one soft edge in place of three, the fight's buttons and the gun's panel out
// in three steps, CALL where FIRE was, the sign his side sees beat for it, and BACK UP. A stand-in SQUAD (FakeTeamArena) whose talk is
// FakeNetLink.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudDownTests
    {
        /// Half an em a letter: widths without fonts.
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        /// A phone that keeps how long each buzz was.
        sealed class Phone : IPlatform
        {
            public readonly List<int> Buzzes = new List<int>();
            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => tag == "mobile";
            public void Vibrate(int ms) => Buzzes.Add(ms);
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(System.Action<bool> done) => done?.Invoke(false);
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "";
            public string ArchitectureName => "";
            public bool PerAppIds() => false;
        }

        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        static readonly Vector2 Screen = new Vector2(1280f, 720f);
        static readonly string[] Fight = { "fire_r", "scope", "jump", "crouch", "prone", "sprint", "medkit", "wall", "grenade", "reload", "swap" };
        static readonly string[] Deeds = { "SetFiring True", "ToggleAds", "DoJump", "ToggleCrouch", "ToggleProne", "DoReload", "SelectWeapon", "UseMedkit", "UseShield", "UseGrenade", "PutAwayItem" };
        static readonly string OutCall = "SendQuick " + GV.Str(HudNetRules.DOWN_HERE) + " TEAM";

        ScriptedTouchSource source;
        HUD hud;
        FakeKitControls player;
        FakeTeamArena arena;
        FakeNetLink link;
        readonly List<FakeTeamFighter> slots = new List<FakeTeamFighter>();

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = Screen;
            hud.Game = new GameState(new NoFiles(), null, null, null);
            hud.ReloadLayout();
            arena = new FakeTeamArena { TeamSizeNow = 4 };
            slots.Clear();
            for (int i = 0; i < 8; i++)
            {
                var f = new FakeTeamFighter { Name = "P" + GV.Str(i), TeamNow = i < 4 ? 0 : 1 };
                slots.Add(f);
                (i < 4 ? arena.Blue : arena.Orange).Add(f);
            }
            slots[0].Me = true;
            player = new FakeKitControls { FighterNow = slots[0] };
            link = new FakeNetLink { Multi = true, Mates = 3, Me = "id0" };
            for (int i = 0; i < 8; i++)
                link.Roster.Add(new GDict { ["id"] = "id" + GV.Str(i), ["name"] = slots[i].Name, ["team"] = (long)slots[i].TeamNow });
            Bind(true);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        /// Against people (`online`), or bots alone.
        void Bind(bool online)
        {
            arena.OnlineNow = online;
            hud.NetLink = online ? link : null;
            hud.Bind(player, arena);
            hud.Team.Metrics = new RecordingCanvas(new HalfEm());
        }

        void Wait(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += 1.0 / 60.0)
            {
                hud.PollTouches(Space);
                hud.Process(1f / 60f);
            }
        }

        void Tap(Vector2 at)
        {
            source.Down(0, Space.ToScreen(at));
            Wait(0.01);
            source.Up(0);
            Wait(0.01);
        }

        void Knock()
        {
            slots[0].KnockedNow = true;
            player.HpNow = slots[0].HpNow = 0f;
        }

        void Up(float help)
        {
            if (help > 0f)
            {
                arena.ReviveNow[slots[0]] = help;
                Wait(0.05);
                arena.ReviveNow.Clear();
            }
            slots[0].KnockedNow = false;
            player.HpNow = slots[0].HpNow = 60f;
        }

        Vector2 Middle(string id)
        {
            GVec2 at = HudLayout.Center((GDict)hud.Layout[id], new GVec2(Screen.x, Screen.y));
            return new Vector2(at.x, at.y);
        }

        List<CanvasCall> Drawn()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            hud.Team.DrawOn(canvas);
            return new List<CanvasCall>(canvas.Calls);
        }

        bool Says(string text) => Drawn().Exists(c => c.Op == "draw_string" && (string)c["text"] == text);

        /// How solid the disc round `at` is.
        float Solid(Vector2 at)
        {
            float most = 0f;
            foreach (CanvasCall c in Drawn())
                if (c.Op == "draw_circle" && Vector2.Distance((Vector2)c["position"], at) < 1f)
                    most = Mathf.Max(most, ((Color)c["color"]).a);
            return most;
        }

        /// The sides of the screen that glow now: their colour at the edge, and how deep each goes in.
        List<(Color Col, float Deep)> Glows()
        {
            var found = new List<(Color, float)>();
            foreach (CanvasCall c in Drawn())
            {
                if (c.Op != "draw_polygon")
                    continue;
                var at = (Vector2[])c["points"];
                Vector2 lo = at[0], hi = at[0];
                Color col = default;
                for (int i = 0; i < at.Length; i++)
                {
                    lo = Vector2.Min(lo, at[i]);
                    hi = Vector2.Max(hi, at[i]);
                    Color k = ((Color[])c["colors"])[i];
                    col = k.a > col.a ? k : col;
                }
                Vector2 big = hi - lo;
                if (big.x >= Screen.x - 1f || big.y >= Screen.y - 1f)
                    found.Add((col, Mathf.Min(big.x, big.y)));
            }
            return found;
        }

        static bool Like(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.01f;

        int Calls => link.Log.FindAll(l => l == OutCall).Count;

        // ------------------------------------------------------------------------------------------- what he sees

        /// Down his health is 0, the flood takes his life many times a second and he bleeds: three red edges beat over each other, and
        /// the fight behind them was not to be seen.
        [Test]
        public void DownThereIsOneSoftEdgeAndAfterASecondItStandsStill()
        {
            Knock();
            Wait(0.02);
            var seen = new HashSet<float>();
            for (int i = 0; i < 12; i++)
            {
                player.Hurt(1f, Vector3.zero, false, null);
                Wait(0.05);
                List<(Color Col, float Deep)> now = Glows();
                Assert.That(now.Count, Is.EqualTo(4), "one edge, its four sides");
                foreach ((Color col, float deep) in now)
                {
                    Assert.That(Like(col, UiKit.DANGER), Is.True);
                    Assert.That(col.a, Is.InRange(0.079f, 0.161f));
                    Assert.That(deep, Is.EqualTo(72f).Within(0.5f));
                }
                seen.Add(now[0].Col.a);
            }
            Assert.That(seen.Count, Is.GreaterThan(4), "it beats as he goes down");
            Wait(0.5);
            float still = Glows()[0].Col.a;
            Assert.That(still, Is.EqualTo(0.08f).Within(0.001f));
            Wait(0.7);
            Assert.That(Glows()[0].Col.a, Is.EqualTo(still), "and stands still then");
            player.Hurt(20f, Vector3.zero, false, slots[5]);
            Assert.That(Glows().Count, Is.EqualTo(8), "a hit is seen as ever");
        }

        [Test]
        public void OnHisFeetLowHealthTakesLessOfThePictureThanAHit()
        {
            player.HpNow = 20f;
            Wait(0.1);
            Assert.That(Glows().Count, Is.EqualTo(4));
            Assert.That(Glows()[0].Deep, Is.EqualTo(720f * 0.14f).Within(1f));
            Assert.That(Glows()[0].Col.a, Is.LessThan(0.29f));
            player.Hurt(60f, Vector3.zero, false, slots[5]);
            Assert.That(Glows()[0].Deep, Is.EqualTo(720f * 0.24f).Within(1f));
        }

        [Test]
        public void TheFightsButtonsGoOutInThreeStepsAndComeBackSo()
        {
            Bind(false);
            hud.Game.Settings["freelook_button"] = true;
            Wait(0.1);
            float up = Solid(Middle("jump")), eye = Solid(Middle("freelook"));
            Assert.That(up, Is.GreaterThan(0.2f));
            Assert.That(eye, Is.GreaterThan(0.2f));
            foreach (bool down in new[] { true, false })
            {
                if (down)
                    Knock();
                else
                    Up(0f);
                var steps = new List<float>();
                for (int i = 0; i < 30; i++)
                {
                    Wait(0.01);
                    float now = Solid(Middle("jump"));
                    if (steps.Count == 0 || Mathf.Abs(steps[steps.Count - 1] - now) > 1e-4f)
                        steps.Add(now);
                    Assert.That(Solid(Middle("freelook")), Is.EqualTo(eye).Within(1e-4f), "the eye works as ever");
                }
                Assert.That(steps.Count, Is.InRange(3, 4), down ? "out" : "back");
                Assert.That(steps[steps.Count - 1], Is.EqualTo(down ? 0f : up).Within(1e-4f));
                foreach (string id in Fight)
                    Assert.That(Solid(Middle(id)) > 0.05f, Is.EqualTo(!down), id);
            }
        }

        [Test]
        public void DownNoButtonOfTheFightTakesATouch()
        {
            hud.Game.Settings["freelook_button"] = true;
            Knock();
            Wait(0.5);
            player.Log.Clear();
            foreach (string id in Fight)
            {
                Assert.That(hud.ButtonVisible(id), Is.False, id);
                Tap(Middle(id));
            }
            GRect2 main = HudLayout.WeaponMain((GDict)hud.Layout["weapons"], new GVec2(Screen.x, Screen.y));
            Tap(new Vector2(main.position.x + main.size.x * 0.5f, main.position.y + main.size.y * 0.5f));
            Assert.That(player.Log.FindAll(l => System.Array.Exists(Deeds, d => l.StartsWith(d, System.StringComparison.Ordinal))), Is.Empty);
            Assert.That(player.Log, Does.Contain("LookBegin"), "the thumb turns the view there");
            Assert.That(hud.ButtonVisible("freelook") && hud.ButtonVisible("settings"), Is.True);
        }

        // ------------------------------------------------------------------------------------------- CALL

        [Test]
        public void AgainstBotsAloneThereIsNoCall()
        {
            Bind(false);
            Knock();
            Wait(1.0);
            Assert.That(Says("CALL"), Is.False);
            Assert.That(float.IsPositiveInfinity(hud.ButtonDistance(Middle("fire_r"))), Is.True);
        }

        /// The first call goes by itself; the button calls again, five seconds after the last.
        [Test]
        public void TheFirstCallGoesByItselfAndTheNextOnesFromOneButtonWhereFireWas()
        {
            Wait(0.1);
            Assert.That(Says("CALL"), Is.False);
            Knock();
            Wait(0.2);
            Assert.That(Calls, Is.EqualTo(1));
            Assert.That(Says("CALL"), Is.False, "not yet: a finger that was shooting is still there");
            Wait(0.2);
            Assert.That(Says("CALL"), Is.True);
            Assert.That(Solid(Middle("fire_r")), Is.GreaterThan(0.6f));
            Tap(Middle("fire_r"));
            Wait(4.0);
            Assert.That(Calls, Is.EqualTo(1), "he has just called");
            Wait(1.0);
            Tap(Middle("fire_r"));
            Wait(0.1);
            Assert.That(Calls, Is.EqualTo(2));
            Up(0.97f);
            Wait(0.5);
            Assert.That(Says("CALL"), Is.False);
            Assert.That(hud.ButtonVisible("fire_r"), Is.True);
        }

        /// Eight seconds, nobody with him and no call of his own since the first: it goes once more by itself.
        [Test]
        public void NobodyCameSoItGoesOnceMoreByItself()
        {
            Knock();
            Wait(7.8);
            Assert.That(Calls, Is.EqualTo(1));
            Wait(0.4);
            Assert.That(Calls, Is.EqualTo(2));
            Wait(20.0);
            Assert.That(Calls, Is.EqualTo(2), "and that is all");
            Up(0f);
            Wait(1.0);

            // somebody is at it then: only when he has left him again
            Knock();
            Wait(6.0);
            arena.ReviveNow[slots[0]] = 0.1f;
            Wait(4.0);
            Assert.That(Calls, Is.EqualTo(3));
            arena.ReviveNow.Clear();
            Wait(0.2);
            Assert.That(Calls, Is.EqualTo(4));
            Up(0f);
            Wait(1.0);

            // he has called himself
            Knock();
            Wait(5.5);
            Tap(Middle("fire_r"));
            Wait(10.0);
            Assert.That(Calls, Is.EqualTo(6));
        }

        /// SETTINGS, AUTO CALLS off: nothing goes by itself, the button is there.
        [Test]
        public void WithAutoCallsOffOnlyTheButtonCalls()
        {
            hud.Game.Settings["auto_calls"] = false;
            Knock();
            Wait(9.0);
            Assert.That(Calls, Is.EqualTo(0));
            Tap(Middle("fire_r"));
            Wait(0.1);
            Assert.That(Calls, Is.EqualTo(1));
        }

        /// A finger that held FIRE as he fell, and one that came down in the moment after, never call.
        [Test]
        public void AFingerThatWasShootingNeverCalls()
        {
            source.Down(0, Space.ToScreen(Middle("fire_r")));
            Wait(0.1);
            Assert.That(player.Log, Does.Contain("SetFiring True"));
            Knock();
            Wait(6.0);
            source.Move(0, Space.ToScreen(Middle("fire_r") + new Vector2(6f, 4f)));
            Wait(0.1);
            source.Up(0);
            Wait(0.1);
            Assert.That(Calls, Is.EqualTo(1), "the first one alone, which goes by itself");
            Up(0f);
            Wait(1.0);
            Knock();
            Wait(0.2);
            Tap(Middle("fire_r"));
            Wait(5.5);
            Assert.That(Calls, Is.EqualTo(2));
        }

        /// The chat takes a line every two seconds: a call that comes too soon goes out when it can, once.
        [Test]
        public void ACallThatTheChatDoesNotTakeYetGoesOutALittleLater()
        {
            link.Answer = "WAIT";
            Knock();
            Wait(1.0);
            Assert.That(hud.Net.Feed.Count, Is.EqualTo(0));
            link.Answer = "";
            Wait(0.5);
            int tried = Calls;
            Wait(2.0);
            Assert.That(Calls, Is.EqualTo(tried), "once it is out, it is out");
            Assert.That(hud.Net.Feed.Count, Is.EqualTo(1));
        }

        /// With the chat off his side gets the mark at his feet: that is no chat.
        [Test]
        public void WithTheChatOffTheCallIsAMarkAtHisFeet()
        {
            link.Answer = "OFF";
            link.MarkerAnswer = "";
            slots[0].At = new Vector3(3f, 0f, -7f);
            Knock();
            Wait(1.0);
            Assert.That(link.Log.FindAll(l => l == "SendMarker").Count, Is.EqualTo(1));
            Assert.That(link.MarkedAt, Is.EqualTo(slots[0].At));
            Assert.That(hud.Net.Feed.Count, Is.EqualTo(0));
        }

        /// A mate who calls: his sign beats for two seconds, and nobody else's does; an enemy's words make none beat.
        [Test]
        public void AMatesSignBeatsForHisCall()
        {
            link.Say("DOWN HERE", "id2", true);
            for (int n = 1; n <= 4; n++)
                Assert.That(hud.Net.CallBeat(n) >= 0.0, Is.EqualTo(n == 3), "member " + n);
            Wait(1.9);
            Assert.That(hud.Net.CallBeat(3), Is.InRange(0.0, 1.0));
            Wait(0.2);
            Assert.That(hud.Net.CallBeat(3), Is.EqualTo(-1.0));
            link.Say("DOWN HERE", "id6");
            for (int n = 0; n <= 8; n++)
                Assert.That(hud.Net.CallBeat(n), Is.EqualTo(-1.0), "an enemy's");
        }

        // ------------------------------------------------------------------------------------------- up again

        [Test]
        public void HelpedUpHeIsToldSoWithATealEdgeAndWithABuzz()
        {
            var phone = new Phone();
            Services.Register<IPlatform>(phone);
            try
            {
                hud.Game.Settings["vibrate_damage"] = true;
                Knock();
                Wait(1.0);
                Assert.That(phone.Buzzes, Is.EqualTo(new[] { 80 }));
                Up(0.97f);
                Wait(0.05);
                Assert.That(phone.Buzzes, Is.EqualTo(new[] { 80, 40 }));
                Assert.That(Says("BACK UP"), Is.True);
                List<(Color Col, float Deep)> edge = Glows().FindAll(g => Like(g.Col, UiKit.ACCENT));
                Assert.That(edge.Count, Is.EqualTo(4));
                Assert.That(edge[0].Col.a, Is.InRange(0.15f, 0.25f));
                Wait(0.5);
                Assert.That(Glows().Exists(g => Like(g.Col, UiKit.ACCENT)), Is.False);
                Assert.That(Says("BACK UP"), Is.True);
                Wait(0.8);
                Assert.That(Says("BACK UP"), Is.False);
                Knock();
                Wait(1.0);
                Up(0f);                                      // (a new round stands him up)
                Wait(0.05);
                Assert.That(Says("BACK UP"), Is.False);
                Assert.That(phone.Buzzes, Is.EqualTo(new[] { 80, 40, 80 }));
            }
            finally
            {
                Services.Reset();
            }
        }
    }
}
