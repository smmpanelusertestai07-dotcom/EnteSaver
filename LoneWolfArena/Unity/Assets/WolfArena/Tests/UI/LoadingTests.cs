using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// LOADING's boot screen (scripts/loading.gd, pin 19eeff1) against Goldens/UI/loading.json: the constants, the
    /// percent text and the progress steps; the five boot timelines frame by frame (the shown progress, the line's
    /// texts, when the load counts as done and when the screen goes on through the scene flow, the timeout on a
    /// FakeClock); the screen's tree at two sizes, the logo's place and the rising water; the boot
    /// loads' list against the game's files, their weighting, the cache, and each file loading by its name. The
    /// MATCH card (main's loading.gd, f706aaf: the lobby's way into a match): its words (match_info, team_info), the
    /// texts of its tree, each topic's drawing, its line frame by frame and its way on to the arena.
    /// </summary>
    public class LoadingTests
    {
        UiFonts fonts;
        FakeClock clock;
        FakeSceneFlow flow;
        FakeLog log;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            clock = new FakeClock();
            flow = new FakeSceneFlow();
            log = new FakeLog();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ISceneFlow>(flow);
            Services.Register<ILog>(log);
            Loading.ResetMarksForTests();
            Loading.HoldForTest = false;
            Loading.TopicForTest = "";
            Loading.DelayForTest = 0.0;
            Loading.Session = null;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            IntroSting.AutomatedRun = true;      // an automated run: no studio mark unless a test shows it
            IntroSting.ShowForTest = false;
            CarryOver.ResetForTests();          // no save this run could not read (another test's lines would hold the cut)
            CarryOverNotice.ResetForTests();
        }

        [TearDown]
        public void DropTheServices()
        {
            Loading.HoldForTest = false;
            Loading.TopicForTest = "";
            Loading.DelayForTest = 0.0;
            Loading.Session = null;
            IntroSting.AutomatedRun = false;
            IntroSting.ShowForTest = false;
            Loading.ResetMarksForTests();
            CarryOver.ResetForTests();
            CarryOverNotice.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            var cache = GameObject.Find(LoadingCache.NAME);
            if (cache != null)
                UnityEngine.Object.DestroyImmediate(cache);
        }

        static Dictionary<string, object> golden;

        static Dictionary<string, object> L() => golden ??= OurLook.Of(Golden.Load("loading.json"),
            (new Color(0.06f, 0.05f, 0.08f), UiKit.PAGE_TOP),               // the backdrop
            (new Color(0.07f, 0.07f, 0.08f), UiKit.PAGE_BOTTOM),            // the bar's track, its light edge, its spark and ticks
            (new Color(1f, 0.88f, 0.5f), UiKit.ACCENT_LINE), (new Color(1f, 0.78f, 0.3f), UiKit.ACCENT_LINE),
            (new Color(1f, 0.9f, 0.6f), UiKit.ACCENT_LINE), (new Color(1f, 0.97f, 0.86f), UiKit.TEXT));

        static List<string> Strings(object o)
        {
            var list = new List<string>();
            foreach (var s in Golden.List(o))
                list.Add((string)s);
            return list;
        }

        /// <summary>The boot loads as the screen sees them: the share in that the test gives each frame.</summary>
        sealed class FakeBootLoads : IBootLoads
        {
            public double Goal;
            public int Kept = 74;
            public int Pending;
            public int Starts, Polls, Finishes;

            public void Start() => Starts++;

            public double Poll()
            {
                Polls++;
                return Goal;
            }

            public void Finish(out int kept, out int pending)
            {
                Finishes++;
                kept = Kept;
                pending = Pending;
            }
        }

        Loading Boot(IBootLoads loads, float w = 1280f, float h = 720f)
        {
            var view = new Loading();
            view.Ready(loads, new Vector2(w, h));
            return view;
        }

        /// <summary>The "[LoneWolf] ..." lines (game.gd mark) the screen logged.</summary>
        List<string> Marks()
        {
            var marks = new List<string>();
            foreach (var line in log.Lines)
                if (line.StartsWith("[LoneWolf] ", StringComparison.Ordinal))
                    marks.Add(line);
            return marks;
        }

        // ------------------------------------------------------------------ constants and numbers

        [Test]
        public void TheConstantsAreLoadingGds()
        {
            var c = Golden.Obj(L()["constants"]);
            var numbers = new Dictionary<string, double>
            {
                ["TIMEOUT_S"] = Loading.TIMEOUT_S, ["LOADING_S"] = Loading.LOADING_S,
                ["MATCH_MIN_S"] = Loading.MATCH_MIN_S, ["MATCH_MAX_S"] = Loading.MATCH_MAX_S,
                ["SHOWN_MAX"] = Loading.SHOWN_MAX, ["BOOT_RATE"] = Loading.BOOT_RATE,
                ["BOOT_DONE"] = Loading.BOOT_DONE, ["LOGO_W"] = Loading.LOGO_W, ["LOGO_MAX_H"] = Loading.LOGO_MAX_H,
                ["LOGO_RIGHT"] = Loading.LOGO_RIGHT, ["LOGO_TOP"] = Loading.LOGO_TOP,
            };
            foreach (var pair in numbers)
                Assert.That(pair.Value, Is.EqualTo(Golden.Num(c[pair.Key])), pair.Key);
            // PROPS as on main (loading.gd 65f9cbc): the golden pin's five guns load as every gun's model (BootLoads.Files)
            var props = Strings(c["PROPS"]);
            var guns = new[] { "weapon_ar", "weapon_smg", "weapon_sg", "weapon_pistol", "weapon_sniper" };
            Assert.That(props.FindAll(p => Array.IndexOf(guns, p) >= 0), Is.EqualTo(guns), "the pin's guns among the props");
            Assert.That(Loading.PROPS, Is.EqualTo(props.FindAll(p => Array.IndexOf(guns, p) < 0)), "PROPS");
            // (TIPS are ours: a few short ones for each lesson, TheTipsAreShortAndTrue; loading.gd's were twelve long ones)
            // TOPICS: the match card's teaching topics, [title, line]
            var topics = Golden.Obj(c["TOPICS"]);
            Assert.That(Loading.TOPICS.Count, Is.EqualTo(topics.Count), "TOPICS");
            foreach (var pair in topics)
            {
                var t = Golden.List(pair.Value);
                Assert.That(Loading.TOPICS.ContainsKey(pair.Key), Is.True, "TOPICS has " + pair.Key);
                Assert.That(Loading.TOPICS[pair.Key].title, Is.EqualTo((string)t[0]), "TOPICS " + pair.Key + " title");
                Assert.That(Loading.TOPICS[pair.Key].sub, Is.EqualTo((string)t[1]), "TOPICS " + pair.Key + " line");
            }
            Assert.That(Loading.TOPIC_KEYS, Is.EqualTo(Strings(L()["topics_order"])), "TOPICS' order (a random pick's)");
            var known = new HashSet<string>(numbers.Keys, StringComparer.Ordinal) { "PROPS", "TIPS", "TOPICS" };
            // (loading.gd's last sentence and how long it stands: ours goes on in the moment the files are in, LoadingWayTests)
            known.UnionWith(new[] { "LAST_STATUS", "STATUS_S" });
            // (ours is seen 0.8 s at least, loading.gd's 1.0: TheStartHasNoMarkAndGoesOnAfterEightTenths)
            known.Add("VISIBLE_MIN");
            // (the place and size of loading.gd's line: ours is water, TheProgressIsWaterThatRises)
            known.UnionWith(new[] { "BAR_X", "BAR_W", "BAR_Y", "MATCH_BAR_Y", "MATCH_BAR_W", "TRACK", "FILL" });
            foreach (var key in c.Keys)
                Assert.That(known.Contains(key), Is.True, "loading.gd has a constant the port does not check: " + key);
        }

        /// <summary>Every lesson has three or four tips, each read at a glance (one short line in plain letters), none twice, and their
        /// numbers are the rules' own.</summary>
        [Test]
        public void TheTipsAreShortAndTrue()
        {
            Assert.That(Loading.TIPS.Keys, Is.EquivalentTo(Loading.TOPIC_KEYS), "one list for each drawing");
            var all = new List<string>();
            foreach (string lesson in Loading.TOPIC_KEYS)
            {
                Assert.That(Loading.TIPS[lesson].Count, Is.InRange(3, 4), lesson);
                all.AddRange(Loading.TIPS[lesson]);
            }
            Assert.That(all, Is.Unique);
            foreach (string tip in all)
            {
                Assert.That(tip.Length, Is.LessThanOrEqualTo(Loading.TIP_MOST), tip);
                Assert.That(tip, Is.Not.EqualTo(GStr.ToUpper(tip)), "plain letters");
                Assert.That(tip, Does.EndWith("."), tip);
            }
            foreach (string id in Weapons.PICKABLE)
                Assert.That(Weapons.Def(id).HeadMult, Is.GreaterThanOrEqualTo(2.0), id + ": a shot at the head counts twice or more");
            Assert.That(all, Does.Contain("A shot at the head counts twice or more."));
            Assert.That(all, Does.Contain(GStr.Format("A medkit gives %d HP in %d seconds.", (long)FighterRules.HEAL_AMOUNT, (long)FighterRules.HEAL_TIME)));
            Assert.That(all, Does.Contain(GStr.Format("It stays dry for the first %d seconds.", (long)RoundRules.STAGE1_S)));
            Assert.That(ArenaRules.ZoneDps(25.0), Is.GreaterThan(ArenaRules.ZoneDps(15.0)), "the farther, the more");
            Assert.That(ArenaRules.ZoneDps(15.0), Is.GreaterThan(ArenaRules.ZoneDps(5.0)));
        }

        /// <summary>A new player's first three matches teach how a match is won, then the wall, then the flood, each with its first tip;
        /// then they come round again with their next ones, also where a match was not counted.</summary>
        [Test]
        public void TheLessonsComeInTheirOrderFromTheFirstMatchOn()
        {
            Loading.ForgetTheCardForTests();
            var game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            Services.Register<GameState>(game);
            string[] order = { "rounds", "wall", "zone" };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 12; i++)
            {
                game.Profile["matches"] = i < 3 ? i : 3L;           // (the later ones: uncounted, against the dummy)
                Loading card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
                string lesson = order[i % 3];
                Assert.That(card.Topic, Is.EqualTo(lesson), "match " + (i + 1));
                Assert.That(card.Tip.text, Is.EqualTo(Loading.TIPS[lesson][i / 3 % Loading.TIPS[lesson].Count]), "match " + (i + 1));
                seen.Add(card.Tip.text);
            }
            int all = 0;
            foreach (string lesson in Loading.TOPIC_KEYS)
                all += Loading.TIPS[lesson].Count;
            Assert.That(seen.Count, Is.EqualTo(all), "every tip had its turn");
            Loading.ForgetTheCardForTests();                    // (the app was closed: on from the matches played)
            game.Profile["matches"] = 7L;
            Assert.That(Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f)).Topic, Is.EqualTo("wall"));
        }

        /// loading.gd's own time floor, for what is compared with it frame by frame.
        static double GodotsLeast() => Golden.Num(Golden.Obj(L()["constants"])["VISIBLE_MIN"]);

        [Test]
        public void ThePercentAndTheProgressStepsAreLoadingGds()
        {
            double least = GodotsLeast();
            foreach (var o in Golden.List(L()["pct_text"]))
            {
                var a = Golden.List(o);
                Assert.That(Loading.PctText(Golden.Num(a[0])), Is.EqualTo((string)a[1]), "pct_text(" + Golden.Num(a[0]).ToString("R", CultureInfo.InvariantCulture) + ")");
            }
            foreach (var o in Golden.List(L()["step_progress"]))
            {
                var a = Golden.List(o);
                Assert.That(Loading.StepProgress(Golden.Num(a[0]), Golden.Num(a[1]), Golden.Num(a[2]), Golden.Num(a[3])),
                    Is.EqualTo(Golden.Num(a[4])), "step_progress" + Args(a, 4));
            }
            foreach (var o in Golden.List(L()["boot_step"]))
            {
                var a = Golden.List(o);
                Assert.That(Loading.BootStep(Golden.Num(a[0]), Golden.Num(a[1]), Golden.Num(a[2]), Golden.Num(a[3]), least),
                    Is.EqualTo(Golden.Num(a[4])), "boot_step" + Args(a, 4));
            }
            foreach (var o in Golden.List(L()["boot_complete"]))
            {
                var a = Golden.List(o);
                Assert.That(Loading.BootComplete(Golden.Num(a[0]), Golden.Num(a[1]), Golden.Num(a[2]), least), Is.EqualTo((bool)a[3]),
                    "boot_complete" + Args(a, 3));
            }
            foreach (var o in Golden.List(L()["boot_text"]))
            {
                var a = Golden.List(o);
                bool complete = (bool)a[2];                 // (then loading.gd says a sentence; ours keeps its percent)
                string line = Loading.BootText(Golden.Num(a[0]), Golden.Num(a[1]));
                if (complete)
                    Assert.That(line, Is.EqualTo("LOADING...").Or.EqualTo(Loading.PctText(Golden.Num(a[1]))), "boot_text" + Args(a, 3));
                else
                    Assert.That(line, Is.EqualTo((string)a[3]), "boot_text" + Args(a, 3));
            }
        }

        static string Args(List<object> a, int n)
        {
            var parts = new List<string>();
            for (int i = 0; i < n; i++)
                parts.Add(a[i] is double d ? d.ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(a[i], CultureInfo.InvariantCulture));
            return "(" + string.Join(", ", parts) + ")";
        }

        // ------------------------------------------------------------------ the boot, frame by frame

        static readonly string[] TIMELINES =
        {
            "warm: the files in at once",
            "cold: the files in at 2.6 s",
            "run_tests.gd: a load that reports a little less now and then, in at 2.0 s",
            "timeout: the files never all in",
            "no mark (an automated run's timing)",
        };

        [Test]
        public void TheGoldenHasTheseTimelines()
        {
            Assert.That(Golden.Obj(L()["boot_timelines"]).Keys, Is.EquivalentTo(TIMELINES));
        }

        /// <summary>
        /// _process_boot as make_ui.gd's _sim_boot runs it: frame k at launch time t (k dt, the mark over the first
        /// mark_len seconds: IntroSting.playing is not (t >= mark_len)), the loads at the golden's goal for that
        /// frame, the real-time clock at t (the timeout counts launch time). Each frame's shown progress is the
        /// golden's to the last bit, and the line's percent is that much of the files' part of the way (ours:
        /// Loading.FILES_SHARE); the load counts as done (or times out) on the golden's frame, and in that same frame the screen
        /// goes on (ISceneFlow.GotoLogin, once), where loading.gd shows its last sentence for STATUS_S first; the marks are game.gd's.
        /// </summary>
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void TheBootRunsAsLoadingGdFrameByFrame(int which)
        {
            string name = TIMELINES[which];
            var tl = Golden.Obj(Golden.Obj(L()["boot_timelines"])[name]);
            double dt = Golden.Num(tl["dt"]), markLen = Golden.Num(tl["mark_len"]);
            var goals = Golden.List(tl["goal"]);
            var shown = Golden.List(tl["shown"]);
            var ev = Golden.Obj(tl["events"]);
            bool timedOut = (bool)ev["timed_out"];
            var loads = new FakeBootLoads { Pending = timedOut ? 5 : 0 };
            double t = 0.0;
            clock.Ms = 0;
            var view = new Loading { SeenAtLeast = GodotsLeast() };
            view.MarkPlaying = () => !(t >= markLen);
            view.Ready(loads, new Vector2(1280f, 720f));
            Assert.That(loads.Starts, Is.EqualTo(1), "the loads start with the screen");
            Assert.That(Marks(), Is.EqualTo(new[] { "[LoneWolf] boot screen" }));

            int doneFrame = -1, leaveFrame = -1;
            double doneT = 0.0, seen = 0.0, stand = 0.0;
            for (int k = 1; k <= goals.Count; k++)
            {
                t += dt;
                clock.Ms = (long)Math.Ceiling(t * 1000.0);
                loads.Goal = Golden.Num(goals[k - 1]);
                if (t >= markLen)
                    seen += dt;
                view.Process(dt);
                Assert.That(view.Progress, Is.EqualTo(Golden.Num(shown[k - 1])), name + ": the shown progress at frame " + k);
                Assert.That(view.Stand, Is.GreaterThanOrEqualTo(stand), name + ": never back, frame " + k);
                stand = view.Stand;
                if (leaveFrame < 0)
                    Assert.That(stand, Is.EqualTo(Loading.FILES_SHARE * Golden.Num(shown[k - 1])), name + ": the files' part of the way, frame " + k);
                Assert.That(view.Text.text, Is.EqualTo(seen < Loading.LOADING_S || stand < 0.01 ? "LOADING..." : Loading.PctText(stand)),
                    name + ": the line's text at frame " + k);
                if (view.Done && doneFrame < 0)
                {
                    doneFrame = k;
                    doneT = t;
                }
                if (flow.Calls.Count > 0 && leaveFrame < 0)
                {
                    leaveFrame = k;
                    Assert.That(view.Leaving, Is.True, name + ": leaving");
                }
                else if (leaveFrame < 0)
                {
                    Assert.That(view.Leaving, Is.False, name + ": not leaving yet at frame " + k);
                }
            }
            Assert.That(doneFrame, Is.EqualTo(Golden.I(ev["done_frame"])), name + ": the frame the load counts as done");
            Assert.That(leaveFrame, Is.EqualTo(doneFrame), name + ": the screen goes on in that very frame");
            Assert.That(t - doneT, Is.GreaterThanOrEqualTo(Golden.Num(Golden.Obj(L()["constants"])["STATUS_S"]) - 1e-9),
                name + ": by loading.gd's last sentence earlier than there");
            Assert.That(t, Is.EqualTo(Golden.Num(ev["leave_t"])), name + ": the launch time loading.gd's goes on at");
            Assert.That(loads.Polls, Is.EqualTo(doneFrame), name + ": polled each frame until done, then no more");
            Assert.That(loads.Finishes, Is.EqualTo(1), name + ": _finish_boot once");

            var marks = new List<string> { "[LoneWolf] boot screen" };
            if (timedOut)
            {
                marks.Add("[LoneWolf] boot timeout");
                marks.Add("[LoneWolf] boot timeout: 5 files still loading");
            }
            else
            {
                marks.Add("[LoneWolf] boot loaded 74 files in " + doneT.ToString("0.0", CultureInfo.InvariantCulture) + "s");
            }
            Assert.That(Marks(), Is.EqualTo(marks), name + ": game.gd's marks");

            // After the cut the screen does nothing more (the next scene replaces it).
            double progress = view.Progress;
            for (int k = 0; k < 120; k++)
            {
                t += dt;
                clock.Ms = (long)Math.Ceiling(t * 1000.0);
                view.Process(dt);
            }
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), name + ": game.gd goto_login, once");
            Assert.That(view.Progress, Is.EqualTo(progress), name + ": the files' progress stays");
            Assert.That(view.Stand, Is.EqualTo(Loading.FILES_SHARE).Within(0.001), name + ": the files' part of the way, all of it");
            Assert.That(view.Text.text, Is.EqualTo(Loading.PctText(view.Stand)), name);
            Assert.That(loads.Polls, Is.EqualTo(doneFrame), name);
        }

        /// <summary>
        /// tests/run_tests.gd _test_start_screens, its boot half, through the screen itself (the studio mark over
        /// the launch's first IntroSting.LENGTH seconds): a load that reports a little less now and then (the
        /// files in at 2.0 s) reads LOADING..., then a percent that never runs back and never 100, and nothing
        /// after it; a warm start (the files already in) and a cold one (2.6 s) leave the screen no later than
        /// 1.11.0's boot did (its 2.4 s sting and floor, rate 6 to 0.985, a 0.4 s fade out), and not before the
        /// mark and VISIBLE_MIN.
        /// </summary>
        [Test]
        public void TheBootReadsLoadingThenAPercentThatNeverRunsBack()
        {
            double markLen = Golden.Num(Golden.Obj(L()["intro_sting"])["LENGTH"]);
            const double dt = 1.0 / 60.0;
            var loads = new FakeBootLoads();
            double t = 0.0;
            var view = new Loading { MarkPlaying = () => !(t >= markLen) };
            view.Ready(loads, new Vector2(1280f, 720f));
            var texts = new List<string>();
            int last = -1;
            bool back = false;
            while (t < 8.0 && !view.Done)
            {
                t += dt;
                clock.Ms = (long)Math.Ceiling(t * 1000.0);
                loads.Goal = Math.Min(1.0, t / 2.0) - ((int)(t * 10.0) % 3 == 0 && t < 2.0 ? 0.05 : 0.0);
                view.Process(dt);
                if (view.Done)
                    break;
                string line = view.Text.text;
                if (line.EndsWith("%", StringComparison.Ordinal))
                {
                    int pct = int.Parse(line.Substring(0, line.Length - 1), CultureInfo.InvariantCulture);
                    back = back || pct < last;
                    last = pct;
                }
                string prev = texts.Count > 0 ? texts[texts.Count - 1] : null;
                if (prev == null || (prev != line && !(prev.EndsWith("%", StringComparison.Ordinal) && line.EndsWith("%", StringComparison.Ordinal))))
                    texts.Add(line);
            }
            Assert.That(view.Done, Is.True, "the files are in");
            Assert.That(texts.Count, Is.EqualTo(2), "LOADING..., then the percent: " + string.Join(" | ", texts));
            Assert.That(texts[0], Is.EqualTo("LOADING..."));
            Assert.That(texts[1], Does.EndWith("%"));
            Assert.That(back, Is.False, "the percent never runs back");
            Assert.That(last, Is.LessThanOrEqualTo(70), "never 100: the files' part of the way");
            Assert.That(view.Text.text, Does.EndWith("%"), "and no sentence after it");

            double warm = LeaveSeconds(_ => 1.0, markLen);
            Assert.That(warm, Is.LessThanOrEqualTo(OldBootSeconds(_ => 1.0)), "a warm start leaves no later than 1.11.0's");
            Assert.That(warm, Is.GreaterThan(markLen + Loading.VISIBLE_MIN), "and not before the mark and VISIBLE_MIN");
            double cold = LeaveSeconds(x => Math.Min(1.0, x / 2.6), markLen);
            Assert.That(cold, Is.LessThanOrEqualTo(OldBootSeconds(x => Math.Min(1.0, x / 2.6))), "a slower load leaves no later than 1.11.0's");
        }

        /// <summary>The app's start: the start's picture shows the sign already, so no mark plays over this page (Godot's: 1.3 s), and with
        /// the files in at once it goes on as soon as it was seen 0.8 s and its water stands as high as the files' part. The next page
        /// knows once that it follows the start.</summary>
        [Test]
        public void TheStartHasNoMarkAndGoesOnAfterEightTenths()
        {
            IntroSting.AutomatedRun = false;                    // the app
            Action was = Loading.StartShaderWarmup;
            Loading.StartShaderWarmup = () => { };
            try
            {
                Assert.That(Loading.StudioMark, Is.False);
                Assert.That(Loading.TakeBoot(), Is.False);
                Loading view = Boot(new FakeBootLoads { Goal = 1.0 });
                Assert.That(view.Sting, Is.Null);
                Assert.That(view.hierarchy.Children().Select(c => c.name), Does.Not.Contain(IntroSting.LAYER_NAME));
                double t = 0.0, shown = 0.0;
                while (flow.Calls.Count == 0 && t < 3.0)
                {
                    t += 1.0 / 60.0;
                    view.Process(1.0 / 60.0);
                    if (t < Loading.LOADING_S - 0.01)
                        Assert.That(view.Text.text, Is.EqualTo("LOADING..."));
                    Assert.That(view.Stand, Is.GreaterThanOrEqualTo(shown), "never back");
                    shown = view.Stand;
                }
                Assert.That(Loading.VISIBLE_MIN, Is.EqualTo(0.8));
                Assert.That(t, Is.InRange(0.8, 1.15));
                Assert.That(shown, Is.EqualTo(Loading.FILES_SHARE).Within(0.02));
                Assert.That(Marks()[0], Is.EqualTo("[LoneWolf] boot screen"));
                Assert.That(Marks(), Has.None.Contains("intro"));
                Assert.That((Loading.TakeBoot(), Loading.TakeBoot()), Is.EqualTo((true, false)), "said once");
            }
            finally
            {
                Loading.StartShaderWarmup = was;
            }
        }

        /// <summary>Seconds from launch until the screen goes on (GotoLogin), for loads that are `target(t)` in.</summary>
        double LeaveSeconds(Func<double, double> target, double markLen)
        {
            Loading.ResetMarksForTests();
            flow.Calls.Clear();
            clock.Ms = 0;
            var loads = new FakeBootLoads();
            double t = 0.0;
            var view = new Loading { MarkPlaying = () => !(t >= markLen) };
            view.Ready(loads, new Vector2(1280f, 720f));
            while (t < 20.0 && flow.Calls.Count == 0)
            {
                t += 1.0 / 60.0;
                clock.Ms = (long)Math.Ceiling(t * 1000.0);
                loads.Goal = target(t);
                view.Process(1.0 / 60.0);
            }
            return flow.Calls.Count > 0 ? t : 99.0;
        }

        /// <summary>run_tests.gd _old_boot_seconds: 1.11.0's boot (a 2.4 s sting and floor, rate 6 to 0.985, a 0.4 s
        /// fade out), the baseline the start must not grow past.</summary>
        internal static double OldBootSeconds(Func<double, double> target)
        {
            const double dt = 1.0 / 60.0;
            double shown = 0.0, t = 0.0;
            while (t < 20.0)
            {
                t += dt;
                double goal = target(t);
                double floorP = Math.Min(1.0, Math.Max(0.0, t / 2.4));
                shown = Math.Max(shown, shown + (Math.Min(goal, floorP) - shown) * Math.Min(1.0, dt * 6.0));
                if (goal >= 1.0 && t >= 2.4 && shown > 0.985)
                    return Math.Max(t, 2.4) + 0.4;
            }
            return 99.0;
        }

        [Test]
        public void TheTimeoutCountsRealTimeNotFrames()
        {
            var loads = new FakeBootLoads { Goal = 0.5, Pending = 7 };
            clock.Ms = 5000;                       // the app ran 5 s before the screen
            var view = Boot(loads);
            view.Process(0.001);
            clock.Ms = 5000 + 12000;
            view.Process(0.001);
            Assert.That(view.Done, Is.False, "TIMEOUT_S of real time is not over it yet");
            clock.Ms = 5000 + 12001;
            view.Process(0.001);
            Assert.That(view.Done, Is.True, "over TIMEOUT_S of real time, however few frames ran");
            Assert.That(Marks(), Is.EqualTo(new[]
            {
                "[LoneWolf] boot screen", "[LoneWolf] boot timeout", "[LoneWolf] boot timeout: 7 files still loading",
            }));
            Assert.That(view.Text.text, Is.EqualTo("LOADING..."));
            Assert.That(view.Progress, Is.LessThan(0.01), "the bar as it was: the time floor held it");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "and it goes on at once");
        }

        [Test]
        public void HoldForTestKeepsTheBootScreenUp()
        {
            Loading.HoldForTest = true;
            var loads = new FakeBootLoads { Goal = 1.0 };
            var view = Boot(loads);
            double t = 0.0;
            for (int k = 0; k < 600; k++)
            {
                t += 1.0 / 60.0;
                clock.Ms = (long)Math.Ceiling(t * 1000.0);
                view.Process(1.0 / 60.0);
            }
            Assert.That(view.Done, Is.True);
            Assert.That(view.Text.text, Is.EqualTo(Loading.PctText(view.Stand)));
            Assert.That(view.Stand, Is.EqualTo(Loading.FILES_SHARE * view.Progress), "the files' part of the way");
            Assert.That(flow.Calls, Is.Empty, "no way on while a test holds the screen");
            Assert.That(view.Leaving, Is.False);
            Loading.HoldForTest = false;
            view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "it goes on once the hold is off");
        }

        [Test]
        public void TheFinishedBootStartsTheShaderWarmUpOnceButNotForAnAutomatedRunOrAHold()
        {
            int starts = 0;
            Action was = Loading.StartShaderWarmup;
            Loading.StartShaderWarmup = () => starts++;
            try
            {
                // the app (loading.gd _finish_boot: Game.autotest == "", not hold_for_test): once, as the boot finishes
                var view = Boot(null);                      // (made as an automated run: no studio mark to wait for)
                IntroSting.AutomatedRun = false;
                for (int k = 0; k < 120; k++)
                {
                    view.Process(1.0 / 60.0);
                    if (!view.Done)
                        Assert.That(starts, Is.EqualTo(0), "not before the files are in");
                }
                Assert.That(view.Done, Is.True);
                Assert.That(starts, Is.EqualTo(1), "the warm-up under the root, once");
                // an automated run: none
                IntroSting.AutomatedRun = true;
                view = Boot(null);
                for (int k = 0; k < 120; k++)
                    view.Process(1.0 / 60.0);
                Assert.That(view.Done, Is.True);
                Assert.That(starts, Is.EqualTo(1), "Game.autotest: no warm-up");
                // a test that holds the screen: none
                view = Boot(null);
                IntroSting.AutomatedRun = false;
                Loading.HoldForTest = true;
                for (int k = 0; k < 120; k++)
                    view.Process(1.0 / 60.0);
                Assert.That(view.Done, Is.True);
                Assert.That(starts, Is.EqualTo(1), "hold_for_test: no warm-up");
            }
            finally
            {
                Loading.StartShaderWarmup = was;
            }
        }

        [Test]
        public void TheDefaultWarmUpStartsNothingOutsidePlay()
        {
            int before = UnityEngine.Object.FindObjectsByType<WolfArena.Game.World.ShaderWarmup>(FindObjectsInactive.Include,
                FindObjectsSortMode.None).Length;
            Loading.StartShaderWarmup();
            Assert.That(UnityEngine.Object.FindObjectsByType<WolfArena.Game.World.ShaderWarmup>(FindObjectsInactive.Include,
                FindObjectsSortMode.None).Length, Is.EqualTo(before), "the Editor's edit mode runs none of its frames");
        }

        [Test]
        public void WhileTheMarkPlaysTheScreenWaitsButTheLoadsRun()
        {
            var loads = new FakeBootLoads { Goal = 1.0 };
            var view = Boot(loads);
            view.MarkPlaying = () => true;
            for (int k = 0; k < 300; k++)
                view.Process(1.0 / 60.0);
            Assert.That(loads.Polls, Is.EqualTo(300), "the loads are polled under the mark");
            Assert.That(view.Progress, Is.EqualTo(0.0), "the bar waits for the screen's own time");
            Assert.That(view.Text.text, Is.EqualTo("LOADING..."));
            Assert.That(view.Done, Is.False);
            Assert.That(flow.Calls, Is.Empty);
        }

        [Test]
        public void WithoutASceneFlowTheDoneScreenSaysSoOnceAndStays()
        {
            Services.Reset();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ILog>(log);
            var view = Boot(new FakeBootLoads { Goal = 1.0 });
            LogAssert.Expect(LogType.Error, "WolfArena: the boot screen is done, but no scene flow is registered (ISceneFlow): it stays");
            for (int k = 0; k < 600; k++)
                view.Process(1.0 / 60.0);
            Assert.That(view.Done, Is.True);
            Assert.That(view.Leaving, Is.True);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void WithoutLoadsTheScreenHasNothingToWaitFor()
        {
            var view = Boot(null);
            for (int k = 0; k < 120; k++)
                view.Process(1.0 / 60.0);
            Assert.That(view.Done, Is.True, "no files: all in (_poll_boot of none)");
            // (Godot's 1.1 with his VISIBLE_MIN of 1.0; ours is 0.8)
            Assert.That(Marks(), Is.EqualTo(new[] { "[LoneWolf] boot screen", "[LoneWolf] boot loaded 0 files in 1.0s" }));
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }));
        }

        // ------------------------------------------------------------------ the match card

        /// <summary>A golden value as Godot's data: objects as GDict (team_info's team match), the rest as read.</summary>
        static object Godotish(object o)
        {
            switch (o)
            {
                case Dictionary<string, object> d:
                    var g = new GDict();
                    foreach (var pair in d)
                        g[pair.Key] = Godotish(pair.Value);
                    return g;
                case List<object> l:
                    var list = new List<object>();
                    foreach (var e in l)
                        list.Add(Godotish(e));
                    return list;
                default:
                    return o;
            }
        }

        static void AssertInfo(GDict info, Dictionary<string, object> want, string what)
        {
            Assert.That(info.Keys(), Is.EquivalentTo(want.Keys), what + ": its keys");
            Assert.That(GV.Str(info["mode"]), Is.EqualTo((string)want["mode"]), what + " mode");
            Assert.That(GV.Str(info["badge"]), Is.EqualTo((string)want["badge"]), what + " badge");
            Assert.That((List<object>)info["chips"], Is.EqualTo(Golden.List(want["chips"])), what + " chips");
            Assert.That(GV.Str(info["desc"]), Is.EqualTo((string)want["desc"]), what + " desc");
        }

        [Test]
        public void TheMatchCardsWordsAreLoadingGds()
        {
            var cases = Golden.List(L()["match_info"]);
            Assert.That(cases.Count, Is.EqualTo(10));
            foreach (var o in cases)
            {
                var c = Golden.Obj(o);
                var a = Golden.List(c["args"]);
                var info = Loading.MatchInfo((bool)a[0], (string)a[1], (bool)a[2], (long)Golden.Num(a[3]), (long)Golden.Num(a[4]), (bool)a[5]);
                AssertInfo(info, Golden.Obj(c["info"]), "match_info" + Args(a, a.Count));
            }
            cases = Golden.List(L()["team_info"]);
            Assert.That(cases.Count, Is.EqualTo(7));
            for (int i = 0; i < cases.Count; i++)
            {
                var c = Golden.Obj(cases[i]);
                var info = Loading.TeamInfo((GDict)Godotish(c["tm"]), (long)Golden.Num(c["rounds"]));
                AssertInfo(info, Golden.Obj(c["info"]), "team_info case " + i);
            }
            var context = Golden.Obj(L()["context"]);
            Assert.That(Loading.TEAM_ROUNDS_TO_WIN, Is.EqualTo(Golden.I(context["TeamArena.TEAM_ROUNDS_TO_WIN"])));
            Assert.That(Loading.TeamRoundsToWin(), Is.EqualTo(Golden.I(context["Loading.team_rounds_to_win()"])),
                "no platform (an exported game's): TEAM_ROUNDS_TO_WIN");
            Assert.That(GameState.ROUNDS_TO_WIN, Is.EqualTo(Golden.I(context["Game.ROUNDS_TO_WIN"])));
        }

        [Test]
        public void AMatchWithACounterSaysItsNameAndItsRule()
        {
            var info = Loading.TeamInfo(new GDict { ["size"] = 4L, ["mode_id"] = "training", ["shop"] = true }, 4L);
            Assert.That(GV.Str(info["mode"]), Is.EqualTo("GUN COUNTER"));
            Assert.That(GV.Str(info["desc"]), Is.EqualTo("Spend your points before every round. Who lives keeps gun and armour."));
        }

        /// <summary>A node of a golden tree by its name (depth first; null: none).</summary>
        static Dictionary<string, object> GoldenNamed(Dictionary<string, object> g, string name)
        {
            if (g.TryGetValue("name", out var n) && (string)n == name)
                return g;
            if (!g.TryGetValue("children", out var ch))
                return null;
            foreach (var c in Golden.List(ch))
            {
                var found = GoldenNamed(Golden.Obj(c), name);
                if (found != null)
                    return found;
            }
            return null;
        }

        static string GoldenText(Dictionary<string, object> node) => (string)Golden.Obj(node["props"])["text"];

        static Dictionary<string, object> Kid(Dictionary<string, object> node, int i) => Golden.Obj(Golden.List(node["children"])[i]);

        [Test]
        public void TheMatchCardShowsTheMatchAsLoadingGdsCard()
        {
            // make_ui.gd's "match 1280x720": a new install's 1 vs 1 against the bot, the topic ROUNDS
            Loading.TopicForTest = "rounds";
            var g = Golden.Obj(Golden.Obj(L()["screens"])["match 1280x720"]);
            var host = new VisualElement { name = "Lobby" };
            var card = Loading.StartMatch(host, new Vector2(1280f, 720f));
            Assert.That(card.parent, Is.SameAs(host), "start_match: on top of its host");
            Assert.That(host[host.childCount - 1], Is.SameAs(card));
            Assert.That(card.name, Is.EqualTo("MatchLoading"));
            Assert.That(card.Mode, Is.EqualTo("match"));
            Assert.That(card.Topic, Is.EqualTo("rounds"));
            Assert.That(card.pickingMode, Is.EqualTo(PickingMode.Position), "it takes the touches over the lobby");
            var head = GoldenNamed(g, "TeachHead");
            var title = Kid(Kid(head, 0), 1);
            Assert.That(card.Q("TeachTitle").Q<Label>().text, Is.EqualTo(GoldenText(title)), "the topic's title");
            Assert.That(card.Q<Label>("TeachSub").text, Is.EqualTo(GoldenText(GoldenNamed(g, "TeachSub"))));
            var box = Kid(GoldenNamed(g, "MatchCard"), 0);
            Assert.That(card.Q<Label>("MatchBadge").text, Is.EqualTo(GoldenText(Kid(Kid(box, 0), 0))), "the badge");
            Assert.That(card.Q<Label>("MatchMode").text, Is.EqualTo(GoldenText(GoldenNamed(g, "MatchMode"))));
            var chips = new List<string>();
            foreach (var c in Golden.List(GoldenNamed(g, "MatchChips")["children"]))
                chips.Add(GoldenText(Kid(Golden.Obj(c), 0)));
            var shown = new List<string>();
            card.Q("MatchChips").Query<Label>().ForEach(l => shown.Add(l.text));
            Assert.That(shown, Is.EqualTo(chips), "the chips");
            Assert.That(card.Q<Label>("MatchDesc").text, Is.EqualTo(GoldenText(GoldenNamed(g, "MatchDesc"))));
            // (loading.gd's one long line "LOADING TRAINING GROUND (CARGO CAGE)..." is a word beside the percent here: the mode
            // stands in the card, the arena's name over it)
            Assert.That(GoldenText(GoldenNamed(g, "ProgressStatus")), Is.EqualTo("LOADING " + card.Q<Label>("MatchMode").text + " ("
                + card.Q<Label>("MatchArena").text + ")..."), "the same three things");
            Assert.That(card.Status.text, Is.EqualTo("LOADING"));
            Assert.That(card.Status.name, Is.EqualTo("ProgressStatus"));
            Assert.That(card.Pct.text, Is.EqualTo(GoldenText(GoldenNamed(g, "ProgressPct"))));
            Assert.That(Loading.TIPS["rounds"], Does.Contain(card.Tip.text), "one tip, about what the drawing shows");
            Assert.That(card.Q<Canvas2D>("TeachCard"), Is.Not.Null, "the topic's drawing");
            Assert.That(card.Q<Canvas2D>("ProgressLine"), Is.SameAs(card.Bar));
            Assert.That(card.Bar.parent, Is.SameAs(card), "the water is the page's own, under a camera's cutout too");
            Assert.That(card.Q("MatchLogo"), Is.Not.Null, "the logo top right");
        }

        /// <summary>A held card loads from its first moment and takes the touches; its picture comes later. The long frame that makes the graphics
        /// programs waits for the picture.</summary>
        [Test]
        public void AHeldCardLoadsAtOnceAndIsSeenLater()
        {
            var host = new VisualElement { name = "Lobby" };
            Func<bool, bool> was = Loading.ArenaPrepared;
            try
            {
                int programs = 0;
                double now = 0.0, asked = -1.0;
                Loading.ArenaPrepared = start =>
                {
                    if (start && programs++ == 0)
                        asked = now;
                    return true;
                };
                var card = Loading.StartMatch(host, new Vector2(1280f, 720f));
                card.HoldPicture(0.45);
                Assert.That((card.Held, card.pickingMode), Is.EqualTo((true, PickingMode.Position)));
                Assert.That(card.childCount, Is.GreaterThan(3));
                foreach (var part in card.Children())
                    Assert.That(part.style.visibility.value, Is.EqualTo(Visibility.Hidden), part.name);
                int calls = flow.Calls.Count;
                double seen = -1.0, left = -1.0;
                while (now < 2.0)
                {
                    now += 0.02;
                    card.Process(0.02);
                    if (seen < 0.0 && !card.Held)
                        seen = now;
                    if (left < 0.0 && flow.Calls.Count > calls)
                        left = now;
                }
                Assert.That(seen, Is.EqualTo(0.46).Within(0.021));
                foreach (var part in card.Children())
                    Assert.That(part.style.visibility.keyword, Is.EqualTo(StyleKeyword.Null), part.name);
                Assert.That(asked, Is.GreaterThanOrEqualTo(seen), "the programs after it");
                Assert.That(left, Is.EqualTo(Loading.MATCH_MIN_S).Within(0.021), "no later than a card that is seen at once");
                var plain = Loading.StartMatch(host, new Vector2(1280f, 720f));
                plain.HoldPicture(0.0);
                Assert.That(plain.Held, Is.False);
            }
            finally
            {
                Loading.ArenaPrepared = was;
            }
        }

        /// <summary>The page is read from the lower left: the arena's name, the match's card, the percent over the water, all on one
        /// edge; the topic's title and drawing above and beside them, the tip under the drawing. Nothing lies on anything else,
        /// every word of every drawing stands on the page and every tip fits its one line.</summary>
        [TestCase(1280, 720)]
        [TestCase(1600, 720)]
        [TestCase(1280, 960)]
        public void WhereWhatAndHowFarStandAtTheLowerLeft(int w, int h)
        {
            foreach (string topic in Loading.TOPIC_KEYS)
            {
                Loading.TopicForTest = topic;
                using var window = new GodotWindow(fonts, w, h);
                var over = new VisualElement();
                window.Show(over);
                Loading page = Loading.StartMatch(over, new Vector2(w, h));
                window.LayOut();
                Rect Of(string name) => page.Q(name).worldBound;
                Rect arena = Of("MatchArena"), card = Of("MatchCard"), pct = Of("ProgressPct"), word = Of("ProgressStatus"), tip = Of("ProgressTip"),
                    water = Of("ProgressLine"), head = Of("TeachHead"), drawing = Of("TeachCard"), logo = Of("MatchLogo");
                string at = topic + " at " + w + " x " + h + ": ";
                Assert.That(page.Q<Label>("MatchArena").text, Is.EqualTo("CARGO CAGE"), "the first hall, till another is picked");
                foreach (Rect r in new[] { arena, card, pct })
                    Assert.That(r.x, Is.EqualTo(Loading.EDGE_X).Within(1f), at + "one left edge");
                Assert.That(arena.y, Is.GreaterThan(h * 0.45f), at + "in the lower half");
                Assert.That(card.y, Is.GreaterThanOrEqualTo(arena.yMax), at + "the card under the arena's name");
                Assert.That(pct.y, Is.GreaterThanOrEqualTo(card.yMax), at + "the percent under the card");
                Assert.That(word.x, Is.GreaterThanOrEqualTo(pct.xMax), at + "LOADING beside the percent");
                Rect bed = Of("WaterBed");
                Assert.That(new[] { bed.x, bed.width, bed.yMax }, Is.EqualTo(new[] { 0f, w, h }).Within(0.5f), at + "the water over the whole foot");
                Assert.That(new[] { water.x, water.width, water.yMax }, Is.EqualTo(new[] { 0f, w, h - Loading.WATER_BED }).Within(0.5f), at + "what rises, over its bed");
                Assert.That(bed.y, Is.InRange(water.yMax - 2f, water.yMax), at + "no gap between them");
                Assert.That(pct.yMax, Is.LessThanOrEqualTo(water.y), at + "the percent over the water's highest");
                Assert.That(tip.yMax, Is.LessThanOrEqualTo(water.y), at + "the tip too");
                Assert.That(tip.xMax, Is.EqualTo(w - Loading.EDGE_X).Within(1f), at + "the tip ends as far from its side");
                Assert.That(tip.x, Is.GreaterThan(word.xMax), at + "the tip clear of LOADING");
                Assert.That(head.yMax, Is.LessThan(arena.y), at + "the topic's title over the match");
                Assert.That(logo.x, Is.GreaterThan(head.xMax), at + "the logo clear of the title");
                Assert.That(drawing.x, Is.GreaterThan(card.xMax), at + "the drawing clear of the card");
                Assert.That(drawing.yMax, Is.LessThan(tip.y), at + "the drawing over the tip");
                Assert.That(drawing.y, Is.GreaterThan(logo.yMax), at + "the drawing under the logo");
                var ci = new RecordingCanvas(new FontMetrics(fonts)) { Size = drawing.size };
                Loading.TeachCard.Paint(ci, topic, Loading.TEAM_ROUNDS_TO_WIN);
                foreach (CanvasCall c in ci.Calls)
                {
                    if (c.Op != "draw_string") continue;
                    var pos = (Vector2)c["pos"] + drawing.position;
                    float wide = UiKit.StringWidth((string)c["font"], (string)c["text"], (int)c["font_size"]);
                    var word1 = new Rect(pos.x, pos.y - (int)c["font_size"], wide, (int)c["font_size"]);
                    string says = at + c["text"] + " " + word1;
                    Assert.That(word1.xMin, Is.GreaterThan(0f), says);
                    Assert.That(word1.xMax, Is.LessThan(w), says);
                    foreach (Rect r in new[] { arena, card, pct, head, tip, logo })
                        Assert.That(word1.Overlaps(r), Is.False, says + " lies on " + r);
                }
                Label line = page.Tip;
                Assert.That(line.resolvedStyle.whiteSpace, Is.EqualTo(WhiteSpace.NoWrap), at + "one line");
                foreach (string t in Loading.TIPS[topic])
                {
                    Vector2 need = line.MeasureTextSize(t, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    Assert.That(need.x, Is.LessThan(tip.width), at + "the tip fits: " + t);
                    Assert.That(need.y, Is.LessThanOrEqualTo(tip.height), at + "and stands: " + t);
                }
                foreach (string most in new[] { "99%", "88%" })
                    Assert.That(UiKit.StringWidth("heavy", most, 38), Is.LessThan(pct.width), at + "the percent fits: " + most);
            }
        }

        [Test]
        public void EachTopicDrawsItsCard()
        {
            foreach (var topic in Loading.TOPIC_KEYS)
            {
                Loading.TopicForTest = topic;
                var card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
                Assert.That(card.Topic, Is.EqualTo(topic));
                Assert.That(card.Q("TeachTitle").Q<Label>().text, Is.EqualTo(Loading.TOPICS[topic].title));
                var ci = new RecordingCanvas { Size = new Vector2(537.6f, 432f) };   // (0.42 x 0.6 of 1280 x 720)
                Loading.TeachCard.Paint(ci, topic, Loading.TEAM_ROUNDS_TO_WIN);
                Assert.That(ci.Calls.Count, Is.GreaterThan(2), topic + ": the card and its drawing");
            }
            Loading.TopicForTest = "no such topic";
            var any = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            Assert.That(Loading.TOPIC_KEYS, Does.Contain(any.Topic), "an unknown topic for a test: a random one");
        }

        /// <summary>The part of a sign's picture that is drawn on (more than a tenth opaque) below `from` of it, in shares of it, from its
        /// file.</summary>
        static Rect DrawnPart(string sign, float from = 0f)
        {
            var t = new Texture2D(2, 2);
            try
            {
                string file = Path.Combine(Application.dataPath, "WolfArena", "Resources", "Art", "Hud", sign + ".png");
                Assert.That(t.LoadImage(File.ReadAllBytes(file)), Is.True, sign);
                Assert.That(t.width, Is.EqualTo(t.height), sign + ": a square picture");
                Color32[] px = t.GetPixels32();
                int x0 = t.width, y0 = t.height, x1 = 0, y1 = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a <= 25) continue;
                    int x = i % t.width, y = t.height - 1 - i / t.width;
                    if (y < from * t.height) continue;
                    x0 = Math.Min(x0, x);
                    y0 = Math.Min(y0, y);
                    x1 = Math.Max(x1, x + 1);
                    y1 = Math.Max(y1, y + 1);
                }
                float side = t.width;
                return Rect.MinMaxRect(x0 / side, y0 / side, x1 / side, y1 / side);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(t);
            }
        }

        /// <summary>The points where a drawing's callouts begin (their dots), in the order of their words.</summary>
        static List<Vector2> Points(RecordingCanvas ci)
        {
            var at = new List<Vector2>();
            foreach (CanvasCall c in ci.Calls)
                if (c.Op == "draw_circle" && (float)c["radius"] == 5f && (Color)c["color"] == UiKit.ACCENT_LINE)
                    at.Add((Vector2)c["position"]);
            return at;
        }

        /// <summary>The wall's drawing is made of the signs of the match's own buttons: sand bags, the low fighter behind them,
        /// his medkit at his back, all on the ground; the shots end at the bags, each word's line at what it names.</summary>
        [Test]
        public void TheWallsDrawingIsMadeOfTheMatchsOwnSigns()
        {
            foreach (var size in new[] { new Vector2(640f, 432f), new Vector2(537.6f, 432f) })
            {
                var ci = new RecordingCanvas { Size = size };
                Loading.TeachCard.Paint(ci, "wall", Loading.TEAM_ROUNDS_TO_WIN);
                Rect ground = default;
                foreach (CanvasCall c in ci.Calls)
                    if (c.Op == "draw_rect" && (Color)c["color"] == UiKit.CARD) ground = (Rect)c["rect"];
                Assert.That(ground.width, Is.GreaterThan(size.x * 0.9f), "the ground");
                Rect Sign((string name, Rect part) sign, float from = 0f)
                {
                    Rect drawn = DrawnPart(sign.name, from);
                    Assert.That(new[] { sign.part.x, sign.part.y, sign.part.xMax, sign.part.yMax },
                        Is.EqualTo(new[] { drawn.x, drawn.y, drawn.xMax, drawn.yMax }).Within(0.012f), sign.name + ": the part of its picture it fills");
                    Assert.That(HudDraw.Tex(sign.name), Is.Not.Null, sign.name);
                    Rect at = default;
                    int count = 0;
                    foreach (CanvasCall c in ci.Calls)
                    {
                        if (c.Op != "draw_texture_rect_region" || !ReferenceEquals(c["texture"], HudDraw.Tex(sign.name))) continue;
                        count++;
                        at = (Rect)c["rect"];
                        var part = (Rect)c["src_rect"];
                        float side = HudDraw.Tex(sign.name).height;
                        Assert.That(part.y / side, Is.EqualTo(sign.part.y).Within(1e-4f), sign.name);
                        Assert.That(at.width / at.height, Is.EqualTo(part.width / part.height).Within(1e-3f), sign.name + ": its own shape, not mirrored");
                    }
                    Assert.That(count, Is.EqualTo(1), sign.name);
                    Assert.That(at.yMax, Is.EqualTo(ground.y).Within(0.5f), sign.name + " stands on the ground");
                    return at;
                }
                Rect bags = Sign(Loading.TeachCard.BAGS), low = Sign(Loading.TeachCard.LOW, 0.23f), kit = Sign(Loading.TeachCard.KIT);
                Assert.That(kit.x, Is.GreaterThan(6f), "on the card");
                Assert.That(low.x, Is.GreaterThan(kit.xMax), "the fighter before his medkit");
                Assert.That(low.xMax, Is.LessThan(bags.x), "behind the wall");
                Assert.That(low.y, Is.GreaterThan(bags.y + bags.height * 0.2f), "lower than it");
                Assert.That(bags.y, Is.InRange(size.y * 0.25f, size.y * 0.5f), "a large wall, all of it on the card");
                int shots = 0;
                foreach (CanvasCall c in ci.Calls)
                {
                    if (c.Op != "draw_multiline" || (Color)c["color"] != HudDraw.ORANGE) continue;
                    shots++;
                    var p = (IReadOnlyList<Vector2>)c["points"];
                    Assert.That(p[0].x, Is.InRange(bags.xMax + 70f, size.x), "a shot comes from the right");
                    Assert.That(p[p.Count - 1].x, Is.InRange(bags.xMax, bags.xMax + 8f), "and ends at the bags");
                    Assert.That(p[p.Count - 1].y, Is.InRange(bags.y, bags.yMax), "on their height");
                }
                Assert.That(shots, Is.EqualTo(3));
                List<Vector2> at = Points(ci);
                Assert.That(at.Count, Is.EqualTo(3));
                Assert.That(bags.Contains(at[0]), Is.True, "SHIELD WALL points at the bags");
                Assert.That((at[1] - new Vector2(kit.center.x, kit.y)).magnitude, Is.LessThan(0.5f), "HEAL BEHIND IT at the medkit");
                Assert.That(at[2].x, Is.InRange(bags.xMax, bags.xMax + 8f), "SHOTS STOP HERE at a shot's end");
            }
        }

        /// <summary>Round the safe ring is water, in it a dry floor; each word's line ends on what it names.</summary>
        [Test]
        public void WaterStandsRoundTheSafeRing()
        {
            var ci = new RecordingCanvas { Size = new Vector2(640f, 432f) };
            Loading.TeachCard.Paint(ci, "zone", Loading.TEAM_ROUNDS_TO_WIN);
            Rect water = default;
            Vector2 middle = default;
            float ring = 0f;
            int waves = 0;
            var boxes = new List<Rect>();
            foreach (CanvasCall c in ci.Calls)
            {
                if (c.Op == "draw_rect")
                {
                    if ((Color)c["color"] == Loading.TeachCard.WATER) water = (Rect)c["rect"];
                    else boxes.Add((Rect)c["rect"]);
                }
                else if (c.Op == "draw_circle" && (Color)c["color"] == Loading.TeachCard.FLOOR)
                {
                    middle = (Vector2)c["position"];
                    ring = (float)c["radius"];
                }
                else if (c.Op == "draw_polyline" && (float)c["width"] == 1.5f)
                {
                    waves++;
                    Assert.That(ring, Is.Zero, "the waves under the dry floor");
                    foreach (Vector2 p in (IReadOnlyList<Vector2>)c["points"])
                        Assert.That(p.x > water.x - 0.5f && p.x < water.xMax + 0.5f && p.y > water.y && p.y < water.yMax, Is.True, "a wave in the water: " + p);
                }
            }
            Assert.That(water.width, Is.GreaterThan(300f));
            Assert.That(waves, Is.GreaterThan(8));
            Assert.That(boxes.Count, Is.EqualTo(5), "the containers");
            Assert.That(ring, Is.InRange(water.width * 0.3f, water.width * 0.4f));
            Assert.That(PaletteTests.Contrast(UiKit.TEXT, Loading.TeachCard.WATER), Is.GreaterThan(4.5), "a word could stand on the water");
            Color mud = Loading.TeachCard.WATER;
            Assert.That(mud.r > mud.g && mud.g > mud.b * 1.3f, Is.True, "muddy, as the match's flood");
            Assert.That(PaletteTests.Contrast(Loading.TeachCard.FOAM, Loading.TeachCard.FLOOR), Is.GreaterThan(7.0), "the foam's line on the floor");
            CanvasCall foam = ci.Calls.Find(c => c.Op == "draw_polyline" && (float)c["width"] == 5f);
            Assert.That(foam, Is.Not.Null, "the line of foam");
            foreach (Vector2 p in (IReadOnlyList<Vector2>)foam["points"])
                Assert.That((p - middle).magnitude, Is.EqualTo(ring).Within(ring * 0.05f), "on the water's edge");
            List<Vector2> at = Points(ci);
            Assert.That(at.Count, Is.EqualTo(3));
            Assert.That((at[0] - middle).magnitude, Is.LessThan(ring - 5f), "DRY GROUND: a point on the dry floor");
            foreach (Rect b in boxes)
                Assert.That(b.Contains(at[0]), Is.False, "and not on a container");
            Assert.That((at[1] - middle).magnitude, Is.EqualTo(ring).Within(0.5f), "IT CLOSES IN: the ring");
            Assert.That((at[2] - middle).magnitude, Is.GreaterThan(ring + 5f), "WATER: beyond it");
            Assert.That(water.Contains(at[2]), Is.True, "in the water");
        }

        /// <summary>The game's look has no indigo and no purple: none of the drawings either.</summary>
        [Test]
        public void NoDrawingHasIndigoOrPurpleInIt()
        {
            foreach (string topic in Loading.TOPIC_KEYS)
            {
                var ci = new RecordingCanvas { Size = new Vector2(640f, 432f) };
                Loading.TeachCard.Paint(ci, topic, Loading.TEAM_ROUNDS_TO_WIN);
                foreach (CanvasCall c in ci.Calls)
                    foreach (object value in c.Values)
                    {
                        if (!(value is Color color) || color.a < 0.05f) continue;
                        Color.RGBToHSV(color, out float hue, out float full, out _);
                        Assert.That(full > 0.08f && hue > 0.597f && hue < 0.93f, Is.False, topic + ": " + c.Op + " " + color);
                    }
            }
        }

        [Test]
        public void TheMatchCardFillsItsLineAndGoesOnToTheArenaAsLoadingGds()
        {
            var tl = Golden.Obj(Golden.Obj(L()["match_timelines"])["the arena loaded at once"]);
            const double dt = 1.0 / 60.0;          // (the golden's 0.016666666666666666)
            Assert.That(Golden.Num(tl["dt"]), Is.EqualTo(dt).Within(1e-15));
            var shown = Golden.List(tl["shown"]);
            var texts = new Dictionary<int, string>();
            foreach (var o in Golden.List(tl["texts"]))
            {
                var a = Golden.List(o);
                texts[Golden.I(a[0])] = (string)a[1];
            }
            int leave = Golden.I(tl["leave_frame"]);
            Assert.That(leave, Is.EqualTo(72), "MATCH_MIN_S at 60 frames a second");
            var card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            Assert.That(card.Pct.text, Is.EqualTo("0%"));
            string want = "0%";
            for (int f = 1; f <= shown.Count; f++)
            {
                card.Process(dt);
                Assert.That(card.Progress, Is.EqualTo(Golden.Num(shown[f - 1])).Within(1e-12), "the shown progress, frame " + f);
                if (texts.TryGetValue(f, out var t))
                    want = t;
                Assert.That(card.Pct.text, Is.EqualTo(want), "the percent, frame " + f);
                Assert.That(card.Leaving, Is.EqualTo(f >= leave), "leaving, frame " + f);
                Assert.That(flow.Calls, Is.EqualTo(f >= leave ? new[] { "goto_arena" } : new string[0]), "the way on, frame " + f);
            }
            for (int k = 0; k < 120; k++)
                card.Process(dt);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "once");
            Assert.That(Marks(), Is.Empty, "the match card marks nothing (game.gd's marks are the arena's)");
        }

        [Test]
        public void TheMatchCardWaitsForItsTestDelay()
        {
            Loading.DelayForTest = 2.0;
            var card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            for (int k = 0; k < 150; k++)
                card.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.Empty, "delay_for_test: real seconds (the clock has not moved)");
            clock.Ms += 2000;
            card.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
        }

        /// <summary>The GPU programs of the match's graphics level are made under the card, not in the first fight: once the card is
        /// on the screen (its third frame), and it stays until they are there, its line short of the end, but never longer than
        /// MATCH_MAX_S, so that no one in an online room waits longer than before.</summary>
        [Test]
        public void TheMatchCardWaitsForItsLevelsProgramsButNeverLongerThanItsLimit()
        {
            Func<bool, bool> was = Loading.ArenaPrepared;
            try
            {
                int started = 0;
                bool there = false;
                Loading.ArenaPrepared = start =>
                {
                    started += start ? 1 : 0;
                    return there;
                };
                var card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
                card.Process(1.5);                          // (the frame that opens it can be a long one)
                card.Process(1.0 / 60.0);
                Assert.That(started, Is.EqualTo(0), "the card is on the screen first");
                Assert.That(flow.Calls, Is.Empty);
                for (int k = 0; k < 120; k++)
                    card.Process(1.0 / 60.0);
                Assert.That(started, Is.EqualTo(120), "asked in every frame");
                Assert.That(flow.Calls, Is.Empty, "past MATCH_MIN_S: still being made");
                Assert.That(card.Progress, Is.EqualTo(0.85).Within(1e-3), "and the line says so");
                there = true;
                card.Process(1.0 / 60.0);
                Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "there: on to the arena");
                card.Process(1.0 / 60.0);
                Assert.That(started, Is.EqualTo(121), "nothing is started any more once it leaves");

                there = false;                              // one that never ends
                flow.Calls.Clear();
                card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
                clock.Ms += (long)(Loading.MATCH_MAX_S * 1000.0) - 1;
                for (int k = 0; k < 300; k++)
                    card.Process(1.0 / 60.0);
                Assert.That(flow.Calls, Is.Empty);
                clock.Ms += 1;
                card.Process(1.0 / 60.0);
                Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "MATCH_MAX_S of real time");
            }
            finally
            {
                Loading.ArenaPrepared = was;
            }
        }

        [Test]
        public void ATeamMatchShowsItsTeamsAndAnOnlineMatchItsOpponent()
        {
            var game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            Services.Register<GameState>(game);
            game.TeamMatch = LobbyRules.OfflineMatch(2, "training", 1, "NEO WOLF 7", "");
            var card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            Assert.That(card.Q<Label>("MatchBadge").text, Is.EqualTo(" DUO "));
            var chips = new List<string>();
            card.Q("MatchChips").Query<Label>().ForEach(l => chips.Add(l.text));
            Assert.That(chips, Is.EqualTo(new[] { "FIRST TO 4", "2 VS 2", "VS BOTS", "BOT: NORMAL" }));
            Assert.That(card.Q<Label>("MatchDesc").text, Is.EqualTo("Knock the other team down, revive your teammates, win the round together."));
            Assert.That(card.Q<Label>("MatchMode").text, Is.EqualTo("TRAINING GROUND"));
            Assert.That(card.Status.text, Is.EqualTo("LOADING"));
            // the online 1 vs 1: the session's opponent (the online lane's Game.session)
            game.TeamMatch = new GDict();
            game.Online = true;
            Loading.Session = () => ("RIVAL", false);
            card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            chips.Clear();
            card.Q("MatchChips").Query<Label>().ForEach(l => chips.Add(l.text));
            Assert.That(card.Q<Label>("MatchMode").text, Is.EqualTo("LONE WOLF"));
            Assert.That(chips, Is.EqualTo(new[] { "FIRST TO 5", "1 VS 1 ONLINE", "VS RIVAL" }));
        }

        // ------------------------------------------------------------------ the screen

        [TestCase("boot 1280x720", 1280f, 720f)]
        [TestCase("boot 1600x720", 1600f, 720f)]
        public void TheBootScreenIsLoadingGds(string screen, float w, float h)
        {
            var view = Boot(new FakeBootLoads(), w, h);
            AssertNode(view, OurBoot(Golden.Obj(Golden.Obj(L()["screens"])[screen]), w), screen);
            Assert.That(view.Art, Is.SameAs(view.Q<UiTextureRect>("KeyArt")));
            Assert.That(view.Bar, Is.SameAs(view.Q<Canvas2D>("ProgressLine")));
            Assert.That(view.Text, Is.SameAs(view.Q<Label>("ProgressText")));
        }

        /// <summary>The golden boot screen, `w` px wide, with what ours has otherwise (Tools/ported_from/look.txt, THE LOGO, THE LOADING
        /// PAGE): the logo large in the middle, on the picture itself; the progress is water over the page's whole foot, under the
        /// words' layer; the words stand big at the lower left over it; the picture grows dark from FOOT_DARK down.</summary>
        static Dictionary<string, object> OurBoot(Dictionary<string, object> g, float w)
        {
            var kids = Golden.List(g["children"]);
            var words = Golden.List(GoldenNamed(g, "Content")["children"]);
            Dictionary<string, object> bar = GoldenNamed(g, "ProgressLine"), text = Golden.Obj(GoldenNamed(g, "ProgressText")["props"]);
            words.Remove(bar);
            kids.Insert(kids.Count - 1, bar);
            const double foot = (float)(1.0 - Loading.WATER_H);
            bar["props"] = new Dictionary<string, object>
            {
                ["mouse_filter"] = "Ignore", ["anchor_top"] = foot, ["anchor_right"] = 1.0, ["anchor_bottom"] = 1.0, ["offset_bottom"] = (double)-Loading.WATER_BED,
            };
            Color deep = Loading.WATER_DEEP;
            kids.Insert(kids.Count - 2, new Dictionary<string, object>
            {
                ["class"] = "ColorRect", ["name"] = "WaterBed", ["props"] = new Dictionary<string, object>
                {
                    ["mouse_filter"] = "Ignore", ["anchor_top"] = 1.0, ["anchor_right"] = 1.0, ["anchor_bottom"] = 1.0, ["offset_top"] = -Loading.WATER_BED - 1.0,
                    ["color"] = new List<object> { (double)deep.r, (double)deep.g, (double)deep.b, 1.0 },
                },
            });
            foreach (var put in new Dictionary<string, object>
                     {
                         ["anchor_left"] = 0.0, ["anchor_right"] = (double)0.6f, ["anchor_top"] = foot, ["anchor_bottom"] = foot, ["offset_left"] = (double)Loading.EDGE_X,
                         ["offset_top"] = -54.0, ["offset_bottom"] = -8.0, ["horizontal_alignment"] = "Left", ["theme_override_font_sizes/font_size"] = 30.0,
                     })
                text[put.Key] = put.Value;
            var shade = Golden.Obj(Golden.Obj(Golden.Obj(Golden.Obj(kids[2])["props"])["texture"])["gradient"]);
            var stops = Golden.List(shade["offsets"]);
            Assert.That(Golden.F(stops[2]), Is.EqualTo(0.86f), "his foot");
            stops[2] = (double)Loading.FOOT_DARK;
            Dictionary<string, object> logo = GoldenNamed(g, "BootLogo"), at = Golden.Obj(logo["props"]);
            words.Remove(logo);
            kids.Insert(3, logo);
            // the numbers of a logo of 900 x 266 are (-205, 16, 205, 137) at 1280 x 720 and (-256, 16, 256, 167) at 1600 x 720
            double form = OurLogosForm(at), wide = Whole(Math.Min(w * 0.32, 720.0 * 0.26 * form)), left = -Whole(wide / 2.0);
            at["anchor_left"] = at["anchor_right"] = 0.5;
            (at["offset_left"], at["offset_top"], at["offset_right"], at["offset_bottom"]) = (left, 16.0, left + wide, 16.0 + Whole(wide / form));
            return g;
        }

        /// <summary>The golden logo's picture gets the size of the one that lies there; its form, width by height. The first game's is
        /// 900 x 266, and so is a drawn one of ours; a painted one has a form of its own (tools/mark/mark.py).</summary>
        internal static double OurLogosForm(Dictionary<string, object> props)
        {
            Texture2D ours = UiKit.Texture("logo.png");
            Golden.Obj(props["texture"])["texture_size"] = new List<object> { (double)ours.width, (double)ours.height };
            return (double)ours.width / ours.height;
        }

        static double Whole(double v) => Math.Round(v, MidpointRounding.AwayFromZero);

        [Test]
        public void AnOnlineSeatsCardIsTheDuelsForASeatOfOneAndSaysTheRoomsOwnRounds()
        {
            // (the match server's seats: Searches.SeatMatch's {size, online, mode_id}; the 1 vs 1's card is loading.gd's
            // match_info, never a DUO's; a custom room plays to its own number of rounds, any other seat to 5 or 4)
            var game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            Services.Register<GameState>(game);
            GDict Seat(long size, string id) => new GDict { { "size", size }, { "online", true }, { "mode_id", id } };
            game.TeamMatch = Seat(1, "solo");
            Assert.That(CardWords(), Is.EqualTo("LONE WOLF | 1 VS 1 | FIRST TO 5, 1 VS 1 ONLINE, VS PLAYER | Win the duel before the flood closes in."));
            game.Practice = true;                       // (left over from a TRAINING: an online seat is no practice)
            game.TeamMatch["vs"] = "RIVAL";
            Assert.That(CardWords(), Is.EqualTo("LONE WOLF | 1 VS 1 | FIRST TO 5, 1 VS 1 ONLINE, VS RIVAL | Win the duel before the flood closes in."));
            game.Practice = false;
            game.RoomRules = new GDict { { "rounds", 3L } };
            Assert.That(CardWords(), Does.Contain("| 1 VS 1 | FIRST TO 3, 1 VS 1 ONLINE,"), "a room's: its number");
            game.TeamMatch = Seat(2, "duo");
            Assert.That(CardWords(), Is.EqualTo("LONE WOLF | DUO | FIRST TO 3, 2 VS 2, VS PLAYER | Knock the other team down, revive your teammates, win the round together."));
            game.RoomRules = new GDict();
            Assert.That(CardWords(), Does.Contain("| DUO | FIRST TO 4, 2 VS 2,"));
            game.TeamMatch = Seat(4, "squad");
            Assert.That(CardWords(), Does.Contain("| SQUAD | FIRST TO 4, 4 VS 4,"));
        }

        // the match card's mode, badge, chips and line, as the player reads them
        static string CardWords()
        {
            var card = Loading.StartMatch(new VisualElement(), new Vector2(1280f, 720f));
            var chips = new List<string>();
            card.Q("MatchChips").Query<Label>().ForEach(l => chips.Add(l.text));
            string words = card.Q<Label>("MatchMode").text + " | " + card.Q<Label>("MatchBadge").text.Trim() + " | " + string.Join(", ", chips)
                + " | " + card.Q<Label>("MatchDesc").text;
            card.RemoveFromHierarchy();
            return words;
        }

        [Test]
        public void TheLogoSitsInTheTopRightCornerAsMakeLogoPutsIt()
        {
            var cases = Golden.List(L()["make_logo"]);
            Assert.That(cases.Count, Is.EqualTo(6));
            foreach (var o in cases)
            {
                var c = Golden.Obj(o);
                var s = Golden.List(c["screen"]);
                var vs = new Vector2(Golden.F(s[0]), Golden.F(s[1]));
                Dictionary<string, object> logo = Golden.Obj(c["logo"]), at = Golden.Obj(logo["props"]);
                double his = Golden.Num(at["offset_left"]), form = OurLogosForm(at), wide = Math.Min(vs.x * 0.18, vs.y * 0.12 * form);
                at["offset_left"] = Golden.Num(at["offset_right"]) - Whole(wide);
                at["offset_bottom"] = Golden.Num(at["offset_top"]) + Whole(wide / form);
                if (form == 900.0 / 266.0)
                    Assert.That(Golden.Num(at["offset_left"]), Is.EqualTo(his), "his form: his place");
                AssertNode(Loading.MakeLogo("BootLogo", vs), logo, "make_logo at " + vs);
            }
        }

        /// <summary>The logo of the boot page and of the login page: in the middle, a name on one line as wide as BIG_W lets it be, one
        /// on two lines as high as BIG_H does; the picture's own form, whole pixels.</summary>
        [TestCase(1280f, 720f, 900, 266, 410f, 121f)]
        [TestCase(1600f, 720f, 900, 266, 512f, 151f)]
        [TestCase(1280f, 720f, 1000, 500, 374f, 187f)]
        [TestCase(1600f, 720f, 1000, 500, 374f, 187f)]
        [TestCase(1280f, 960f, 1000, 500, 410f, 205f)]
        public void TheBigLogoStandsInTheMiddleOfThePicturesSky(float w, float h, int wide, int high, float shownWide, float shownHigh)
        {
            var tex = new Texture2D(wide, high);
            try
            {
                var lg = new UiTextureRect { Texture = tex };
                Loading.PlaceBigLogo(lg, new Vector2(w, h));
                Assert.That(lg.style.left.value, Is.EqualTo(Length.Percent(50f)));
                Assert.That(lg.style.marginLeft.value.value, Is.EqualTo(-shownWide / 2f).Within(0.51f), "as far to the left as to the right");
                Assert.That((lg.style.width.value.value, lg.style.height.value.value), Is.EqualTo((shownWide, shownHigh)));
                Assert.That(lg.style.marginTop.value.value, Is.EqualTo((float)Math.Round(h * Loading.BIG_TOP)));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        /// <summary>The boot screen's pictures (the key art, the logo) and the studio mark's (intro_sting.gd's
        /// emblem.png) are the game's, at their sizes; the logo may have a form of its own (a painted one: tools/mark/mark.py), sharp
        /// on a screen of 2400 x 1080 and not heavier than it needs to be.</summary>
        [Test]
        public void ThePicturesAreTheGamesCopies()
        {
            var images = Golden.Obj(L()["images"]);
            Assert.That(images.Keys, Is.EquivalentTo(new[] { "keyart_clean.jpg", "logo.png", "emblem.png" }));
            foreach (var pair in images)
            {
                var t = UiKit.Texture(pair.Key);
                Assert.That(t, Is.Not.Null, pair.Key);
                var size = Golden.List(pair.Value);
                if (pair.Key == "logo.png" && t.height != Golden.I(size[1]))
                {
                    Assert.That((t.width, t.height), Is.LessThanOrEqualTo((1024, 512)), "a painted logo's form");
                    Assert.That(t.width >= 2400 * Loading.BIG_W || t.height >= 1080 * Loading.BIG_H, Is.True, "sharp on a large phone: " + t.width + " x " + t.height);
                    Assert.That(t.height, Is.LessThanOrEqualTo(512));
                    continue;
                }
                Assert.That(t.width, Is.EqualTo(Golden.I(size[0])), pair.Key + " width");
                Assert.That(t.height, Is.EqualTo(Golden.I(size[1])), pair.Key + " height");
            }
        }

        const float EPS = 1e-6f;

        internal static void AssertColor(Color actual, object golden, string what)
        {
            var c = Golden.List(golden);
            Assert.That(actual.r, Is.EqualTo(Golden.F(c[0])).Within(EPS), what + " r");
            Assert.That(actual.g, Is.EqualTo(Golden.F(c[1])).Within(EPS), what + " g");
            Assert.That(actual.b, Is.EqualTo(Golden.F(c[2])).Within(EPS), what + " b");
            Assert.That(actual.a, Is.EqualTo(Golden.F(c[3])).Within(EPS), what + " a");
        }

        static Vector2 Vec(object o)
        {
            var v = Golden.List(o);
            return new Vector2(Golden.F(v[0]), Golden.F(v[1]));
        }

        internal static int MouseFilterOf(string godot, string what)
        {
            switch (godot)
            {
                case "Stop": return UiLayout.MOUSE_FILTER_STOP;
                case "Pass (Propagate Up)": return UiLayout.MOUSE_FILTER_PASS;
                case "Ignore": return UiLayout.MOUSE_FILTER_IGNORE;
            }
            Assert.Fail(what + ": a mouse_filter the port does not have: " + godot);
            return -1;
        }

        static int StretchOf(string godot, string what)
        {
            switch (godot)
            {
                case "Scale": return UiTextureRect.STRETCH_SCALE;
                case "Keep Aspect": return UiTextureRect.STRETCH_KEEP_ASPECT;
                case "Keep Aspect Centered": return UiTextureRect.STRETCH_KEEP_ASPECT_CENTERED;
                case "Keep Aspect Covered": return UiTextureRect.STRETCH_KEEP_ASPECT_COVERED;
            }
            Assert.Fail(what + ": a stretch_mode the port does not draw: " + godot);
            return -1;
        }

        static readonly HashSet<string> TEXTURE_RECT_PROPS = new HashSet<string>(StringComparer.Ordinal)
        {
            "expand_mode", "stretch_mode", "texture", "texture_filter",
        };

        static readonly HashSet<string> LABEL_PROPS = new HashSet<string>(StringComparer.Ordinal)
        {
            "text", "theme_override_colors/font_color", "theme_override_colors/font_shadow_color",
            "theme_override_constants/shadow_offset_x", "theme_override_constants/shadow_offset_y",
            "theme_override_font_sizes/font_size", "theme_override_fonts/font", "horizontal_alignment",
            "vertical_alignment", "clip_text", "text_overrun_behavior",
        };

        /// <summary>A node of the screen as Godot built it: its class and name, its anchors and offsets, its
        /// mouse filter, its own properties (each one Godot set is checked) and its children. Godot's Timer under
        /// the content layer is keep_clear_of_cutout's 1 s timer: a schedule on the element here (UiCutoutTests).</summary>
        void AssertNode(VisualElement e, Dictionary<string, object> g, string what)
        {
            Assert.That(e, Is.Not.Null, what);
            string cls = (string)g["class"];
            var props = g.TryGetValue("props", out var p) ? Golden.Obj(p) : new Dictionary<string, object>();
            if (g.TryGetValue("name", out var nm))
                Assert.That(e.name, Is.EqualTo((string)nm), what + " name");
            what += " (" + cls + (nm != null ? " " + nm : "") + ")";
            int defaultFilter;
            switch (cls)
            {
                case "Control":
                    Assert.That(e.GetType() == typeof(VisualElement) || e is Canvas2D || e is Loading, Is.True,
                        what + ": a plain element, not a " + e.GetType().Name);
                    defaultFilter = UiLayout.MOUSE_FILTER_STOP;
                    break;
                case "ColorRect":
                    Assert.That(e, Is.InstanceOf<UiColorRect>(), what);
                    defaultFilter = UiLayout.MOUSE_FILTER_STOP;
                    break;
                case "TextureRect":
                    Assert.That(e, Is.InstanceOf<UiTextureRect>(), what);
                    defaultFilter = UiLayout.MOUSE_FILTER_PASS;
                    break;
                case "Label":
                    Assert.That(e, Is.InstanceOf<Label>(), what);
                    defaultFilter = UiLayout.MOUSE_FILTER_IGNORE;
                    break;
                default:
                    Assert.Fail(what + ": a class the boot screen does not have");
                    return;
            }
            AssertPlace(e, props, what);
            int filter = props.TryGetValue("mouse_filter", out var mf) ? MouseFilterOf((string)mf, what) : defaultFilter;
            Assert.That(UiLayout.GetMouseFilter(e), Is.EqualTo(filter), what + " mouse_filter");
            foreach (var key in props.Keys)
            {
                if (key.StartsWith("anchor_", StringComparison.Ordinal) || key.StartsWith("offset_", StringComparison.Ordinal)
                    || key == "mouse_filter")
                    continue;
                bool known = e is UiColorRect ? key == "color"
                    : e is UiTextureRect ? TEXTURE_RECT_PROPS.Contains(key)
                    : e is Label && LABEL_PROPS.Contains(key);
                Assert.That(known, Is.True, what + ": Godot set " + key + ", which the test does not check");
            }
            switch (e)
            {
                case UiColorRect cr:
                    AssertColor(cr.Color, props.TryGetValue("color", out var col) ? col : new List<object> { 1.0, 1.0, 1.0, 1.0 }, what + " color");
                    break;
                case UiTextureRect tr:
                    AssertTextureRect(tr, props, what);
                    break;
                case Label l:
                    AssertLabel(l, props, what);
                    break;
            }
            var kids = new List<Dictionary<string, object>>();
            if (g.TryGetValue("children", out var ch))
            {
                foreach (var c in Golden.List(ch))
                {
                    var cg = Golden.Obj(c);
                    if ((string)cg["class"] == "Timer")
                    {
                        Assert.That(e.name, Is.EqualTo("Content"), what + ": the cutout's timer is the content layer's");
                        continue;
                    }
                    kids.Add(cg);
                }
            }
            Assert.That(e.childCount, Is.EqualTo(kids.Count), what + ": the children");
            for (int i = 0; i < kids.Count; i++)
                AssertNode(e[i], kids[i], what + " > " + i);
        }

        /// <summary>Godot's anchors and offsets: each edge an absolute percent of the parent (its anchor) and a
        /// margin (its offset; right and bottom counted inwards). full_rect's edges are 0 px, the same place. Along
        /// an axis whose anchors are the same and whose offsets are not, the start edge and the size (UiKit.Anchor:
        /// a size of its own).</summary>
        internal static void AssertPlace(VisualElement e, Dictionary<string, object> props, string what)
        {
            float N(string key) => props.TryGetValue(key, out var v) ? Golden.F(v) : 0f;
            Assert.That(e.style.position.value, Is.EqualTo(Position.Absolute), what + ": placed by its anchors");
            AssertEdge(e.style.left, N("anchor_left"), what + " left");
            AssertEdge(e.style.top, N("anchor_top"), what + " top");
            AssertMargin(e.style.marginLeft, N("offset_left"), what + " offset_left");
            AssertMargin(e.style.marginTop, N("offset_top"), what + " offset_top");
            AssertEnd(e.style.right, e.style.marginRight, e.style.width, N("anchor_left"), N("anchor_right"), N("offset_left"),
                N("offset_right"), what + " right");
            AssertEnd(e.style.bottom, e.style.marginBottom, e.style.height, N("anchor_top"), N("anchor_bottom"), N("offset_top"),
                N("offset_bottom"), what + " bottom");
        }

        static void AssertEnd(StyleLength end, StyleLength endMargin, StyleLength size, float a0, float a1, float o0, float o1, string what)
        {
            if (a0 == a1 && o0 != o1)
            {
                Assert.That(end.keyword == StyleKeyword.Null || end.keyword == StyleKeyword.Auto, Is.True, what + ": free (a size of its own)");
                Assert.That(size.keyword, Is.EqualTo(StyleKeyword.Undefined), what + ": the size");
                Assert.That(size.value.unit, Is.EqualTo(LengthUnit.Pixel), what + ": the size in px");
                Assert.That(size.value.value, Is.EqualTo(o1 - o0), what + ": the size");
                return;
            }
            AssertEdge(end, 1f - a1, what);
            AssertMargin(endMargin, -o1, what + " offset");
        }

        static void AssertEdge(StyleLength l, float share, string what)
        {
            Assert.That(l.keyword, Is.EqualTo(StyleKeyword.Undefined), what + " is set");
            if (l.value.unit == LengthUnit.Pixel)
            {
                Assert.That(share, Is.EqualTo(0f), what + ": a pixel edge only where the anchor is the parent's own edge");
                Assert.That(l.value.value, Is.EqualTo(0f), what);
                return;
            }
            Assert.That(l.value.unit, Is.EqualTo(LengthUnit.Percent), what);
            Assert.That(l.value.value, Is.EqualTo(share * 100f).Within(1e-4f), what);
        }

        static void AssertMargin(StyleLength l, float px, string what)
        {
            if (l.keyword == StyleKeyword.Null)
            {
                Assert.That(px, Is.EqualTo(0f), what + " (not set: 0)");
                return;
            }
            Assert.That(l.keyword, Is.EqualTo(StyleKeyword.Undefined), what);
            Assert.That(l.value.unit, Is.EqualTo(LengthUnit.Pixel), what);
            Assert.That(l.value.value, Is.EqualTo(px), what);
        }

        internal static void AssertTextureRect(UiTextureRect tr, Dictionary<string, object> props, string what)
        {
            Assert.That(props.TryGetValue("expand_mode", out var em) ? (string)em : null, Is.EqualTo("Ignore Size"),
                what + ": expand_mode IGNORE_SIZE (the port's texture rects never size themselves by the texture)");
            Assert.That(tr.StretchMode, Is.EqualTo(StretchOf(props.TryGetValue("stretch_mode", out var sm) ? (string)sm : "Scale", what)),
                what + " stretch_mode");
            var tex = Golden.Obj(props["texture"]);
            var size = Golden.List(tex["texture_size"]);
            string filter = props.TryGetValue("texture_filter", out var tf) ? (string)tf : "Linear";
            switch ((string)tex["class"])
            {
                case "CompressedTexture2D":
                    Assert.That(tr.Gradient, Is.Null, what);
                    Assert.That(tr.Texture, Is.SameAs(UiKit.Texture("res://" + (string)tex["path"])), what + ": the copy of " + tex["path"]);
                    break;
                case "GradientTexture2D":
                    AssertGradient(tr, tex, what);
                    break;
                default:
                    Assert.Fail(what + ": a texture the boot screen does not have: " + tex["class"]);
                    break;
            }
            Assert.That(tr.Texture.width, Is.EqualTo(Golden.I(size[0])), what + " texture width");
            Assert.That(tr.Texture.height, Is.EqualTo(Golden.I(size[1])), what + " texture height");
            switch (filter)
            {
                case "Linear":
                    Assert.That(tr.Texture.mipmapCount, Is.EqualTo(1), what + ": TEXTURE_FILTER_LINEAR (no mipmaps)");
                    Assert.That(tr.Texture.filterMode, Is.EqualTo(FilterMode.Bilinear), what + ": TEXTURE_FILTER_LINEAR");
                    break;
                case "Linear Mipmap":
                    Assert.That(tr.Texture.mipmapCount, Is.GreaterThan(1), what + ": TEXTURE_FILTER_LINEAR_WITH_MIPMAPS");
                    Assert.That(tr.Texture.filterMode, Is.EqualTo(FilterMode.Trilinear), what + ": TEXTURE_FILTER_LINEAR_WITH_MIPMAPS");
                    break;
                default:
                    Assert.Fail(what + ": a texture filter the boot screen does not use: " + filter);
                    break;
            }
        }

        static readonly HashSet<string> GRADIENT_TEXTURE_PROPS = new HashSet<string>(StringComparer.Ordinal)
        {
            "class", "gradient", "texture_size", "width", "height", "fill_from", "fill_to",
        };

        static void AssertGradient(UiTextureRect tr, Dictionary<string, object> tex, string what)
        {
            foreach (var key in tex.Keys)
                Assert.That(GRADIENT_TEXTURE_PROPS.Contains(key), Is.True, what + ": Godot's GradientTexture2D has " + key + ", the port's does not");
            var gt = tr.Gradient;
            Assert.That(gt, Is.Not.Null, what + ": a GradientTexture2D");
            Assert.That(tr.Texture, Is.SameAs(gt.Texture), what + ": drawn from its pixels");
            Assert.That(gt.Width, Is.EqualTo(tex.TryGetValue("width", out var w) ? Golden.I(w) : 64), what + " width");
            Assert.That(gt.Height, Is.EqualTo(tex.TryGetValue("height", out var h) ? Golden.I(h) : 64), what + " height");
            Assert.That(gt.FillFrom, Is.EqualTo(tex.TryGetValue("fill_from", out var ff) ? Vec(ff) : Vector2.zero), what + " fill_from");
            Assert.That(gt.FillTo, Is.EqualTo(tex.TryGetValue("fill_to", out var ft) ? Vec(ft) : new Vector2(1f, 0f)), what + " fill_to");
            var grad = Golden.Obj(tex["gradient"]);
            foreach (var key in grad.Keys)
                Assert.That(key == "class" || key == "offsets" || key == "colors", Is.True, what + ": Godot's Gradient has " + key + ", the port's does not");
            var offsets = Golden.List(grad["offsets"]);
            var colors = Golden.List(grad["colors"]);
            Assert.That(gt.Offsets.Length, Is.EqualTo(offsets.Count), what + " stops");
            Assert.That(gt.Colors.Length, Is.EqualTo(colors.Count), what + " stops");
            for (int i = 0; i < offsets.Count; i++)
            {
                Assert.That(gt.Offsets[i], Is.EqualTo(Golden.F(offsets[i])), what + " offset " + i);
                AssertColor(gt.Colors[i], colors[i], what + " colour " + i);
            }
        }

        void AssertLabel(Label l, Dictionary<string, object> props, string what)
        {
            Assert.That(l.enableRichText, Is.False, what + ": the text is shown as it is");
            foreach (var pair in props)
            {
                string at = what + " " + pair.Key;
                if (pair.Key.StartsWith("anchor_", StringComparison.Ordinal) || pair.Key.StartsWith("offset_", StringComparison.Ordinal)
                    || pair.Key == "mouse_filter")
                    continue;   // AssertNode checks them (AssertPlace, the mouse filter)
                switch (pair.Key)
                {
                    case "text": Assert.That(l.text, Is.EqualTo((string)pair.Value), at); break;
                    case "theme_override_colors/font_color": AssertColor(l.style.color.value, pair.Value, at); break;
                    case "theme_override_colors/font_shadow_color": AssertColor(l.style.textShadow.value.color, pair.Value, at); break;
                    case "theme_override_constants/shadow_offset_x": Assert.That(l.style.textShadow.value.offset.x, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_constants/shadow_offset_y": Assert.That(l.style.textShadow.value.offset.y, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_font_sizes/font_size": Assert.That(l.style.fontSize.value.value, Is.EqualTo(Golden.F(pair.Value)), at); break;
                    case "theme_override_fonts/font":
                        string kind = (string)Golden.Obj(pair.Value)["kind"];
                        Assert.That(l.style.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset(kind)), at + ": font of kind " + kind);
                        Assert.That(l.style.unityFontStyleAndWeight.value, Is.EqualTo(fonts.Style(kind)), at + ": style of kind " + kind);
                        break;
                    case "horizontal_alignment":
                    case "vertical_alignment":
                        break;   // below, together
                    case "clip_text":
                        Assert.That((bool)pair.Value, Is.True, at);
                        Assert.That(l.style.overflow.value, Is.EqualTo(Overflow.Hidden), at + ": the text is cut at the label's edge");
                        break;
                    case "text_overrun_behavior":
                        Assert.That((string)pair.Value, Does.StartWith("Ellipsis"), at);
                        Assert.That(l.style.textOverflow.value, Is.EqualTo(TextOverflow.Ellipsis), at + ": an ellipsis where it is cut");
                        break;
                    default: Assert.Fail(at + ": Godot set it, the test does not check it"); break;
                }
            }
            if (props.ContainsKey("theme_override_colors/font_shadow_color"))
                Assert.That(l.style.textShadow.value.blurRadius, Is.EqualTo(0f), what + ": a sharp shadow");
            string hAlign = props.TryGetValue("horizontal_alignment", out var hv) ? (string)hv : "Left";
            string vAlign = props.TryGetValue("vertical_alignment", out var vv) ? (string)vv : "Top";
            var anchors = new Dictionary<string, TextAnchor>(StringComparer.Ordinal)
            {
                ["Left Top"] = TextAnchor.UpperLeft, ["Center Top"] = TextAnchor.UpperCenter, ["Right Top"] = TextAnchor.UpperRight,
                ["Left Center"] = TextAnchor.MiddleLeft, ["Center Center"] = TextAnchor.MiddleCenter, ["Right Center"] = TextAnchor.MiddleRight,
                ["Left Bottom"] = TextAnchor.LowerLeft, ["Center Bottom"] = TextAnchor.LowerCenter, ["Right Bottom"] = TextAnchor.LowerRight,
            };
            Assert.That(anchors.TryGetValue(hAlign + " " + vAlign, out var anchor), Is.True, what + ": an alignment the port has");
            Assert.That(l.style.unityTextAlign.value, Is.EqualTo(anchor), what + ": " + hAlign + ", " + vAlign);
            Assert.That(l.style.whiteSpace.value, Is.EqualTo(WhiteSpace.NoWrap), what + ": one line");
        }

        // ------------------------------------------------------------------ the water

        /// <summary>The progress is water in the picture's foot (Tools/ported_from/look.txt, THE LOADING PAGE): it is there from the
        /// start, only ever rises, fills its place at the end and never leaves it; two waves in the kit's teals under one thin
        /// light edge.</summary>
        [Test]
        public void TheProgressIsWaterThatRises()
        {
            foreach (var size in new[] { new Vector2(1280f, 74.4f), new Vector2(1600f, 74.4f), new Vector2(1280f, 103.2f) })
            {
                double before = double.MaxValue;
                foreach (double frac in new[] { 0.0, 0.01, 0.25, 0.5, 0.75, 0.99, 1.0 })
                {
                    string at = size + " at " + frac.ToString("0.##", CultureInfo.InvariantCulture);
                    var rec = new RecordingCanvas { Size = size };
                    Loading.DrawWater(rec, size, frac);
                    Assert.That(rec.Calls.ConvertAll(c => c.Op), Is.EqualTo(new[] { "draw_polygon", "draw_polygon", "draw_polyline" }), at);
                    var edge = (Vector2[])rec.Calls[2]["points"];
                    double level = 0.0;
                    foreach (var p in edge)
                    {
                        level += p.y / edge.Length;
                        Assert.That(p.y, Is.InRange(0f, size.y), at + ": inside its place");
                    }
                    Assert.That(level, Is.EqualTo(Loading.WaterTop(size.y, frac)).Within(0.5), at + ": the waves swing about the level");
                    Assert.That(level, Is.LessThan(before), at + ": higher than before");
                    before = level;
                    Assert.That(size.y - level, Is.GreaterThanOrEqualTo(size.y * 0.15), at + ": there is water over the bed from the start");
                    Assert.That(edge[0].x, Is.EqualTo(0f), at + ": from one side of the picture");
                    Assert.That(edge[edge.Length - 1].x, Is.EqualTo(size.x), at + ": to the other");
                    for (int i = 0; i < 2; i++)
                    {
                        var body = (Vector2[])rec.Calls[i]["points"];
                        Assert.That(body[body.Length - 2], Is.EqualTo(size), at + ": down to the bed");
                        Assert.That(body[body.Length - 1], Is.EqualTo(new Vector2(0f, size.y)), at + ": down to the bed");
                        var depth = (Color[])rec.Calls[i]["colors"];
                        Assert.That(depth.Length, Is.EqualTo(body.Length), at);
                        for (int k = 0; k < depth.Length; k++)
                            Assert.That(depth[k], Is.EqualTo(k >= depth.Length - 2 ? Loading.WATER_DEEP : i == 0 ? Loading.WATER_BEHIND : Loading.WATER), at);
                    }
                    Assert.That(Loading.WATER.a, Is.LessThan(0.75f), "the picture shows through the water near its top");
                    Assert.That(Loading.WATER_DEEP.a, Is.GreaterThan(0.9f), "and it is deep over the bed");
                    Assert.That((Color)rec.Calls[2]["color"], Is.EqualTo(UiKit.ACCENT_LINE), at);
                }
                Assert.That(before, Is.LessThan(size.y * 0.12), size + ": at the end it fills its place");
            }
        }

        [Test]
        public void TheRisingWaterAllocatesNothing()
        {
            var ci = new GeometryCanvas();
            double frac = 0.0;
            QuietFrame.AllocatesNothing(() =>
            {
                ci.Clear();
                frac = frac < 0.9 ? frac + 0.01 : 0.0;
                Loading.DrawWater(ci, new Vector2(1600f, 74.4f), frac);
            }, "the water, a frame of the loading");
        }

        // ------------------------------------------------------------------ the shade's pixels

        /// <summary>The alpha of each row of the boot's shade (4 x 64: 0.28 at the top to clear by 0.14, clear to 0.86,
        /// then to 0.7 at the foot), as Godot 4.7.2's GradientTexture2D makes it: its Image's bytes read back (each
        /// channel rounded to a byte, in float32: 0.7 is 179).</summary>
        static readonly byte[] SHADE_ALPHA =
        {
            71, 63, 55, 47, 39, 31, 23, 15, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 17, 37, 57, 77, 98, 118, 138, 158, 179,
        };

        static readonly (float, Color)[] SHADE =
        {
            (0f, new Color(0f, 0f, 0f, 0.28f)), (0.14f, new Color(0f, 0f, 0f, 0f)),
            (0.86f, new Color(0f, 0f, 0f, 0f)), (1f, new Color(0f, 0f, 0f, 0.7f)),
        };

        [Test]
        public void TheShadesPixelsAreGodots()
        {
            var tr = UiKit.GradientRect(SHADE);
            var gt = tr.Gradient;
            var px = gt.Pixels();
            Assert.That(px.Length, Is.EqualTo(4 * 64));
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    var c = px[y * 4 + x];
                    Assert.That(new[] { c.r, c.g, c.b, c.a }, Is.EqualTo(new byte[] { 0, 0, 0, SHADE_ALPHA[y] }), "pixel " + x + ", " + y);
                }
            }
            // On the GPU: Unity's rows go up, so its first row is Godot's last (the dark foot at the bottom).
            var tex = gt.Texture;
            Assert.That(tex.width, Is.EqualTo(4));
            Assert.That(tex.height, Is.EqualTo(64));
            Assert.That(tex.format, Is.EqualTo(TextureFormat.RGBA32), "8 bits a channel (use_hdr false)");
            Assert.That(tex.mipmapCount, Is.EqualTo(1));
            Assert.That(tex.filterMode, Is.EqualTo(FilterMode.Bilinear), "filtered linearly, as Godot's canvas draws it");
            Assert.That(tex.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), "no repeat");
            var gpu = tex.GetPixels32();
            for (int y = 0; y < 64; y++)
                Assert.That(gpu[(63 - y) * 4].a, Is.EqualTo(SHADE_ALPHA[y]), "Godot's row " + y + " on the GPU");
            Assert.That(tr.StretchMode, Is.EqualTo(UiTextureRect.STRETCH_SCALE), "stretched over the rect");
            Assert.That(tr.pickingMode, Is.EqualTo(PickingMode.Ignore), "touches pass through");
            UnityEngine.Object.DestroyImmediate(tex);
        }

        [Test]
        public void AHorizontalShadeRunsAcross()
        {
            var tr = UiKit.GradientRect(SHADE, horizontal: true);
            var gt = tr.Gradient;
            Assert.That(gt.Width, Is.EqualTo(64));
            Assert.That(gt.Height, Is.EqualTo(4));
            Assert.That(gt.FillTo, Is.EqualTo(new Vector2(1f, 0f)));
            var px = gt.Pixels();
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 64; x++)
                    Assert.That(px[y * 64 + x].a, Is.EqualTo(SHADE_ALPHA[x]), "pixel " + x + ", " + y);
            UnityEngine.Object.DestroyImmediate(gt.Texture);
        }

        [Test]
        public void TheGradientsColourIsGodotsAtAndPastItsStops()
        {
            var offsets = new[] { 0f, 0.14f, 0.86f, 1f };
            var colors = new[] { new Color(1f, 0f, 0f, 1f), new Color(0f, 1f, 0f, 1f), new Color(0f, 0f, 1f, 1f), new Color(1f, 1f, 1f, 0f) };
            Assert.That(GradientTexture2D.ColorAt(offsets, colors, -1f), Is.EqualTo(colors[0]), "before the first stop");
            Assert.That(GradientTexture2D.ColorAt(offsets, colors, 2f), Is.EqualTo(colors[3]), "after the last");
            for (int i = 0; i < offsets.Length; i++)
                Assert.That(GradientTexture2D.ColorAt(offsets, colors, offsets[i]), Is.EqualTo(colors[i]), "at stop " + i);
            var half = GradientTexture2D.ColorAt(offsets, colors, 0.5f);
            Assert.That(half.g, Is.EqualTo(1f - (0.5f - 0.14f) / (0.86f - 0.14f)).Within(1e-6f), "between two stops, linearly");
            Assert.That(GradientTexture2D.ColorAt(new float[0], new Color[0], 0.5f), Is.EqualTo(new Color(0f, 0f, 0f, 1f)), "no stops: black");
        }

        // ------------------------------------------------------------------ the boot loads

        static string ResourcesDir => Path.Combine(Application.dataPath, "WolfArena", "Resources");

        [Test]
        public void TheSoundsAreEveryOneTheGameHas()
        {
            var found = new List<string>();
            foreach (var f in Directory.GetFiles(Path.Combine(ResourcesDir, "Audio")))
            {
                string ext = Path.GetExtension(f);
                if (string.Equals(ext, ".wav", StringComparison.Ordinal) || string.Equals(ext, ".ogg", StringComparison.Ordinal))
                    found.Add(Path.GetFileNameWithoutExtension(f));
            }
            found.Sort(StringComparer.Ordinal);
            Assert.That(BootLoads.SOUNDS, Is.EqualTo(found), "every .wav and .ogg of Resources/Audio (assets/audio), in order");
        }

        [Test]
        public void TheBootFilesAreStartBootLoadsList()
        {
            var files = BootLoads.Files();
            var guns = Weapons.Models();
            Assert.That(guns.Count, Is.EqualTo(13), "every gun's own model, each once (the 12 picks and the sidearm)");
            Assert.That(files.Count, Is.EqualTo(3 + Loading.PROPS.Count + guns.Count + BootLoads.SOUNDS.Count));
            Assert.That(files[0], Is.EqualTo(("Art/character/character", 8.0)), "character.glb");
            Assert.That(files[1], Is.EqualTo(("Art/character/anims_extra", 2.0)), "CharacterModel.EXTRA_GLBS");
            Assert.That(files[2], Is.EqualTo(("Art/character/anims_extra2", 2.0)), "CharacterModel.EXTRA_GLBS");
            for (int i = 0; i < Loading.PROPS.Count; i++)
                Assert.That(files[3 + i], Is.EqualTo(("Art/props/" + Loading.PROPS[i], 1.0)), "prop " + i);
            for (int i = 0; i < guns.Count; i++)
                Assert.That(files[3 + Loading.PROPS.Count + i], Is.EqualTo(("Art/weapons/" + guns[i], 1.0)), "gun " + i);
            for (int i = 0; i < BootLoads.SOUNDS.Count; i++)
                Assert.That(files[3 + Loading.PROPS.Count + guns.Count + i], Is.EqualTo(("Audio/" + BootLoads.SOUNDS[i], 0.25)), "sound " + i);
            // Each one is a file Unity has, but the two props with no GLB yet (the loader skips missing files).
            foreach (var (path, _) in files)
            {
                string dir = Path.Combine(ResourcesDir, Path.GetDirectoryName(path));
                string stem = Path.GetFileName(path);
                bool there = Directory.Exists(dir) && Directory.GetFiles(dir, stem + ".*").Length > 0
                    && Array.Exists(Directory.GetFiles(dir, stem + ".*"), f => !f.EndsWith(".meta", StringComparison.Ordinal));
                bool missing = path == "Art/props/forklift" || path == "Art/props/tank";
                Assert.That(there, Is.EqualTo(!missing), path + (missing ? " has no GLB at the pin" : " is in Resources"));
            }
        }

        [Test]
        public void TheWornOutfitsBodyIsAmongTheBootFiles()
        {
            // _start_boot_loads: "the player's outfit's own body, when it has one: the lobby wears it at once" (weight 3, after
            // the guns, before the sounds); Unity's body is its GLB and the maps that Godot's GLB holds
            var plain = BootLoads.Files();
            int before = 3 + Loading.PROPS.Count + Weapons.Models().Count;
            Assert.That(BootLoads.Files("", 1), Is.EqualTo(plain), "no outfit");
            foreach (string bundle in new[] { "wolf", "blaze", "phantom", "strike", "w_jugnu", "w_koel", "m_garaj", "m_cheel" })
            {
                for (int graphics = 0; graphics < 4; graphics++)
                {
                    var files = BootLoads.Files(bundle, graphics);
                    int more = files.Count - plain.Count;
                    Assert.That(files.GetRange(0, before), Is.EqualTo(plain.GetRange(0, before)), bundle);
                    Assert.That(files.GetRange(before + more, plain.Count - before), Is.EqualTo(plain.GetRange(before, plain.Count - before)), bundle);
                    double weight = 0.0;
                    var body = new List<string>();
                    foreach (var (path, w) in files.GetRange(before, more))
                    {
                        Assert.That(w, Is.GreaterThan(0.0), path);
                        weight += w;
                        body.Add(path);
                        Assert.That(Resources.Load(path), Is.Not.Null, path + " is in Resources");
                    }
                    Assert.That(weight, Is.EqualTo(3.0).Within(1e-9), bundle + ": Godot's weight for its body");
                    Assert.That(Resources.Load<GameObject>(body[0]), Is.Not.Null, bundle + ": the body's model first");
                    // whatever wearing it loads is in: every picture its material shows on that level
                    Services.Reset();
                    var game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
                    game.AfterDeleteMyData();
                    game.Settings["graphics"] = (double)graphics;
                    Services.Register<GameState>(game);
                    var stage = new GameObject("stage");
                    CharacterModel m = CharacterModel.Create(stage.transform, bundle);
                    try
                    {
                        Assert.That(m.BodyKey, Is.Not.Empty, bundle + " wears its body");
                        int maps = 0;
                        foreach (Material mat in m.BodyRenderer.sharedMaterials)
                        {
                            foreach (string name in mat.GetTexturePropertyNames())
                            {
                                Texture t = mat.GetTexture(name);
                                if (t == null || !UnityEditor.AssetDatabase.Contains(t))
                                    continue;
                                maps++;
                                Assert.That(body.Exists(p => Resources.Load<Texture>(p) == t), Is.True, bundle + ", graphics " + graphics + ": " + name + " (" + t.name + ")");
                            }
                        }
                        Assert.That(maps, Is.EqualTo(more - 1), bundle + ", graphics " + graphics + ": and nothing it does not show");
                    }
                    finally
                    {
                        m.ReleaseGraph();
                        UnityEngine.Object.DestroyImmediate(stage);
                    }
                }
            }
            // the boot takes the outfit of the profile
            Services.Reset();
            var saved = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            saved.AfterDeleteMyData();
            Services.Register<GameState>(saved);
            saved.Profile["bundle"] = "blaze";
            Assert.That(BootLoads.Files(), Is.EqualTo(BootLoads.Files("blaze", (int)Player.Setting("graphics", 1.0))));
            Assert.That(BootLoads.Files().Count, Is.GreaterThan(plain.Count));
        }

        /// <summary>The older outfits are pieces of character.glb: Godot's holds their pictures, here they are files, and those the
        /// player wears are in before the lobby opens, with a part of the GLB's weight.</summary>
        [Test]
        public void TheWornOutfitsPicturesAreAmongTheBootFiles()
        {
            var plain = BootLoads.Files();
            int before = 3 + Loading.PROPS.Count + Weapons.Models().Count;
            foreach (string bundle in new[] { "default", "desert", "neon", "shadow", "royal", "no such outfit" })
            {
                List<string> worn = CharacterModel.WornFiles(bundle, 1);
                Assert.That(worn, Has.Count.GreaterThan(6), bundle);
                var files = BootLoads.Files(bundle, 1);
                Assert.That(files.Count, Is.EqualTo(plain.Count + worn.Count), bundle);
                Assert.That(files[0], Is.EqualTo(("Art/character/character", 5.0)), bundle);
                Assert.That(files.GetRange(1, before - 1), Is.EqualTo(plain.GetRange(1, before - 1)), bundle);
                Assert.That(files.GetRange(before + worn.Count, plain.Count - before), Is.EqualTo(plain.GetRange(before, plain.Count - before)), bundle);
                double weight = files[0].weight;
                for (int i = 0; i < worn.Count; i++)
                {
                    Assert.That(files[before + i].path, Is.EqualTo(worn[i]), bundle);
                    weight += files[before + i].weight;
                    Assert.That(Resources.Load<Texture2D>(worn[i]), Is.Not.Null, worn[i] + " is in Resources");
                }
                Assert.That(weight, Is.EqualTo(8.0).Within(1e-9), bundle + ": Godot's weight for character.glb with its pictures");
            }
            Assert.That(CharacterModel.WornFiles("no such outfit", 1), Is.EqualTo(CharacterModel.WornFiles("default", 1)), "an unknown outfit is ROOKIE's");
        }

        /// <summary>A file's load as the test drives it.</summary>
        sealed class FakeRequest : IBootRequest
        {
            public bool IsDone { get; set; }
            public float Progress { get; set; }
            public UnityEngine.Object Asset { get; set; }
        }

        /// <summary>BootLoads with a fake request per file, by its Resources name.</summary>
        static BootLoads FakeLoads(out Dictionary<string, FakeRequest> requests, List<string> asked = null)
        {
            var made = new Dictionary<string, FakeRequest>(StringComparer.Ordinal);
            requests = made;
            var loads = new BootLoads(path =>
            {
                asked?.Add(path);
                var r = new FakeRequest();
                made[path] = r;
                return r;
            });
            loads.Start();
            return loads;
        }

        /// <summary>A new player's first look is chosen before the boot asks for its files: the lobby has them when it opens.</summary>
        [Test]
        public void ANewPlayersFirstLookIsChosenBeforeItsFilesAreAskedFor()
        {
            Services.Reset();
            var fresh = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            fresh.AfterDeleteMyData();
            Services.Register<GameState>(fresh);
            Assert.That(fresh.Profile["bundle"], Is.EqualTo("default"));
            var asked = new List<string>();
            FakeLoads(out _, asked);
            string look = GV.Str(fresh.Profile["bundle"]);
            Assert.That(new[] { "w_jugnu", "w_koel", "m_garaj", "m_cheel" }, Does.Contain(look));
            Assert.That(asked, Is.SupersetOf(CharacterModel.WornFiles(look, (int)Player.Setting("graphics", 1.0))), look + "'s files");
            // a player who has a look: the same one, whatever chance says
            fresh.Profile["bundle"] = "default";
            fresh.Profile["guest_ok"] = true;
            FakeLoads(out _);
            Assert.That(fresh.Profile["bundle"], Is.EqualTo("default"));
        }

        [Test]
        public void TheBootLoadsAskForEveryFileOnceInOrder()
        {
            var asked = new List<string>();
            var loads = FakeLoads(out _, asked);
            var expected = new List<string>();
            foreach (var (path, _) in BootLoads.Files())
                expected.Add(path);
            Assert.That(asked, Is.EqualTo(expected), "_start_boot_loads: one request per file, in its order");
            Assert.That(loads.Requests, Is.EqualTo(expected.Count));
            // A file that cannot be asked for (Godot: a request that is not OK) is left out.
            var some = new BootLoads(path => path.StartsWith("Audio/", StringComparison.Ordinal) ? null : new FakeRequest());
            some.Start();
            Assert.That(some.Requests, Is.EqualTo(expected.Count - BootLoads.SOUNDS.Count));
        }

        /// <summary>_poll_boot: the share in by weight (character.glb 8, each animation GLB 2, each prop and each gun's
        /// model 1, each sound 0.25: 12 + 18 + 13 = 43 and the sounds), a file still loading by its own progress; a file Unity
        /// does not have counts as never asked for; 1 once nothing is loading.</summary>
        [Test]
        public void ThePollWeighsTheFilesAsPollBootDoes()
        {
            var loads = FakeLoads(out var r);
            Assert.That(8.0 + 2 * 2.0 + Loading.PROPS.Count + Weapons.Models().Count, Is.EqualTo(43.0), "the character 12, the props 18, the guns 13");
            double all = 43.0 + 0.25 * BootLoads.SOUNDS.Count;
            Assert.That(loads.Poll(), Is.EqualTo(0.0), "nothing in yet");
            var asset = new Texture2D(1, 1);
            try
            {
                r["Art/character/character"].IsDone = true;
                r["Art/character/character"].Asset = asset;
                Assert.That(loads.Poll(), Is.EqualTo(8.0 / all).Within(1e-12), "character.glb's 8 of all");
                r["Art/character/anims_extra"].Progress = 0.5f;
                r["Art/character/anims_extra2"].Progress = 0.25f;
                Assert.That(loads.Poll(), Is.EqualTo((8.0 + 1.0 + 0.5) / all).Within(1e-12), "two halfway and a quarter");
                r["Art/props/forklift"].IsDone = true;
                r["Art/props/tank"].IsDone = true;
                Assert.That(loads.Poll(), Is.EqualTo((8.0 + 1.0 + 0.5) / (all - 2.0)).Within(1e-12),
                    "the two props with no GLB: done with nothing, as if never asked for");
                foreach (var pair in r)
                {
                    if (pair.Value.IsDone)
                        continue;
                    pair.Value.IsDone = true;
                    pair.Value.Asset = asset;
                }
                Assert.That(loads.Poll(), Is.EqualTo(1.0), "every file in");
                foreach (var req in r.Values)
                    req.Asset = null;
                Assert.That(loads.Poll(), Is.EqualTo(1.0), "nothing loaded at all: nothing to wait for");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
        }

        /// <summary>_finish_boot's loads and the LoadingCache: the files in are kept (its "resources"); the ones still
        /// loading after a timeout go to the cache, which keeps each one as it finishes and stops ticking with none
        /// left (Cache._process).</summary>
        [Test]
        public void TheCacheKeepsTheFilesInAndCollectsTheRestAsTheyFinish()
        {
            var loads = FakeLoads(out var r);
            var assets = new List<Texture2D>();
            try
            {
                Texture2D Asset()
                {
                    var t = new Texture2D(1, 1);
                    assets.Add(t);
                    return t;
                }
                var still = new List<FakeRequest>();
                foreach (var (path, _) in BootLoads.Files())
                {
                    var req = r[path];
                    if (path.StartsWith("Audio/", StringComparison.Ordinal))
                        still.Add(req);                        // the sounds still loading at the timeout
                    else
                    {
                        req.IsDone = true;
                        if (path != "Art/props/forklift" && path != "Art/props/tank")
                            req.Asset = Asset();
                    }
                }
                loads.Finish(out int kept, out int pending);
                Assert.That(kept, Is.EqualTo(3 + Loading.PROPS.Count - 2 + Weapons.Models().Count), "the character, every prop with a GLB, every gun");
                Assert.That(pending, Is.EqualTo(BootLoads.SOUNDS.Count), "the sounds, still loading");
                var holder = LoadingCache.Holder();
                Assert.That(holder.name, Is.EqualTo(LoadingCache.NAME), "the root node \"LoadingCache\"");
                Assert.That(LoadingCache.Holder(), Is.SameAs(holder), "one cache");
                Assert.That(holder.Kept, Is.EqualTo(assets), "the files in, kept in their order");
                Assert.That(holder.Pending, Is.EqualTo(BootLoads.SOUNDS.Count));
                Assert.That(holder.enabled, Is.True, "it ticks while it has requests to collect");

                holder.Process();
                Assert.That(holder.Pending, Is.EqualTo(BootLoads.SOUNDS.Count), "none over yet");
                still[0].IsDone = true;
                still[0].Asset = Asset();
                still[1].IsDone = true;                          // over, with nothing
                holder.Process();
                Assert.That(holder.Pending, Is.EqualTo(BootLoads.SOUNDS.Count - 2));
                Assert.That(holder.Kept.Count, Is.EqualTo(kept + 1), "the one that loaded is kept");
                Assert.That(holder.Kept[kept], Is.SameAs(assets[assets.Count - 1]));
                Assert.That(holder.enabled, Is.True);
                foreach (var req in still)
                {
                    if (req.IsDone)
                        continue;
                    req.IsDone = true;
                    req.Asset = Asset();
                }
                holder.Process();
                Assert.That(holder.Pending, Is.EqualTo(0));
                Assert.That(holder.Kept.Count, Is.EqualTo(kept + BootLoads.SOUNDS.Count - 1), "every file that loaded");
                Assert.That(holder.enabled, Is.False, "none left: it stops ticking");
            }
            finally
            {
                foreach (var t in assets)
                    UnityEngine.Object.DestroyImmediate(t);
            }
        }

        /// <summary>Every boot file the game has loads by its name as what the game uses it as: the character, its
        /// animations, the props and the guns as models (the GLB copies), the sounds as clips. (Resources.LoadAsync itself
        /// runs on the phone: in the Editor's EditMode its requests are never processed.)</summary>
        [Test]
        public void EveryBootFileLoadsByItsName()
        {
            foreach (var (path, _) in BootLoads.Files())
            {
                if (path == "Art/props/forklift" || path == "Art/props/tank")
                {
                    Assert.That(Resources.Load(path), Is.Null, path + " has no GLB at the pin");
                    continue;
                }
                var asset = Resources.Load(path);
                Assert.That(asset, Is.Not.Null, path);
                if (path.StartsWith("Audio/", StringComparison.Ordinal))
                    Assert.That(asset, Is.InstanceOf<AudioClip>(), path);
                else
                    Assert.That(asset, Is.InstanceOf<GameObject>(), path);
            }
        }
    }
}
