// EditMode tests of the words on the match's screen (cross lane): the moments that bring the most of them at once, on the three
// shapes a phone's screen has, drawn with the game's own fonts. No word stands on another one, on a button, on the gun's panel or
// on the crosshair's middle, none leaves the screen, no plate covers a button, and each word is read before a white wall of the
// hall as before a black one. Damage numbers and the minimap's letters belong to the world and are left out; the names over the
// mates' heads too, but that they give way to the words over the middle.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudWordsTests
    {
        static readonly Vector2[] Shapes = { new Vector2(1280f, 720f), new Vector2(1600f, 720f), new Vector2(1680f, 720f) };
        /// Two names of sixteen letters: as long as a player's name gets.
        const string MINE = "STONEEAGLE_00057", THEIRS = "MORNINGRAIN_2024";
        /// The canvases whose words are read here; every other one of the HUD's own is a button (or the stick).
        static readonly string[] Written = { "Hud Aim", "Hud Gun", "Hud Info", "Hud Over", "TeamList", "TeamOver", "HudNetLines" };
        /// Two of them name men in the men's own colours, a line each: read at 3 to 1, as large letters are.
        static readonly string[] Lists = { "TeamList", "HudNetLines" };

        /// A word on the glass: where its capitals stand, its letters, and what is under it on its own canvas.
        sealed class Word
        {
            public string Canvas, Text;
            public Rect Box;
            public int Size, Rim;           // the letters' size and the width of their dark outline
            public Color Ink;
            public CanvasCall[] Under;
            public int Layer;               // (a later canvas lies over an earlier one)
        }

        UiFonts fonts;
        HudFight fight;
        FightSide side;
        readonly List<Word> words = new List<Word>(), tags = new List<Word>();
        readonly List<(string Id, Vector2 C, float R)> controls = new List<(string, Vector2, float)>(), talk = new List<(string, Vector2, float)>();
        readonly List<(string Id, Rect R)> panels = new List<(string, Rect)>();
        readonly List<(Rect R, int Layer)> plates = new List<(Rect, int)>();

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        [TearDown]
        public void EndTheMatch()
        {
            fight?.Dispose();
            fight = null;
        }

        /// A match with names as long as they get, in `phase`.
        void Begin(bool squad, int phase)
        {
            fight = new HudFight(fonts, squad, 1);
            side = fight.Sides[0];
            side.Me.Name = MINE;
            side.Enemy.Name = THEIRS;
            side.Arena.PhaseNow = phase;
            side.Arena.StageLeftNow = 95f;
            Wait(0.1);
        }

        /// `seconds` of the match go by.
        void Wait(double seconds)
        {
            for (; seconds > 1e-6; seconds -= 0.1)
                side.Hud.Process((float)Math.Min(seconds, 0.1));
        }

        // ------------------------------------------------------------------------------------------- what is on the glass

        /// Everything the HUD shows now on a screen of `shape`.
        void Look(Vector2 shape)
        {
            HUD hud = side.Hud;
            hud.Size = shape;                                    // (its frame takes the screen's)
            var vs = new GVec2(shape.x, shape.y);
            words.Clear();
            tags.Clear();
            controls.Clear();
            talk.Clear();
            panels.Clear();
            plates.Clear();
            int layer = 0;
            List<Canvas2D> all = HudRedrawTests.Canvases(hud);
            Canvas2D over = all.Find(c => c.name == "Hud Over");
            over.DrawTo(new RecordingCanvas(over.Metrics) { Size = shape });      // (the picture before: what gives way to these words)
            foreach (Canvas2D c in all)
            {
                layer++;
                if (c.name == "MinimapCanvas" || c.name == "Panels")
                    continue;
                var ci = new RecordingCanvas(c.Metrics) { Size = shape };
                c.DrawTo(ci);
                if (ci.Calls.Count == 0)
                    continue;
                int before = words.Count;
                Read(c.name, ci, layer);
                if (c.name == "Team")
                {
                    tags.AddRange(words.Skip(before));
                    words.RemoveRange(before, words.Count - before);
                    continue;
                }
                if (c.name == "Hud Gun")
                {
                    var w = (GDict)hud.Layout["weapons"];
                    panels.Add(("the gun's panel", Of(HudLayout.WeaponMain(w, vs))));
                    for (int i = 0; i < 3; i++)
                        panels.Add(("gun tile " + (i + 1), Of(HudLayout.WeaponSlot(w, vs, i))));
                }
                else if (c.name.StartsWith("Hud ", StringComparison.Ordinal) && Array.IndexOf(Written, c.name) < 0)
                {
                    string id = c.name == "Hud Stick" ? "joystick" : c.name.Substring(4);
                    var w = (GDict)hud.Layout[id];
                    GVec2 at = HudLayout.Center(w, vs);
                    controls.Add((id, new Vector2(at.x, at.y), (float)HudLayout.Radius(w, vs)));
                }
            }
            foreach (HudNet.NetButton b in hud.Net.ButtonCenters())
                talk.Add((b.Id, b.C, hud.Net.Radius(b.Id)));
            panels.Add(("the minimap", Of(HudLayout.MinimapRect((GDict)hud.Layout["minimap"], vs))));
        }

        static Rect Of(GRect2 r) => new Rect(r.position.x, r.position.y, r.size.x, r.size.y);

        /// The words `ci` was told to draw, and the plates of the bands and the cards.
        void Read(string canvas, RecordingCanvas ci, int layer)
        {
            bool plated = Array.IndexOf(Written, canvas) >= 0 && canvas != "Hud Aim" && canvas != "Hud Gun";
            Vector2 at = Vector2.zero, by = Vector2.one;
            int rim = 0;
            for (int i = 0; i < ci.Calls.Count; i++)
            {
                CanvasCall k = ci.Calls[i];
                switch (k.Op)
                {
                    case "draw_set_transform":
                        at = (Vector2)k["position"];
                        by = (Vector2)k["scale"];
                        break;
                    case "reset_transform":
                        at = Vector2.zero;
                        by = Vector2.one;
                        break;
                    case "draw_rect":
                        if (plated && (bool)k["filled"] && ((Color)k["color"]).a >= 0.5f && ((Rect)k["rect"]).width < ci.Size.x * 0.99f)
                            plates.Add(((Rect)k["rect"], layer));
                        break;
                    case "draw_string_outline":
                        rim = (int)k["size"];
                        break;
                    case "draw_string":
                    {
                        var text = (string)k["text"];
                        int fs = (int)k["font_size"];
                        var pos = (Vector2)k["pos"];
                        var ink = (Color)k["modulate"];
                        float w = ci.StringWidth((string)k["font"], text, fs), h = fs * 0.68f;     // (a capital's height)
                        if (ink.a >= 0.25f && text.Trim() != "")
                            words.Add(new Word
                            {
                                Canvas = canvas, Text = text, Size = fs, Rim = rim, Ink = ink,
                                Box = new Rect(at.x + by.x * pos.x, at.y + by.y * (pos.y - h), by.x * w, by.y * h),
                                Under = ci.Calls.GetRange(0, i).ToArray(), Layer = layer,
                            });
                        rim = 0;
                        break;
                    }
                }
            }
        }

        static bool Meet(Rect a, Rect b) =>
            Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.x, b.x) > 1f && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.y, b.y) > 1f;

        /// Whether a round button (or what is within `r` of `c`) reaches into a rect.
        static bool Meet(Rect a, Vector2 c, float r) =>
            Vector2.Distance(c, new Vector2(Mathf.Clamp(c.x, a.x, a.xMax), Mathf.Clamp(c.y, a.y, a.yMax))) < r - 1f;

        /// `top` drawn over `below`, both see-through.
        static Color Put(Color below, Color top)
        {
            float a = top.a + below.a * (1f - top.a);
            if (a <= 0f)
                return Color.clear;
            Color c = (top * top.a + below * (below.a * (1f - top.a))) / a;
            c.a = a;
            return c;
        }

        /// What was drawn at `at` before the word: the plates' colour and how much of the hall they hold back. A plate's fading
        /// ends (draw_polygon with a colour for each corner) do not count.
        static Color Ground(Word w, Vector2 at)
        {
            Color c = Color.clear;
            foreach (CanvasCall k in w.Under)
            {
                bool there = k.Op == "draw_rect" ? (bool)k["filled"] && ((Rect)k["rect"]).Contains(at)
                    : k.Op == "draw_circle" ? (bool)k["filled"] && Vector2.Distance((Vector2)k["position"], at) < (float)k["radius"]
                    : k.Op == "draw_colored_polygon" && Inside((Vector2[])k["points"], at);
                if (there)
                    c = Put(c, (Color)k["color"]);
            }
            return c;
        }

        static bool Inside(Vector2[] p, Vector2 at)
        {
            bool inside = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if (p[i].y > at.y != p[j].y > at.y && at.x < (p[j].x - p[i].x) * (at.y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                    inside = !inside;
            return inside;
        }

        /// How well a word is told from what is behind it: the least of its corners and its middle, before a white wall and a
        /// black one.
        static double Contrast(Word w)
        {
            Rect b = w.Box;
            double least = double.MaxValue;
            foreach (Vector2 at in new[] { b.center, new Vector2(b.x, b.y), new Vector2(b.xMax, b.y), new Vector2(b.x, b.yMax), b.max })
            {
                Color ground = Ground(w, at);
                foreach (Color wall in new[] { Color.white, Color.black })
                    least = Math.Min(least, HudTeamTests.Contrast(HudTeamTests.BeforeTheWorld(Put(ground, w.Ink), wall), HudTeamTests.BeforeTheWorld(ground, wall)));
            }
            return least;
        }

        /// Everything is where it can be read, on every shape: all that is wrong is told at once. `there`: words that are part of
        /// this moment; `dimmed`: the whole screen lies under a dark sheet, its buttons too.
        void Clear(string moment, bool dimmed, params string[] there)
        {
            var wrong = new List<string>();
            foreach (Vector2 shape in Shapes)
            {
                Look(shape);
                string where = shape.x + " x " + shape.y + ": ";
                foreach (string t in there)
                    if (!words.Exists(w => w.Text == t))
                        wrong.Add(where + "\"" + t + "\" is not on the glass");
                for (int i = 0; i < words.Count; i++)
                {
                    Word w = words[i];
                    bool written = Array.IndexOf(Written, w.Canvas) >= 0;
                    string said = where + "\"" + w.Text + "\" ";
                    if (w.Box.x < 2f || w.Box.y < 2f || w.Box.xMax > shape.x - 2f || w.Box.yMax > shape.y - 2f)
                        wrong.Add(said + "leaves the screen");
                    for (int j = i + 1; j < words.Count; j++)
                        if ((written || Array.IndexOf(Written, words[j].Canvas) >= 0) && Meet(w.Box, words[j].Box))
                            wrong.Add(said + "and \"" + words[j].Text + "\" stand on each other");
                    if (!written)
                        continue;
                    // (large letters are read at 3 to 1; the great ones have a thick dark outline of their own; "!" is a sign)
                    double needed = w.Size >= 19 || Array.IndexOf(Lists, w.Canvas) >= 0 ? 3.0 : 4.5, has = Contrast(w);
                    if (w.Text != "!" && has < needed && !(w.Size >= 28 && w.Rim >= 4))
                        wrong.Add(said + "is read at " + has.ToString("0.0") + " to 1 only");
                    if (!side.Hud.MatchOver && Meet(w.Box, shape * 0.5f, 14f))
                        wrong.Add(said + "stands on the crosshair");
                    if (dimmed || w.Canvas == "Hud Gun")
                        continue;
                    foreach (var b in controls.Concat(talk))
                        if (Meet(w.Box, b.C, b.R))
                            wrong.Add(said + "stands on the button " + b.Id);
                    foreach (var p in panels)
                        if (Meet(w.Box, p.R))
                            wrong.Add(said + "stands on " + p.Id);
                }
                foreach (Word t in tags)
                    foreach (Word w in words)
                        if (w.Canvas == "Hud Over" && Meet(t.Box, w.Box))
                            wrong.Add(where + "\"" + t.Text + "\" over a mate's head stands on \"" + w.Text + "\"");
                foreach ((Rect plate, int layer) in plates)
                {
                    foreach (Word w in words)
                        if (w.Layer < layer && Meet(plate, w.Box))
                            wrong.Add(where + "a plate at " + plate + " lies over \"" + w.Text + "\"");
                    if (dimmed)
                        continue;
                    foreach (var b in controls.Concat(talk))
                        if (Meet(plate, b.C, b.R))
                            wrong.Add(where + "a plate at " + plate + " covers the button " + b.Id);
                    foreach (var p in panels)
                        if (Meet(plate, p.R))
                            wrong.Add(where + "a plate at " + plate + " covers " + p.Id);
                }
            }
            Assert.That(wrong, Is.Empty, moment + ":\n" + string.Join("\n", wrong));
        }

        // ------------------------------------------------------------------------------------------- the moments

        [Test]
        public void BeforeARoundTheNamesTheGunAndTheSecondsStandClear([Values(false, true)] bool squad)
        {
            Begin(squad, 0);
            side.Arena.PrepLeftNow = 2.95f;                      // (a new second: it stands at its largest)
            side.Arena.PickNoteNow = "THE HOST PICKED FALCON SR";
            side.Hud.TipsTime = 9f;
            side.Hud.Net.AddLine(THEIRS, "GOOD LUCK, HAVE FUN!", false, squad ? 2 : 0);
            side.Hud.Net.AddLine("YOU", "GG", true, squad ? 1 : 0);
            side.Hud.Net.AddLine(MINE, "READY?", false, squad ? 3 : 0);
            Wait(0.1);
            Clear("the prep", false, "PREPARE", "3", "THE HOST PICKED FALCON SR", squad ? "BLUE: " : MINE, squad ? "ORANGE: " : THEIRS,
                "MOVE", "HOLD TO FIRE", "DRAG TO AIM", "TAP: SHIELD WALL", "GG", "READY?");
            Assert.That(!squad || tags.Count > 0, "a mate beside the words keeps his name");
            side.Arena.PhaseNow = 3;                             // (said as the break ends: the prep itself says nothing more)
            side.Hud.ShowCenter(MINE + " LEFT", 2f, Color.white, 64);
            side.Arena.PhaseNow = 0;
            Wait(0.4);
            Clear("the prep when a man leaves", false, MINE + " LEFT", squad ? "BLUE: " : MINE);
            Wait(2.0);
            side.Arena.PrepLeftNow = 2.95f;
            side.Link.RejoiningNow = true;
            Wait(0.1);
            Clear("the prep of a phone that comes back", false, "RECONNECTING...", "3");
            side.Hud.NetLink = null;                             // (against bots: no voice column, the team's list beside the map)
            Wait(0.1);
            Clear("the prep against bots", false, "PREPARE", "3");
        }

        [Test]
        public void AMatchThatWaitsForItsPlayersSaysWhomAndCountsNothing([Values(false, true)] bool squad)
        {
            Begin(squad, 0);
            string note = squad ? "WAITING FOR THE OTHER PLAYERS..." : "WAITING FOR " + THEIRS + "...";
            side.Arena.PrepLeftNow = 0f;                         // (online: the room has no clock before its players are there)
            side.Arena.PickNoteNow = note;
            Wait(0.1);
            Clear("the wait for the players", false, note);
            Assert.That(words.Exists(w => w.Text == "PREPARE"), Is.False, "no seconds yet");
            Assert.That(words.Exists(w => w.Text == (squad ? "BLUE: " : "   VS   ")), Is.False, "nor who against whom: nobody else is there");
            side.Arena.PhaseNow = 3;                             // (said before: the prep itself says nothing more)
            side.Hud.ShowCenter(MINE + " LEFT", 1f, Color.white, 64);
            side.Arena.PhaseNow = 0;
            Wait(0.1);
            Look(Shapes[0]);
            Assert.That(words.Exists(w => w.Text == note), Is.False, "one thing in the middle at a time");
            Wait(2.0);
            Look(Shapes[0]);
            Assert.That(words.Exists(w => w.Text == note), Is.True, "and then again");
            side.Arena.PickNoteNow = "";
            Wait(0.1);
            Look(Shapes[0]);
            Assert.That(words.Exists(w => w.Text == note), Is.False, "nobody to wait for");
        }

        [Test]
        public void TheFirstRoundsBandAndItsTipsStandClear([Values(false, true)] bool squad)
        {
            Begin(squad, 1);
            side.Hud.ShowRoundBanner(1, "CARGO CAGE", "FIRST TO 5");
            side.Hud.TipsTime = 9f;
            const string NOTE = "ALLOW THE MIC IN THE LOBBY FIRST";
            side.Voice.Note(NOTE);
            Wait(0.6);
            Clear("the first round", false, "ROUND 1", "FIRST TO 5", "MOVE", "HOLD TO FIRE", "DRAG TO AIM", "TAP: SHIELD WALL", NOTE);
            Assert.That(Contrast(words.Find(w => w.Text == NOTE)), Is.GreaterThanOrEqualTo(4.5), "small letters");
            side.Hud.NetLink = null;
            Wait(0.1);
            Clear("the first round against bots", false, "ROUND 1", "FIRST TO 5");
        }

        [Test]
        public void AKillTheZoneAndTheWordsInTheMiddleStandClear([Values(false, true)] bool squad)
        {
            Begin(squad, 1);
            side.Hud.KillBanner(THEIRS, true);
            side.Hud.ShowCenter("RAVI LEFT", 2f, null, 64);
            side.Hud.Net.AddLine(THEIRS, "NICE SHOT!", false, squad ? 2 : 0);
            side.Hud.Net.AddLine("YOU", "THANKS", true, squad ? 1 : 0);
            Wait(0.4);
            Clear("a kill", false, "HEADSHOT", THEIRS, "RAVI LEFT", "NICE SHOT!", "THANKS");
            side.Hud.Net.Feed[1].Stk = side.Hud.Net.Feed[0].Stk = 1;       // (a sticker in place of the words)
            side.Arena.ZoneWarningNow = "FLOOD IN 7s";
            Clear("a kill under the zone's warning", false, "HEADSHOT", THEIRS, "RAVI LEFT", "FLOOD IN 7s");
            side.Arena.ZoneRadiusNow = 30f;
            side.Arena.InZoneNow = false;
            side.Player.HealingNow = side.Me.HealingNow = true;
            side.Me.HealLeftNow = 2.5f;
            side.Hud.OutBanner(THEIRS, "zone");
            Wait(0.4);
            Clear("outside the zone", false, THEIRS, "TAKEN BY THE FLOOD", "GET OUT OF THE WATER!", "RAVI LEFT");
            side.Arena.InZoneNow = true;
            side.Arena.ZoneWarningNow = "";
            side.Hud.KnockBanner(THEIRS);
            Wait(0.4);
            Clear("a man knocked", false, "KNOCKED", THEIRS);
            side.Hud.ShowCenter("TRAINING GROUND", 2f, null, 80, "TARGET DUMMY: IT NEVER GOES DOWN");
            Wait(0.4);
            Clear("two lines over the crosshair", false, "TRAINING GROUND", "TARGET DUMMY: IT NEVER GOES DOWN");
            side.Hud.ShowCenter("5", 1.3f, null, 96, "THE SERVER IS STARTING AGAIN: THE MATCH WAITS FOR YOU");
            Wait(0.4);
            Clear("the seconds of a phone that comes back", false, "5", "THE SERVER IS STARTING AGAIN: THE MATCH WAITS FOR YOU");
            Wait(HUD.KILL_BANNER_TIME);
            side.Arena.PhaseNow = 3;
            side.Hud.MatchOver = true;
            side.Hud.ShowCenter("OPPONENT LEFT", 2.5f, Color.white, 80, "YOU WIN");
            Wait(0.4);
            Clear("the other one left", false, "OPPONENT LEFT", "YOU WIN");
        }

        /// What is said while the fight goes on stays out of the middle of the screen, where the man is who is aimed at: 300 of 960 to
        /// each side of it, from five sixteenths of the height to five eighths.
        [Test]
        public void TheWordsOfARunningFightLeaveTheMiddleFree([Values(false, true)] bool squad)
        {
            Begin(squad, 1);
            HUD hud = side.Hud;
            void Free(string moment, params string[] there)
            {
                Clear(moment, false, there);
                foreach (Vector2 shape in Shapes)
                {
                    Look(shape);
                    float half = shape.y * 300f / 960f;
                    Rect middle = Rect.MinMaxRect(shape.x * 0.5f - half, shape.y * 0.3125f, shape.x * 0.5f + half, shape.y * 0.625f);
                    foreach (Word w in words)
                        Assert.That(Meet(w.Box, middle), Is.False, moment + " at " + shape + ": \"" + w.Text + "\"");
                }
            }
            foreach (string flood in new[] { ArenaRules.ZoneWarning(15.5, false), ArenaRules.ZoneWarning(20.5, false), ArenaRules.ZoneWarning(20.5, true) })
            {
                Assert.That(flood, Is.Not.Empty);
                side.Arena.ZoneWarningNow = flood;
                Wait(0.3);
                Free("the flood", flood);
            }
            side.Arena.ZoneWarningNow = "";
            side.Arena.ZoneRadiusNow = 30f;
            side.Arena.InZoneNow = false;
            Wait(0.3);
            Free("in the water", "GET OUT OF THE WATER!");
            side.Arena.InZoneNow = true;
            Wait(0.3);
            foreach (string id in new[] { "wall", "crouch", "prone", "jump", "sprint" })
            {
                hud.NoRoom(id);
                Wait(0.1);
                Free("no room at " + id, "NO ROOM");
            }
            Wait(1.0);
            double hall = hud.PlatesTop;
            hud.PlatesTop = BayHud.PLATES_TOP;                   // (the big map's)
            hud.ShowPlace("FERRY GHAT", 2.2f);
            Wait(0.3);
            Free("a place's name", "FERRY GHAT");
            hud.ShowFlood("FERRY GHAT AND BRICK KILN", "FLOODS IN 45 S: LEAVE NOW", true, 3.4f);
            Wait(0.3);
            Free("the flood's call", "FERRY GHAT AND BRICK KILN", "FLOODS IN 45 S: LEAVE NOW");
            side.Arena.ZoneWarningNow = "DEEP WATER: GET TO DRY GROUND!";
            Wait(0.3);
            Free("both at once", "DEEP WATER: GET TO DRY GROUND!", "FERRY GHAT AND BRICK KILN", "FLOODS IN 45 S: LEAVE NOW");
            hud.PlatesTop = hall;
        }

        /// What somebody types in the chat may be long, and one word: it ends before the gun's panel and has four rows at most.
        [TestCase(false, THEIRS, "HAHAHAHAHAHAHAHAHAHAHAHAHAHA")]
        [TestCase(true, THEIRS, "HAHAHAHAHAHAHAHAHAHAHAHAHAHA")]
        [TestCase(false, THEIRS, "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW")]
        [TestCase(true, THEIRS, "WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW")]
        [TestCase(false, "RIVERSTONE_7", "PLEASE WAIT, SOMEBODY RINGS AT THE DOOR, I COME BACK QUICKLY")]
        [TestCase(true, "PINETREE", "PLEASE WAIT, SOMEBODY RINGS AT THE DOOR, I COME BACK QUICKLY")]
        public void ALongLineOfTheChatKeepsToItsPlace(bool squad, string who, string line)
        {
            Begin(squad, 0);
            if (!squad)
                side.Enemy.Name = who;
            side.Arena.PrepLeftNow = 2.95f;
            side.Hud.Net.AddLine(who, line, false, squad ? 2 : 0);
            Wait(0.1);
            Clear("before a round", false, "PREPARE", who + ": ");
            foreach (Vector2 shape in Shapes)
            {
                Look(shape);
                List<Word> rows = words.FindAll(w => w.Canvas == "HudNetLines" && w.Size == 16);
                Assert.That(rows.Select(w => Mathf.Round(w.Box.center.y)).Distinct().Count(), Is.LessThanOrEqualTo(4), "rows at " + shape);
                string all = string.Concat(rows.Where(w => w.Text != who + ": ").Select(w => w.Text));
                Assert.That(all.Replace(" ", "") == line.Replace(" ", "") || line[0] == 'W' && shape.x < 1300f && all.EndsWith("...", StringComparison.Ordinal), all);
            }
            side.Arena.PhaseNow = 1;
            side.Arena.ZoneWarningNow = "FLOOD IN 7s";
            side.Hud.KillBanner(side.Enemy.Name, true);
            Wait(0.4);
            Clear("a kill under the zone's warning", false, "HEADSHOT", who + ": ");
            side.Arena.PhaseNow = 3;
            side.Hud.MatchOver = true;
            side.Hud.ShowBreak("ROUND WON", 2, 1, 1, 4, "CARGO CAGE", "MATCH POINT!");
            Wait(RoundRules.BREAK_RESULT_AT + 0.7);
            Clear("the result", false, "ROUND WON", who + ": ");
        }

        /// DUO and SQUAD: a mate's name over his head is away while words of the match stand there, and back when they are gone; so
        /// is the line of one whose phone is away.
        [Test]
        public void AMatesNameGivesWayToTheWordsOverTheMiddle()
        {
            Begin(true, 1);
            FightFighter gone = side.All[side.All.Count - 1];
            gone.AwayNow = true;
            gone.At = new Vector3(0f, 0f, -20f);                 // (behind the camera: his line is at the top)
            string away = gone.Name + " RECONNECTING...";
            Wait(0.1);
            string mate = side.All[2].Name.ToUpperInvariant();
            bool Named()
            {
                Look(Shapes[0]);
                return tags.Exists(t => t.Text.ToUpperInvariant() == mate);
            }
            Assert.That(Named(), "the mate in front has his name");
            Assert.That(words.Exists(w => w.Text == away), away);
            Rect name = tags.Find(t => t.Text.ToUpperInvariant() == mate).Box, sign = name;
            foreach (Word t in tags)                             // (under it his number and the metres, on a plate)
                if (Mathf.Abs(t.Box.center.x - name.center.x) < 60f && Mathf.Abs(t.Box.center.y - name.center.y) < 40f)
                    sign = Rect.MinMaxRect(Mathf.Min(sign.xMin, t.Box.xMin - 8f), Mathf.Min(sign.yMin, t.Box.yMin - 8f),
                        Mathf.Max(sign.xMax, t.Box.xMax + 8f), Mathf.Max(sign.yMax, t.Box.yMax + 8f));
            side.Arena.ZoneWarningNow = "FLOOD IN 7s";
            side.Hud.KillBanner(THEIRS, true);
            Wait(0.4);
            Assert.That(Named(), Is.False, "under the badge");
            Assert.That(words.Exists(w => w.Text == THEIRS) && side.Hud.OnWords(sign), "the badge stands there now");
            Assert.That(words.Exists(w => w.Text == away), Is.False, away);
            Clear("a kill while one is away", false, "HEADSHOT", THEIRS);
            Wait(HUD.KILL_BANNER_TIME);
            Assert.That(Named(), "the badge is gone");
            Assert.That(words.Exists(w => w.Text == away), away);
        }

        /// The break's four steps for one who stands and for one who fell: the cards of the fallen (who beat him, whom he
        /// watches) lie where the stick and the buttons were, so those are away until the next prep.
        [Test]
        public void InTheBreakBandsCardsAndButtonsStandClear([Values(false, true)] bool squad, [Values(false, true)] bool fallen)
        {
            Begin(squad, 1);
            HUD hud = side.Hud;
            string word = fallen ? "ROUND LOST" : "ROUND WON";
            if (fallen)
            {
                side.Player.AliveNow = side.Me.AliveNow = false;
                side.Player.HpNow = side.Me.HpNow = 0f;
                side.Player.KitThen = new GDict { ["walls"] = 1L, ["frags"] = 0L, ["medkits"] = 2L };
                side.Arena.EliminatedByNow = new GDict { ["cause"] = "gun", ["name"] = THEIRS, ["gun"] = "FALCON SR", ["gun_id"] = "sniper", ["damage"] = 200L };
                if (squad)
                    side.Team.SpectatedNow = side.Mate;
                else
                    side.Player.Watched = side.Enemy;
            }
            else
                hud.KillBanner(THEIRS, true);
            if (squad)
                hud.AddTeamFeed(fallen ? THEIRS : MINE, !fallen, fallen ? MINE : THEIRS, fallen, "FALCON SR", "weapon_sniper", true, !fallen);
            else
                hud.AddKillFeed(fallen ? THEIRS : MINE, fallen ? MINE : THEIRS, "FALCON SR", "weapon_sniper", true, !fallen);
            hud.Net.AddLine(THEIRS, "NICE SHOT!", false, squad ? 2 : 0);
            side.Arena.PhaseNow = 3;
            hud.MatchOver = true;
            hud.ShowBreak(word, 2, 1, fallen ? -1 : 1, 4, "CARGO CAGE", "MATCH POINT!");
            Wait(0.6);
            Clear("the round's last picture", false, !fallen ? "HEADSHOT" : squad ? "FINISHED" : "WATCHING ");
            Assert.That(words.Exists(w => w.Text == HUD.BEATEN_BY), Is.False, "the card at the lower left has said it");
            Assert.That(controls.Exists(c => c.Id == "fire_r"), Is.EqualTo(!fallen), "FIRE");
            Assert.That(!fallen || controls.Count == 0 && !panels.Exists(p => p.Id == "the gun's panel"), "nothing to press for a fallen man");
            Wait(RoundRules.BREAK_RESULT_AT + 0.7 - 0.6);        // (between two steps: nothing fades in or out)
            Clear("the result", false, word, "ROUND 3");
            Wait(RoundRules.BREAK_TICK_AT - RoundRules.BREAK_RESULT_AT);
            // (the hall is seen behind it, and the buttons: it stands clear of them as the bands before and after it do)
            Clear("the score", false, word, squad ? "YOUR TEAM" : MINE, squad ? "THE OTHER TEAM" : THEIRS);
            Wait(RoundRules.BREAK_BAND_AT - RoundRules.BREAK_TICK_AT);
            Clear("the next round's band", false, "ROUND 4", "MATCH POINT!");
            Assert.That(!fallen || controls.Count == 0, "his buttons wait for the next prep");

            side.Player.AliveNow = side.Me.AliveNow = true;
            side.Player.Watched = null;
            side.Arena.PhaseNow = 0;
            side.Arena.PrepLeftNow = 4.5f;
            hud.MatchOver = false;
            Wait(0.1);
            Clear("the next prep", false, "PREPARE", "5");
            Assert.That(controls.Exists(c => c.Id == "fire_r") && panels.Exists(p => p.Id == "the gun's panel"), "everybody has his buttons");
        }

        [Test]
        public void AtTheMatchsEndTheWordAndTheScoreStandClear([Values(false, true)] bool squad, [Values(false, true)] bool won)
        {
            Begin(squad, 1);
            side.Arena.ScorePlayerNow = won ? 5 : 3;
            side.Arena.ScoreBotNow = won ? 3 : 5;
            side.Arena.PhaseNow = 2;
            side.Hud.MatchOver = true;
            side.Hud.ShowResult(won ? "VICTORY" : "DEFEAT", "ROUNDS 5 - 3", 0f);
            string big = won ? "VICTORY!" : "DEFEAT";
            bool said = false;
            double age = 0.0;
            foreach (double at in new[] { 0.4, 1.2, 1.8, 2.8, 3.4 })        // (between them one thing goes and the next comes)
            {
                Wait(at - age);
                age = at;
                Clear("the end after " + at.ToString("0.0") + " s", false);
                said |= words.Exists(w => w.Text == big);
            }
            Assert.That(said, big);
        }

        /// DUO and SQUAD while the round goes on: a mate knocked at my feet, helping him up, knocked myself, helped up, and out
        /// of the round behind a mate's back, each with the list of the four and two lines of the chat.
        [Test]
        public void ATeamsCardsItsListAndTheChatStandClear()
        {
            Begin(true, 1);
            side.Hud.Net.AddLine("RAVI", "ENEMY HERE!", false, 2);
            side.Hud.Net.AddLine("YOU", "HELP ME!", true, 1);
            side.Mate.KnockedNow = true;
            side.Team.Candidate = side.Mate;
            Wait(0.1);
            Clear("a mate knocked", false, "TEAM", "KNOCKED", "REVIVE", "HELP ME!");
            side.Me.RevivingNow = side.Mate;
            side.Team.ReviveNow[side.Mate] = 0.4f;
            Wait(0.1);
            Clear("helping him up", false, "REVIVING RAVI", "STAY STILL", "STOP");
            side.Me.RevivingNow = null;
            side.Team.Candidate = null;
            side.Team.ReviveNow.Clear();
            side.Mate.KnockedNow = false;
            side.Me.KnockedNow = true;
            side.Me.KnockHpNow = 55f;
            Wait(0.25);                                          // (what he cannot use is gone by then, the gun's panel too)
            Clear("knocked", false, "BLEEDING OUT", "KNOCKED");
            side.All[2].RevivingNow = side.Me;
            side.Team.ReviveNow[side.Me] = 0.3f;
            Wait(0.1);
            Clear("helped up", false, "BEING REVIVED");
            side.Team.ReviveNow[side.Me] = 0.95f;
            Wait(0.05);
            side.All[2].RevivingNow = null;
            side.Team.ReviveNow.Clear();
            side.Me.KnockedNow = false;
            Wait(0.25);
            Clear("up again", false, "BACK UP");
            side.Me.KnockedNow = true;
            Wait(0.1);
            side.Me.KnockedNow = side.Player.AliveNow = side.Me.AliveNow = false;
            side.Player.HpNow = side.Me.HpNow = 0f;
            side.Team.SpectatedNow = side.Mate;
            Wait(0.1);
            Clear("out of the round", false, "WATCHING", "RAVI", "NEXT", "OUT");
        }

        // ------------------------------------------------------------------------------------------- the gun's panel

        /// Every tile shows its weapon: the one in hand too (a teal line at its foot says so), and while the round's gun is
        /// being picked by the other one. While this phone picks, the gun page has the screen.
        [Test]
        public void NoTileOfTheGunsPanelIsEverEmpty()
        {
            Begin(false, 1);
            for (int held = 0; held < 3; held++)
            {
                side.Player.CurrentNow = held;
                Wait(0.1);
                Tiles("weapon " + held + " in hand", HudKit.CYCLE.ToList().IndexOf(held));
            }
            side.Arena.PhaseNow = 0;
            side.Arena.PrepLeftNow = 4f;
            side.Player.CurrentNow = 0;
            side.Player.Picking = true;
            Wait(0.1);
            Tiles("the other one picks", -1);
            side.Hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 3f, id => { });
            Wait(0.1);
            var ci = new RecordingCanvas();
            HudRedrawTests.Canvases(side.Hud).Find(c => c.name == "Hud Gun").DrawTo(ci);
            Assert.That(ci.Calls, Is.Empty, "this phone picks: the page has the screen, no tile looks out beside it");
            side.Hud.CloseWeaponPick();
            Wait(0.1);
            Tiles("the page is gone", -1);
        }

        /// Who bought no gun at the counter has the side arm in the gun's place too: it is shown once, in hand or not.
        [Test]
        public void WithoutAGunTheSideArmIsShownOnce()
        {
            Begin(false, 1);
            side.Player.Kit = new[] { HudKit.SIDEARM, "fists", HudKit.SIDEARM };
            var vs = new GVec2(1600f, 720f);
            side.Hud.Size = new Vector2(1600f, 720f);
            for (int held = 0; held < 3; held++)
            {
                side.Player.CurrentNow = held;
                Wait(0.1);
                Tiles("weapon " + held + " in hand", HudKit.CYCLE.ToList().IndexOf(held));
                Canvas2D gun = HudRedrawTests.Canvases(side.Hud).Find(c => c.name == "Hud Gun");
                var ci = new RecordingCanvas(gun.Metrics);
                gun.DrawTo(ci);
                Texture2D arm = HudDraw.WeaponTex(HudKit.Def(HudKit.SIDEARM));
                int shown = 0;
                for (int i = 0; i < 3; i++)
                {
                    Rect tile = Of(HudLayout.WeaponSlot((GDict)side.Hud.Layout["weapons"], vs, i));
                    if (ci.Calls.Exists(k => k.Op == "draw_texture_rect" && ReferenceEquals(k["texture"], arm) && tile.Contains(((Rect)k["rect"]).center)))
                        shown++;
                }
                Assert.That(shown, Is.EqualTo(1), "weapon " + held + " in hand");
            }
        }

        /// Each tile has a picture or a word in it, and `held` alone the line of the weapon in hand.
        void Tiles(string when, int held)
        {
            var vs = new GVec2(1600f, 720f);
            side.Hud.Size = new Vector2(1600f, 720f);
            Canvas2D gun = HudRedrawTests.Canvases(side.Hud).Find(c => c.name == "Hud Gun");
            var ci = new RecordingCanvas(gun.Metrics);
            gun.DrawTo(ci);
            for (int i = 0; i < 3; i++)
            {
                Rect tile = Of(HudLayout.WeaponSlot((GDict)side.Hud.Layout["weapons"], vs, i));
                bool shown = ci.Calls.Exists(k => k.Op == "draw_texture_rect" && k["texture"] != null && tile.Contains(((Rect)k["rect"]).center)
                    || k.Op == "draw_string" && tile.Contains((Vector2)k["pos"]));
                Assert.That(shown, when + ": tile " + (i + 1) + " is empty");
                // (across its foot, from beside the cut corner)
                bool line = ci.Calls.Exists(k => k.Op == "draw_rect" && Mathf.Abs(((Rect)k["rect"]).xMax - tile.xMax) < 0.01f
                    && Mathf.Abs(((Rect)k["rect"]).yMax - tile.yMax) < 0.01f && ((Rect)k["rect"]).width > tile.width * 0.8f
                    && ((Rect)k["rect"]).height < tile.height * 0.15f);
                Assert.That(line, Is.EqualTo(i == held), when + ": the line under tile " + (i + 1));
            }
        }

        /// A button with nothing to do now is paler and still plain to see: its glyph has HUD.OFF_GLYPH of its white (three
        /// tenths: Tools/ported_from/look.txt; that this stands out from its disc by 2 : 1 and more: HudButtonsTests).
        [Test]
        public void AButtonWithNothingToDoNowIsPalerAndStillPlainToSee()
        {
            Begin(false, 1);
            side.Player.AmmoNow = 12;
            Wait(0.1);
            float full = Glyph("Hud reload");
            side.Player.AmmoNow = 30;
            Wait(0.1);
            float paler = (float)HUD.OFF_GLYPH / HudDraw.GLYPH.a;
            Assert.That(Glyph("Hud reload") / full, Is.EqualTo(paler).Within(0.005f), "RELOAD with a full magazine");
            side.Player.HoldFireNow = false;
            Wait(0.1);
            full = Glyph("Hud fire_r");
            side.Player.HoldFireNow = true;
            Wait(0.1);
            Assert.That(Glyph("Hud fire_r") / full, Is.EqualTo(paler).Within(0.005f), "FIRE before the round");
        }

        /// Knocked down no button of the fight works: they are away, and all as bright as before when the man is up again. The gear and
        /// the free look are not of the fight.
        [Test]
        public void AKnockedMansButtonsAreAway()
        {
            Begin(true, 1);
            side.Player.AmmoNow = 12;
            side.Player.HoldFireNow = false;
            Wait(0.1);
            string[] fight = { "fire_r", "scope", "jump", "crouch", "prone", "sprint", "medkit", "wall", "grenade", "reload", "swap" };
            var up = new Dictionary<string, float>();
            foreach (string id in fight)
                up[id] = Glyph("Hud " + id);
            float gear = Glyph("Hud settings");
            side.Me.KnockedNow = true;
            Wait(0.25);
            foreach (string id in fight)
                Assert.That(Glyph("Hud " + id), Is.EqualTo(0f), id + " of a knocked man is away");
            Assert.That(Glyph("Hud settings"), Is.EqualTo(gear).Within(1e-4f), "the gear works as ever");
            side.Me.KnockedNow = false;
            Wait(0.25);
            foreach (string id in fight)
                Assert.That(Glyph("Hud " + id), Is.EqualTo(up[id]).Within(1e-4f), id + " of a man on his feet");
        }

        /// The strongest white a button's pictures have.
        float Glyph(string canvas)
        {
            Canvas2D c = HudRedrawTests.Canvases(side.Hud).Find(x => x.name == canvas);
            var ci = new RecordingCanvas(c.Metrics);
            c.DrawTo(ci);
            return ci.Calls.Where(k => k.Op == "draw_texture_rect").Select(k => ((Color)k["modulate"]).a).DefaultIfEmpty(0f).Max();
        }
    }
}
