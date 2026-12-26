using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Not in Godot (Tools/ported_from/unity_only.txt, OWNER CHANGE 15 Dec): Settings > ONLINE's CRASH REPORTS
    /// (SettingsCrash): its place (after Godot's rows, before REPORTS and My reports, which end the page: the owner's
    /// order), its words, ON as a new install's, the player's
    /// OFF saved at once in the crash reporter's own file (crash_prefs.json) with the queued reports deleted, the
    /// running crash log's switch where one runs, the tab's RESET leaving it (not a setting), and DELETE MY DATA's two
    /// crash lines in their order. The row's look against Godot's nodes is SettingsPanelTests.TheOnlinePageIsGodots
    /// (ONLINE_UNITY_ROWS); the crash log itself is Tests/App/CrashLogTests and the whole erase over the game's own
    /// files Tests/App/DeleteMyDataTests (PlayMode).
    /// </summary>
    public sealed class SettingsCrashTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        /// <summary>A queued report's time (15 Dec 2026, 06:00 UTC).</summary>
        const long NOW_MS = 1797314400000L;

        UiFonts fonts;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        GameState game;
        int changes;

        /// <summary>The running crash log as the UI sees it (ICrashReports: App's CrashLog in the game): its switch and
        /// the calls it had, in order.</summary>
        sealed class FakeCrashReports : ICrashReports
        {
            public bool On { get; set; } = true;
            public readonly List<string> Calls = new List<string>();

            public void SetOn(bool on)
            {
                Calls.Add(on ? "on" : "off");
                On = on;
            }

            public void Forget() => Calls.Add("forget");

            public void AfterDeleteMyData() => Calls.Add("after delete");
        }

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(new FakePlatform());
            Services.Register<IFileStore>(files);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            NetChat.ResetForTest();
            changes = 0;
            game.SettingsChanged += Count;
        }

        [TearDown]
        public void DropTheServices()
        {
            game.SettingsChanged -= Count;
            NetChat.ResetForTest();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        void Count() => changes++;

        /// <summary>The panel as the lobby opens it, on ONLINE.</summary>
        static SettingsPanel OpenOnline()
        {
            var root = new VisualElement { name = "Lobby" };
            var p = new SettingsPanel();
            p.Ready(VIEW, false);
            root.Add(p);
            p.ShowTab(4);
            return p;
        }

        static UiButton Seg(VisualElement row, int i) => (UiButton)row[i];

        static VisualElement Switch(SettingsPanel p) => p.Q("Toggle_crash_reports");

        /// <summary>The texts of `e`'s labels, top to bottom.</summary>
        static List<string> Texts(VisualElement e)
        {
            var texts = new List<string>();
            foreach (var l in e.Query<Label>().ToList())
                texts.Add(l.text);
            return texts;
        }

        /// <summary>The body's row that holds `e`.</summary>
        static VisualElement RowOf(SettingsPanel p, VisualElement e)
        {
            while (e != null && e.parent != p.Body)
                e = e.parent;
            return e;
        }

        /// <summary>Whether the switch shows `on` (ON picked, OFF not, or the other way round).</summary>
        static void AssertShows(SettingsPanel p, bool on, string what)
        {
            var seg = Switch(p);
            Assert.That(seg, Is.Not.Null, what + ": the switch is there");
            Assert.That(Seg(seg, 1).ButtonPressed, Is.EqualTo(on), what + ": ON");
            Assert.That(Seg(seg, 0).ButtonPressed, Is.EqualTo(!on), what + ": OFF");
        }

        /// <summary>A queued report (DiagQueue.QUEUED: crash_q_1.json).</summary>
        DiagQueue QueueOneReport()
        {
            var queue = new DiagQueue(files, () => NOW_MS);
            var r = DiagReport.ForException("NullReferenceException: x", "WolfArena.UI.Tests.SettingsCrashTests.Thrower ()", null,
                new DiagDevice { Ver = "1.15.0", Code = 33, Os = "Android 13", Api = 33, Model = "SM-A145F", Gfx = "Vulkan", Mem = 3800, Scene = "Lobby" },
                NOW_MS, null);
            Assert.That(queue.Add(r), Is.EqualTo(DiagQueue.QUEUED));
            Assert.That(queue.Files(), Has.Count.EqualTo(1), "one report waits to be sent");
            return queue;
        }

        /// <summary>crash_prefs.json's "on" as written (null: no file, or no bool).</summary>
        object SavedOn()
        {
            string text = files.ReadText(DiagPrefs.PATH);
            if (text == null || !GodotJson.TryParse(text, out object data, out _, out _) || !(data is GDict d))
                return null;
            return d.Get("on");
        }

        /// <summary>ONLINE has CRASH REPORTS and its one row, Send crash reports OFF / ON with its note, right after
        /// Godot's last row (Vibration out of a match) and before REPORTS and My reports, which end the page (the
        /// owner's order: Godot's rows, CRASH REPORTS, REPORTS last; MyReportsTests checks the end); the hint is the
        /// tab's own; ON as a new install's (no crash_prefs.json), and opening the page writes nothing.</summary>
        [Test]
        public void TheSectionFollowsGodotsRowsBeforeReportsAndIsOnForANewInstall()
        {
            var p = OpenOnline();
            int n = p.Body.childCount;
            Assert.That(n, Is.GreaterThan(5));
            Assert.That(Texts(p.Body[n - 5])[0], Is.EqualTo("Vibration out of a match"), "Godot's last row before it");
            Assert.That(Texts(p.Body[n - 4]), Is.EqualTo(new[] { SettingsCrash.SECTION }), "the section");
            Assert.That(SettingsCrash.SECTION, Is.EqualTo("CRASH REPORTS"));
            Assert.That(RowOf(p, Switch(p)), Is.SameAs(p.Body[n - 3]), "its one row");
            Assert.That(Texts(p.Body[n - 2]), Is.EqualTo(new[] { "REPORTS" }), "then REPORTS");
            Assert.That(Texts(p.Body[n - 1])[0], Is.EqualTo("My reports"), "and My reports, the page's last row");
            var texts = Texts(p.Body[n - 3]);
            Assert.That(texts[0], Is.EqualTo("Send crash reports"), "its title");
            Assert.That(texts, Has.Member(SettingsCrash.NOTE), "its note");
            Assert.That(SettingsCrash.NOTE, Does.Contain("your phone's model").And.Contain("no name, no chat, no player ID"));
            var seg = Switch(p);
            Assert.That(seg.childCount, Is.EqualTo(2));
            Assert.That(Seg(seg, 0).text, Is.EqualTo("OFF"));
            Assert.That(Seg(seg, 1).text, Is.EqualTo("ON"));
            AssertShows(p, true, "a new install");
            Assert.That(p.Hint.text, Is.EqualTo(SettingsOnline.HINT), "the hint stays the tab's");
            Assert.That(files.Exists(DiagPrefs.PATH), Is.False, "the page wrote nothing");
            Assert.That(SettingsCrash.On, Is.True);
        }

        /// <summary>OFF is saved at once in crash_prefs.json ("on": false) and deletes the reports waiting to be sent; ON
        /// lets them go again. Neither is a setting: no settings change, no settings write.</summary>
        [Test]
        public void OffIsSavedAtOnceAndDeletesTheQueuedReports()
        {
            var queue = QueueOneReport();
            var p = OpenOnline();
            AssertShows(p, true, "before");
            Seg(Switch(p), 0).EmitPressed();
            Assert.That(SavedOn(), Is.EqualTo(false), "saved at once: off");
            Assert.That(queue.Files(), Is.Empty, "the queued report is deleted");
            foreach (var path in files.Files.Keys)
                Assert.That(path, Does.Not.StartWith("user://" + DiagQueue.PREFIX), "no report left");
            Assert.That(SettingsCrash.On, Is.False);
            Assert.That(game.Settings.Has("crash_reports"), Is.False, "not a setting");
            Assert.That(changes, Is.EqualTo(0), "no setting changed");
            Assert.That(p.SaveLeft, Is.LessThan(0.0), "no settings write");
            AssertShows(p, false, "after OFF");
            Seg(Switch(p), 1).EmitPressed();
            Assert.That(SavedOn(), Is.EqualTo(true), "saved at once: on");
            Assert.That(DiagPrefs.Load(files).On, Is.True);
            p.ShowTab(4);
            AssertShows(p, true, "the page built again");
        }

        /// <summary>A player's OFF from an earlier run is shown OFF; a crash_prefs.json that does not read counts as OFF
        /// (DiagPrefs: nothing goes on a doubt), and ON writes a fresh one.</summary>
        [Test]
        public void TheSavedChoiceIsShownAndAFileThatDoesNotReadIsOff()
        {
            files.WriteText(DiagPrefs.PATH, "{\"on\":false}");
            AssertShows(OpenOnline(), false, "a player's OFF");
            files.WriteText(DiagPrefs.PATH, "{\"on\":");
            var p = OpenOnline();
            AssertShows(p, false, "a file that does not read");
            Seg(Switch(p), 1).EmitPressed();
            Assert.That(SavedOn(), Is.EqualTo(true), "a fresh file");
            Assert.That(DiagPrefs.Load(files).Unreadable, Is.False);
        }

        /// <summary>Where the crash log runs (ICrashReports registered, as App's CrashLog does at the start), the row is
        /// its switch: it shows its On and the taps go to its SetOn (the files are the crash log's to write).</summary>
        [Test]
        public void WhereTheCrashLogRunsTheRowIsItsSwitch()
        {
            var crash = new FakeCrashReports { On = false };
            Services.Register<ICrashReports>(crash);
            var p = OpenOnline();
            AssertShows(p, false, "the crash log's OFF");
            Seg(Switch(p), 1).EmitPressed();
            Assert.That(crash.Calls, Is.EqualTo(new[] { "on" }));
            Assert.That(crash.On, Is.True);
            Assert.That(files.Exists(DiagPrefs.PATH), Is.False, "the crash log writes its own file");
            p.ShowTab(4);
            AssertShows(p, true, "the crash log's ON");
            Seg(Switch(p), 0).EmitPressed();
            Assert.That(crash.Calls, Is.EqualTo(new[] { "on", "off" }));
        }

        /// <summary>ONLINE's RESET puts TAB_KEYS[4] back and leaves CRASH REPORTS as it is (not one of them); the settings
        /// file written after it has no crash key.</summary>
        [Test]
        public void OnlineResetLeavesTheCrashReportsSwitch()
        {
            var p = OpenOnline();
            Seg(Switch(p), 0).EmitPressed();
            game.Settings["chat"] = false;
            p.AskReset();
            ((UiButton)p.Question.Q("ConfirmOk")).EmitPressed();
            Assert.That(game.Settings["chat"], Is.EqualTo(true), "RESET put ONLINE's settings back");
            Assert.That(SavedOn(), Is.EqualTo(false), "the crash reports stay off");
            AssertShows(p, false, "the page built again");
            Assert.That(SettingsPanel.TAB_KEYS[4], Has.No.Member("crash_reports"));
            p.Process(SettingsPanel.SAVE_DELAY_S + 0.01);
            string saved = files.ReadText(GameState.SETTINGS_PATH);
            Assert.That(saved, Is.Not.Null, "the settings were written");
            Assert.That(saved, Does.Not.Contain("crash"), "no crash key in settings.json");
        }

        /// <summary>DELETE MY DATA: ForgetEverything has the crash log forget its lines and queued reports, and EraseAll,
        /// once the files went, has it write a player's OFF and its marker again (ICrashReports.AfterDeleteMyData), in
        /// that order and once each.</summary>
        [Test]
        public void DeleteMyDataForgetsTheCrashLogThenLetsItWriteAgain()
        {
            var crash = new FakeCrashReports();
            Services.Register<ICrashReports>(crash);
            SettingsAccount.ForgetEverything();
            Assert.That(crash.Calls, Is.EqualTo(new[] { "forget" }));
            SettingsAccount.EraseAll(files);
            Assert.That(crash.Calls, Is.EqualTo(new[] { "forget", "after delete" }));
        }
    }
}
