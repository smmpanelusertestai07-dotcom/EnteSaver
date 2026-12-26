using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The studio mark at launch (scripts/intro_sting.gd, pin 19eeff1) against Goldens/UI/intro_sting.json: its
    /// constants and mark_alpha; the layer and controls play_over and _ready build over a host; every golden scene
    /// (the timeline at 60 and 30 fps and over slow frames, skip() at and around SKIP_AFTER and HOLD_END, the
    /// presses, releases, a key and Android back as _input and _notification take them, hold_at as the screenshot
    /// tour uses it) replayed step for step on a FakeClock, the presses dispatched on a live panel. Then the game's
    /// own checks: tests/login_check.gd _check_intro, run_tests.gd _test_start_screens' studio-mark half and
    /// shots_login.gd _intro_tour's (its three screenshots, l01_mark_fading_in, l02_mark and l03_mark_black_gap, are
    /// the integrator's: they need `uwrun shot`); and the mark over LOADING's boot screen (loading.gd _ready): on
    /// top, the loads started under it, every press the mark's, Android back the mark's while it plays, and a boot
    /// with the mark frame for frame the boot with the mark's model over its first frames.
    /// </summary>
    public class IntroStingTests
    {
        const long START_US = 2000000;          // the app ran 2 s before the screen was built

        UiFonts fonts;
        FakeClock clock;
        FakeSceneFlow flow;
        FakeLog log;
        GameObject entry;                       // the live panel's scene entry (made on first use)
        VisualElement root;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            clock = new FakeClock { Us = START_US };
            flow = new FakeSceneFlow();
            log = new FakeLog();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ISceneFlow>(flow);
            Services.Register<ILog>(log);
            Loading.ResetMarksForTests();
            Loading.HoldForTest = false;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            IntroSting.AutomatedRun = true;      // an automated run: the mark only where a test shows it
            Loading.StudioMark = true;           // (Godot's start: the app's own has no mark, LoadingTests)
            IntroSting.ShowForTest = false;
            CarryOver.ResetForTests();          // no save this run could not read (a notice is not this test's)
            CarryOverNotice.ResetForTests();
        }

        [TearDown]
        public void DropTheServices()
        {
            Loading.HoldForTest = false;
            Loading.StudioMark = false;
            IntroSting.AutomatedRun = false;
            IntroSting.ShowForTest = false;
            Loading.ResetMarksForTests();
            CarryOver.ResetForTests();
            CarryOverNotice.ResetForTests();
            if (entry != null)
                UnityEngine.Object.DestroyImmediate(entry);
            entry = null;
            root = null;
            Services.Reset();
            fonts.Dispose();
            var cache = GameObject.Find(LoadingCache.NAME);
            if (cache != null)
                UnityEngine.Object.DestroyImmediate(cache);
        }

        static Dictionary<string, object> golden;

        static Dictionary<string, object> G() => golden ??= Golden.Load("intro_sting.json");

        /// <summary>The "[LoneWolf] ..." lines (game.gd mark) logged.</summary>
        List<string> Marks()
        {
            var marks = new List<string>();
            foreach (var line in log.Lines)
                if (line.StartsWith("[LoneWolf] ", StringComparison.Ordinal))
                    marks.Add(line);
            return marks;
        }

        static string Num(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ a live panel and its presses

        /// <summary>The root of a live panel (a scene's UIDocument, as LoadingEntry's), where presses are dispatched
        /// as the app's are.</summary>
        VisualElement LiveRoot()
        {
            if (entry == null)
            {
                entry = new GameObject("SceneEntry");
                root = UiRoot.Create(entry.transform, fonts).rootVisualElement;
            }
            return root;
        }

        /// <summary>A full-screen host on the live panel.</summary>
        VisualElement LiveHost(string name)
        {
            var host = new VisualElement { name = name };
            UiKit.FullRect(host);
            LiveRoot().Add(host);
            Assert.That(host.panel, Is.Not.Null, name + " is on the document's panel");
            return host;
        }

        static readonly Vector2 MIDDLE = new Vector2(640f, 360f);    // where make_ui.gd presses (a 1280x720 screen's middle)

        static Touch Finger(Vector2 at, TouchPhase phase) => new Touch
        {
            fingerId = 0, position = at, phase = phase, tapCount = 1, pressure = 1f, maximumPossiblePressure = 1f,
        };

        /// <summary>Godot's InputEventScreenTouch (index 0) as Unity sends it: a pointer down or up of a finger.</summary>
        static EventBase TouchEvent(Vector2 at, bool pressed) => pressed
            ? PointerDownEvent.GetPooled(Finger(at, TouchPhase.Began), EventModifiers.None)
            : (EventBase)PointerUpEvent.GetPooled(Finger(at, TouchPhase.Ended), EventModifiers.None);

        /// <summary>Godot's InputEventMouseButton as Unity sends it: buttons 1-3 (left, right, middle) and 8-9 (the
        /// side buttons) a pointer down or up of Unity's button 0-4; 4-7 (the wheel's four ways) a turn of the wheel,
        /// Godot's press (the release Godot sends after it has no Unity event: null).</summary>
        static EventBase MouseEvent(int godotButton, Vector2 at, bool pressed)
        {
            if (godotButton >= 4 && godotButton <= 7)
            {
                if (!pressed)
                    return null;
                var turn = godotButton == 4 ? new Vector2(0f, -1f) : godotButton == 5 ? new Vector2(0f, 1f)
                    : godotButton == 6 ? new Vector2(-1f, 0f) : new Vector2(1f, 0f);
                return WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, delta = turn, mousePosition = at });
            }
            int button = godotButton <= 3 ? godotButton - 1 : godotButton - 5;
            var e = new Event { type = pressed ? EventType.MouseDown : EventType.MouseUp, button = button, mousePosition = at };
            return pressed ? PointerDownEvent.GetPooled(e) : (EventBase)PointerUpEvent.GetPooled(e);
        }

        /// <summary>The element a press over `host` lands on: the mark while it plays (its layer is the host's last
        /// child, the whole screen, and in it the mark alone takes presses: PlayOverBuildsIntroStingGdsLayer), else
        /// the host.</summary>
        static VisualElement Under(VisualElement host)
        {
            int n = host.hierarchy.childCount;
            var top = n > 0 ? host.hierarchy[n - 1] : null;
            if (top != null && top.name == IntroSting.LAYER_NAME && top.hierarchy.childCount > 0)
                return top.hierarchy[0];
            return host;
        }

        /// <summary>Dispatches `e` (none: nothing) on the panel to what is under it over `host`.</summary>
        static void Send(VisualElement host, EventBase e)
        {
            if (e == null)
                return;
            using (e)
            {
                var target = Under(host);
                e.target = target;
                target.SendEvent(e);
            }
        }

        // ------------------------------------------------------------------ constants, mark_alpha, the tree

        [Test]
        public void TheConstantsAreIntroStingGds()
        {
            var c = Golden.Obj(G()["constants"]);
            var numbers = new Dictionary<string, double>
            {
                ["FADE_IN"] = IntroSting.FADE_IN, ["HOLD_END"] = IntroSting.HOLD_END, ["LENGTH"] = IntroSting.LENGTH,
                ["SKIP_AFTER"] = IntroSting.SKIP_AFTER, ["MARK_H"] = IntroSting.MARK_H, ["MARK_Y"] = IntroSting.MARK_Y,
            };
            foreach (var pair in numbers)
                Assert.That(pair.Value, Is.EqualTo(Golden.Num(c[pair.Key])), pair.Key);
            Assert.That(IntroSting.LAYER_NAME, Is.EqualTo((string)c["LAYER_NAME"]), "LAYER_NAME");
            Assert.That(IntroSting.MARK, Is.EqualTo((string)c["MARK"]), "MARK");
            var known = new HashSet<string>(numbers.Keys, StringComparer.Ordinal) { "LAYER_NAME", "MARK" };
            foreach (var key in c.Keys)
                Assert.That(known.Contains(key), Is.True, "intro_sting.gd has a constant the port does not check: " + key);
            // loading.json keeps the same (the boot timelines' mark length is its LENGTH)
            var inLoading = Golden.Obj(Golden.Load("loading.json")["intro_sting"]);
            Assert.That(inLoading.Keys, Is.EquivalentTo(c.Keys));
            foreach (var pair in c)
                Assert.That(inLoading[pair.Key], Is.EqualTo(pair.Value), "loading.json's " + pair.Key);
        }

        [Test]
        public void MarkAlphaIsIntroStingGds()
        {
            var cases = Golden.List(G()["mark_alpha"]);
            Assert.That(cases.Count, Is.EqualTo(20));
            foreach (var o in cases)
            {
                var a = Golden.List(o);
                double t = Golden.Num(a[0]);
                Assert.That(IntroSting.MarkAlpha(t), Is.EqualTo(Golden.Num(a[1])), "mark_alpha(" + Num(t) + ")");
            }
        }

        /// <summary>tests/run_tests.gd _test_start_screens, its studio-mark check, and shots_login.gd _intro_tour's
        /// (is_equal_approx: Godot's CMP_EPSILON, 1e-5, here).</summary>
        [Test]
        public void TheMarkIsAPlainFadeInAHoldUnderASecondACutAndABlackGap()
        {
            Assert.That(IntroSting.MarkAlpha(0.0), Is.EqualTo(0.0), "clear at the start");
            Assert.That(IntroSting.MarkAlpha(IntroSting.FADE_IN * 0.5), Is.EqualTo(0.5).Within(1e-5), "a plain fade in");
            Assert.That(IntroSting.MarkAlpha(IntroSting.FADE_IN), Is.EqualTo(1.0), "in at FADE_IN");
            Assert.That(IntroSting.MarkAlpha(0.6), Is.EqualTo(1.0), "held");
            Assert.That(IntroSting.MarkAlpha(IntroSting.HOLD_END - 0.01), Is.EqualTo(1.0), "held to HOLD_END");
            Assert.That(IntroSting.MarkAlpha(IntroSting.HOLD_END), Is.EqualTo(0.0), "then a cut to black");
            Assert.That(IntroSting.FADE_IN, Is.LessThanOrEqualTo(0.35), "a short fade");
            Assert.That(IntroSting.HOLD_END - IntroSting.FADE_IN, Is.LessThan(1.0), "a hold under a second");
            Assert.That(IntroSting.LENGTH, Is.GreaterThan(IntroSting.HOLD_END), "a black gap before the boot screen");
            Assert.That(IntroSting.LENGTH, Is.LessThan(1.6), "and short");
        }

        /// <summary>play_over over a host: the layer (Godot's CanvasLayer 90: here the host's last child, the whole
        /// screen, taking no touch itself), the mark's control in it (the whole screen, taking every touch), the black
        /// under the emblem and the emblem (anchored about MARK_Y, its aspect kept in the middle, clear at the start),
        /// each property Godot set checked.</summary>
        [Test]
        public void PlayOverBuildsIntroStingGdsLayer()
        {
            var tree = Golden.Obj(G()["tree"]);
            var host = new VisualElement { name = "Host" };
            Assert.That(IntroSting.PlayOver(host), Is.Null, "an automated run: no mark");
            Assert.That(host.hierarchy.childCount, Is.EqualTo(0));
            IntroSting.ShowForTest = true;
            var s = IntroSting.PlayOver(host);
            Assert.That(s, Is.Not.Null, "a tour shows it (show_for_test)");
            Assert.That(host.hierarchy.childCount, Is.EqualTo(Golden.I(tree["host_children"])), "the host's children: the layer");
            Assert.That(IntroSting.Playing(host), Is.EqualTo((bool)tree["playing"]));

            var g = Golden.Obj(tree["layer"]);
            var layer = host.hierarchy[0];
            Assert.That((string)g["class"], Is.EqualTo("CanvasLayer"));
            Assert.That(layer, Is.SameAs(s.Layer));
            Assert.That(layer.name, Is.EqualTo((string)g["name"]));
            var lp = Golden.Obj(g["props"]);
            Assert.That(lp.Keys, Is.EquivalentTo(new[] { "layer" }));
            Assert.That(Golden.I(lp["layer"]), Is.EqualTo(90), "CanvasLayer 90: over all of the host's controls (here its last child)");
            Assert.That(layer.GetType(), Is.EqualTo(typeof(VisualElement)), "a plain element");
            Assert.That(layer.pickingMode, Is.EqualTo(PickingMode.Ignore), "a CanvasLayer is no control: it takes no touch itself");
            LoadingTests.AssertPlace(layer, new Dictionary<string, object> { ["anchor_right"] = 1.0, ["anchor_bottom"] = 1.0 },
                "the layer: the whole screen");
            var kids = Golden.List(g["children"]);
            Assert.That(layer.hierarchy.childCount, Is.EqualTo(kids.Count));
            Assert.That(layer.hierarchy[0], Is.SameAs(s));

            var sg = Golden.Obj(kids[0]);
            Assert.That((string)sg["class"], Is.EqualTo("Control"), "IntroSting extends Control");
            var sp = Golden.Obj(sg["props"]);
            Assert.That(sp.Keys, Is.EquivalentTo(new[] { "anchor_bottom", "anchor_right", "process_mode" }));
            LoadingTests.AssertPlace(s, sp, "the mark's control");
            Assert.That((string)sp["process_mode"], Is.EqualTo("Always"), "run in its host's frame, which nothing pauses");
            Assert.That(UiLayout.GetMouseFilter(s), Is.EqualTo(UiLayout.MOUSE_FILTER_STOP), "it takes every touch (MOUSE_FILTER_STOP)");
            var parts = Golden.List(sg["children"]);
            Assert.That(s.childCount, Is.EqualTo(parts.Count));
            Assert.That(parts.Count, Is.EqualTo(2));

            var bg = Golden.Obj(parts[0]);
            Assert.That((string)bg["class"], Is.EqualTo("ColorRect"));
            Assert.That(s[0], Is.InstanceOf<UiColorRect>());
            var black = (UiColorRect)s[0];
            Assert.That(black.name, Is.EqualTo((string)bg["name"]));
            var bp = Golden.Obj(bg["props"]);
            Assert.That(bp.Keys, Is.EquivalentTo(new[] { "anchor_bottom", "anchor_right", "color", "mouse_filter" }));
            LoadingTests.AssertPlace(black, bp, "Black");
            LoadingTests.AssertColor(black.Color, bp["color"], "Black color");
            Assert.That(UiLayout.GetMouseFilter(black), Is.EqualTo(LoadingTests.MouseFilterOf((string)bp["mouse_filter"], "Black")),
                "Black mouse_filter");

            var mg = Golden.Obj(parts[1]);
            Assert.That((string)mg["class"], Is.EqualTo("TextureRect"));
            Assert.That(s[1], Is.SameAs(s.Mark));
            Assert.That(s.Mark.name, Is.EqualTo((string)mg["name"]));
            var mp = Golden.Obj(mg["props"]);
            Assert.That(mp.Keys, Is.EquivalentTo(new[]
            {
                "anchor_bottom", "anchor_right", "anchor_top", "expand_mode", "modulate", "mouse_filter", "stretch_mode",
                "texture", "texture_filter",
            }));
            LoadingTests.AssertPlace(s.Mark, mp, "Mark");
            LoadingTests.AssertTextureRect(s.Mark, mp, "Mark");
            LoadingTests.AssertColor(s.Mark.Modulate, mp["modulate"], "Mark modulate");
            Assert.That(s.Mark.style.unityBackgroundImageTintColor.value, Is.EqualTo(s.Mark.Modulate), "drawn with its modulate");
            Assert.That(UiLayout.GetMouseFilter(s.Mark), Is.EqualTo(LoadingTests.MouseFilterOf((string)mp["mouse_filter"], "Mark")),
                "Mark mouse_filter");
            Assert.That(s.Done, Is.False);
            Assert.That(s.Now(), Is.EqualTo(0.0), "no frame yet");
            Assert.That(Marks(), Is.EqualTo(new[] { "[LoneWolf] intro sting" }), "game.gd mark in _ready");
        }

        // ------------------------------------------------------------------ the golden scenes

        [Test]
        public void EveryGoldenSceneIsIntroStingGdsStepForStep()
        {
            var scenes = Golden.Obj(G()["scenes"]);
            Assert.That(scenes.Count, Is.EqualTo(42));
            int presses = 0;
            foreach (var pair in scenes)
                presses += Replay(pair.Key, Golden.Obj(pair.Value));
            Assert.That(presses, Is.EqualTo(12), "the presses the scenes make (a finger, the left and right buttons, the wheel; at 0.2, 0.6 and 1.1 s)");
        }

        /// <summary>A golden scene: a mark over a new host on the live panel, the clock at start_us, each step done
        /// and what it left compared (the clock, now(), the mark's modulate.a, done, playing, what skip() returned);
        /// a press the mark took reaches nothing under it; finished and "[LoneWolf] intro done" once, when it ends.
        /// The press count.</summary>
        int Replay(string name, Dictionary<string, object> scene)
        {
            Loading.ResetMarksForTests();
            log.Lines.Clear();
            clock.Us = (long)Golden.Num(scene["start_us"]);
            var host = LiveHost("Host");
            var reached = new List<string>();      // what got through to the host
            host.RegisterCallback<PointerDownEvent>(_ => reached.Add("press"));
            host.RegisterCallback<WheelEvent>(_ => reached.Add("wheel"));
            IntroSting.ShowForTest = true;
            var s = IntroSting.PlayOver(host);
            IntroSting.ShowForTest = false;
            Assert.That(s, Is.Not.Null, name);
            int finished = 0;
            s.Finished += () => finished++;
            AssertLeft(name + ", built", s, host, null, Golden.List(scene["built"]));
            int presses = 0;
            var steps = Golden.List(scene["steps"]);
            for (int i = 0; i < steps.Count; i++)
            {
                var step = Golden.List(steps[i]);
                var act = Golden.List(step[0]);
                var parts = new List<string>();
                foreach (var a in act)
                    parts.Add(a is double d ? Num(d) : Convert.ToString(a, CultureInfo.InvariantCulture));
                string what = name + ", step " + i + " [" + string.Join(", ", parts) + "]";
                bool press = ((string)act[0] == "touch" && (bool)act[1]) || ((string)act[0] == "mouse" && (bool)act[2]);
                bool wasDone = s.Done;
                reached.Clear();
                object got = Do(s, host, act, what);
                AssertLeft(what, s, host, got, Golden.List(step[1]));
                if (press)
                {
                    presses++;
                    Assert.That(wasDone, Is.False, what + ": (a press on the mark)");
                    Assert.That(reached, Is.Empty, what + ": the press is the mark's (set_input_as_handled): nothing under it gets it");
                }
            }
            bool done = s.Done;
            Assert.That(finished, Is.EqualTo(done ? 1 : 0), name + ": finished, once, when it ends");
            var marks = new List<string> { "[LoneWolf] intro sting" };
            if (done)
                marks.Add("[LoneWolf] intro done");
            Assert.That(Marks(), Is.EqualTo(marks), name + ": game.gd's marks");
            host.RemoveFromHierarchy();
            return presses;
        }

        object Do(IntroSting s, VisualElement host, List<object> act, string what)
        {
            switch ((string)act[0])
            {
                case "frame":                   // the clock moves on, then _process (its delta unused)
                    clock.Us = (long)Golden.Num(act[1]);
                    s.Process(0.0);
                    return null;
                case "clock":
                    clock.Us = (long)Golden.Num(act[1]);
                    return null;
                case "hold_at":
                    s.HoldAt(Golden.Num(act[1]));
                    return null;
                case "skip":
                    return s.Skip();
                case "touch":
                    Send(host, TouchEvent(MIDDLE, (bool)act[1]));
                    return null;
                case "mouse":
                    Send(host, MouseEvent(Golden.I(act[1]), MIDDLE, (bool)act[2]));
                    return null;
                case "key":                     // the space key: no press
                    Send(host, KeyDownEvent.GetPooled(' ', KeyCode.Space, EventModifiers.None));
                    return null;
                case "back":                    // NOTIFICATION_WM_GO_BACK_REQUEST (its screen hands it on: Loading.GoBack)
                    s.GoBack();
                    return null;
            }
            Assert.Fail(what + ": a step the test does not know");
            return null;
        }

        void AssertLeft(string what, IntroSting s, VisualElement host, object got, List<object> want)
        {
            Assert.That(clock.Us, Is.EqualTo((long)Golden.Num(want[0])), what + ": the clock");
            Assert.That(s.Now(), Is.EqualTo(Golden.Num(want[1])), what + ": now()");
            Assert.That((double)s.Mark.Modulate.a, Is.EqualTo(Golden.Num(want[2])), what + ": the mark's modulate.a");
            Assert.That(s.Done, Is.EqualTo((bool)want[3]), what + ": done");
            Assert.That(IntroSting.Playing(host), Is.EqualTo((bool)want[4]), what + ": IntroSting.playing(host)");
            Assert.That(got, Is.EqualTo(want[5]), what + ": what skip() returned");
        }

        [Test]
        public void AFrameOfTheMarkAllocatesNothing()
        {
            IntroSting.ShowForTest = true;
            VisualElement host = null;
            IntroSting s = null;
            QuietFrame.AllocatesNothing(() =>
            {
                for (int k = 0; k < 70; k++)     // the fade in, the hold and the cut to black (1.17 s)
                {
                    clock.Us += 16667;
                    s.Process(1.0 / 60.0);
                    IntroSting.Playing(host);
                }
            }, "the fade in, the hold and the cut to black", () =>
            {
                host = new VisualElement();
                s = IntroSting.PlayOver(host);
                s.Process(1.0 / 60.0);           // the first frame: its clock starts
            });
            Assert.That(s.Mark.Modulate.a, Is.EqualTo(0f), "cut to black");
            Assert.That(s.Done, Is.False, "the black gap");
        }

        // ------------------------------------------------------------------ the game's own checks

        /// <summary>tests/login_check.gd _check_intro, on the live panel (the press as a finger's, at 400, 300; the
        /// hosts' frames run the marks, as the boot screen's does).</summary>
        [Test]
        public void AnAutomatedRunSkipsItATapAfterSkipAfterSkipsItAndItEndsByItself()
        {
            var host = LiveHost("Host");
            Assert.That(IntroSting.PlayOver(host) == null && !IntroSting.Playing(host), Is.True, "automated runs skip the intro sting");
            IntroSting.ShowForTest = true;
            var s = IntroSting.PlayOver(host);
            IntroSting.ShowForTest = false;
            Assert.That(s != null && IntroSting.Playing(host), Is.True, "the intro sting plays over its host");
            for (int k = 0; k < 2; k++)          // await _frames(2)
            {
                clock.Us += 16667;
                s.Process(1.0 / 60.0);
            }
            s.HoldAt(0.2);
            Assert.That(s.Skip(), Is.False, "a tap in the first 0.4 s does not skip the sting");
            s.HoldAt(0.6);
            s.HoldAt(-1.0);
            var w = new Vector2(400f, 300f);
            Send(host, TouchEvent(w, true));
            Send(host, TouchEvent(w, false));
            double t = 0.0;
            while (IntroSting.Playing(host) && t < 2.0)
            {
                clock.Us += 16667;
                s.Process(1.0 / 60.0);
                t += 1.0 / 60.0;
            }
            Assert.That(!IntroSting.Playing(host) && s.Done, Is.True, "a tap after 0.4 s skips the sting (gone in " + Num(t) + "s)");
            Assert.That(t, Is.EqualTo(0.0), "at once: on the press");

            var host2 = LiveHost("Host2");
            IntroSting.ShowForTest = true;
            var s2 = IntroSting.PlayOver(host2);
            IntroSting.ShowForTest = false;
            bool finished = false;
            s2.Finished += () => finished = true;
            long start = clock.Ms;
            while (IntroSting.Playing(host2) && clock.Ms - start < 5000)
            {
                clock.Us += 16667;
                s2.Process(1.0 / 60.0);
            }
            double took = (clock.Ms - start) / 1000.0;
            Assert.That(finished && !IntroSting.Playing(host2) && took >= IntroSting.LENGTH - 0.1 && took < IntroSting.LENGTH + 1.5,
                Is.True, "the sting ends by itself after its " + Num(IntroSting.LENGTH) + "s (" + Num(took) + "s)");
        }

        // ------------------------------------------------------------------ over LOADING's boot screen

        /// <summary>The boot loads as the screen sees them: in by `Target` of the launch time the test gives each
        /// frame.</summary>
        sealed class Loads : IBootLoads
        {
            public Func<double, double> Target = _ => 1.0;
            public double T;
            public int Starts, Polls;
            public Action OnStart;

            public void Start()
            {
                Starts++;
                OnStart?.Invoke();
            }

            public double Poll()
            {
                Polls++;
                return Target(T);
            }

            public void Finish(out int kept, out int pending)
            {
                kept = 74;
                pending = 0;
            }
        }

        /// <summary>App frame k (from 1) of 1/60 s: the clock at launch time k/60 (Time.get_ticks_usec, whole
        /// microseconds), the loads in by then, then the screen's frame (and its mark's, after it).</summary>
        void Frame(Loading view, Loads loads, int k)
        {
            clock.Us = START_US + (long)Math.Round(k * 1000000.0 / 60.0);
            loads.T = k / 60.0;
            view.Process(1.0 / 60.0);
        }

        /// <summary>loading.gd _ready: the boot screen built, the mark on top (the app plays it), the loads started
        /// under it; a press anywhere is the mark's (the screen gets none), a tap in its first SKIP_AFTER does nothing,
        /// a tap after it cuts to the boot screen, whose own time starts with the next frame.</summary>
        [Test]
        public void TheBootScreenPlaysTheMarkOnTopAndStartsItsLoadsUnderIt()
        {
            IntroSting.AutomatedRun = false;                    // the app
            var loads = new Loads();
            var view = new Loading();
            bool startedUnder = false;
            loads.OnStart = () => startedUnder = IntroSting.Playing(view);
            LiveRoot().Add(view);
            view.Ready(loads, new Vector2(1280f, 720f));
            var s = view.Sting;
            Assert.That(s, Is.Not.Null, "IntroSting.play_over(self): the app plays the studio mark");
            Assert.That(view.hierarchy[view.hierarchy.childCount - 1], Is.SameAs(s.Layer), "on top: the screen's last child");
            Assert.That(s.Layer.name, Is.EqualTo(IntroSting.LAYER_NAME));
            Assert.That(s.hierarchy.parent, Is.SameAs(s.Layer));
            Assert.That(IntroSting.Playing(view), Is.True);
            Assert.That(loads.Starts, Is.EqualTo(1), "the loads start with the screen");
            Assert.That(startedUnder, Is.True, "under the mark (play_over, then _start_boot_loads)");
            Assert.That(Marks(), Is.EqualTo(new[] { "[LoneWolf] boot screen", "[LoneWolf] intro sting" }));

            int onScreen = 0;
            view.RegisterCallback<PointerDownEvent>(_ => onScreen++);
            view.RegisterCallback<WheelEvent>(_ => onScreen++);
            var at = new Vector2(400f, 300f);
            int k = 0;
            while (k < 12)
                Frame(view, loads, ++k);                        // 0.18 s into the mark
            Send(view, TouchEvent(at, true));
            Send(view, TouchEvent(at, false));
            Send(view, MouseEvent(1, at, true));
            Send(view, MouseEvent(1, at, false));
            Send(view, MouseEvent(4, at, true));
            Assert.That(onScreen, Is.EqualTo(0), "a press is the mark's: the screen under it gets none");
            Assert.That(IntroSting.Playing(view), Is.True, "and in its first SKIP_AFTER it does not skip it");
            Assert.That(loads.Polls, Is.EqualTo(12), "the loads are polled under the mark");
            Assert.That(view.Text.text, Is.EqualTo("LOADING..."));
            Assert.That(view.Progress, Is.EqualTo(0.0), "the bar waits for the screen's own time");

            while (k < 31)
                Frame(view, loads, ++k);                        // 0.5 s
            Send(view, TouchEvent(at, true));
            Assert.That(onScreen, Is.EqualTo(0), "the press that skips it is the mark's too");
            Assert.That(s.Done, Is.True, "a tap after SKIP_AFTER skips the mark");
            Assert.That(IntroSting.Playing(view), Is.False);
            Assert.That(s.Layer.hierarchy.parent, Is.Null, "its layer is gone");
            Assert.That(view.Sting, Is.SameAs(s));
            Assert.That(Marks(), Is.EqualTo(new[] { "[LoneWolf] boot screen", "[LoneWolf] intro sting", "[LoneWolf] intro done" }));
            Send(view, TouchEvent(at, false));
            Send(view, TouchEvent(at, true));
            Assert.That(onScreen, Is.EqualTo(1), "after it, a press is the screen's");
            var progress = new List<double>();
            for (int i = 0; i < 60; i++)
            {
                Frame(view, loads, ++k);
                progress.Add(view.Progress);
            }
            Assert.That(progress[0], Is.EqualTo(0.0), "the boot screen's own time starts with the next frame: LOADING_S of an empty bar");
            Assert.That(progress[59], Is.GreaterThan(0.0), "then the bar");
        }

        /// <summary>Android back (LoadingEntry: the Escape key, Loading.GoBack) is the mark's while it plays: in its
        /// first SKIP_AFTER it does nothing, after it skips the mark; once the mark is cut to black it does nothing
        /// either (the mark ends by itself a moment later).</summary>
        [Test]
        public void AndroidBackIsTheMarksWhileItPlays()
        {
            IntroSting.AutomatedRun = false;
            var loads = new Loads();
            var view = new Loading();
            view.Ready(loads, new Vector2(1280f, 720f));
            int k = 0;
            while (k < 13)
                Frame(view, loads, ++k);                        // 0.2 s into the mark
            view.GoBack();
            Assert.That(IntroSting.Playing(view), Is.True, "back in the mark's first SKIP_AFTER does nothing");
            while (k < 37)
                Frame(view, loads, ++k);                        // 0.6 s
            view.GoBack();
            Assert.That(view.Sting.Done, Is.True, "back after SKIP_AFTER skips the mark");
            Assert.That(IntroSting.Playing(view), Is.False);

            Loading.ResetMarksForTests();
            var view2 = new Loading();
            view2.Ready(loads, new Vector2(1280f, 720f));
            int k2 = 0;
            while (k2 < 67)
                Frame(view2, loads, ++k2);                      // 1.1 s: in the black gap
            view2.GoBack();
            Assert.That(IntroSting.Playing(view2), Is.True, "back in the black gap does nothing");
            while (IntroSting.Playing(view2) && k2 < 120)
                Frame(view2, loads, ++k2);
            Assert.That(k2, Is.EqualTo(79), "it ends by itself, on time");
        }

        /// <summary>shots_login.gd _intro_tour (show_for_test, hold_for_test): the boot screen plays the mark on top;
        /// held at its three shots' times (l01_mark_fading_in at 0.12 s, l02_mark at 0.6 s, l03_mark_black_gap at
        /// 1.1 s) it shows that time's opacity and the boot screen waits under it (LOADING..., the bar empty, not
        /// leaving); let go, it ends by itself and the boot screen goes on (held by the tour at its end).</summary>
        [Test]
        public void TheTourHoldsTheMarkWhileTheBootScreenWaitsUnderIt()
        {
            IntroSting.ShowForTest = true;
            Loading.HoldForTest = true;
            var loads = new Loads();
            var ld = new Loading();
            ld.Ready(loads, new Vector2(1280f, 720f));
            VisualElement layer = null;
            for (int i = 0; i < ld.hierarchy.childCount; i++)
                if (ld.hierarchy[i].name == IntroSting.LAYER_NAME)
                    layer = ld.hierarchy[i];
            var intro = layer != null && layer.hierarchy.childCount > 0 ? layer.hierarchy[0] as IntroSting : null;
            Assert.That(intro, Is.Not.Null, "the boot screen plays the studio mark on top");
            int k = 0;
            var shots = new[] { (0.12, "l01_mark_fading_in"), (0.6, "l02_mark"), (1.1, "l03_mark_black_gap") };
            foreach (var (at, shot) in shots)
            {
                intro.HoldAt(at);
                for (int i = 0; i < 6; i++)                     // _settle(0.1)
                    Frame(ld, loads, ++k);
                Assert.That(intro.Now(), Is.EqualTo(at), shot + ": frozen");
                Assert.That(intro.Mark.Modulate.a, Is.EqualTo((float)IntroSting.MarkAlpha(at)), shot + ": the mark's opacity");
                Assert.That(IntroSting.Playing(ld), Is.True, shot + ": playing");
            }
            Assert.That(IntroSting.Playing(ld) && !ld.Leaving && ld.Text != null && ld.Text.text == "LOADING..." && ld.Progress == 0.0,
                Is.True, "the boot screen waits for the mark, its bar empty");
            intro.HoldAt(-1.0);
            double t = 0.0;
            while (IntroSting.Playing(ld) && t < 3.0)
            {
                for (int i = 0; i < 6; i++)                     // _at.wait(0.1)
                    Frame(ld, loads, ++k);
                t += 0.1;
            }
            Assert.That(IntroSting.Playing(ld), Is.False, "the mark ends by itself and lets the boot screen go on");
            Assert.That(t, Is.LessThanOrEqualTo(0.3), "on from 1.1 s: LENGTH 0.2 s later");
            for (int i = 0; i < 180; i++)
                Frame(ld, loads, ++k);
            Assert.That(ld.Done, Is.True, "the boot screen ran on (_boot_tour: LoadingTests)");
            Assert.That(ld.Text.text, Is.EqualTo(Loading.PctText(ld.Stand)));
            Assert.That(ld.Leaving, Is.False, "held for the tour");
            Assert.That(flow.Calls, Is.Empty);
        }

        /// <summary>A boot under the real mark (the app's) at 60 fps is, frame for frame, the boot with the mark's
        /// model over its first frames (LoadingTests' timelines: MarkPlaying): the mark's clock starts on the first
        /// frame and it ends on the frame its time reaches LENGTH; the screen, whose frame runs before its mark's,
        /// sees it gone from the frame after. The marks come in order; the boot leaves no later than 1.11.0's
        /// (run_tests.gd _test_start_screens: _old_boot_seconds), and not before the mark and VISIBLE_MIN.</summary>
        [TestCase("warm: the files in at once", 0.0)]
        [TestCase("cold: the files in at 2.6 s", 2.6)]
        public void ABootUnderTheMarkIsTheBootWithTheMarksModel(string name, double inAt)
        {
            Func<double, double> target = inAt > 0.0 ? x => Math.Min(1.0, x / inAt) : (Func<double, double>)(_ => 1.0);
            IntroSting.AutomatedRun = false;                    // the app: the mark plays
            var loadsA = new Loads { Target = target };
            var a = new Loading();
            a.Ready(loadsA, new Vector2(1280f, 720f));
            Assert.That(a.Sting, Is.Not.Null);
            var states = new List<string>();
            int markEnd = -1, leave = -1;
            for (int k = 1; k <= 1200 && leave < 0; k++)
            {
                Frame(a, loadsA, k);
                states.Add(State(a));
                if (a.Sting.Done && markEnd < 0)
                    markEnd = k;
                if (a.Leaving)
                    leave = k;
            }
            Assert.That(markEnd, Is.EqualTo(79), name + ": the mark ends on frame 79 (its time from frame 1 reaches 1.3 s)");
            Assert.That(leave, Is.GreaterThan(0), name + ": the screen goes on");
            var marks = Marks();
            Assert.That(marks.Count, Is.EqualTo(4), name + ": " + string.Join(" | ", marks));
            Assert.That(marks.GetRange(0, 3), Is.EqualTo(new[] { "[LoneWolf] boot screen", "[LoneWolf] intro sting", "[LoneWolf] intro done" }));
            Assert.That(marks[3], Does.StartWith("[LoneWolf] boot loaded 74 files in "), name);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), name);

            Loading.ResetMarksForTests();
            IntroSting.AutomatedRun = true;
            var loadsB = new Loads { Target = target };
            int kb = 0;
            var b = new Loading { MarkPlaying = () => kb <= markEnd };
            b.Ready(loadsB, new Vector2(1280f, 720f));
            Assert.That(b.Sting, Is.Null, "(the model: no mark)");
            for (kb = 1; kb <= leave; kb++)
            {
                Frame(b, loadsB, kb);
                Assert.That(State(b), Is.EqualTo(states[kb - 1]), name + ": frame " + kb);
            }

            double leaveT = leave / 60.0;
            Assert.That(leaveT, Is.LessThanOrEqualTo(LoadingTests.OldBootSeconds(target)), name + ": leaves no later than 1.11.0's boot");
            if (inAt == 0.0)
                Assert.That(leaveT, Is.GreaterThan(IntroSting.LENGTH + Loading.VISIBLE_MIN), name + ": and not before the mark and VISIBLE_MIN");
        }

        static string State(Loading v) =>
            Num(v.Progress) + " | " + v.Text.text + " | " + (v.Done ? "done" : "loading") + " | " + (v.Leaving ? "leaving" : "staying");
    }
}
