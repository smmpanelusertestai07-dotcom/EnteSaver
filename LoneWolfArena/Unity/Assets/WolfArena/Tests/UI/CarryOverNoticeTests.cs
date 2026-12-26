using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The carry-over error (PLAN 2.5b; lanes/ui.txt STEP 1f): while GameState.Unreadable has a line (a save of the
    /// Godot game this build could not read or verify, quarantined by the data lane's CarryOver and kept read-only),
    /// LOADING shows "Your saved data could not be read; nothing was changed" with the files' names, in the lobby's
    /// popup look (lobby_dialogs.gd open_modal + notice, pin 19eeff1), and goes on to the next screen only once the
    /// player has closed it (OK, the X, Android back); a line a closed notice listed is not shown again in the run
    /// (the lobby shows only the lines that came after); a line that comes during the boot is shown before the cut.
    /// With no such line the boot is loading.gd's (LoadingTests). The studio mark plays over the notice (IntroStingTests
    /// for the mark itself).
    /// </summary>
    public class CarryOverNoticeTests
    {
        UiFonts fonts;
        FakeClock clock;
        FakeSceneFlow flow;
        FakeLog log;
        FakeAudio audio;
        MemoryFiles files;

        /// <summary>user:// in memory: what CarryOver.Quarantine reads and copies.</summary>
        sealed class MemoryFiles : IFileStore
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            public string Root => "memory";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => Files.ContainsKey(userPath);
            public string ReadText(string userPath) => Files.TryGetValue(userPath, out var b) ? Encoding.UTF8.GetString(b) : null;
            public byte[] ReadBytes(string userPath) => Files.TryGetValue(userPath, out var b) ? (byte[])b.Clone() : null;
            public bool WriteText(string userPath, string text) => WriteBytes(userPath, Encoding.UTF8.GetBytes(text));

            public bool WriteBytes(string userPath, byte[] data)
            {
                Files[userPath] = (byte[])data.Clone();
                return true;
            }

            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => new string[0];
        }

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            clock = new FakeClock();
            flow = new FakeSceneFlow();
            log = new FakeLog();
            audio = new FakeAudio();
            files = new MemoryFiles();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IClock>(clock);
            Services.Register<ISceneFlow>(flow);
            Services.Register<ILog>(log);
            Services.Register<IAudio>(audio);
            Loading.ResetMarksForTests();
            Loading.HoldForTest = false;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            IntroSting.AutomatedRun = true;      // an automated run: no studio mark unless a test shows it
            IntroSting.ShowForTest = false;
            CarryOver.ResetForTests();
            CarryOverNotice.ResetForTests();
        }

        [TearDown]
        public void DropTheServices()
        {
            Loading.HoldForTest = false;
            IntroSting.AutomatedRun = false;
            IntroSting.ShowForTest = false;
            Loading.StudioMark = false;
            Loading.ResetMarksForTests();
            CarryOver.ResetForTests();
            CarryOverNotice.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            var cache = GameObject.Find(LoadingCache.NAME);
            if (cache != null)
                UnityEngine.Object.DestroyImmediate(cache);
        }

        /// <summary>A save of the Godot game this build could not read: quarantined as the data lane's loaders do
        /// it (a copy aside, the original kept, the line for GameState.Unreadable).</summary>
        void Unreadable(string file, string why)
        {
            string path = "user://" + file;
            files.Files[path] = Encoding.UTF8.GetBytes("{\"settings_version\": 12}");
            CarryOver.Quarantine(files, clock, log, path, why);
        }

        /// <summary>The boot screen with no files to load (all in at once: done after about 1.1 s of frames).</summary>
        static Loading Boot()
        {
            var view = new Loading();
            view.Ready(null, new Vector2(1280f, 720f));
            return view;
        }

        /// <summary>`frames` frames of 1/60 s.</summary>
        static void Run(Loading view, int frames)
        {
            for (int k = 0; k < frames; k++)
                view.Process(1.0 / 60.0);
        }

        List<string> NoticeLines() => log.Lines.FindAll(l => l.StartsWith("[LoneWolf] carry-over notice", StringComparison.Ordinal));

        void AssertText(Label l, string text, int size, Color color, string kind, string what)
        {
            Assert.That(l.text, Is.EqualTo(text), what);
            Assert.That(l.enableRichText, Is.False, what + ": shown as it is");
            Assert.That(l.style.fontSize.value.value, Is.EqualTo((float)size), what + ": its size");
            Assert.That(l.style.color.value, Is.EqualTo(color), what + ": its colour");
            Assert.That(l.style.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset(kind)), what + ": font " + kind);
            Assert.That(l.style.unityFontStyleAndWeight.value, Is.EqualTo(fonts.Style(kind)), what + ": style of " + kind);
            Assert.That(l.style.whiteSpace.value, Is.EqualTo(WhiteSpace.Normal), what + ": autowrap WORD_SMART");
            Assert.That(l.style.minWidth.value.value, Is.EqualTo(CarryOverNotice.TEXT_MIN_W), what + ": custom_minimum_size (600, 0)");
        }

        // ------------------------------------------------------------------ the names

        [Test]
        public void TheFilesAreNamedOnceEachInTheLinesOrder()
        {
            var names = CarryOverNotice.FileNames(new[]
            {
                "settings.json: settings_version 12 is newer than this game's 11",
                "profile.json: the signature does not match",
                "settings.json.bak: is not JSON (line 1: Unexpected character.)",
                "settings.json: is not JSON (line 3: Expected ':')",
                "net_identity.key",
                "",
            });
            Assert.That(names, Is.EqualTo(new[] { "settings.json", "profile.json", "settings.json.bak", "net_identity.key" }));
        }

        // ------------------------------------------------------------------ LOADING

        [Test]
        public void WithNoUnreadableSaveNothingIsShownAndTheBootGoesOn()
        {
            var screen = new VisualElement();
            Assert.That(CarryOverNotice.ShowNew(screen), Is.Null, "nothing to show");
            Assert.That(screen.childCount, Is.EqualTo(0));
            var view = Boot();
            Assert.That(view.Notice, Is.Null);
            Assert.That(view.Q<CarryOverNotice>(), Is.Null);
            view.GoBack();                       // back on the boot screen: nothing (quit_on_go_back is off)
            Run(view, 120);
            Assert.That(view.Notice, Is.Null, "none at the load's end either");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "loading.gd's way on");
            Assert.That(NoticeLines(), Is.Empty);
        }

        [Test]
        public void TheBootScreenShowsTheNoticeWithTheFileNamesInTheLobbysPopupLook()
        {
            var game = new GameState(files, clock, null, log);
            Services.Register<GameState>(game);
            Unreadable("settings.json", "settings_version 12 is newer than this game's 11");
            Unreadable("profile.json", "the signature does not match");
            Assert.That(game.Unreadable.Count, Is.EqualTo(2), "GameState.Unreadable has the two lines");

            var view = Boot();
            var n = view.Notice;
            Assert.That(n, Is.Not.Null, "the carry-over error is up from the screen's start");
            Assert.That(n.Lines, Is.EqualTo(game.Unreadable), "GameState.Unreadable's lines");
            Assert.That(view.hierarchy.childCount, Is.GreaterThan(1));
            Assert.That(view.hierarchy[view.hierarchy.childCount - 1], Is.SameAs(n), "over everything on the screen");
            Assert.That(NoticeLines(), Is.EqualTo(new[] { "[LoneWolf] carry-over notice: settings.json, profile.json" }));

            // open_modal: a full-screen control that takes the touches, the blurred shade, the 680 px frame in the middle
            Assert.That(n.name, Is.EqualTo("CarryOverNotice"));
            Assert.That(n.pickingMode, Is.EqualTo(PickingMode.Position), "mouse_filter STOP: nothing under it can be tapped");
            Assert.That(n.style.position.value, Is.EqualTo(Position.Absolute), "full rect");
            Assert.That(n.childCount, Is.EqualTo(2));
            Assert.That(n[0], Is.InstanceOf<UiBlurShade>(), "blur_shade(0.72) above LOW graphics");
            Assert.That(((UiBlurShade)n[0]).Keep, Is.EqualTo(((UiBlurShade)UiKit.BlurShade(0.72f)).Keep));
            Assert.That(n[0].style.position.value, Is.EqualTo(Position.Absolute), "the shade covers the screen");
            var frame = n[1] as UiBox;
            Assert.That(frame, Is.Not.Null);
            Assert.That(frame.name, Is.EqualTo("Frame"));
            Assert.That(frame.Vertical, Is.True);
            Assert.That(frame.Separation, Is.EqualTo(0));
            Assert.That(frame.style.width.value.value, Is.EqualTo(680f), "open_modal(title, 680.0)");
            Assert.That(frame.style.left.value, Is.EqualTo(Length.Percent(50f)), "anchored at the middle");
            Assert.That(frame.style.marginLeft.value.value, Is.EqualTo(-340f), "offset_left -340");
            Assert.That(frame.style.top.value, Is.EqualTo(Length.Percent(50f)));
            Assert.That(frame.style.translate.value.y, Is.EqualTo(Length.Percent(-50f)), "grow_vertical BOTH: centred");
            Assert.That(n.style.opacity.value, Is.EqualTo(0f), "modulate.a = 0, then the fade in");
            Assert.That(n.style.transitionProperty.value, Is.EqualTo(new List<StylePropertyName> { new StylePropertyName("opacity") }));
            Assert.That(n.style.transitionDuration.value[0], Is.EqualTo(new TimeValue(0.15f, TimeUnit.Second)), "tween 0.15 s");
            Assert.That(n.style.transitionTimingFunction.value[0].mode, Is.EqualTo(EasingMode.Linear), "Tween's default: linear");

            // popup_header(title, 26, 56.0), its X; popup_body with the column (separation 12)
            Assert.That(frame.childCount, Is.EqualTo(2));
            var head = frame[0] as UiBox;
            Assert.That(head, Is.Not.Null);
            Assert.That(head.Vertical, Is.False);
            Assert.That(head.style.minHeight.value.value, Is.EqualTo(56f), "the header's height");
            var title = head.Q<Label>("Title");
            Assert.That(title.text, Is.EqualTo("SAVED DATA"));
            Assert.That(title.style.fontSize.value.value, Is.EqualTo(26f));
            Assert.That(n.X, Is.SameAs(UiKit.Child(head, "Close")), "the header's X");
            var body = frame[1] as UiPanel;
            Assert.That(body, Is.Not.Null, "popup_body()");
            Assert.That(((StyleBoxFlat)body.Panel).BgColor, Is.EqualTo(((StyleBoxFlat)UiKit.PopupBody().Panel).BgColor));
            Assert.That(body.childCount, Is.EqualTo(1));
            var v = body[0] as UiBox;
            Assert.That(v, Is.Not.Null);
            Assert.That(v.Vertical, Is.True);
            Assert.That(v.Separation, Is.EqualTo(12));

            // notice(): the text (21 px semi, wrapping), the files (the port's: 18 px semi, dim), OK at the right
            Assert.That(v.childCount, Is.EqualTo(3));
            Assert.That(v[0], Is.SameAs(n.Text));
            Assert.That(n.Text.name, Is.EqualTo("NoticeText"));
            AssertText(n.Text, "Your saved data could not be read; nothing was changed", 21, UiKit.TEXT, "semi", "the text");
            Assert.That(n.Text.text, Is.EqualTo(CarryOver.NOTICE));
            Assert.That(v[1], Is.SameAs(n.Files));
            Assert.That(n.Files.name, Is.EqualTo("NoticeFiles"));
            AssertText(n.Files, "settings.json, profile.json", 18, UiKit.TEXT_DIM, "semi", "the files");
            var row = v[2] as UiBox;
            Assert.That(row, Is.Not.Null);
            Assert.That(row.Vertical, Is.False);
            Assert.That(row.Alignment, Is.EqualTo(UiBox.AlignmentMode.End), "OK at the right end");
            Assert.That(row.childCount, Is.EqualTo(1));
            Assert.That(row[0], Is.SameAs(n.Ok));
            Assert.That(n.Ok.name, Is.EqualTo("NoticeOk"));
            Assert.That(n.Ok.text, Is.EqualTo("OK"));
            Assert.That(n.Ok.CustomMinimumSize, Is.EqualTo(new Vector2(190f, 56f)));
            Assert.That(n.Ok.FontKind, Is.EqualTo("heavy"), "button(\"OK\", 22, \"primary\"): heavy caps");
            Assert.That(n.Ok.style.fontSize.value.value, Is.EqualTo(26f), "22 + 4 for a primary button");
            Assert.That(((StyleBoxFlat)n.Ok.GetThemeStyleboxOverride("normal")).BgColor, Is.EqualTo(UiKit.ACCENT), "yellow");
        }

        [TestCase("OK")]
        [TestCase("X")]
        [TestCase("back")]
        public void TheBootGoesOnOnlyOnceThePlayerHasClosedTheNotice(string way)
        {
            Unreadable("settings.json", "settings_version 12 is newer than this game's 11");
            var view = Boot();
            var n = view.Notice;
            Assert.That(n, Is.Not.Null);
            Run(view, 600);                      // 10 s: far past the load (1.1 s)
            Assert.That(view.Done, Is.True, "the load is complete under it");
            Assert.That(view.Text.text, Is.EqualTo(Loading.PctText(view.Stand)));
            Assert.That(flow.Calls, Is.Empty, "the cut waits for the player");
            Assert.That(view.Leaving, Is.False);
            Assert.That(view.Notice, Is.SameAs(n), "still up");

            if (way == "OK")
                n.Ok.EmitPressed();
            else if (way == "X")
                n.X.EmitPressed();
            else
                view.GoBack();
            Assert.That(n.IsClosed, Is.True, way + " closes it");
            Assert.That(n.hierarchy.parent, Is.Null, way + ": gone from the screen");
            Assert.That(view.Notice, Is.Null);
            var sound = way == "OK" ? new[] { ("ui_click", -4.0) } : way == "X" ? new[] { ("ui_back", -4.0) } : new (string, double)[0];
            Assert.That(audio.Played, Is.EqualTo(sound), way + ": the kit's tap sound");
            view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "then the cut, at once");
            Run(view, 60);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "once");
        }

        [Test]
        public void ALineIsShownOnceARunAndALaterScreenShowsOnlyTheNewOnes()
        {
            Unreadable("settings.json", "settings_version 12 is newer than this game's 11");
            var view = Boot();
            var lobby = new VisualElement();
            var open = CarryOverNotice.ShowNew(lobby);
            Assert.That(open, Is.Not.Null, "a notice not closed yet: its lines still count as not seen");
            open.Close();
            Assert.That(view.Notice, Is.Not.Null, "LOADING's own is still up");
            view.Notice.Ok.EmitPressed();
            Assert.That(CarryOverNotice.ShowNew(lobby), Is.Null, "the lobby, after LOADING: nothing new");
            Assert.That(lobby.childCount, Is.EqualTo(0));
            Assert.That(Boot().Notice, Is.Null, "nor any screen after it in the run");

            Unreadable("chat.json", "is not a JSON object");       // a file first read in the lobby
            var later = CarryOverNotice.ShowNew(lobby);
            Assert.That(later, Is.Not.Null);
            Assert.That(later.Lines, Is.EqualTo(new[] { "chat.json: is not a JSON object" }), "only the new line");
            Assert.That(later.Files.text, Is.EqualTo("chat.json"));
            Assert.That(lobby[lobby.childCount - 1], Is.SameAs(later), "over the lobby's UI");
            Assert.That(NoticeLines(), Is.EqualTo(new[]
            {
                "[LoneWolf] carry-over notice: settings.json", "[LoneWolf] carry-over notice: settings.json",
                "[LoneWolf] carry-over notice: chat.json",
            }));
        }

        [Test]
        public void ALineThatComesDuringTheBootIsShownBeforeTheCut()
        {
            var view = Boot();
            Assert.That(view.Notice, Is.Null);
            Run(view, 30);                       // 0.5 s: still loading
            Assert.That(view.Done, Is.False);
            Unreadable("hud_layout.json", "is not JSON (line 1: Unexpected character.)");
            Assert.That(view.Notice, Is.Null, "the screen looks again when the load is complete");
            Run(view, 60);
            Assert.That(view.Done, Is.True);
            Assert.That(view.Notice, Is.Not.Null, "up when the load is complete");
            Assert.That(view.Notice.Files.text, Is.EqualTo("hud_layout.json"));
            Run(view, 300);
            Assert.That(flow.Calls, Is.Empty, "the cut waits");

            Unreadable("chat.json", "is not a JSON object");       // while it is open
            view.Notice.Ok.EmitPressed();
            Assert.That(view.Notice, Is.Not.Null, "the line that came while it was open gets its own");
            Assert.That(view.Notice.Lines, Is.EqualTo(new[] { "chat.json: is not a JSON object" }));
            Run(view, 60);
            Assert.That(flow.Calls, Is.Empty, "the cut waits for that one too");
            view.GoBack();
            Assert.That(view.Notice, Is.Null);
            view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }));
        }

        [Test]
        public void AfterATimeoutTheNoticeHoldsTheCutAsWell()
        {
            Unreadable("profile.json", "the signature does not match");
            var view = new Loading();
            var loads = new NeverInLoads();
            view.Ready(loads, new Vector2(1280f, 720f));
            Assert.That(view.Notice, Is.Not.Null);
            view.Process(0.001);
            clock.Ms = 12001;                    // TIMEOUT_S of real time: it moves on anyway
            view.Process(0.5);
            Assert.That(view.Done, Is.True, "the timeout");
            Run(view, 120);
            Assert.That(flow.Calls, Is.Empty, "the notice holds the cut after a timeout too");
            view.Notice.X.EmitPressed();
            view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }));
        }

        /// <summary>The studio mark (IntroSting, as Godot's start plays it) over a boot screen with a notice: the mark's
        /// layer stays on top of the notice (Godot's CanvasLayer 90 over the screen's controls); Android back is the
        /// mark's while it plays (nothing in its first SKIP_AFTER, then it skips the mark) and leaves the notice under
        /// it up; the cut then waits for the notice as it does without the mark.</summary>
        [Test]
        public void TheStudioMarkPlaysOverTheNoticeAndBackIsTheMarksWhileItPlays()
        {
            IntroSting.AutomatedRun = false;     // Godot's start: the mark plays
            Loading.StudioMark = true;
            Unreadable("settings.json", "settings_version 12 is newer than this game's 11");
            var view = Boot();
            var n = view.Notice;
            var s = view.Sting;
            Assert.That(n, Is.Not.Null, "the notice is up from the screen's start");
            Assert.That(s, Is.Not.Null, "under the studio mark");
            Assert.That(view.hierarchy[view.hierarchy.childCount - 1], Is.SameAs(s.Layer), "the mark's layer over the notice");
            Assert.That(view.hierarchy.IndexOf(n), Is.LessThan(view.hierarchy.IndexOf(s.Layer)));
            RunClocked(view, 12);                // 0.18 s into the mark
            view.GoBack();
            Assert.That(IntroSting.Playing(view), Is.True, "back in the mark's first SKIP_AFTER does nothing");
            Assert.That(n.IsClosed, Is.False, "nor reaches the notice under it");
            RunClocked(view, 18);                // 0.48 s
            view.GoBack();
            Assert.That(s.Done, Is.True, "back after SKIP_AFTER skips the mark");
            Assert.That(IntroSting.Playing(view), Is.False);
            Assert.That(n.IsClosed, Is.False, "and leaves the notice, seen now");
            Assert.That(view.Notice, Is.SameAs(n));
            Assert.That(audio.Played, Is.Empty, "back makes no sound");
            RunClocked(view, 600);               // 10 s: far past the load
            Assert.That(view.Done, Is.True);
            Assert.That(flow.Calls, Is.Empty, "the cut waits for the notice");
            view.GoBack();
            Assert.That(n.IsClosed, Is.True, "back now closes the notice");
            view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }));
        }

        /// <summary>`frames` frames of 1/60 s, the clock on by as much each (the studio mark's timeline is the wall
        /// clock's).</summary>
        void RunClocked(Loading view, int frames)
        {
            for (int k = 0; k < frames; k++)
            {
                clock.Us += 16667;
                view.Process(1.0 / 60.0);
            }
        }

        /// <summary>Boot loads that never finish (the timeout's case).</summary>
        sealed class NeverInLoads : IBootLoads
        {
            public void Start() { }
            public double Poll() => 0.5;

            public void Finish(out int kept, out int pending)
            {
                kept = 0;
                pending = 3;
            }
        }
    }
}
