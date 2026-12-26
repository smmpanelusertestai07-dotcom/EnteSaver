using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// STEP 2, settings_panel.gd part 3 of 3, its last part (pin 19eeff1; main has these files as the pin): the ACCOUNT
    /// page (settings_account.gd), the cache row (settings_panel.gd cache_row, _ask_clear_cache; cache_cleaner.gd) and
    /// DELETE MY DATA, typed from the .gd (the pin's golden has no ACCOUNT tree), with run_tests.gd's cases
    /// (_test_settings_panel's ACCOUNT part, _test_delete_my_data, _test_clear_cache), login_check.gd
    /// _check_delete_my_data's half in the panel and restore_unit.gd's done_text checks. The port's own: the erase in
    /// the order of the data lane's carry-over steps, a notice that never says a file is deleted that is still there,
    /// CANCEL leaving every file and setting as it was, a first run after the erase. The erase on the game's own
    /// FileStore, with every path the game writes and the Godot snapshot, is Tests/App/DeleteMyDataTests (PlayMode).
    /// </summary>
    public sealed class SettingsAccountTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeFiles files;
        FakePlatform platform;
        FakeSceneFlow flow;
        GameState game;
        string disk;                        // a test's folder on the disk (DiskFiles), or null
        GameObject host;                    // the lobby's scene object with its document (OpenAccount), or null

        /// <summary>A player ID as Godot's tests make one: the first 32 hex digits of a text's SHA-256.</summary>
        static string Id(string seed)
        {
            using (var sha = SHA256.Create())
            {
                var hex = new StringBuilder();
                foreach (byte b in sha.ComputeHash(Encoding.UTF8.GetBytes(seed)))
                    hex.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return hex.ToString().Substring(0, 32);
            }
        }

        static readonly string ME = Id("me-key");
        static readonly string FRIEND = Id("friend-f");

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            files = new FakeFiles();
            platform = new FakePlatform();
            flow = new FakeSceneFlow();
            game = NewGame(files);
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            profile["guest_ok"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<IPlatform>(platform);
            Services.Register<IFileStore>(files);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            NetChat.Link = new ChatLink();
            NetChat.ResetForTest();
            SettingsAccount.ResetForTests();
        }

        [TearDown]
        public void DropTheServices()
        {
            SettingsAccount.ResetForTests();
            if (host != null)
                UnityEngine.Object.DestroyImmediate(host);
            host = null;
            NetChat.ResetForTest();
            NetChat.Link = null;
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            if (disk != null && Directory.Exists(disk))
                Directory.Delete(disk, true);
            disk = null;
        }

        /// <summary>A GameState over `store` with make_ui.gd's settings (Game.DEFAULT_SETTINGS with FIXED_SETTINGS over
        /// them), its read-only marks of a first run let go.</summary>
        GameState NewGame(IFileStore store)
        {
            var g = new GameState(store, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            g.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) g.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) g.Settings[pair.Key] = pair.Value;
            return g;
        }

        /// <summary>The panel as the lobby opens it (on the lobby's screen, a root on the app's panel in the document of
        /// the lobby's scene object, `host`: UiRoot.Create, as a scene's entry makes it), on ACCOUNT.</summary>
        SettingsPanel OpenAccount(bool inMatch = false)
        {
            host = new GameObject("Lobby");
            var root = new VisualElement { name = "Lobby" };
            UiRoot.Create(host.transform, fonts).rootVisualElement.Add(root);
            var p = new SettingsPanel();
            p.Ready(VIEW, inMatch);
            root.Add(p);
            p.ShowTab(5);
            return p;
        }

        /// <summary>The ACCOUNT row new in Unity (no Godot source: OWNER CHANGE 23 Dec), marked MyReports.NEW_IN_UNITY (SUPPORT:
        /// InboxButtonTests), taken out of the page so that the rest can be held to Godot's.</summary>
        static void LeaveOutNewInUnity(SettingsPanel p)
        {
            for (int i = p.Body.childCount - 1; i >= 0; i--)
                if (UiLayout.HasMeta(p.Body[i], MyReports.NEW_IN_UNITY))
                    p.Body.RemoveAt(i);
            p.Body.Sort();
        }

        /// <summary>The lobby's scene goes (a match was found: the scene changes), its document and the panel on it with it.</summary>
        void LobbySceneGoes()
        {
            UnityEngine.Object.DestroyImmediate(host);
            host = null;
        }

        static UiButton Button(VisualElement under, string name) => (UiButton)under.Q(name);

        /// <summary>The texts of the labels under `e`, in tree order.</summary>
        static List<string> Texts(VisualElement e)
        {
            var texts = new List<string>();
            e.Query<Label>().ForEach(l => texts.Add(l.text));
            return texts;
        }

        /// <summary>The Cloud the app made (RegisterNet's), with no network, its player ID `myId`.</summary>
        Cloud RegisterCloud(string myId, FakeRestore restore = null)
        {
            var c = new Cloud(null, clock, files, game, null, log) { MyId = myId, Restore = restore };
            Services.Register<Cloud>(c);
            return c;
        }

        /// <summary>A store's files and their bytes, as text (to see that nothing changed).</summary>
        static SortedDictionary<string, string> Snapshot(FakeFiles store)
        {
            var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in store.Files)
                all[pair.Key] = Convert.ToBase64String(pair.Value);
            return all;
        }

        /// <summary>A phone's files folder as the game leaves it (user paths: the memory store has no folders of its
        /// own, so each cache folder holds its files directly): the saves with their .bak, .tmp, FileStore's write in
        /// progress and a quarantine copy, the chats, the identity keys, the session file, the server's and the
        /// restore's files, the engine's logs and caches, and a file the game does not write.</summary>
        static readonly string[] PHONE =
        {
            "user://settings.json", "user://settings.json.bak", "user://settings.json.tmp", "user://settings.json.unity.tmp",
            "user://settings.json.unreadable-1700000000000", "user://profile.json", "user://profile.json.bak", "user://hud_layout.json",
            "user://chat.json", "user://chat.json.bak", "user://net_identity.key", "user://net_identity_host.key", "user://match_resume.bin",
            "user://server_last_order.json", "user://server_bonus.json", "user://server_recovery.json", "user://restore_state.json",
            "user://restore_forget.owed", "user://logs/godot.log", "user://logs/godot2026-11-01T10.00.00.log",
            "user://shader_cache/s.cache", "user://vulkan/pipelines.cache", "user://notes.txt",
        };

        /// <summary>What DELETE MY DATA keeps of PHONE: the forgets the game's server still owes (DeviceRestore sends
        /// them later), a file the game does not write.</summary>
        static readonly string[] KEPT = { "user://notes.txt", "user://restore_forget.owed" };

        void FillPhone()
        {
            foreach (string path in PHONE)
                files.WriteText(path, path.EndsWith(".json", StringComparison.Ordinal) ? "{\"a\": 1}" : "x");
        }

        /// <summary>A folder of the disk as user:// (the game's FileStore's paths, none of its rules): CacheCleaner reads
        /// the sub-folders, the sizes and the times from it.</summary>
        DiskFiles NewDisk()
        {
            disk = Path.Combine(Path.GetTempPath(), "wolfarena-ui-account-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(disk);
            return new DiskFiles(disk);
        }

        static void Put(DiskFiles store, string rel, string text)
        {
            string path = Path.Combine(store.Dir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        // ------------------------------------------------------------------ the constants and the texts

        [Test]
        public void TheConstantsAreGodotsAndTheTextsSayWhatGoesAndWhatStays()
        {
            Assert.That(SettingsAccount.RELAY_WAIT_S, Is.EqualTo(6.0));
            Assert.That(SettingsAccount.FLUSH_S, Is.EqualTo(1.2));
            Assert.That(SettingsAccount.SAVE_EXTENSIONS, Is.EqualTo(new[] { "json", "key", "bak", "tmp", "bin" }));
            // (not Godot's words, "Delete everything ...": the game's server keeps the account with its coins and payments, the
            // match results, bans and reports)
            Assert.That(SettingsAccount.DELETE_TEXT, Is.EqualTo("DELETED ON THIS PHONE: your profile, player ID and its key, level, "
                + "history, friends, blocked players, chats, settings and button layout.\nDELETED ON OUR SERVERS: your player card, "
                + "waiting friend requests and messages, and the copy that can bring your progress back after a reinstall.\nSTAYS ON "
                + "OUR SERVERS: your account with its coins, diamonds and payments, match results, bans and reports, for payments and "
                + "fair play.\nIN A CUP: you leave it before its start and your entry comes back; in one that runs your matches are lost.\n"
                + "Your account too? Withdraw your diamonds and ask in SUPPORT first."));
            Assert.That(SettingsAccount.SURE_TEXT, Is.EqualTo("%s and all your progress will be gone for good: this cannot be undone. "
                + "The game then starts again at the guest login."));
            Assert.That(CacheCleaner.CACHE_DIRS, Is.EqualTo(new[] { "shader_cache", "vulkan" }));
            Assert.That(CacheCleaner.LOG_DIR, Is.EqualTo("logs"));
            Assert.That(CacheCleaner.CURRENT_LOG, Is.EqualTo("godot.log"));
            const string later = " The game's server did not confirm that it deleted the copy that can bring your progress back "
                + "after a reinstall: the game asks again the next time it is online, and never takes that copy back on this phone.";
            const string unreached = "The server for friends and chat could not be reached. If this phone was ever online, that server "
                + "deletes your old player card and messages by itself once they are 7 days old (your card is renewed only while you are online).";
            Assert.That(Cloud.RELAY_KEEP_DAYS, Is.EqualTo(7));
            Assert.That(SettingsAccount.DoneText(true), Is.EqualTo("Your data on this phone is deleted, and the server for friends and "
                + "chat was asked to delete your player card, friend requests and messages."));
            Assert.That(SettingsAccount.DoneText(false), Is.EqualTo("Your data on this phone is deleted. " + unreached));
            Assert.That(SettingsAccount.DoneText(true, false), Is.EqualTo(SettingsAccount.DoneText(true) + later));
            Assert.That(SettingsAccount.DoneText(false, false), Is.EqualTo(SettingsAccount.DoneText(false) + later));
            // restore_unit.gd's checks
            Assert.That(SettingsAccount.DoneText(true, false), Does.Contain("did not confirm that it deleted the copy that can bring your progress back"));
            Assert.That(SettingsAccount.DoneText(true, false), Does.Contain("never takes that copy back on this phone"));
            Assert.That(SettingsAccount.DoneText(true, true), Does.Not.Contain("copy"));
            Assert.That(SettingsAccount.DELETE_TEXT, Does.Contain("bring your progress back"));
            // The port's own: a file the erase deletes is still there, so the notice does not say everything is deleted.
            Assert.That(SettingsAccount.LEFT_TEXT, Is.EqualTo("The game could not delete everything it kept on this phone: some of its "
                + "files are still there (clearing the app's storage in the phone's settings deletes them)."));
            Assert.That(SettingsAccount.DoneText(true, true, false), Is.EqualTo(SettingsAccount.LEFT_TEXT
                + " The server for friends and chat was asked to delete your player card, friend requests and messages."));
            Assert.That(SettingsAccount.DoneText(false, false, false), Is.EqualTo(SettingsAccount.LEFT_TEXT + " " + unreached + later));
            Assert.That(SettingsAccount.DoneText(true, true, true), Is.EqualTo(SettingsAccount.DoneText(true)));
            foreach (bool told in new[] { true, false })
                foreach (bool copy in new[] { true, false })
                    Assert.That(SettingsAccount.DoneText(told, copy, false), Does.Not.Contain("is deleted"));
            // cache_cleaner.gd size_text
            Assert.That(CacheCleaner.SizeText(0), Is.EqualTo("0 B"));
            Assert.That(CacheCleaner.SizeText(1023), Is.EqualTo("1023 B"));
            Assert.That(CacheCleaner.SizeText(1024), Is.EqualTo("1 KB"));
            Assert.That(CacheCleaner.SizeText(1536), Is.EqualTo("2 KB"));
            Assert.That(CacheCleaner.SizeText(13 * 1048576), Is.EqualTo("13.0 MB"));
            Assert.That(CacheCleaner.SizeText(1048576 + 104858), Is.EqualTo("1.1 MB"));
        }

        // ------------------------------------------------------------------ the page

        [Test]
        public void AccountShowsThePlayerIdTheCacheAndTheLinksInTheHintsPlace()
        {
            RegisterCloud(ME);
            var p = OpenAccount();
            Assert.That(UiLayout.IsVisible(p.ResetButton), Is.False, "ACCOUNT: no setting, no RESET");
            Assert.That(UiLayout.IsVisible(p.Hint), Is.False, "the links in the hint's place");
            LeaveOutNewInUnity(p);
            Assert.That(p.Body.childCount, Is.EqualTo(5), "ACCOUNT, Player ID, a spacer, TOOLS, Cache");
            Assert.That(((Label)p.Body[0][1]).text, Is.EqualTo("ACCOUNT"));
            Assert.That(((Label)p.Body[3][1]).text, Is.EqualTo("TOOLS"));
            Assert.That(p.Body[2].style.minHeight.value.value, Is.EqualTo(4f), "UI.spacer(4)");
            // the player ID: the short code friends add you by, and COPY for the whole ID
            var value = p.Q<Label>("PlayerIdValue");
            Assert.That(value.text, Is.EqualTo(Cloud.FriendCode(ME)));
            Assert.That(value.text, Is.EqualTo(ME.Substring(0, 8).ToUpperInvariant()));
            Assert.That(value.style.fontSize.value.value, Is.EqualTo(26f));
            Assert.That(value.style.unityFontDefinition.value.fontAsset, Is.SameAs(UiKit.Fonts.FontAsset("number")));
            UiKitTests.AssertColor(value.style.color.value, UiKit.TEXT, "the ID");
            Assert.That(value.style.unityTextAlign.value, Is.EqualTo(TextAnchor.MiddleLeft), "vertical_alignment CENTER");
            var box = (UiBox)value.parent;
            Assert.That(box.Separation, Is.EqualTo(14));
            Assert.That(box.Alignment, Is.EqualTo(UiBox.AlignmentMode.End));
            var copy = Button(p, "CopyId");
            Assert.That(box.IndexOf(copy), Is.EqualTo(1));
            Assert.That(copy.text, Is.EqualTo("COPY"));
            Assert.That(copy.Disabled, Is.False);
            Assert.That(copy.CustomMinimumSize, Is.EqualTo(new Vector2(130f, UiKit.TOUCH_MIN)));
            var plate = p.Body[1];
            Assert.That(Texts(plate[0][0]), Is.EqualTo(new[] { "Player ID", "A guest profile: your progress is kept only on this phone. Friends add you by this ID" }));
            copy.EmitPressed();
            Assert.That(platform.Clipboard, Is.EqualTo(ME), "the whole ID to the clipboard");
            Assert.That(copy.text, Is.EqualTo("COPIED"));
            // TOOLS: the cache
            var clear = Button(p, "ClearCache");
            Assert.That(clear.text, Is.EqualTo("CLEAR"));
            Assert.That(clear.CustomMinimumSize, Is.EqualTo(new Vector2(170f, 52f)));
            Assert.That(Texts(p.Body[4][0][0]), Is.EqualTo(new[] { "Cache", "Shader cache, old logs, leftover temporary files: 0 B" }));
            Assert.That(p.CacheNote, Is.SameAs(p.Body[4][0][0][1]));
            // the links along the bottom
            var links = p.Q<UiBox>("AccountLinks");
            Assert.That(links.parent, Is.SameAs(p), "set_footer: on the panel, along its bottom");
            Assert.That(links.Separation, Is.EqualTo(30));
            Assert.That(links.childCount, Is.EqualTo(4), "DELETE MY DATA, a gap, the Terms of Use, the Privacy Policy");
            Assert.That(links[0].name, Is.EqualTo("DeleteData"));
            Assert.That(UiLayout.IsVisible(links[1]) && !(links[1] is UiButton), Is.True, "the gap");
            Assert.That(links[1].pickingMode, Is.EqualTo(PickingMode.Ignore), "the gap lets touches through");
            Assert.That(links[2].name, Is.EqualTo("TermsLink"));
            Assert.That(links[3].name, Is.EqualTo("PrivacyLink"));
            string[] captions = { "Delete my data", null, "Terms of Use", "Privacy Policy" };
            for (int i = 0; i < 4; i++)
            {
                if (captions[i] == null)
                    continue;
                var b = (UiButton)links[i];
                Assert.That(b.text, Is.EqualTo(captions[i]));
                Assert.That(b.CustomMinimumSize.y, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), "the link " + b.name + " is a full touch target");
                Assert.That(b.FontKind, Is.EqualTo("semi"));
                Assert.That(b.style.fontSize.value.value, Is.EqualTo(18f));
                Assert.That(b.focusable, Is.False);
                foreach (var st in new[] { "font_color", "font_hover_color", "font_focus_color" })
                    UiKitTests.AssertColor(b.GetThemeColor(st), UiColor.WithAlpha(UiKit.TEXT, 0.88f), b.name + " " + st);
                foreach (var st in new[] { "font_pressed_color", "font_hover_pressed_color" })
                    UiKitTests.AssertColor(b.GetThemeColor(st), UiKit.ACCENT, b.name + " " + st);
                foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                {
                    var pad = b.GetThemeStylebox(st) as StyleBoxEmpty;
                    Assert.That(pad, Is.Not.Null, b.name + " " + st);
                    Assert.That(pad.ContentMarginLeft, Is.EqualTo(6f));
                    Assert.That(pad.ContentMarginRight, Is.EqualTo(6f));
                }
            }
            // another page takes the links away and brings the hint back
            p.ShowTab(4);
            Assert.That(p.Q("AccountLinks"), Is.Null);
            Assert.That(UiLayout.IsVisible(p.Hint), Is.True);
            Assert.That(p.CacheNote, Is.Null);
        }

        [Test]
        public void WithoutAPlayerIdThereIsNothingToCopy()
        {
            var p = OpenAccount();
            var value = p.Q<Label>("PlayerIdValue");
            Assert.That(value.text, Is.EqualTo("--------"));
            UiKitTests.AssertColor(value.style.color.value, UiKit.TEXT_DIM, "no ID yet");
            Assert.That(Button(p, "CopyId").Disabled, Is.True);
            // a Cloud whose key is not made yet has no ID either; a restore that is on keeps the profile on a reinstall
            RegisterCloud("", new FakeRestore { On = true });
            p.ShowTab(5);
            Assert.That(p.Q<Label>("PlayerIdValue").text, Is.EqualTo("--------"));
            Assert.That(Button(p, "CopyId").Disabled, Is.True);
            Assert.That(Texts(p.Body[1][0][0])[1], Is.EqualTo("A guest profile kept on this phone: a reinstall on it brings your progress "
                + "back, under a new ID. Friends add you by this ID"));
        }

        [Test]
        public void TheLinksOpenTheDocumentsOverThePanel()
        {
            var p = OpenAccount();
            var lobby = p.hierarchy.parent;
            Button(p, "PrivacyLink").EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new[] { ("ui_click", -4.0) }));
            Assert.That(p.Sheet, Is.Not.Null);
            Assert.That(p.Sheet.Q("DocScroll"), Is.Not.Null);
            Assert.That(p.Sheet.Q("SheetOk"), Is.Not.Null);
            Assert.That(Texts(p.Sheet), Does.Contain("PRIVACY POLICY"));
            p.GoBack();
            Assert.That(p.Sheet, Is.Null, "back closes the page, not the settings");
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby));
            Button(p, "TermsLink").EmitPressed();
            Assert.That(Texts(p.Sheet), Does.Contain("TERMS OF USE"));
            Button(p.Sheet, "SheetOk").EmitPressed();
            Assert.That(p.Sheet, Is.Null, "the Terms of Use open too; OK closes them");
        }

        [Test]
        public void InAMatchDeleteMyDataWaitsForTheLobby()
        {
            var p = OpenAccount(inMatch: true);
            Assert.That(p.Q("Menu_ACCOUNT"), Is.Null, "the column leaves ACCOUNT out (LOBBY_ONLY)");
            Assert.That(p.Q("DeleteData"), Is.Null);
            var note = p.Q<Label>("DeleteNote");
            Assert.That(note.text, Is.EqualTo("DELETE MY DATA: IN THE LOBBY"));
            Assert.That(note.style.fontSize.value.value, Is.EqualTo(16f));
            UiKitTests.AssertColor(note.style.color.value, UiKit.TEXT_DIM, "the note");
            Assert.That(note.style.unityFontDefinition.value.fontAsset, Is.SameAs(UiKit.Fonts.FontAsset("bold")));
            Assert.That(p.Q<UiBox>("AccountLinks")[0], Is.SameAs(note));
            Assert.That(p.Q("PrivacyLink"), Is.Not.Null, "the documents still open");
            Assert.That(p.Q("TermsLink"), Is.Not.Null);
        }

        // ------------------------------------------------------------------ CLEAR CACHE

        /// <summary>The files of run_tests.gd _test_clear_cache: what CLEAR CACHE deletes (the caches, an old log, a
        /// save's .tmp, the .bak of a save that reads whole and is as new) and what it keeps.</summary>
        static void PutCacheCheck(DiskFiles store, string root)
        {
            var sizes = new Dictionary<string, int>
            {
                { "shader_cache/a1/b2/shader.cache", 300 }, { "vulkan/pipelines.cache", 200 }, { "logs/godot2026-11-01T10.00.00.log", 50 },
                { "logs/godot.log", 40 }, { "settings.json", -1 }, { "settings.json.bak", -1 }, { "profile.json.tmp", 70 },
                { "hud_layout.json", 10 }, { "hud_layout.json.bak", -1 }, { "net_identity.key", 30 }, { "notes.txt", 5 },
            };
            var when = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
            foreach (var pair in sizes)
            {
                string rel = root + pair.Key;
                Put(store, rel, pair.Key.EndsWith(".json.bak", StringComparison.Ordinal) || pair.Key == "settings.json"
                    ? "{\"a\": 1}" : new string('x', pair.Value));        // hud_layout.json: not whole JSON
                File.SetLastWriteTimeUtc(Path.Combine(store.Dir, rel), when);
            }
        }

        static readonly string[] CACHE_GONE = { "shader_cache/a1/b2/shader.cache", "vulkan/pipelines.cache", "logs/godot2026-11-01T10.00.00.log",
            "profile.json.tmp", "settings.json.bak" };
        static readonly string[] CACHE_KEPT = { "logs/godot.log", "settings.json", "hud_layout.json", "hud_layout.json.bak", "net_identity.key", "notes.txt" };

        [Test]
        public void ClearCacheFreesTheCachesOldLogsAndLeftoversOnly()
        {
            // run_tests.gd _test_clear_cache, on a folder of the disk under user://cache_check
            var store = NewDisk();
            PutCacheCheck(store, "cache_check/");
            var found = CacheCleaner.Scan(store, "user://cache_check");
            const long want = 300 + 200 + 50 + 70 + 8;          // settings.json.bak: its 8 bytes
            Assert.That(found.bytes, Is.EqualTo(want));
            Assert.That(found.files, Is.EqualTo(new[]
            {
                "user://cache_check/shader_cache/a1/b2/shader.cache", "user://cache_check/vulkan/pipelines.cache",
                "user://cache_check/logs/godot2026-11-01T10.00.00.log", "user://cache_check/settings.json.bak",
                "user://cache_check/profile.json.tmp",
            }), "Godot's order: the cache folders, the old logs, then each save's .tmp and .bak");
            Assert.That(CacheCleaner.Clear(store, "user://cache_check"), Is.EqualTo(want));
            foreach (string rel in CACHE_GONE)
                Assert.That(File.Exists(Path.Combine(store.Dir, "cache_check", rel)), Is.False, rel + " goes");
            foreach (string rel in CACHE_KEPT)
                Assert.That(File.Exists(Path.Combine(store.Dir, "cache_check", rel)), Is.True, rel + " stays");
            Assert.That(Directory.Exists(Path.Combine(store.Dir, "cache_check", "shader_cache", "a1", "b2")), Is.True, "folders stay");
            Assert.That(CacheCleaner.Clear(store, "user://cache_check"), Is.EqualTo(0), "a second clear frees nothing");
            // a .bak newer than its save is still needed; one whose save does not read whole too
            Put(store, "cache_check/settings.json.bak", "{\"a\": 1}");
            File.SetLastWriteTimeUtc(Path.Combine(store.Dir, "cache_check", "settings.json.bak"), new DateTime(2026, 11, 1, 10, 0, 1, DateTimeKind.Utc));
            Assert.That(CacheCleaner.Scan(store, "user://cache_check").files, Is.Empty);
            Assert.That(CacheCleaner.Scan(null).bytes, Is.EqualTo(0), "no store: nothing");
        }

        [Test]
        public void ClearCacheAsksFirstThenSaysWhatItFreed()
        {
            var store = NewDisk();
            Services.Register<IFileStore>(store);
            PutCacheCheck(store, "");
            var p = OpenAccount();
            Assert.That(p.CacheNote.text, Is.EqualTo("Shader cache, old logs, leftover temporary files: 628 B"));
            Button(p, "ClearCache").EmitPressed();
            Assert.That(p.Question, Is.Not.Null, "CLEAR CACHE asks first");
            Assert.That(Texts(p.Question), Is.EqualTo(new[] { "CLEAR CACHE", "Delete 628 B: the shader cache (rebuilt as you play, the next match "
                + "may stutter for a moment), old logs and leftover temporary files? Your profile, settings, player ID and HUD layout stay." }));
            Assert.That(Button(p.Question, "ConfirmOk").text, Is.EqualTo("CLEAR"));
            Assert.That(File.Exists(Path.Combine(store.Dir, "shader_cache", "a1", "b2", "shader.cache")), Is.True, "nothing goes before the OK");
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(p.Question, Is.Null);
            foreach (string rel in CACHE_GONE)
                Assert.That(File.Exists(Path.Combine(store.Dir, rel)), Is.False, rel + " goes");
            foreach (string rel in CACHE_KEPT)
                Assert.That(File.Exists(Path.Combine(store.Dir, rel)), Is.True, rel + " stays");
            Assert.That(p.CacheNote.text, Is.EqualTo("Freed 628 B"));
            Button(p, "ClearCache").EmitPressed();
            Assert.That(p.Question, Is.Null, "nothing to clear: no question");
            Assert.That(p.CacheNote.text, Is.EqualTo("Nothing to clear"));
            // CANCEL deletes nothing
            Put(store, "logs/godot_old.log", "old");
            p.ShowTab(5);
            Button(p, "ClearCache").EmitPressed();
            Button(p.Question, "ConfirmCancel").EmitPressed();
            Assert.That(File.Exists(Path.Combine(store.Dir, "logs", "godot_old.log")), Is.True);
            Assert.That(p.CacheNote.text, Is.EqualTo("Shader cache, old logs, leftover temporary files: 3 B"));
        }

        // ------------------------------------------------------------------ DELETE MY DATA

        [Test]
        public void EraseFilesDeletesTheSavesKeysAndCachesNothingElse()
        {
            // run_tests.gd _test_delete_my_data, its files' case (on a folder of the disk under user://erase_check)
            var store = NewDisk();
            string[] list =
            {
                "profile.json", "profile.json.bak", "settings.json", "settings.json.tmp", "hud_layout.json", "chat.json",
                "net_identity.key", "net_identity_host.key", "notes.txt", "restore_state.json", "restore_forget.owed",
                "shader_cache/a1/s.cache", "logs/godot.log", "logs/godot2026-11-01T10.00.00.log", "keep/inner.json",
            };
            foreach (string rel in list)
                Put(store, "erase_check/" + rel, "{\"a\": 1}");
            int n = SettingsAccount.EraseFiles(store, "user://erase_check");
            var left = new List<string>();
            foreach (string rel in list)
                if (File.Exists(Path.Combine(store.Dir, "erase_check", rel)))
                    left.Add(rel);
            Assert.That(n, Is.EqualTo(11));
            Assert.That(left, Is.EqualTo(new[] { "notes.txt", "restore_forget.owed", "logs/godot.log", "keep/inner.json" }),
                "the saves, backups, leftovers, keys and caches go, nothing else; a forget the game's server still owes stays");
            Assert.That(SettingsAccount.Left(store, "user://erase_check"), Is.EqualTo(new[] { "user://erase_check/logs/godot.log" }),
                "nothing it deletes is left; the Godot game's last log goes with EraseAll");
            Assert.That(SettingsAccount.EraseFiles(null), Is.EqualTo(0));
        }

        [Test]
        public void DeleteMyDataDeletesTheKeyStoresKeysWithTheirNote()
        {
            // the usec lane: an account whose key is in the phone's key store has a note among the saves
            // (IdentityKeys.NotePath); EraseAll deletes the note with the saves, then the key it named and every other of
            // the game's keys there; with no note and the switch off the store is not asked
            string mine = IdentityKeys.ALIAS_PREFIX + "0011223344556677", left = IdentityKeys.ALIAS_PREFIX + "8899aabbccddeeff";
            var keys = new AliasesOnly(mine, left, "not_the_games");
            Services.Register<IIdentityKeystore>(keys);
            IdentityKeys.KeystoreAsked = false;
            SettingsAccount.EraseAll(files);
            Assert.That(keys.Calls, Is.Empty, "no note, the switch off: the store is not asked");
            Assert.That(keys.Held, Is.EqualTo(new[] { mine, left, "not_the_games" }));

            string note = IdentityKeys.NotePath();
            Assert.That(files.WriteText(note, "{\"v\": 1, \"alias\": \"" + mine + "\"}"), Is.True);
            SettingsAccount.EraseAll(files);
            Assert.That(files.Exists(note), Is.False, "the note goes with the saves");
            Assert.That(keys.Held, Is.EqualTo(new[] { "not_the_games" }), "its key and the game's other key go, no other");
            Assert.That(keys.Calls, Does.Contain("delete " + mine).And.Contain("delete " + left));
        }

        [Test]
        public void DeleteMyDataAsksTwiceAndCancelLeavesEverythingAsItWas()
        {
            FillPhone();
            var restore = new FakeRestore { On = true };
            var cloud = RegisterCloud(ME, restore);
            game.Settings["vibrate_damage"] = true;
            var p = OpenAccount();
            var before = Snapshot(files);
            string settings = GodotJson.Stringify(game.Settings);
            string profile = GodotJson.Stringify(game.Profile);
            Button(p, "DeleteData").EmitPressed();
            Assert.That(audio.Played, Is.EqualTo(new[] { ("ui_click", -4.0) }));
            Assert.That(Texts(p.Question), Is.EqualTo(new[] { "DELETE MY DATA", SettingsAccount.DELETE_TEXT }), "DELETE MY DATA asks first");
            Assert.That(Button(p.Question, "ConfirmOk").text, Is.EqualTo("DELETE"));
            Button(p.Question, "ConfirmCancel").EmitPressed();
            Assert.That(p.Question, Is.Null);
            for (int round = 0; round < 2; round++)
            {
                Button(p, "DeleteData").EmitPressed();
                Button(p.Question, "ConfirmOk").EmitPressed();
                Assert.That(p.Question, Is.Not.Null, "and asks a second time");
                Assert.That(Texts(p.Question), Is.EqualTo(new[] { "ARE YOU SURE?", "Your player ID " + Cloud.FriendCode(ME)
                    + " and all your progress will be gone for good: this cannot be undone. The game then starts again at the guest login." }),
                    "the second question names the player ID");
                Assert.That(Button(p.Question, "ConfirmOk").text, Is.EqualTo("DELETE FOREVER"));
                if (round == 0)
                    Button(p.Question, "ConfirmCancel").EmitPressed();
                else
                    p.GoBack();                      // back answers the question as CANCEL does
                Assert.That(p.Question, Is.Null);
                Assert.That(p.Q("Erasing"), Is.Null, "CANCEL the second time deletes nothing");
                Assert.That(p.Busy, Is.False);
                Assert.That(SettingsAccount.Deleting, Is.False, "no run");
                SettingsAccount.Step(SettingsAccount.RELAY_WAIT_S + SettingsAccount.FLUSH_S);
                Assert.That(Snapshot(files), Is.EqualTo(before), "every file as it was");
                Assert.That(GodotJson.Stringify(game.Settings), Is.EqualTo(settings), "the settings as they were");
                Assert.That(GodotJson.Stringify(game.Profile), Is.EqualTo(profile), "the profile as it was");
                Assert.That(cloud.MyId, Is.EqualTo(ME), "the player ID as it was");
                Assert.That(restore.Calls, Is.Empty, "the restore not stopped, nothing asked of the server");
                Assert.That(flow.Calls, Is.Empty);
            }
            Assert.That(p.hierarchy.parent, Is.Not.Null, "the settings stay open");
        }

        [Test]
        public void WithoutAPlayerIdTheSecondQuestionNamesTheProfile()
        {
            var p = OpenAccount();
            Button(p, "DeleteData").EmitPressed();
            Button(p.Question, "ConfirmOk").EmitPressed();
            Assert.That(Texts(p.Question)[1], Is.EqualTo("Your profile and all your progress will be gone for good: this cannot be undone. "
                + "The game then starts again at the guest login."));
        }

        // ------------------------------------------------------------------ DELETE MY DATA and the money

        /// <summary>The open question's buttons by name, in their order.</summary>
        static List<string> ButtonNames(SettingsPanel p)
        {
            var names = new List<string>();
            VisualElement ok = p.Question?.Q("ConfirmOk");
            if (ok != null)
            {
                foreach (VisualElement b in ok.parent.Children())
                    names.Add(b.name);
            }
            return names;
        }

        [Test]
        public void DeleteMyDataSaysWhereTheCoinsAndDiamondsGo()
        {
            // run_tests.gd _test_delete_money's flow (the Godot game's change of 15 Dec 2026): with coins or diamonds on
            // the game's server the first question says that they stay there and that only the recovery code brings them
            // back; while the code is kept on this phone SAVE RECOVERY CODE comes before DELETE (its I SAVED IT asks again,
            // the code stays kept). Here no server said the wallets, so they are not known: the word in general (the
            // numbers, WITHDRAW, no account, coins moved: Tests/Server/DeleteMoneyNoteTests).
            const string CODE = "ABCD-EFGH-JKLM";
            RegisterCloud(ME);
            var server = new ServerApi(null, clock, files, game, log);
            server.SetCfg(ServerApi.DefaultCfg());           // (its settings came: the money parts show)
            Services.Register(server);
            Assert.That(server.KeepRecovery(CODE, ME, server.RecoveryPath), Is.True);
            var p = OpenAccount();
            Button(p, "DeleteData").EmitPressed();
            VisualElement q = p.Question;
            var note = q.Q<Label>("DeleteMoney");
            Assert.That(note, Is.Not.Null);
            Assert.That(note.text, Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_SAVE));
            Assert.That(Texts(q), Is.EqualTo(new[] { "DELETE MY DATA", SettingsAccount.DELETE_TEXT, note.text }));
            VisualElement row = q.Q("ConfirmOk").parent;
            Assert.That(note.parent, Is.SameAs(row.parent));
            Assert.That(note.parent.IndexOf(note), Is.EqualTo(row.parent.IndexOf(row) - 1), "the word on the money sits right above the buttons");
            Assert.That(ButtonNames(p), Is.EqualTo(new[] { "ConfirmCancel", "SaveRecovery", "ConfirmOk" }), "SAVE RECOVERY CODE comes before DELETE");
            Assert.That(Button(q, "ConfirmOk").text, Is.EqualTo("DELETE"));

            Button(q, "SaveRecovery").EmitPressed();
            VisualElement shown = p.Question;
            Assert.That(shown, Is.Not.Null.And.Not.SameAs(q));
            Assert.That(Texts(shown), Is.EqualTo(new[] { "RECOVERY CODE", DeleteMoneyNote.CODE_TEXT, CODE }), "the code kept on this phone, to write down");
            Assert.That(shown.Q<Label>("DeleteRecoveryCode").text, Is.EqualTo(CODE));
            Assert.That(Button(shown, "ConfirmOk").text, Is.EqualTo("I SAVED IT"));
            Button(shown, "ConfirmOk").EmitPressed();
            VisualElement again = p.Question;
            Assert.That(again, Is.Not.Null.And.Not.SameAs(shown));
            Assert.That(Texts(again)[0], Is.EqualTo("DELETE MY DATA"), "its I SAVED IT asks DELETE MY DATA again");
            Assert.That(again.Q("SaveRecovery"), Is.Not.Null);
            Assert.That(server.KeptRecovery(ME, server.RecoveryPath), Is.EqualTo(CODE), "the code stays kept");

            Button(again, "ConfirmOk").EmitPressed();
            Assert.That(Texts(p.Question)[0], Is.EqualTo("ARE YOU SURE?"), "DELETE still asks a second time");
            Assert.That(p.Question.Q("DeleteMoney"), Is.Null);
            Button(p.Question, "ConfirmCancel").EmitPressed();
            Assert.That(p.Question, Is.Null);
            Assert.That(p.Q("Erasing"), Is.Null);
            Assert.That(p.Busy, Is.False);
            Assert.That(server.KeptRecovery(ME, server.RecoveryPath), Is.EqualTo(CODE), "CANCEL deletes nothing and keeps the code");

            // No code kept here (written down already): no SAVE RECOVERY CODE; have it written down.
            server.DropRecovery(server.RecoveryPath);
            Button(p, "DeleteData").EmitPressed();
            Assert.That(p.Question.Q<Label>("DeleteMoney").text, Is.EqualTo(DeleteMoneyNote.MONEY_TEXT + " " + DeleteMoneyNote.MONEY_NO_CODE));
            Assert.That(ButtonNames(p), Is.EqualTo(new[] { "ConfirmCancel", "ConfirmOk" }));
            Button(p.Question, "ConfirmCancel").EmitPressed();
        }

        [Test]
        public void WithoutAServerOrAPlayerIdNothingIsSaidOfTheMoney()
        {
            var p = OpenAccount();
            Button(p, "DeleteData").EmitPressed();
            Assert.That(Texts(p.Question), Is.EqualTo(new[] { "DELETE MY DATA", SettingsAccount.DELETE_TEXT }), "no server: no account");
            Assert.That(ButtonNames(p), Is.EqualTo(new[] { "ConfirmCancel", "ConfirmOk" }));
            Button(p.Question, "ConfirmCancel").EmitPressed();
            Services.Register(new ServerApi(null, clock, files, game, log));
            RegisterCloud("");
            Button(p, "DeleteData").EmitPressed();
            Assert.That(p.Question.Q("DeleteMoney"), Is.Null, "no player ID");
            Assert.That(ButtonNames(p), Is.EqualTo(new[] { "ConfirmCancel", "ConfirmOk" }));
        }

        /// <summary>Presses DELETE MY DATA, its OK and DELETE FOREVER.</summary>
        static void DeleteForever(SettingsPanel p)
        {
            Button(p, "DeleteData").EmitPressed();
            Button(p.Question, "ConfirmOk").EmitPressed();
            Button(p.Question, "ConfirmOk").EmitPressed();
        }

        [Test]
        public void DeleteMyDataDeletesEverythingThenTheGuestLoginStartsAgain()
        {
            // login_check.gd _check_delete_my_data's half in the panel, with run_tests.gd's checks of forget_everything
            FillPhone();
            var restore = new FakeRestore { On = true };
            var cloud = RegisterCloud(ME, restore);
            cloud.Status = "online";
            var server = new ServerApi(null, clock, files, game, log);
            Services.Register(server);
            NetChat.Add(FRIEND, 100, false, "SEE YOU");
            Assert.That(NetChat.UnreadTotal(), Is.EqualTo(1));
            game.Profile["xp"] = 1200L;
            game.Practice = true;
            game.Online = true;
            game.RoomRules = new GDict { { "rounds", 3L } };
            game.LastResult = new GDict { { "won", true } };
            GDict myHud = HudLayout.ToSave(HudLayout.Current(new GDict()));
            ((GDict)myHud["jump"])["o"] = 0.4;
            game.SaveHudLayout(myHud);                  // the player's own HUD (the HUD editor's SAVE)
            Assert.That(game.HudLayout.IsEmpty(), Is.False);
            game.Settings["vibrate_damage"] = true;
            game.Settings["dynamic_joystick"] = false;
            game.Settings["mode"] = "lonewolf";
            var p = OpenAccount();
            var lobby = p.hierarchy.parent;
            int closed = 0;
            p.Closed += () => closed++;
            DeleteForever(p);
            var erasing = p.Q("Erasing");
            Assert.That(erasing, Is.Not.Null, "a waiting screen while the data goes");
            Assert.That(erasing.parent, Is.SameAs(p));
            Assert.That(p.IndexOf(erasing), Is.EqualTo(p.childCount - 1), "over everything on the panel");
            Assert.That(erasing.pickingMode, Is.EqualTo(PickingMode.Position), "it takes the touches");
            Assert.That(p.Busy, Is.True);
            Assert.That(p.Question, Is.Null);
            var text = erasing.Q<Label>("EraseText");
            var ok = Button(erasing, "EraseOk");
            Assert.That(Texts(erasing)[0], Is.EqualTo("DELETE MY DATA"));
            Assert.That(UiLayout.IsVisible(ok), Is.False);
            // the relay online and the server's answer at once: nothing to wait for, forget_everything now
            Assert.That(restore.Calls, Is.EqualTo(new[] { "forget " + ME, "reset" }), "the restore's forget first, then the Cloud's forget_me");
            Assert.That(text.text, Is.EqualTo("Deleting your data..."));
            Assert.That(cloud.MyId, Is.EqualTo(""), "forget_me: no player ID");
            Assert.That(cloud.Status, Is.EqualTo("offline"));
            Assert.That(GodotJson.Stringify(game.Profile), Is.EqualTo(GodotJson.Stringify(GameState.DefaultProfile())), "a new install's profile");
            Assert.That(GameScenes.GuestOk(game), Is.False, "the guest login comes back");
            Assert.That(game.Practice || game.Online, Is.False);
            Assert.That(game.RoomRules.IsEmpty() && game.LastResult.IsEmpty(), Is.True, "nothing of the session");
            Assert.That(game.HudLayout.IsEmpty(), Is.True, "Game.hud_layout = {}: the default HUD now, not after a restart");
            Assert.That(game.Settings["vibrate_damage"], Is.EqualTo(false));
            Assert.That(game.Settings["dynamic_joystick"], Is.EqualTo(true));
            Assert.That(game.Settings["mode"], Is.EqualTo("training"), "a new install's settings");
            Assert.That(NetChat.Messages(FRIEND), Is.Empty, "no chats");
            Assert.That(NetChat.UnreadTotal(), Is.EqualTo(0));
            Assert.That(files.Exists("user://server_recovery.json"), Is.False, "ServerApi.forget: the recovery code kept here goes");
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True, "the files go FLUSH_S later");
            // back and the X do nothing while the data goes
            p.GoBack();
            Button(p, "Close").EmitPressed();
            p.ClosePanel();
            Assert.That(p.hierarchy.parent, Is.SameAs(lobby));
            Assert.That(closed, Is.EqualTo(0));
            Assert.That(SettingsAccount.Deleting, Is.True, "the app's frame loop counts the waits down (SettingsAccount.Step)");
            p.Process(SettingsAccount.FLUSH_S);
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True, "not the panel's frame");
            SettingsAccount.Step(1.0);
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True, "the relay's deletes go out meanwhile");
            Assert.That(UiLayout.IsVisible(ok), Is.False);
            SettingsAccount.Step(0.2);
            Assert.That(SettingsAccount.Deleting, Is.False, "the run is over");
            var left = new List<string>(files.Files.Keys);
            left.Sort(StringComparer.Ordinal);
            Assert.That(left, Is.EqualTo(KEPT), "every file of the game goes but the owed forgets");
            Assert.That(text.text, Is.EqualTo(SettingsAccount.DoneText(false)), "the relay was never connected here: it could not be told");
            Assert.That(text.text, Does.Contain("Your data on this phone is deleted").And.Contain("could not be reached")
                .And.Contain("by itself once they are 7 days old"));
            Assert.That(UiLayout.IsVisible(ok), Is.True, "the deletion ends with a notice");
            Assert.That(ok.text, Is.EqualTo("OK"));
            Assert.That(ok.CustomMinimumSize, Is.EqualTo(new Vector2(200f, UiKit.TOUCH_MIN)));
            Assert.That(p.Busy, Is.True, "until its OK");
            SettingsAccount.Step(10.0);
            Assert.That(UiLayout.IsVisible(ok) && flow.Calls.Count == 0, Is.True, "the notice waits for its OK");
            ok.EmitPressed();
            Assert.That(p.Busy, Is.False);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "its OK opens the guest login");
            ok.EmitPressed();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_login" }), "once: a second press while the login loads does nothing");
            // the next start is a first run
            var next = NewGame(files);
            var fresh = NewGame(new FakeFiles());
            next.LoadAll();
            fresh.LoadAll();
            Assert.That(GodotJson.Stringify(next.Profile), Is.EqualTo(GodotJson.Stringify(fresh.Profile)), "a first run's profile");
            Assert.That(GodotJson.Stringify(next.Settings), Is.EqualTo(GodotJson.Stringify(fresh.Settings)), "a first run's settings");
            Assert.That(GameScenes.GuestOk(next), Is.False);
            Assert.That(next.SettingsReadOnly || next.ProfileReadOnly, Is.False);
        }

        [Test]
        public void PlayWithoutInternetsMatchAndItsCopyOfThePlayerGoToo()
        {
            // settings_account.gd forget_everything: Game.lan.stop() and Game.lan.forget_me(). Before, the next HOST still said the
            // deleted player's ID and key to everyone on the Wi-Fi, until the app was started again.
            var lan = new Lan(new NoLanNet(), clock, files, game, null, log, null);
            lan.Ready();
            lan.Role = "host";
            lan.Code = "0427";
            lan.Cloud.MyId = ME;
            lan.Cloud.InSession = true;
            var ended = new List<string>();
            lan.Cloud.SessionEnded += ended.Add;
            try
            {
                NetVoice.GameLan = () => lan.Cloud;          // (Game.lan, as App's LanHooks gives it)
                Assert.That(SettingsAccount.ForgetEverything(), Is.False, "no relay was told");
                Assert.That(lan.Role, Is.EqualTo(""), "stop(): HOST and JOIN are over");
                Assert.That(lan.Code, Is.EqualTo(""));
                Assert.That(ended, Is.EqualTo(new[] { "left" }), "the match without internet ends for the other phone too");
                Assert.That(lan.Cloud.InSession, Is.False);
                Assert.That(lan.Cloud.MyId, Is.EqualTo(""), "forget_me(): its copy of the player ID and key");
                NetVoice.GameLan = () => null;               // (nobody opened the page: no Lan)
                Assert.That(() => SettingsAccount.ForgetEverything(), Throws.Nothing);
            }
            finally
            {
                NetVoice.GameLan = null;
            }
            Assert.That(() => SettingsAccount.ForgetEverything(), Throws.Nothing);
        }

        /// <summary>A phone on no network: nothing opens.</summary>
        sealed class NoLanNet : ILanNet
        {
            public IUdpPeer NewUdp() => null;
            public ITcpPeer NewTcp() => null;
            public ITcpServer NewTcpServer() => null;
            public string[] LocalAddresses() => new[] { "127.0.0.1" };
            public IMulticastLock AcquireMulticastLock() => null;
        }

        [Test]
        public void AConnectingRelayAndTheServersAnswerAreWaitedForAtMostRelayWaitS()
        {
            FillPhone();
            var restore = new FakeRestore { On = true, AnswerAtOnce = false };
            var cloud = RegisterCloud(ME, restore);
            cloud.Status = "connecting";
            var p = OpenAccount();
            object from = game.Settings["challenges_from"], requests = game.Settings["friend_requests"];
            DeleteForever(p);
            var text = p.Q<Label>("EraseText");
            Assert.That(text.text, Is.EqualTo("Reaching our server to delete your player card..."));
            // (the two settings were changed here: a run cut short left them so)
            Assert.That(cloud.RequestsAllowed(), Is.False, "nobody can reach this player meanwhile");
            Assert.That((game.Settings["challenges_from"], game.Settings["friend_requests"]), Is.EqualTo((from, requests)), "the player's own settings stay");
            Assert.That(cloud.MyId, Is.EqualTo(ME), "nothing forgotten yet");
            // 0.25 s steps until RELAY_WAIT_S: 24 of them
            for (int i = 1; i < 24; i++)
            {
                SettingsAccount.Step(0.25);
                Assert.That(text.text, Is.EqualTo("Reaching our server to delete your player card..."), "still waiting after " + i + " steps");
            }
            SettingsAccount.Step(0.25);
            Assert.That(text.text, Is.EqualTo("Deleting your data..."), "RELAY_WAIT_S at most");
            Assert.That(cloud.MyId, Is.EqualTo(""));
            SettingsAccount.Step(SettingsAccount.FLUSH_S);
            Assert.That(text.text, Is.EqualTo(SettingsAccount.DoneText(false, false)),
                "the server did not answer: it is asked again later, and the copy is never taken back here");
            Assert.That(cloud.RequestsAllowed(), Is.True, "the run is over");
            Assert.That(files.Exists(GameState.SETTINGS_PATH), Is.False);
            // the server's answer after the notice changes nothing
            restore.Pending(true);
            Assert.That(text.text, Is.EqualTo(SettingsAccount.DoneText(false, false)));
        }

        [Test]
        public void TheWaitEndsWhenTheRelayIsOnlineAndTheServerHasAnswered()
        {
            var restore = new FakeRestore { On = true, AnswerAtOnce = false };
            var cloud = RegisterCloud(ME, restore);
            cloud.Status = "connecting";
            var p = OpenAccount();
            DeleteForever(p);
            var text = p.Q<Label>("EraseText");
            SettingsAccount.Step(0.25);
            cloud.Status = "online";
            SettingsAccount.Step(0.25);
            Assert.That(text.text, Is.EqualTo("Reaching our server to delete your player card..."), "the server has not answered");
            restore.Pending(true);
            SettingsAccount.Step(0.125);
            Assert.That(text.text, Is.EqualTo("Reaching our server to delete your player card..."), "the next timer's timeout");
            SettingsAccount.Step(0.125);
            Assert.That(text.text, Is.EqualTo("Deleting your data..."));
            SettingsAccount.Step(SettingsAccount.FLUSH_S);
            Assert.That(text.text, Is.EqualTo(SettingsAccount.DoneText(false, true)), "the server confirmed: nothing about the copy");
        }

        /// <summary>A paid room not started yet (the port's own: Tools/ported_from/gap_money.txt ASKED TWICE): its /cancel goes out,
        /// signed, before the account does, also while another call was on its way, and is waited for: CALL_OFF_WAIT_S at most.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void APaidRoomIsCalledOffBeforeTheAccountGoes(bool answered)
        {
            string was = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:47841");
            try
            {
                var restore = new FakeRestore { On = true };
                var cloud = RegisterCloud(ME, restore);
                cloud.Status = "online";
                var http = new HeldHttp();
                var server = new ServerApi(http, clock, files, game, log) { Cloud = new KeyedPhone() };
                Services.Register(server);
                var paid = new GDict { ["tid"] = "t1", ["role"] = "host", ["fee"] = 20L, ["code"] = "123456", ["size"] = 1L, ["started"] = false };
                typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(server, new object[] { paid });
                server.FetchTx();                                // (TRANSACTIONS was opened: this call is on its way)
                var p = OpenAccount();
                DeleteForever(p);
                var text = p.Q<Label>("EraseText");
                Assert.That(text.text, Is.EqualTo(SettingsAccount.CALL_OFF_TEXT));
                Assert.That(cloud.MyId, Is.EqualTo(ME), "nothing forgotten yet");
                Assert.That(http.Paths, Is.EqualTo(new[] { "/v1/tx" }));
                http.AnswerNext(200, new GDict { ["ok"] = true, ["rows"] = new List<object>(), ["orders"] = new List<object>() });
                Assert.That(http.Paths, Is.EqualTo(new[] { "/v1/tx", "/v1/t/t1/cancel" }), "its turn came: it is out");
                if (answered)
                {
                    SettingsAccount.Step(0.25);
                    Assert.That(cloud.MyId, Is.EqualTo(ME));
                    http.AnswerNext(200, new GDict { ["ok"] = true, ["coins"] = 40L });
                    SettingsAccount.Step(0.25);
                }
                else
                {
                    for (int i = 1; i < 8; i++)
                    {
                        SettingsAccount.Step(0.25);
                        Assert.That(cloud.MyId, Is.EqualTo(ME), "still waiting after " + i + " steps");
                    }
                    SettingsAccount.Step(0.25);
                }
                Assert.That(text.text, Is.EqualTo("Deleting your data..."));
                Assert.That(cloud.MyId, Is.EqualTo(""));
                Assert.That(server.CallingOff, Is.False);
                Assert.That(http.Paths.Count, Is.EqualTo(2), "once");
                SettingsAccount.Step(SettingsAccount.FLUSH_S);
                Assert.That(SettingsAccount.Deleting, Is.False);
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_SERVER_URL", was);
            }
        }

        /// <summary>A cup that has not begun: his place is given up, signed, before the account goes, and the answer is waited for,
        /// CALL_OFF_WAIT_S at most.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void ACupIsLeftBeforeTheAccountGoes(bool answered)
        {
            var link = new FakeCupsLink { ListSaid = FakeCupsLink.Cups("list_check") };
            CupsHooks.Link = link;
            try
            {
                var cloud = RegisterCloud(ME, new FakeRestore { On = true });
                cloud.Status = "online";
                int mine = link.ListSaid.List.FindAll(CupsRules.CanLeave).Count;
                Assert.That(mine, Is.GreaterThan(0));
                var p = OpenAccount();
                link.Hold = true;
                DeleteForever(p);
                var text = p.Q<Label>("EraseText");
                Assert.That(text.text, Is.EqualTo(SettingsAccount.CUP_LEAVE_TEXT));
                Assert.That(link.Asked, Is.EqualTo(new[] { "list" }));
                var done = new List<Action<CupsAnswer>>();
                link.Hold = false;
                link.Said[CupsRules.LEAVE] = FakeCupsLink.No("net");
                link.Stepped = d => done.Add(d);
                link.ListDone(link.ListSaid);
                Assert.That(link.Asked.FindAll(x => x == CupsRules.LEAVE).Count, Is.EqualTo(mine), "out of each of them");
                SettingsAccount.Step(0.25);
                Assert.That(cloud.MyId, Is.EqualTo(ME), "the key is still here");
                if (answered)
                    done.ForEach(d => d(link.Said[CupsRules.LEAVE]));
                for (int i = 1; i < (answered ? 1 : 7); i++)
                {
                    SettingsAccount.Step(0.25);
                    Assert.That(cloud.MyId, Is.EqualTo(ME), "still waiting after " + (i + 1) + " steps");
                }
                SettingsAccount.Step(0.25);
                Assert.That(cloud.MyId, Is.EqualTo(""));
                SettingsAccount.Step(SettingsAccount.FLUSH_S);
                Assert.That(SettingsAccount.Deleting, Is.False);
            }
            finally
            {
                CupsHooks.ResetForTests();
            }
        }

        [Test]
        public void ASearchOnTheMatchServerEndsAsTheDeletionBegins()
        {
            // The port's own: SETTINGS opens over a running search. Godot's search needed the relay, which forget_me left; the
            // match server's goes on without it, and a seat that came during the wait loaded a match over the waiting screen:
            // the lobby's scene went, the run stopped, and nothing was deleted.
            var restore = new FakeRestore { On = true, AnswerAtOnce = false };
            var cloud = RegisterCloud(ME, restore);
            cloud.Status = "online";
            var desk = new TicketDesk();
            var online = new LobbyOnline(desk.NewSearch, () => cloud);
            var lobby = new FakeLobby();
            ILobbyOnline was = LobbyHooks.Online;
            LobbyHooks.Online = online;
            try
            {
                Assert.That(online.Start(lobby, "quick", 1), Is.EqualTo(""));
                Assert.That(online.SearchKind(), Is.EqualTo("quick"));
                Assert.That(desk.Open, Is.EqualTo(1), "an ask is out");
                var p = OpenAccount();
                DeleteForever(p);
                Assert.That(restore.Calls, Is.EqualTo(new[] { "forget " + ME }), "the wait for the server's answer");
                Assert.That(desk.Leaves, Is.EqualTo(1), "the match server is told at once, while the key can sign it");
                Assert.That(cloud.MyId, Is.EqualTo(ME));
                Assert.That(online.SearchKind(), Is.EqualTo(""));
                desk.Seat(0);                                   // (the ask that was out comes back with a seat)
                online.Process(0.25);
                Assert.That(lobby.Loads, Is.Empty, "no match loads over the waiting screen");
                restore.Pending(true);
                SettingsAccount.Step(0.25);
                SettingsAccount.Step(SettingsAccount.FLUSH_S);
                Assert.That(p.Q<Label>("EraseText").text, Is.EqualTo(SettingsAccount.DoneText(false)), "and everything is deleted");
                Assert.That(desk.Leaves, Is.EqualTo(1), "once");
            }
            finally
            {
                LobbyHooks.Online = was;
                Searches.ResetForTests();
            }
        }

        [TestCase("searching", 4L)]
        [TestCase("in_match", 0L)]          // (the leader's seat came first: this phone's own comes with its next ask, LobbyOnline.SeatComing)
        public void AMemberIsOutOfTheTeamAsTheDeletionBeginsSoItsSearchLoadsNoMatch(string leaders, long needed)
        {
            // The port's own: a member's phone asks the match server too while its leader's search runs, and a member's phone
            // cannot end that one (LobbyOnline.CancelSearch). ForgetMe leaves the team, but only after the wait: a seat that came
            // before it loaded the team's match over the waiting screen, and nothing was deleted.
            var restore = new FakeRestore { On = true, AnswerAtOnce = false };
            var cloud = RegisterCloud(ME, restore);
            cloud.Status = "online";
            GDict Member(string id, string name) => new GDict { ["id"] = id, ["name"] = name, ["bundle"] = "default", ["team"] = 0L, ["slot"] = 0L };
            void Team() => cloud.Group = new GDict
            {
                ["gid"] = "g1", ["leader"] = FRIEND, ["size"] = 2L, ["status"] = "searching", ["mode"] = "lonewolf",
                ["members"] = new List<object> { Member(FRIEND, "RAVI"), Member(ME, "ASHA") },
            };
            Team();
            cloud.SearchNeeded = 4;                             // (the leader's roster: its DUO search)
            var desk = new TicketDesk();
            var online = new LobbyOnline(desk.NewSearch, () => cloud);
            var lobby = new FakeLobby();
            ILobbyOnline was = LobbyHooks.Online;
            LobbyHooks.Online = online;
            try
            {
                online.Attach(lobby);
                online.Process(0.1);
                Assert.That((online.SearchKind(), desk.Open), Is.EqualTo(("group", 1)), "the member's phone asks too");
                cloud.Group["status"] = leaders;
                cloud.SearchNeeded = needed;
                online.Process(0.1);
                Assert.That((online.SearchKind(), desk.Leaves), Is.EqualTo(("group", 0)), "and goes on asking");
                var p = OpenAccount();
                DeleteForever(p);
                Assert.That(restore.Calls, Is.EqualTo(new[] { "forget " + ME }), "the wait for the server's answer");
                Assert.That(cloud.InGroup(), Is.False, "out of the team at once");
                online.Process(0.1);
                Assert.That(desk.Leaves, Is.EqualTo(1), "and out of its search");
                Assert.That(cloud.MyId, Is.EqualTo(ME));
                desk.Seat((int)WolfArena.Net.Protocol.Match.MatchMode.Duo);      // (the ask that was out comes back with a seat)
                online.Process(0.25);
                Assert.That(lobby.Loads, Is.Empty, "no match loads over the waiting screen");
                restore.Pending(true);
                SettingsAccount.Step(0.25);
                SettingsAccount.Step(SettingsAccount.FLUSH_S);
                Assert.That(p.Q<Label>("EraseText").text, Is.EqualTo(SettingsAccount.DoneText(false)), "and everything is deleted");
            }
            finally
            {
                LobbyHooks.Online = was;
                Searches.ResetForTests();
            }
        }

        [Test]
        public void TheEraseRunsTheDataLanesStepsInTheirOrder()
        {
            // Tools/ported_from/data.txt, carry-over rules 2 and 3: erase_files, CarryOver.EraseCopies,
            // GameState.AfterDeleteMyData, and last CarryOver.EraseSnapshot, with the store the saves were erased with.
            var keeper = new KeeperFiles();
            Services.Register<IFileStore>(keeper);
            keeper.WriteText(GameState.SETTINGS_PATH, "{not json");
            var g = NewGame(keeper);
            g.LoadAll();
            Assert.That(g.SettingsReadOnly, Is.True, "a settings file this build cannot read: kept read-only");
            Assert.That(Array.Exists(keeper.List("user://"), CarryOver.IsCopy), Is.True, "and a quarantine copy of it");
            Services.Register<GameState>(g);
            string[] listedThen = null;
            bool readOnlyThen = true;
            keeper.Erased = () =>
            {
                listedThen = keeper.List("user://");        // (CarryOver.EraseSnapshot catches what the keeper throws)
                readOnlyThen = g.SettingsReadOnly;
            };
            var p = OpenAccount();
            DeleteForever(p);
            Assert.That(keeper.Calls, Is.EqualTo(0), "not before FLUSH_S");
            SettingsAccount.Step(SettingsAccount.FLUSH_S);
            Assert.That(keeper.Calls, Is.EqualTo(1), "the snapshot, once, last");
            Assert.That(listedThen, Is.Empty, "the saves and their copies are gone before the snapshot");
            Assert.That(readOnlyThen, Is.False, "AfterDeleteMyData ran before the snapshot");
            Assert.That(p.Q<Label>("EraseText").text, Is.EqualTo(SettingsAccount.DoneText(false)));
            Assert.That(CarryOver.Lines(), Is.Empty, "no line about a file that is gone");
        }

        [Test]
        public void TheNoticeNeverSaysAFileIsDeletedThatIsStillThere()
        {
            // A store that removes nothing (the game's FileStore in a run whose snapshot could not be made writes and
            // removes nothing): the files stay, and the notice says so.
            var shut = new ShutFiles(files);
            FillPhone();
            Services.Register<IFileStore>(shut);
            var p = OpenAccount();
            DeleteForever(p);
            SettingsAccount.Step(SettingsAccount.FLUSH_S);
            string said = p.Q<Label>("EraseText").text;
            Assert.That(said, Is.EqualTo(SettingsAccount.DoneText(false, true, false)));
            Assert.That(said, Does.StartWith(SettingsAccount.LEFT_TEXT).And.Not.Contain("is deleted"));
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True);
            Assert.That(SettingsAccount.Left(shut), Does.Contain(GameState.PROFILE_PATH).And.Contain("user://net_identity.key")
                .And.Contain("user://shader_cache/s.cache").And.Contain("user://settings.json.unreadable-1700000000000")
                .And.Contain("user://logs/godot.log"));
            Assert.That(SettingsAccount.Left(shut), Does.Not.Contain("user://restore_forget.owed").And.Not.Contain("user://notes.txt"),
                "what the erase keeps is not left behind");
            Assert.That(UiLayout.IsVisible(Button(p, "EraseOk")), Is.True);
        }

        [Test]
        public void APanelFreedWhileItWaitsDeletesNothing()
        {
            // run_delete's is_instance_valid(panel) after the wait: the scene changed meanwhile (a match was found), and
            // the panel went with the lobby's document.
            FillPhone();
            var restore = new FakeRestore { On = true, AnswerAtOnce = false };
            var cloud = RegisterCloud(ME, restore);
            cloud.Status = "connecting";
            var p = OpenAccount();
            var before = Snapshot(files);
            DeleteForever(p);
            LobbySceneGoes();
            Assert.That(p.panel, Is.Null, "the panel is on no live UI any more");
            for (int i = 0; i < 30; i++)
                SettingsAccount.Step(0.25);
            Assert.That(SettingsAccount.Deleting, Is.False, "the run stopped at the end of the wait");
            Assert.That(cloud.RequestsAllowed(), Is.True, "friends reach this player again");
            Assert.That(cloud.MyId, Is.EqualTo(ME), "nothing forgotten");
            Assert.That(Snapshot(files), Is.EqualTo(before), "nothing erased");
            // a panel taken out of its parent is freed as well
            FillPhone();
            var q = OpenAccount();
            DeleteForever(q);
            q.RemoveFromHierarchy();
            for (int i = 0; i < 30; i++)
                SettingsAccount.Step(0.25);
            Assert.That(cloud.MyId, Is.EqualTo(ME), "nothing forgotten");
            Assert.That(Snapshot(files), Is.EqualTo(before), "nothing erased");
        }

        [Test]
        public void TheFilesStillGoWhenTheSceneChangesDuringFlushS()
        {
            // run_delete awaits the SceneTree's timers, which outlive the panel: a match found during FLUSH_S changes the
            // scene (lobby.gd close_layers leaves a busy panel to it), erase_files() still runs, and no notice comes
            // (is_instance_valid(panel) after it). The app's frame loop counts the wait down (SettingsAccount.Step, App's
            // Pump); nobody steps the panel any more.
            FillPhone();
            var cloud = RegisterCloud(ME, new FakeRestore { On = true });
            cloud.Status = "online";
            var p = OpenAccount();
            DeleteForever(p);
            var text = p.Q<Label>("EraseText");
            var ok = Button(p, "EraseOk");
            Assert.That(text.text, Is.EqualTo("Deleting your data..."));
            Assert.That(cloud.MyId, Is.EqualTo(""), "forget_everything ran");
            SettingsAccount.Step(1.0);
            LobbySceneGoes();
            Assert.That(p.panel, Is.Null, "the panel is on no live UI any more");
            Assert.That(files.Exists(GameState.PROFILE_PATH), Is.True, "FLUSH_S is not over");
            SettingsAccount.Step(0.2);
            var left = new List<string>(files.Files.Keys);
            left.Sort(StringComparer.Ordinal);
            Assert.That(left, Is.EqualTo(KEPT), "the files go all the same");
            Assert.That(SettingsAccount.Deleting, Is.False, "the run is over");
            Assert.That(text.text, Is.EqualTo("Deleting your data..."), "no notice: the panel is gone");
            Assert.That(UiLayout.IsVisible(ok), Is.False);
            SettingsAccount.Step(10.0);
            Assert.That(flow.Calls, Is.Empty, "and nothing opens the guest login: the scene that came stays");
        }

        [Test]
        public void OnlineTheRelayIsToldBeforeTheFilesGo()
        {
            // run_tests.gd forget_me's case through the panel: a Cloud the relay took (its CONNACK) is told
            // (forget_everything's told), its deletes and its DISCONNECT go out during FLUSH_S, before erase_files, and the
            // notice says the relay was asked.
            FillPhone();
            CryptoKey key = GCrypto.GenerateRsa(2048);
            Assert.That(key, Is.Not.Null);
            string role = Environment.GetEnvironmentVariable("LW_NET_ROLE") ?? "";
            files.WriteText("user://net_identity" + (role != "" ? "_" + role : "") + ".key", key.SaveToString());   // Cloud's key path
            var socket = new RelaySocket(files);
            var restore = new FakeRestore { On = true };
            var cloud = new Cloud(new RelayNet(socket), clock, files, game, new HelloServer(), log) { Restore = restore };
            Services.Register<Cloud>(cloud);
            cloud.StartLobby();
            for (int i = 0; i < 5; i++)
            {
                clock.Ms += 16;
                cloud.Process(0.016);
            }
            string id = cloud.MyId;
            Assert.That(id.Length, Is.EqualTo(32), "the key on the phone is the player ID");
            Assert.That(cloud.Status, Is.EqualTo("online"), "the relay took this phone");
            int sentBefore = socket.Sent.Count;
            var p = OpenAccount();
            DeleteForever(p);
            var text = p.Q<Label>("EraseText");
            Assert.That(text.text, Is.EqualTo("Deleting your data..."), "online: nothing to wait for");
            Assert.That(restore.Calls, Is.EqualTo(new[] { "forget " + id, "reset" }));
            Assert.That(cloud.MyId, Is.EqualTo(""));
            for (int i = 0; i < 100 && SettingsAccount.Deleting; i++)
            {
                // a frame of the app's loop: the ui lane's step, then the Cloud's (made after it: Pump order)
                clock.Ms += 16;
                SettingsAccount.Step(0.016);
                cloud.Process(0.016);
            }
            Assert.That(SettingsAccount.Deleting, Is.False);
            var after = Packets(socket.Sent.GetRange(sentBefore, socket.Sent.Count - sentBefore));
            var deleted = new List<string>();
            foreach (var (head, body, filesThere) in after)
            {
                int tl = body.Length >= 2 ? (body[0] << 8) | body[1] : -1;
                if (head == 0x31 && body.Length == 2 + tl)          // a retained PUBLISH with nothing in it: a delete
                {
                    deleted.Add(Encoding.UTF8.GetString(body, 2, tl));
                    Assert.That(filesThere, Is.True, "the relay's deletes go out before the files go");
                }
            }
            Assert.That(deleted, Does.Contain(Cloud.ROOT + "/p/" + id).And.Contain(Cloud.ROOT + "/rm/" + id),
                "the player card and the room card are deleted (" + string.Join(", ", deleted) + ")");
            Assert.That(after.Count, Is.GreaterThan(0));
            var last = after[after.Count - 1];
            Assert.That(last.head == 0xE0 && last.body.Length == 0 && last.filesThere, Is.True,
                "DISCONNECT last, before the files go");
            var left = new List<string>(files.Files.Keys);
            left.Sort(StringComparer.Ordinal);
            Assert.That(left, Is.EqualTo(KEPT), "then the files go");
            Assert.That(text.text, Is.EqualTo(SettingsAccount.DoneText(true)), "the notice: the relay was asked");
            Assert.That(text.text, Does.Contain("was asked to delete your player card, friend requests and messages"));
        }

        /// <summary>The MQTT packets in the WebSocket messages a Cloud sent, in order: each one's first byte, its body
        /// and whether the profile's file was still on the phone when its message went.</summary>
        static List<(int head, byte[] body, bool filesThere)> Packets(List<(byte[] message, bool filesThere)> sent)
        {
            var all = new List<(int, byte[], bool)>();
            foreach (var (msg, there) in sent)
            {
                int i = 0;
                while (i < msg.Length)
                {
                    int head = msg[i++];
                    int length = 0, mult = 1, b;
                    do
                    {
                        b = msg[i++];
                        length += (b & 0x7F) * mult;
                        mult *= 128;
                    }
                    while ((b & 0x80) != 0);
                    var body = new byte[length];
                    Array.Copy(msg, i, body, 0, length);
                    i += length;
                    all.Add((head, body, there));
                }
            }
            return all;
        }

        // ------------------------------------------------------------------ fakes

        /// <summary>The phone's key store as DELETE MY DATA asks it (IIdentityKeystore): the aliases it holds, deleted
        /// on request; it makes, signs and decrypts nothing.</summary>
        sealed class AliasesOnly : IIdentityKeystore
        {
            public readonly List<string> Held;
            public readonly List<string> Calls = new List<string>();

            public AliasesOnly(params string[] aliases)
            {
                Held = new List<string>(aliases);
            }

            public bool Available => true;
            public byte[] Make(string alias) => null;

            public byte[] PublicKey(string alias, out bool failed)
            {
                failed = false;
                return null;
            }

            public byte[] SignDigestInfo(string alias, byte[] digestInfo) => null;
            public byte[] DecryptPkcs1(string alias, byte[] cipher) => null;

            public bool Delete(string alias)
            {
                Calls.Add("delete " + alias);
                Held.Remove(alias);
                return true;
            }

            public string[] Aliases()
            {
                Calls.Add("aliases");
                return Held.ToArray();
            }

            public string Where(string alias) => "unknown";
        }

        /// <summary>The game's server: every call waits for AnswerNext.</summary>
        sealed class HeldHttp : IHttp
        {
            public readonly List<string> Paths = new List<string>();
            readonly Queue<Action<HttpResp>> held = new Queue<Action<HttpResp>>();

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Paths.Add(req.Url.Substring(ServerApi.BaseUrl().Length));
                held.Enqueue(done);
            }

            public void AnswerNext(int code, GDict body) =>
                held.Dequeue()(new HttpResp { Result = 0, Code = code, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(body)) });
        }

        /// <summary>A phone with its key made (its calls are signed and sent).</summary>
        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => ME;
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => new GDict();
        }

        /// <summary>The restore as DELETE MY DATA reaches it (IRestoreLink): its calls in order; Forget answers at once
        /// (AnswerAtOnce, with ToldCopy) or when the test calls Pending.</summary>
        sealed class FakeRestore : IRestoreLink
        {
            public bool On;
            public bool AnswerAtOnce = true;
            public bool ToldCopy = true;
            public Action<bool> Pending;
            public readonly List<string> Calls = new List<string>();

            public bool Enabled() => On;
            public bool Busy() => false;
            public void BeginLookup(ICloudLink cloud) => Calls.Add("lookup");
            public GDict TakeCopy() => null;
            public void Apply(GDict fields, GDict profile, bool look = true) { }
            public void Settled(string id, GDict copy = null) { }
            public void Tick(double delta, ICloudLink cloud) { }
            public void Stop() => Calls.Add("stop");
            public void Reset() => Calls.Add("reset");

            public void Forget(ICloudLink cloud, Action<bool> done)
            {
                Calls.Add("forget " + cloud.MyId);
                if (AnswerAtOnce)
                    done(ToldCopy);
                else
                    Pending = done;
            }

            public void SendOwed() => Calls.Add("send_owed");
            public List<string> GoneIds() => new List<string>();
        }

        /// <summary>The relay's end of the Cloud's WebSocket: open as soon as it is asked for, a CONNACK 0 (the relay takes
        /// this phone) waiting on it, and what the Cloud sends, each message with whether the profile's file was on the
        /// phone then. Nothing leaves the machine.</summary>
        sealed class RelaySocket : IWebSocketPeer
        {
            readonly IFileStore files;
            readonly Queue<byte[]> incoming = new Queue<byte[]>();
            WsState state = WsState.Closed;
            public readonly List<(byte[] message, bool filesThere)> Sent = new List<(byte[], bool)>();

            public RelaySocket(IFileStore files) { this.files = files; }
            public string[] SupportedProtocols { get; set; } = new string[0];
            public string[] HandshakeHeaders { get; set; } = new string[0];
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }

            public int ConnectToUrl(string url)
            {
                state = WsState.Open;
                incoming.Enqueue(new byte[] { 0x20, 0x02, 0x00, 0x00 });
                return 0;
            }

            public void Poll() { }
            public WsState GetReadyState() => state;
            public int GetAvailablePacketCount() => incoming.Count;
            public byte[] GetPacket() => incoming.Count > 0 ? incoming.Dequeue() : new byte[0];

            public int Send(byte[] data)
            {
                Sent.Add(((byte[])data.Clone(), files.Exists(GameState.PROFILE_PATH)));
                return 0;
            }

            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") => state = WsState.Closing;
            public int GetCloseCode() => 1000;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "mqtt";
            public int GetHandshakeStatus() => 0;
        }

        /// <summary>The Cloud's sockets (INetFactory): the one RelaySocket.</summary>
        sealed class RelayNet : INetFactory
        {
            readonly RelaySocket socket;
            public RelayNet(RelaySocket socket) { this.socket = socket; }
            public IWebSocketPeer NewWebSocket() => socket;
            public IUdpPeer NewUdp() => null;
        }

        /// <summary>The game's server as the Cloud reads it (IServerLink): the account's hello answered.</summary>
        sealed class HelloServer : IServerLink
        {
            public bool HelloOk => true;
            public bool Closed => false;
            public bool AccountBlocked => false;
            public bool Full => false;
            public long ServerOffset => 0;
            public void Hello() { }
        }

        /// <summary>NetChat's links for a test: everyone a friend, kept in memory only (an automated run).</summary>
        sealed class ChatLink : NetChat.ILink
        {
            public bool IsFriend(string id) => true;
            public bool IsBlocked(string id) => false;
            public GDict Settings { get; } = new GDict();
            public bool VerifySigned(string pk, string text, string sig) => false;
            public string Autotest => "unit";
        }

        /// <summary>A memory store that keeps a snapshot of the Godot files as the game's FileStore does
        /// (ISnapshotKeeper): it counts the erases and runs Erased at each.</summary>
        sealed class KeeperFiles : IFileStore, ISnapshotKeeper
        {
            readonly FakeFiles inner = new FakeFiles();
            public int Calls;
            public Action Erased;

            public string Root => inner.Root;
            public string Abs(string userPath) => inner.Abs(userPath);
            public bool Exists(string userPath) => inner.Exists(userPath);
            public string ReadText(string userPath) => inner.ReadText(userPath);
            public byte[] ReadBytes(string userPath) => inner.ReadBytes(userPath);
            public bool WriteText(string userPath, string text) => inner.WriteText(userPath, text);
            public bool WriteBytes(string userPath, byte[] data) => inner.WriteBytes(userPath, data);
            public bool Rename(string fromUserPath, string toUserPath) => inner.Rename(fromUserPath, toUserPath);
            public bool Remove(string userPath) => inner.Remove(userPath);
            public string[] List(string userDirPath) => inner.List(userDirPath);

            int ISnapshotKeeper.EraseSnapshotForDeleteMyData()
            {
                Calls++;
                Erased?.Invoke();
                return 3;
            }
        }

        /// <summary>A store that writes and removes nothing (FileStore.ClosedWhy), over another's files.</summary>
        sealed class ShutFiles : IFileStore
        {
            readonly FakeFiles inner;
            public ShutFiles(FakeFiles inner) { this.inner = inner; }
            public string Root => inner.Root;
            public string Abs(string userPath) => inner.Abs(userPath);
            public bool Exists(string userPath) => inner.Exists(userPath);
            public string ReadText(string userPath) => inner.ReadText(userPath);
            public byte[] ReadBytes(string userPath) => inner.ReadBytes(userPath);
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => inner.List(userDirPath);
        }

        /// <summary>user:// as a folder of the disk (Dir), files only through these calls, hidden names left out of
        /// List as FileStore leaves them out.</summary>
        sealed class DiskFiles : IFileStore
        {
            public readonly string Dir;
            public DiskFiles(string dir) { Dir = dir; }
            public string Root => Dir;

            public string Abs(string userPath) =>
                userPath != null && userPath.StartsWith("user://", StringComparison.Ordinal) ? Dir + "/" + userPath.Substring(7) : userPath;

            public bool Exists(string userPath) => File.Exists(Abs(userPath));
            public string ReadText(string userPath) => Exists(userPath) ? File.ReadAllText(Abs(userPath)) : null;
            public byte[] ReadBytes(string userPath) => Exists(userPath) ? File.ReadAllBytes(Abs(userPath)) : null;
            public bool WriteText(string userPath, string text) => WriteBytes(userPath, Encoding.UTF8.GetBytes(text));

            public bool WriteBytes(string userPath, byte[] data)
            {
                string path = Abs(userPath);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, data);
                return true;
            }

            public bool Rename(string fromUserPath, string toUserPath)
            {
                if (!Exists(fromUserPath))
                    return false;
                if (File.Exists(Abs(toUserPath)))
                    File.Delete(Abs(toUserPath));
                File.Move(Abs(fromUserPath), Abs(toUserPath));
                return true;
            }

            public bool Remove(string userPath)
            {
                if (!Exists(userPath))
                    return false;
                File.Delete(Abs(userPath));
                return true;
            }

            public string[] List(string userDirPath)
            {
                string dir = Abs(userDirPath);
                if (!Directory.Exists(dir))
                    return new string[0];
                var names = new List<string>();
                foreach (string f in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(f);
                    if (name.Length > 0 && name[0] != '.')
                        names.Add(name);
                }
                names.Sort(StringComparer.Ordinal);
                return names.ToArray();
            }
        }
    }
}
