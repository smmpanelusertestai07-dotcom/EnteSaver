using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/settings_account.gd (pin 19eeff1; main has it as the pin), class SettingsAccount: "SettingsPanel's ACCOUNT
    /// tab, in the reference's account-section style (our own words; there is no account: a guest profile lives on this
    /// phone only)" (the game's server keeps one for the coins all the same, so no line here says that there is none) ":
    ///  - ACCOUNT: the player ID (the short code friends add you by) and COPY (the whole ID to the clipboard);
    ///  - TOOLS: CLEAR CACHE (SettingsPanel.cache_row);
    ///  - along the bottom, as links in the hint's place: DELETE MY DATA on the left (in a match a note instead: it
    ///    belongs to the lobby), the TERMS OF USE and the PRIVACY POLICY on the right (Login's own texts, as pages over
    ///    the panel: SettingsPanel.open_doc).
    /// DELETE MY DATA asks twice (the first time, with coins or diamonds on the game's server, saying that they stay
    /// there and come back only with the recovery code, and offering SAVE RECOVERY CODE while that code is still kept
    /// on this phone), then shows a screen that waits (back and the X do nothing, the panel is `busy`): the
    /// restore stops (no save of this account goes out any more) and the game's server is asked to delete this phone's
    /// restore copy (DeviceRestore.forget, signed with the key before it goes and kept to be sent again later while the
    /// server does not confirm it), and a relay still connecting is waited for (RELAY_WAIT_S at most for both, with
    /// challenges and friend requests shut off meanwhile), forget_everything() asks the relay to delete what this phone
    /// left there and resets the game's memory, and FLUSH_S later erase_files() deletes the saves, the key, the chats and
    /// the caches. A notice says what was done; its OK goes to the guest login."
    /// Node names: PlayerIdValue, CopyId, ClearCache, AccountLinks, DeleteData, DeleteNote, TermsLink, PrivacyLink,
    /// DeleteMoney, SaveRecovery, DeleteRecoveryCode, Erasing (EraseText, EraseOk). The words on the money and
    /// money_note / money_now (the Godot game's change of 15 Dec 2026) are WolfArena.Server's DeleteMoneyNote.
    /// In the port: Game.cloud is the registered Cloud (Services.TryGet: null until something made it), its restore the
    /// IRestoreLink it was given (DeviceRestore; a Cloud without one has nothing filed: done(true), as a restore that is
    /// off), Server the registered ServerApi, DisplayServer.clipboard_set IPlatform.ClipboardSet, the login's scene
    /// ISceneFlow.GotoLogin (a new install's profile has no guest_ok: GotoLogin opens the login; SceneFlow sets the time
    /// scale back, and nothing in the port pauses its tree). The awaits of run_delete are the tree's timers, counted down
    /// by the app's frame loop (DeleteRun, stepped by Step: App's Pump), which outlives the panel and its scene as Godot's
    /// SceneTree does. The files are the game's IFileStore's, and after erase_files the data lane's
    /// carry-over steps run in the order its rules ask (Tools/ported_from/data.txt, rules 2 and 3): the quarantine copies
    /// (CarryOver.EraseCopies), GameState.AfterDeleteMyData, and last the snapshot of the Godot files the Unity app made
    /// at its first start (CarryOver.EraseSnapshot), then what only that snapshot held back (EraseAll). Game.lan is the Lan
    /// of the Cloud the voice hub is given for it (NetVoice.GameLan, App's LanHooks; none before the page PLAY WITHOUT
    /// INTERNET was used): Lan.ForgetMe is its stop() and forget_me(). Game.session and Game.match_notice are the arena's
    /// (Arena.GameSession: a match without internet's stays until the next one; Arena.MatchNotice). Not ported:
    /// Game.autotest's skip of erase_files (the tests' stores are their own). The port's own: the notice says that the
    /// data on this phone is deleted only when none of what the erase deletes is left (Left); otherwise LEFT_TEXT
    /// says that some files are still there (a run whose files folder lets nothing be written or removed:
    /// FileStore.ClosedWhy). A PAID CUSTOM room not started yet is called off as the waiting screen opens and its answer waited
    /// for, CALL_OFF_WAIT_S at most (Tools/ported_from/gap_money.txt ASKED TWICE): Godot calls it off as it forgets the account,
    /// and a call that only waited its turn then never goes. A search on the match server ends as the waiting screen opens
    /// (DeleteRun.Begin: Godot's search went with the relay's key; this one would go on, and a seat in it would load a match
    /// over the screen and end the deletion with nothing deleted). And the crash reports (Unity only:
    /// ICrashReports, App's CrashLog; SettingsCrash): ForgetEverything empties their log and deletes the reports not
    /// sent yet, and EraseAll has a player's OFF and this run's marker written again a frame later.
    /// </summary>
    public static class SettingsAccount
    {
        public const double RELAY_WAIT_S = 6.0;
        public const double FLUSH_S = 1.2;

        /// <summary>The port's own: how long the /cancel (or /leave) of a paid room not started yet is waited for, at most,
        /// seconds; and what the waiting screen says meanwhile.</summary>
        public const double CALL_OFF_WAIT_S = 2.0;
        public const string CALL_OFF_TEXT = "Leaving your paid room: its entry fees go back first...";
        public const string CUP_LEAVE_TEXT = "Leaving your cups: an entry comes back first...";

        /// <summary>"What a save, its .bak / .tmp or a key is kept in at the top of user:// (erase_files)" (bin: the
        /// session file a match is rejoined from, Cloud.resume_path).</summary>
        public static readonly ReadOnlyCollection<string> SAVE_EXTENSIONS = Array.AsReadOnly(new[] { "json", "key", "bak", "tmp", "bin" });

        /// <summary>The first question, a line each: what goes from the phone, what the servers are asked to delete, and what
        /// they keep and why. (Not Godot's words, "Delete everything Wolf Arena keeps on this phone ...", which do not say that
        /// the server keeps the account, its money and its matches.)</summary>
        public const string DELETE_TEXT = "DELETED ON THIS PHONE: your profile, player ID and its key, level, history, friends, blocked "
            + "players, chats, settings and button layout.\n"
            + "DELETED ON OUR SERVERS: your player card, waiting friend requests and messages, and the copy that can bring your "
            + "progress back after a reinstall.\n"
            + "STAYS ON OUR SERVERS: your account with its coins, diamonds and payments, match results, bans and reports, for "
            + "payments and fair play.\n"
            + "IN A CUP: you leave it before its start and your entry comes back; in one that runs your matches are lost.\n"
            + "Your account too? Withdraw your diamonds and ask in SUPPORT first.";

        public const string SURE_TEXT = "%s and all your progress will be gone for good: this cannot be undone. The game then starts again at the guest login.";

        /// <summary>The port's own first sentence of the notice when the erase left a file it deletes (Left).</summary>
        public const string LEFT_TEXT = "The game could not delete everything it kept on this phone: some of its files are still there "
            + "(clearing the app's storage in the phone's settings deletes them).";

        /// <summary>FileStore.SNAPSHOT_PREFIX (App): the folders at the top of the files folder that hold the Godot
        /// game's files as the Unity app's first start found them (Tests/App/DeleteMyDataTests holds the two equal).</summary>
        public const string SNAPSHOT_PREFIX = "godot_snapshot_";

        static readonly PolyCanvas linkCanvas = new PolyCanvas();     // the links' draw signals' scratch (one thread)

        static DeleteRun running;         // DELETE MY DATA between its awaits (RunDelete), stepped by Step until it is over

        static GameState Game => Services.Get<GameState>();

        /// <summary>Game.cloud: the Cloud once something made it, else null.</summary>
        static Cloud CloudOrNull() => Services.TryGet(out Cloud cloud) ? cloud : null;

        /// <summary>build(panel): the section ACCOUNT with the player ID row (PlayerIdValue, COPY "CopyId"), a spacer,
        /// the section TOOLS with the cache row, then the links along the bottom (AccountLinks: DeleteData or, in a
        /// match, DeleteNote; a gap; TermsLink, PrivacyLink) in the hint's place.</summary>
        public static void Build(SettingsPanel panel)
        {
            var body = panel.Body;
            body.AddChild(UiKit.Section("ACCOUNT"));
            Cloud cloud = CloudOrNull();
            string id = cloud != null ? cloud.MyId ?? "" : "";
            var box = new UiBox(false);
            box.Separation = 14;
            box.Alignment = UiBox.AlignmentMode.End;
            var value = UiKit.Label(id != "" ? Cloud.FriendCode(id) : "--------", 26, id != "" ? UiKit.TEXT : UiKit.TEXT_DIM, "number");
            value.name = "PlayerIdValue";
            value.style.unityTextAlign = TextAnchor.MiddleLeft;     // vertical_alignment CENTER
            box.AddChild(value);
            var copy = UiKit.Button("COPY", 18, "light", new Vector2(130f, UiKit.TOUCH_MIN));
            copy.name = "CopyId";
            copy.Disabled = id == "";
            copy.Pressed += () =>
            {
                if (Services.TryGet(out IPlatform platform))
                    platform.ClipboardSet(id);
                copy.text = "COPIED";
            };
            box.AddChild(copy);
            string kept = cloud != null && cloud.Restore != null && cloud.Restore.Enabled()
                ? "A guest profile kept on this phone: a reinstall on it brings your progress back, under a new ID"
                : "A guest profile: your progress is kept only on this phone";
            body.AddChild(panel.Plate("Player ID", box, kept + ". Friends add you by this ID"));
            InboxHooks.AddSettingsRow(panel);       // SUPPORT (not in Godot)
            body.AddChild(UiKit.Spacer(4f));
            body.AddChild(UiKit.Section("TOOLS"));
            body.AddChild(panel.CacheRow());
            var links = new UiBox(false) { name = "AccountLinks" };
            links.Separation = 30;
            if (panel.InMatch)
            {
                var note = UiKit.Label("DELETE MY DATA: IN THE LOBBY", 16, UiKit.TEXT_DIM, "bold");
                note.name = "DeleteNote";
                note.style.unityTextAlign = TextAnchor.MiddleLeft;  // vertical_alignment CENTER
                UiLayout.SetSizeFlagsVertical(note, UiLayout.SIZE_FILL);
                links.AddChild(note);
            }
            else
                links.AddChild(Link("Delete my data", "DeleteData", () => AskDelete(panel)));
            var gap = new VisualElement();
            UiLayout.SetSizeFlagsHorizontal(gap, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetMouseFilter(gap, UiLayout.MOUSE_FILTER_IGNORE);
            links.AddChild(gap);
            links.AddChild(Link("Terms of Use", "TermsLink", () => panel.OpenDoc("TERMS OF USE", Login.TermsSections())));
            links.AddChild(Link("Privacy Policy", "PrivacyLink", () => panel.OpenDoc("PRIVACY POLICY", Login.PrivacySections())));
            panel.SetFooter(links);
        }

        /// <summary>link: "A link along the bottom: light underlined text, a full touch target tall." 18 px semi, the
        /// text at 88 % (the accent while pressed), 6 px either side; its underline 1.5 px, 3 px under the baseline of
        /// the centred line, as wide as the text, the accent while pressed, else the text colour at 60 %. A tap plays
        /// "ui_click" (-4 dB) and runs `open`.</summary>
        public static UiButton Link(string text, string nodeName, Action open)
        {
            var b = new UiButton { name = nodeName };
            b.text = text;
            b.focusable = false;   // focus_mode = FOCUS_NONE
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            b.AddThemeFontOverride("semi");
            b.AddThemeFontSizeOverride(18);
            foreach (var st in new[] { "font_color", "font_hover_color", "font_focus_color" })
                b.AddThemeColorOverride(st, UiColor.WithAlpha(UiKit.TEXT, 0.88f));
            foreach (var st in new[] { "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(st, UiKit.ACCENT);
            var pad = new StyleBoxEmpty { ContentMarginLeft = 6f, ContentMarginRight = 6f };
            foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(st, pad);
            float w = UiKit.StringWidth("semi", text, 18);
            float height = UiKit.Ascent("semi", 18) + UiKit.Descent("semi", 18);    // Font.get_height
            float descent = UiKit.Descent("semi", 18);
            b.Draw += mgc =>
            {
                var size = b.Size;
                float y = (size.y + height) * 0.5f - descent + 3f;
                float x = (size.x - w) * 0.5f;
                linkCanvas.DrawLine(new Vector2(x, y), new Vector2(x + w, y), b.IsPressed() ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.TEXT, 0.6f), 1.5f);
                linkCanvas.Paint(mgc);
            };
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                open?.Invoke();
            };
            return b;
        }

        // ---------------------------------------------------------------- DELETE MY DATA

        /// <summary>ask_delete: "DELETE MY DATA asks twice (the second time naming the player ID), then deletes
        /// (run_delete). The first question says what becomes of the money (DeleteMoney: money_now) and, while this
        /// account's recovery code is still kept on this phone, offers SAVE RECOVERY CODE (SaveRecovery: show_code)
        /// before DELETE." Both questions' OK is red. (Server: the registered ServerApi; none: no word on the money.)
        /// </summary>
        public static void AskDelete(SettingsPanel panel)
        {
            Cloud mine = CloudOrNull();
            string me = mine != null ? mine.MyId ?? "" : "";
            ServerApi server = Services.TryGet(out ServerApi s) ? s : null;
            string code = server != null ? server.KeptRecovery(me, server.RecoveryPath) : "";
            UiBox col = panel.Ask("DELETE MY DATA", DELETE_TEXT, "DELETE", () =>
            {
                Cloud cloud = CloudOrNull();
                string id = cloud != null ? cloud.MyId ?? "" : "";
                string who = id != "" ? GStr.Format("Your player ID %s", Cloud.FriendCode(id)) : "Your profile";
                panel.Ask("ARE YOU SURE?", GStr.Format(SURE_TEXT, who), "DELETE FOREVER", () => RunDelete(panel), true);
            }, true);
            string note = DeleteMoneyNote.Now(server, me, code != "");
            if (note == "" || col == null)
                return;
            var row = col.childCount > 0 ? col[col.childCount - 1] as UiBox : null;     // the question's buttons' row
            var l = UiKit.Label(note, 17, UiKit.ACCENT, "bold");
            l.name = "DeleteMoney";
            l.style.whiteSpace = WhiteSpace.Normal;                     // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(l, new Vector2(540f, 0f));
            l.style.width = 540f;                                       // a wrapped Label is as wide as its minimum
            AboveRow(col, row, l);
            if (code != "" && row != null)
            {
                var save = UiKit.Button("SAVE RECOVERY CODE", 18, "primary", new Vector2(250f, 50f));
                save.name = "SaveRecovery";
                save.Pressed += () => ShowCode(panel, code);
                row.Insert(1, save);                                    // CANCEL, SAVE RECOVERY CODE, DELETE
                row.Sort();
            }
        }

        /// <summary>show_code: "SAVE RECOVERY CODE (DELETE MY DATA's first question): the recovery code kept on this
        /// phone, big (DeleteRecoveryCode), to write down; I SAVED IT asks DELETE MY DATA again, CANCEL closes it. The
        /// code stays kept (the COINS page shows it until its own I SAVED IT; DELETE drops it)."</summary>
        public static void ShowCode(SettingsPanel panel, string code)
        {
            UiBox col = panel.Ask("RECOVERY CODE", DeleteMoneyNote.CODE_TEXT, "I SAVED IT", () => AskDelete(panel));
            if (col == null)
                return;
            var l = UiKit.Label(code, 34, UiKit.TEXT, "number");
            l.name = "DeleteRecoveryCode";
            l.style.unityTextAlign = TextAnchor.MiddleCenter;           // horizontal_alignment CENTER
            AboveRow(col, col.childCount > 0 ? col[col.childCount - 1] as UiBox : null, l);
        }

        /// <summary>A question's extra line, right above its buttons' row (`row`; none: at its end).</summary>
        static void AboveRow(UiBox col, UiBox row, VisualElement line)
        {
            if (row != null)
                col.Insert(col.IndexOf(row), line);
            else
                col.Add(line);
            col.Sort();
        }

        /// <summary>run_delete: "The deletion behind its waiting screen, then the notice whose OK opens the guest login."
        /// Its first part runs now (to its first wait: with nothing to wait for, forget_everything too); the app's frame
        /// loop steps the rest (Step).</summary>
        public static DeleteRun RunDelete(SettingsPanel panel)
        {
            var run = new DeleteRun(panel);
            running = run;
            run.Begin();
            return run;
        }

        /// <summary>The Pump's step (AppRoot's RegisterUi: Pump.Add), once a frame for the app's life: DELETE MY DATA's
        /// run between its awaits while one runs (RunDelete). Godot's awaits are the SceneTree's timers, which outlive the
        /// panel and its scene: a scene change during the run (lobby.gd close_layers leaves a busy panel to it: a match
        /// was found) frees the panel, and the run stops at its next is_instance_valid(panel), the files erased first when
        /// that comes after FLUSH_S. Allocates nothing but at the run's steps (forget_everything, erase_files, the
        /// notice).</summary>
        public static void Step(double delta)
        {
            var run = running;
            if (run != null && !run.Step(delta) && running == run)
                running = null;
        }

        /// <summary>Whether DELETE MY DATA's run is under way (Step still has its awaits to count down).</summary>
        public static bool Deleting => running != null;

        /// <summary>Tests: no run under way.</summary>
        public static void ResetForTests() => running = null;

        /// <summary>done_text: "What the notice after the deletion says: everything on the phone is gone, whether the
        /// relay was asked to delete its copies (else when the relay deletes them by itself: Cloud.RELAY_KEEP_DAYS), and,
        /// when the game's server did not say it deleted the restore copy, that it is asked again." (The words are the
        /// port's: "your data", not Godot's "everything": a request the server still owes an answer for stays until it has
        /// come; the relay is "the server for friends and chat".)</summary>
        public static string DoneText(bool told, bool copyTold = true) => DoneText(told, copyTold, true);

        /// <summary>DoneText with the port's own case: `allGone` false (the erase left a file it deletes: Left) begins
        /// with LEFT_TEXT instead of "Your data on this phone is deleted".</summary>
        public static string DoneText(bool told, bool copyTold, bool allGone)
        {
            string later = copyTold ? "" : " The game's server did not confirm that it deleted the copy that can bring "
                + "your progress back after a reinstall: the game asks again the next time it is online, and never takes that "
                + "copy back on this phone.";
            string unreached = GStr.Format("The server for friends and chat could not be reached. If this phone was ever online, "
                + "that server deletes your old player card and messages by itself once they are %d days old (your card is "
                + "renewed only while you are online).", Cloud.RELAY_KEEP_DAYS);
            const string asked = "server for friends and chat was asked to delete your player card, friend requests and messages.";
            if (!allGone)
                return LEFT_TEXT + (told ? " The " + asked : " " + unreached) + later;
            return "Your data on this phone is deleted" + (told ? ", and the " + asked : ". " + unreached) + later;
        }

        /// <summary>_erasing_screen: "The waiting screen over the panel (node "Erasing"): a dark box with the title, a
        /// line that says what happens (EraseText) and an OK (EraseOk) hidden until the end."</summary>
        static VisualElement ErasingScreen(SettingsPanel panel, out Label text, out UiButton ok)
        {
            var layer = new VisualElement { name = "Erasing" };
            UiKit.FullRect(layer);
            UiLayout.SetMouseFilter(layer, UiLayout.MOUSE_FILTER_STOP);
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.74f) };
            UiKit.FullRect(shade);
            layer.Add(shade);
            var center = new UiCenter();
            UiKit.FullRect(center);
            layer.Add(center);
            var box = UiKit.Panel(new Color(0.085f, 0.08f, 0.075f, 0.98f), 12, 1);
            center.Add(box);
            var v = new UiBox(true);
            v.Separation = 16;
            box.AddChild(v);
            v.AddChild(UiKit.Section("DELETE MY DATA", 24));
            text = UiKit.Label("", 19, UiKit.TEXT, "semi");
            text.name = "EraseText";
            text.style.whiteSpace = WhiteSpace.Normal;                  // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(text, new Vector2(560f, 0f));
            text.style.width = 560f;                                    // a wrapped Label is as wide as its minimum
            v.AddChild(text);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            ok = UiKit.Button("OK", 20, "primary", new Vector2(200f, UiKit.TOUCH_MIN));
            ok.name = "EraseOk";
            UiLayout.SetVisible(ok, false);
            row.AddChild(ok);
            v.AddChild(row);
            panel.Add(layer);
            return layer;
        }

        /// <summary>forget_everything: "Forgets this player everywhere the game can (DELETE MY DATA): the relay's copies
        /// and the identity (Cloud.forget_me; PLAY WITHOUT INTERNET's copy of it too), then the game's memory as on a new
        /// install: settings, profile (the guest login comes back), HUD layout, the chats and the session's choices. The
        /// files are erase_files'. Returns whether the relay was told. The game's server: a PAID CUSTOM room not started
        /// yet is called off first (its fees back), then all this phone knew of it goes (ServerApi.forget: the coins shown,
        /// the recovery code kept here)." Game.lan, Game.session and Game.match_notice: see the class. Game.hud_layout =
        /// {}: GameState.HudLayout (the default HUD from now on, not only after a restart: a later save of the HUD editor
        /// would write the old one back).
        /// The port's own: the crash reports' log, the reports not sent yet and the running marker's tail
        /// (ICrashReports.Forget: the switch's position kept for EraseAll).</summary>
        public static bool ForgetEverything()
        {
            bool told = false;
            if (Services.TryGet(out ServerApi server))
            {
                server.DropPaid();
                server.Forget();
            }
            Cloud cloud = CloudOrNull();
            if (cloud != null)
                told = cloud.ForgetMe();
            Lan.Of(NetVoice.GameLan?.Invoke())?.ForgetMe();
            if (Services.TryGet(out GameState game))
            {
                game.Profile = GameState.DefaultProfile();
                game.HudLayout = new GDict();
                game.LastResult = new GDict();
                game.Practice = false;
                game.Online = false;
                game.RoomRules = new GDict();
                game.ResetSettings();
            }
            WolfArena.Game.Arena.GameSession = null;
            WolfArena.Game.Arena.MatchNotice = new List<object>();
            // The crash reports: no line logged before this goes into a report or the running marker.
            if (Services.TryGet(out ICrashReports crash))
                crash.Forget();
            // The chats: an empty store that is not read from the file again (erase_files deletes it).
            NetChat.ForgetAll();
            return told;
        }

        /// <summary>erase_files: "Deletes the game's files under `root` (user:// in the game): every file at its top
        /// level that a save, its .bak / .tmp or the identity key is kept in (profile, settings, HUD layout, chats), and
        /// what CLEAR CACHE deletes (shader caches, old logs). Returns how many files went." Through the store's Remove
        /// (a store that writes nothing in this run removes nothing either).</summary>
        public static int EraseFiles(IFileStore files, string root = "user://") => EraseFiles(files, root, false);

        // (`profileStays`: EraseAll's, whose last file the profile is)
        static int EraseFiles(IFileStore files, string root, bool profileStays)
        {
            if (files == null)
                return 0;
            int n = 0;
            foreach (string f in files.List(root) ?? Array.Empty<string>())
            {
                string path = CacheCleaner.Join(root, f);
                if (SAVE_EXTENSIONS.Contains(Extension(f)) && !(profileStays && IsProfile(path)) && files.Remove(path))
                    n++;
            }
            n += CacheCleaner.Scan(files, root).files.Count;
            CacheCleaner.Clear(files, root);
            return n;
        }

        /// <summary>DELETE MY DATA's files, FLUSH_S after forget_everything (run_delete's erase_files()), with the data
        /// lane's carry-over steps in the order its rules ask (Tools/ported_from/data.txt, rules 2 and 3): erase_files,
        /// the quarantine copies of the saves (CarryOver.EraseCopies), GameState.AfterDeleteMyData (a save kept read-only
        /// and now gone is written again as on a first run), and last the snapshot of the Godot files (CarryOver.EraseSnapshot:
        /// godot_snapshot_* with its late and half-made copies; its marker stays). Then what is still there (Left): a file the
        /// first start could not copy is held back from every deletion until the snapshot is gone (FileStore.LeftOut), and it
        /// is the player's as the others are: a key file that stayed could give the deleted account back, a chat file its
        /// chats. And the profile last of all: with it gone the next start is the guest login, which says that nothing of the
        /// player is left, so a run that ends in the middle of this (the phone ended the app) shows him at the next start, and
        /// he can ask again. Returns how many files went.
        /// The usec lane: an account whose key is in the phone's key store has a note among the saves; the key goes
        /// with it (IdentityKeys.NotedAlias before the files, IdentityKeys.Erase after them), and so does every other
        /// of the game's keys there. Without a note or the key store's switch the store is not asked. The port's
        /// own: the crash reports' ICrashReports.AfterDeleteMyData (a player's OFF and this run's marker written again at
        /// the next frame, once Left has looked).</summary>
        public static int EraseAll(IFileStore files)
        {
            if (files == null)
                return 0;
            string noted = IdentityKeys.NotedAlias(files);
            int n = EraseFiles(files, "user://", true);
            n += CarryOver.EraseCopies(files);
            if (Services.TryGet(out GameState game))
                game.AfterDeleteMyData();
            if (Services.TryGet(out ICrashReports crash))
                crash.AfterDeleteMyData();
            n += CarryOver.EraseSnapshot(files);
            foreach (string path in Left(files))
            {
                if (!IsSnapshot(path.Substring(path.LastIndexOf('/') + 1)) && !IsProfile(path) && files.Remove(path))
                    n++;
            }
            IdentityKeys.Erase(files, noted);
            if (files.Remove(GameState.PROFILE_PATH + ".bak"))
                n++;
            if (files.Remove(GameState.PROFILE_PATH))
                n++;
            CarryOver.EraseCopies(files);           // (what the lobby says of a save that could not be read goes with the save)
            game?.AfterDeleteMyData();
            return n;
        }

        /// <summary>The profile's file or its .bak (either is the player at the next start: GameState.LoadProfile).</summary>
        static bool IsProfile(string path) => string.Equals(path, GameState.PROFILE_PATH, StringComparison.Ordinal)
            || string.Equals(path, GameState.PROFILE_PATH + ".bak", StringComparison.Ordinal);

        /// <summary>The port's own (the notice never says a file is deleted that is still there): what of the files
        /// DELETE MY DATA deletes is under `root` now: a file at the top with a save's extension (SAVE_EXTENSIONS), a
        /// quarantine copy (CarryOver.IsCopy), what CLEAR CACHE would delete, the Godot game's last log (CLEAR CACHE leaves
        /// it to the engine that writes it: here none does), and an entry at the top named SNAPSHOT_PREFIX... in any letter
        /// case (on a store that is a folder on the disk). A folder that cannot be read counts as left (nothing shows it is
        /// empty). Kept by design, so never in it: restore_forget.owed (the forgets the game's server still owes:
        /// DeviceRestore), the snapshot's marker, files the game does not write.</summary>
        public static List<string> Left(IFileStore files, string root = "user://")
        {
            var left = new List<string>();
            if (files == null)
                return left;
            try
            {
                foreach (string f in files.List(root) ?? Array.Empty<string>())
                {
                    if (SAVE_EXTENSIONS.Contains(Extension(f)) || CarryOver.IsCopy(f))
                        left.Add(CacheCleaner.Join(root, f));
                }
                left.AddRange(CacheCleaner.Scan(files, root).files);
                string log = CacheCleaner.Join(CacheCleaner.Join(root, CacheCleaner.LOG_DIR), CacheCleaner.CURRENT_LOG);
                if (files.Exists(log))
                    left.Add(log);
                string abs = files.Abs(root);
                if (!string.IsNullOrEmpty(abs) && Directory.Exists(abs))
                {
                    var snapshots = new List<string>();
                    foreach (string entry in Directory.GetFileSystemEntries(abs))
                    {
                        string name = Path.GetFileName(entry);
                        if (IsSnapshot(name))
                            snapshots.Add(CacheCleaner.Join(root, name));
                    }
                    snapshots.Sort(StringComparer.Ordinal);
                    left.AddRange(snapshots);
                }
            }
            catch (Exception)
            {
                left.Add(root);
            }
            return left;
        }

        /// <summary>Whether a name at the top of the files folder is a snapshot's (SNAPSHOT_PREFIX, in any letter case).</summary>
        static bool IsSnapshot(string name) => name.StartsWith(SNAPSHOT_PREFIX, StringComparison.OrdinalIgnoreCase);

        /// <summary>String.get_extension: what follows the name's last ".", "" without one.</summary>
        static string Extension(string name)
        {
            int dot = name.LastIndexOf('.');
            return dot < 0 ? "" : name.Substring(dot + 1);
        }

        /// <summary>
        /// run_delete between its awaits. Begin runs to the first one. The waits are the tree's timers (SceneTreeTimer:
        /// its time left less each frame's delta, its timeout once that is 0 or less), counted down by Step, which the
        /// app's frame loop calls once a frame (SettingsAccount.Step, App's Pump: it goes on across a scene change, as
        /// the SceneTree's timers do): a timer made by Begin from the next Step on, one made at a timeout from the Step
        /// after (Godot leaves a timer added during its timers' pass to the next frame). Where Godot returns because the
        /// panel was freed (is_instance_valid), the run stops once the panel is out of every live UI (its scene's
        /// document went, or it was taken out of its parent): after the relay's wait before anything is forgotten, after
        /// FLUSH_S once the files are erased, with no notice.
        /// </summary>
        public sealed class DeleteRun
        {
            const double WAIT_STEP_S = 0.25;      // create_timer(0.25)

            readonly SettingsPanel panel;
            Label text;
            UiButton ok;
            Cloud cloud;
            ServerApi server;                     // whose paid room is called off first (null: no server's client)
            bool relayWait;
            bool cupsLeft;                        // out of every cup that has not begun, or there is none
            bool copyAnswered;                    // copy[0]: the server answered (or there was nothing to ask)
            bool copyTold = true;                 // copy[1]: it confirmed
            bool told;                            // forget_everything(): the relay was told
            double waited;
            double timeLeft;                      // the timer awaited now
            bool flushing;                        // the relay's deletes go out (FLUSH_S) before the files go
            bool leaving;                         // the notice's OK was pressed: the login is on its way

            internal DeleteRun(SettingsPanel panel)
            {
                this.panel = panel;
            }

            /// <summary>False once the run is over (the notice is up, or the panel is gone).</summary>
            public bool Running { get; private set; }

            /// <summary>The erasing screen's text (EraseText) and OK (EraseOk).</summary>
            public Label Text => text;
            public UiButton Ok => ok;

            /// <summary>Whether the erase left a file it deletes (Left), once it ran.</summary>
            public bool AllGone { get; private set; } = true;

            internal void Begin()
            {
                Running = true;
                panel.Busy = true;
                ErasingScreen(panel, out text, out ok);
                cloud = CloudOrNull();
                // The port's own: the paid room first (its /cancel or /leave goes before the restore's call), while the key that
                // signs it is still here.
                if (Services.TryGet(out server))
                    server.DropPaid();
                CupsHooks.LeaveAll(() => cupsLeft = true);
                // The port's own: a search on the match server ends now, and is told so while the key can still sign it.
                LobbyHooks.Online?.CancelSearch();
                // (a team member's goes on until its leader stops it: out of the team now, not only with ForgetMe after the wait)
                if (cloud != null && LobbyHooks.Online?.SearchKind() == "group" && !cloud.InRoom())
                    cloud.LeaveGroup();
                // First the restore stops (no save of this account may follow) and the game's server deletes this phone's
                // restore copy, so the progress does not come back after a reinstall: signed now, while the key is still
                // here (kept and sent again later while not confirmed: DeviceRestore.forget).
                copyAnswered = cloud == null;
                if (cloud != null)
                {
                    if (cloud.Restore != null)
                    {
                        cloud.Restore.Forget(cloud, toldCopy =>
                        {
                            copyAnswered = true;
                            copyTold = toldCopy;
                        });
                    }
                    else
                        copyAnswered = true;      // (no restore here: nothing filed, as a restore that is off answers)
                }
                relayWait = cloud != null && (cloud.MyId ?? "") != "" && cloud.Status != "online";
                if (relayWait)
                {
                    // The relay is still connecting (or there is no internet): wait a little for it, with nobody able to
                    // reach this player meanwhile (a challenge or request is turned away).
                    // (Not as Godot, which changes the two settings: a run cut short would leave them so.)
                    cloud.TurnAway(true);
                    text.text = "Reaching our server to delete your player card...";
                }
                else if (CallingOff())
                    text.text = CALL_OFF_TEXT;
                else if (!cupsLeft)
                    text.text = CUP_LEAVE_TEXT;
                waited = 0.0;
                if (Waits())
                    timeLeft = WAIT_STEP_S;
                else
                    Delete();
            }

            bool Waits() => (waited < RELAY_WAIT_S && ((relayWait && cloud.Status != "online") || !copyAnswered)) || (waited < CALL_OFF_WAIT_S && (CallingOff() || !cupsLeft));

            /// <summary>The /cancel or /leave of a paid room has no answer yet.</summary>
            bool CallingOff() => server != null && server.CallingOff;

            /// <summary>One frame of `delta` seconds; false once the run is over.</summary>
            public bool Step(double delta)
            {
                if (!Running)
                    return false;
                timeLeft -= delta;
                if (timeLeft > 0.0)
                    return true;
                if (!flushing)
                {
                    waited += WAIT_STEP_S;
                    if (Waits())
                    {
                        timeLeft = WAIT_STEP_S;
                        return true;
                    }
                    if (Gone())
                    {
                        LetIn();
                        return Running = false;
                    }
                    Delete();
                    return true;
                }
                Finish();
                return false;
            }

            /// <summary>The panel was freed: it is on no live UI any more (VisualElement.panel: its scene's document
            /// went with the scene, or the panel was taken out of its parent).</summary>
            bool Gone() => panel.panel == null;

            /// <summary>The run is over: challenges and requests are the settings' own matter again.</summary>
            void LetIn()
            {
                if (cloud != null)
                    cloud.TurnAway(false);
            }

            void Delete()
            {
                text.text = "Deleting your data...";
                told = ForgetEverything();
                flushing = true;
                timeLeft = FLUSH_S;               // the relay's deletes go out meanwhile
            }

            void Finish()
            {
                Running = false;
                LetIn();
                Services.TryGet(out IFileStore files);
                EraseAll(files);
                AllGone = files != null && Left(files).Count == 0;      // (no files folder in this run: nothing was erased)
                if (Gone())
                    return;
                text.text = DoneText(told, copyAnswered && copyTold, AllGone);
                UiLayout.SetVisible(ok, true);
                ok.Pressed += () =>
                {
                    // Once: Godot's change_scene_to_file changes the scene at the frame's end, before another press
                    // comes; the login's scene loads over several frames here.
                    if (leaving)
                        return;
                    leaving = true;
                    panel.Busy = false;
                    if (Services.TryGet(out ISceneFlow flow))
                        flow.GotoLogin();
                };
            }
        }
    }
}
