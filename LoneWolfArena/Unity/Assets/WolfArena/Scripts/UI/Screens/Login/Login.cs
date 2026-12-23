using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/login.gd (pin 19eeff1), class Login: "The guest login and the first profile setup
    /// (scenes/login.tscn). Game.goto_login() starts a session here until the player has passed it
    /// (profile.guest_ok); returning players go straight to the lobby.
    /// 1. GUEST LOGIN: the key art with a slow push-in and the logo small in the top-right corner, where the boot
    ///    screen has them, PLAY AS GUEST, the note that guest progress lives only on this phone, and the consent
    ///    line whose Terms of Use and Privacy Notice open as in-game popups (no web links; nothing on this screen
    ///    goes online). The version small in the top-left corner (the only screen that shows it).
    /// 2. CREATE PROFILE (first time only): the name [...], a profile picture [...], a name card [...], a live
    ///    preview of the card and the player ID, made on the phone (Cloud.prepare_identity). CONFIRM writes name,
    ///    name_set, guest_ok, avatar and banner (create_profile), shows WELCOME and goes to the lobby [...]
    /// Android back closes a popup, takes the profile step back to the guest step and on the guest step asks before
    /// quitting. The Privacy Notice states what scripts/cloud.gd and autoload/game.gd really do: change it together
    /// with them (tests/login_check.gd holds the two together)." The port's two texts are its own, short enough to be
    /// read: the words of LoneWolfArena/legal/, which the download site shows too (PrivacySections, TermsSections;
    /// LoginTests holds them to those files and to the game).
    /// Built in code by the Login scene's entry (App LoginEntry), which calls Process once a frame. This file is the
    /// guest login (step 1) with its popups (the Terms of Use, the Privacy Notice, the quit dialog:
    /// LobbyDialogs.QuitPopup); Login.Profile.cs is the profile step (step 2: _open_profile through _welcome, CONFIRM
    /// and create_profile). LOADING opens this screen once the lobby, where the login goes on to, is in too
    /// (GameScenes.WayOnFromLoading). Node names as login.gd's: GuestButton, TermsLink, PrivacyLink, Modal, Close,
    /// ModalOk, DocScroll, QuitDialog, QuitCancel, QuitConfirm; ProfileStep, ProfileBox, BackButton, NameField,
    /// NameRandom, NameHint, PickTabs (TabPictures, TabCards), Avatars (Avatar_&lt;id&gt;), Banners (Banner_&lt;id&gt;),
    /// NameCard, PlayerId, GuestBadge, ConfirmButton, Welcome. Log markers (GameMarks): "login ready", "ui guest",
    /// "profile setup", "ui name_field", "ui confirm", "profile created", "profile restored".
    /// </summary>
    public sealed partial class Login : VisualElement
    {
        // Under PLAY AS GUEST: guest progress lives only on this phone, unless the game's server keeps an encrypted
        // restore copy (DeviceRestore: Android 8 or newer, the build allows it), then a reinstall brings it back.
        public const string GUEST_NOTE = "Guest progress is saved only on this phone. Uninstalling the game or clearing its data deletes it.";
        public const string GUEST_NOTE_BACK = "Guest progress is saved on this phone. Reinstall the game on it and your progress comes back.";
        public const string NAME_HINT = "Up to 14 letters or digits (spaces and . _ - too). Other players see it in matches.";
        public const string NAME_EMPTY = "TYPE A NAME OR TAP RANDOM";
        // An outfit portrait's head and shoulders (bundle_<id>.png is 300 x 400; from its top-left corner, as
        // Godot's Rect2): a profile picture that has no drawn art of its own.
        public static readonly Rect PORTRAIT_CROP = new Rect(88f, 2f, 104f, 104f);
        public const float COL_W = 576f;                                 // the profile step's left column (name, pictures, cards)
        public static readonly Vector2 CARD = new Vector2(600f, 200f);   // the name card preview (the banners' 3:1)
        public const float BOX_H = 720f;
        public static readonly Vector2 TILE = new Vector2(86f, 86f);           // a profile picture (6 a row fill COL_W)
        public static readonly Vector2 BANNER_TILE = new Vector2(186f, 62f);   // a name card (3 a row)

        /// <summary>_ready's cut in: the near-black Fade over the screen, its color:a tweened from 1 to 0 over 0.35 s.</summary>
        public static readonly Color FADE_COLOR = new Color(0.02f, 0.02f, 0.03f, 1f);
        public const float FADE_S = 0.35f;

        /// <summary>_build_guest: the guest step comes in after 0.12 s, its modulate:a from 0 to 1 over 0.3 s.</summary>
        public const float GUEST_DELAY_S = 0.12f;
        public const float GUEST_FADE_S = 0.3f;

        /// <summary>_open_doc's fade in: modulate:a from 0 to 1 over 0.15 s.</summary>
        public const float DOC_FADE_S = 0.15f;

        /// <summary>_process: "the boot screen's slow push-in on the hero": the key art grows by 3.5 % over 12 s
        /// about 36 % across and 42 % down it, then stays.</summary>
        public const double PUSH_IN = 0.035;
        public const double PUSH_IN_S = 12.0;
        public static readonly Vector2 PUSH_PIVOT = new Vector2(0.36f, 0.42f);

        /// <summary>_ready: Audio.play_music("lobby_music", -4.0).</summary>
        public const string MUSIC = "lobby_music";
        public const double MUSIC_DB = -4.0;

        /// <summary>_confirm_quit's line under QUIT THE GAME?</summary>
        public const string QUIT_TEXT = "Come back any time to create your profile.";

        /// <summary>The day of both texts: it changes with every change of theirs (LoneWolfArena/legal/README.txt).</summary>
        public const string TEXTS_DATE = "23 December 2026";

        // What only the servers decide of the times the two texts state (server/dl/test/legal.test.mjs holds the files to
        // the servers' own constants, LoginTests these to the files): a report is kept 90 days (server/src/reports.js
        // REPORTS_KEEP_D), a crash report 30 (server/backup/src/prune.js SAMPLES_DAYS), an address' scrambled code 2
        // (server/src/config.js IP_KEEP_DAYS), the weekly copy 8 weeks (server/backup/src/snapshot.js KEEP_DAYS), an
        // automatic ban 1 day, the next 7 (server/match/src/core/anticheat.js BAN.DAYS).
        public const long REPORT_DAYS = 90;
        public const long CRASH_DAYS = 30;
        public const long ADDRESS_DAYS = 2;
        public const long BACKUP_WEEKS = 8;
        public const long BAN_DAYS_FIRST = 1;
        public const long BAN_DAYS_NEXT = 7;

        /// <summary>Who buys coins, plays in paid rooms and withdraws: the server's "adult" (ServerApi's words for it say it too).</summary>
        public const long ADULT_AGE = 18;

        /// <summary>
        /// Where a player writes to ask or to complain: the address the Privacy Notice names (the download site's copy
        /// takes it from this line: server/dl/tools/legal_texts.mjs). EMPTY UNTIL IT IS DECIDED: the notice then names
        /// CONTACT_NONE, which is true of a test build only.
        /// </summary>
        public const string CONTACT = "";

        /// <summary>Who to ask while there is no address: whoever gave the player the test build.</summary>
        public const string CONTACT_NONE = "the person who gave you this test version";

        string step = "guest";            // "guest", "profile", "welcome"
        VisualElement modal;              // the open popup (Terms, Privacy, the quit dialog)
        double t;
        float zoom = 1f;                  // the key art's scale now (set again only when it changes)
        bool started;
        Vector2 viewport;
        UiTextureRect keyart;
        UiColorRect fade;
        VisualElement guestUi;
        UiButton guestBtn;

        /// <summary>get_tree().quit(): QUIT in the quit dialog (Application.Quit; tests put their own here).</summary>
        public Action QuitGame = Application.Quit;

        /// <summary>"guest", "profile" or "welcome" (_step).</summary>
        public string Step => step;

        /// <summary>The open popup (the Terms of Use, the Privacy Notice or the quit dialog); null: none.</summary>
        public VisualElement Modal => modal;

        /// <summary>The key art (null without its picture).</summary>
        public UiTextureRect KeyArt => keyart;

        /// <summary>The near-black cut in over everything ("Fade").</summary>
        public UiColorRect Fade => fade;

        /// <summary>The guest step ("GuestStep").</summary>
        public VisualElement GuestStep => guestUi;

        /// <summary>PLAY AS GUEST ("GuestButton").</summary>
        public UiButton GuestButton => guestBtn;

        // ---------------------------------------------------------------- the texts

        /// <summary>A part's lines, one under the other; an empty one is left out.</summary>
        static string Lines(params string[] lines) => string.Join("\n", Array.FindAll(lines, l => l != ""));

        /// <summary>The automatic bans, said in both texts.</summary>
        static string Bans() => GStr.Format("The server bans cheating by itself: %d day, then %d days, then for good.",
            BAN_DAYS_FIRST, BAN_DAYS_NEXT);

        /// <summary>
        /// THE PRIVACY NOTICE as (heading, lines) parts, a paragraph a line; the first part, without a heading, is the line
        /// under the title. Word for word LoneWolfArena/legal/privacy_en.txt, which the download site shows too (LoginTests
        /// holds the two together); a change is made in both (LoneWolfArena/legal/README.txt). True to the game: what
        /// Save/, Net.Protocol/, Server/ and App/Platform/ keep and send and what the servers keep of it. Its numbers
        /// come from the classes that decide them. The sentence on a changed app is IntegrityReport's and stands there
        /// while a release sends that report. `contact` is where a player writes to (tests give one; "" names whoever gave
        /// the player the test build).
        /// </summary>
        public static List<(string title, string text)> PrivacySections(string contact = CONTACT)
        {
            return new List<(string, string)>
            {
                ("", TEXTS_DATE + ". New: how long we keep things."),
                ("WHO WE ARE", Lines(
                    "One private person in India makes and runs Wolf Arena (\"we\").",
                    "You play under a random player ID. We never ask for your real name, a password, e-mail or phone number.",
                    "No ads, no tracking, no selling of your data. The game does not read your location, contacts or camera.")),
                ("ON YOUR PHONE", Lines(
                    GStr.Format("Profile, settings, last %d matches, last coin orders, friends, blocked and recent players, waiting "
                        + "crash reports, a recovery code not saved yet, the secret key behind your player ID.",
                        (long)GameState.MAX_HISTORY),
                    GStr.Format("Your last %d messages with each friend, for %d hours.", NetChat.HISTORY_MAX, NetChat.CHAT_KEEP_HOURS),
                    "Not in phone backups.")),
                ("ON OUR SERVERS", Lines(
                    "Hosting companies (today Cloudflare) run them for us.",
                    "Account (player ID, name, public key, game version, first and last visit): for online play. No end date.",
                    GStr.Format("Player card, friend requests, your public room: so others find you. %d days at most after your last "
                        + "visit.", Cloud.RELAY_KEEP_DAYS),
                    "Locked copy of your progress, with a code made from your phone's device number: for a reinstall. Only this "
                        + "phone opens it. Until DELETE MY DATA.",
                    "Match results, fair-play score, bans: for fair matches. No end date.",
                    GStr.Format("Crash reports (phone model, memory, graphics, Android version, log lines; no name, no player ID): to "
                        + "repair the game. %d days. Settings, ONLINE turns them off.", CRASH_DAYS),
                    GStr.Format("Internet (IP) address: to stop abuse. Kept only as a scrambled code, %d days.", ADDRESS_DAYS),
                    GStr.Format("Weekly safety copy: in case a server breaks. %d weeks; coin history: no end date.", BACKUP_WEEKS))),
                ("WHAT OTHER PLAYERS SEE", Lines(
                    "Everyone online can see your player card (name, player ID, outfit, pictures, signature, level, last visit), "
                        + "whether you are in a match, your public room (name, rules, host), and your career unless you turn SHOW "
                        + "MY CAREER off.",
                    "So do not use your real name.")),
                ("MATCHES AND FAIR PLAY", Lines(
                    "Our match server plays every online match: it gets your name, player ID, outfit and moves, not your chat.",
                    "A match search sends the player IDs of your group, players you blocked and, if only friends may challenge you, "
                        + "your friends: for that search only.",
                    IntegrityReport.NoticeWords(),
                    Bans())),
                ("CHAT, VOICE AND REPORTS", Lines(
                    "Chat and voice are end-to-end encrypted: only the players they are for can read or hear them, we cannot. In "
                        + "a match that is your team; in a team match of only your group, both teams.",
                    "The microphone is off until you turn MIC on. Voice is never recorded.",
                    "Your last message to an offline friend waits about a day on our server.",
                    GStr.Format("REPORT sends us the player, where it happened, the reason, your words and, from a chat, their last "
                        + "%d lines. We keep it %d days and never tell them who sent it.", (long)ReportRules.LINES_MAX, REPORT_DAYS))),
                ("COINS AND PAYMENTS", Lines(
                    "We keep your coin history, orders, paid rooms and withdrawals (with the UPI ID you type). No end date.",
                    "You pay in your own UPI app. TranzUPI, the payment company, never gets your player ID; the game never sees "
                        + "your bank details.")),
                ("YOUR RIGHTS", Lines(
                    "See: your profile, HISTORY, TRANSACTIONS, MY REPORTS.",
                    "Correct: your name and card, in your profile.",
                    "Delete: DELETE MY DATA (Settings, ACCOUNT) clears this phone and, on our servers, your card, waiting messages "
                        + "and the copy of your progress. Use it before you give your phone away. Your account, coins, payments, match "
                        + "results, bans and reports stay, for payments and fair play.",
                    "Ask or complain: write to " + (contact != "" ? contact : CONTACT_NONE) + " with your player ID.",
                    GStr.Format("Under %d? Read this with your parents. Buying coins, paid rooms and withdrawing are for adults only.",
                        ADULT_AGE))),
            };
        }

        /// <summary>THE TERMS OF USE, as PrivacySections: word for word LoneWolfArena/legal/terms_en.txt. What they say of the
        /// coins is what the game's server does: the two wallets, the fee held, every fee back without a winner, a withdrawal
        /// checked and paid by hand.</summary>
        public static List<(string title, string text)> TermsSections()
        {
            return new List<(string, string)>
            {
                ("", "Wolf Arena, " + TEXTS_DATE + ". By playing you accept these terms."),
                ("PLAY FAIR", "No cheats, no changed game files, no tools that give you an edge. A match you tampered with does not "
                    + "count for you. " + Bans()),
                ("NAMES, CHAT AND VOICE", "Do not insult, threaten or pretend to be someone else. No spam. We can ban a player for it."),
                ("ONLINE PLAY", "It goes through our servers: it can be slow, stop, or drop a match. " + LobbyRules.PRACTICE_TITLE
                    + " works without them."),
                ("COINS AND DIAMONDS", Lines(
                    "Playing is free. Only PAID CUSTOM rooms ask an entry fee.",
                    "COINS pay that fee; you buy them with UPI. Our server holds the fee (coins first, then diamonds); the prize is "
                        + "paid in DIAMONDS.",
                    "If the match does not start or has no winner, every fee comes back. If you leave, do not come or cheat, you can "
                        + "lose yours.",
                    "Coins and diamonds cannot be sold, traded or passed to another player. We can correct a balance after a fault or "
                        + "abuse.")),
                ("WITHDRAWING", GStr.Format("Only diamonds can be withdrawn (1 diamond = Rs %d), and only after you have bought coins. "
                    + "We check each request and pay it by hand to your UPI ID. If we refuse it, the diamonds come back, with the "
                    + "reason.", ServerApi.DIAMOND_INR)),
                ("ADULTS ONLY", GStr.Format("Buying coins, PAID CUSTOM rooms and withdrawing are for adults (%d+).", ADULT_AGE)),
                ("YOUR PROGRESS", Lines(
                    GStr.Format("It is on your phone. On Android 8 or newer our server keeps a locked copy too, so a reinstall on the "
                        + "same phone within %d days brings it back, under a new player ID.", DeviceRestore.MAX_AGE_MS / (24 * 3600 * 1000)),
                    "Coins and diamonds are on our server. Only your recovery code (COINS, ACCOUNT) moves them to a new player ID: "
                        + "keep it safe and secret.")),
                ("AS IS", "The game comes as it is, without any warranty: it can have faults or be unavailable."),
                ("CHANGES", "These terms can change with a game update. The version in your game applies."),
            };
        }

        // ---------------------------------------------------------------- the scene

        /// <summary>
        /// _ready for a canvas of `viewport` (get_viewport_rect().size: UiRoot.CanvasSize): full screen, taking the
        /// touches (mouse_filter STOP), the backdrop and the guest step, the near-black Fade over them going clear
        /// over 0.35 s, and the lobby's music. "login ready" and where PLAY AS GUEST is ("ui guest") are logged on
        /// the first frame, once it is laid out (Process).
        /// </summary>
        public void Ready(Vector2 viewport)
        {
            this.viewport = viewport;
            name = "Login";
            var p = Profile();
            avatar = p != null ? GV.Str(p.Get("avatar")) : GV.Str(GameState.DEFAULT_PROFILE["avatar"]);
            banner = p != null ? GV.Str(p.Get("banner")) : GV.Str(GameState.DEFAULT_PROFILE["banner"]);
            UiKit.FullRect(this);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            BuildBackdrop();
            BuildGuest();
            fade = new UiColorRect { name = "Fade", Color = FADE_COLOR };
            fade.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(fade);
            Add(fade);
            UiKit.FadeOut(fade, FADE_S);
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayMusic(MUSIC, MUSIC_DB);
        }

        /// <summary>_mark_guest: "login ready", then where PLAY AS GUEST is (its middle), once laid out.</summary>
        void MarkGuest()
        {
            GameMarks.Mark("login ready");
            MarkUiLaidOut("guest", guestBtn);
        }

        /// <summary>game.gd mark_ui(what, c, c.size / 2.0) once `c` is laid out (at once when it is).</summary>
        static void MarkUiLaidOut(string what, VisualElement c)
        {
            var size = c.layout.size;
            if (size.x > 0f && size.y > 0f)
            {
                GameMarks.MarkUi(what, c, size * 0.5f);
                return;
            }
            EventCallback<GeometryChangedEvent> laidOut = null;
            laidOut = e =>
            {
                var s = e.newRect.size;
                if (!(s.x > 0f && s.y > 0f))
                    return;
                c.UnregisterCallback(laidOut);
                GameMarks.MarkUi(what, c, s * 0.5f);
            };
            c.RegisterCallback(laidOut);
        }

        /// <summary>_process: one frame of `delta` seconds: the key art's push-in (the scale is set again only while
        /// it grows), the player ID past the guest step (_update_id), then the screen's tweens (Godot steps a tree's
        /// tweens after its nodes' _process). The first frame logs the markers (_mark_guest), the first one after
        /// PLAY AS GUEST the profile step's (_mark_profile). Allocates nothing.</summary>
        public void Process(double delta)
        {
            if (!started)
            {
                started = true;
                MarkGuest();
            }
            if (markProfile)
            {
                markProfile = false;
                MarkProfile();
            }
            t += delta;
            if (keyart != null)
            {
                // the boot screen's slow push-in on the hero
                float z = (float)(1.0 + PUSH_IN * Clamp01(t / PUSH_IN_S));
                if (z != zoom)
                {
                    zoom = z;
                    keyart.style.scale = new Scale(new Vector2(z, z));
                }
            }
            if (step != "guest")
                UpdateId(delta);
            tweens.Step(delta);
        }

        /// <summary>The key art's scale now (_keyart.scale.x).</summary>
        public float KeyArtZoom => zoom;

        /// <summary>Android back (_notification NOTIFICATION_WM_GO_BACK_REQUEST): "closes the popup, goes from the
        /// profile step back to the guest step and asks before quitting on the guest step."</summary>
        public void GoBack()
        {
            if (modal != null)
                CloseModal();
            else if (step == "profile")
                BackToGuest();
            else if (step == "guest")
                ConfirmQuit();
        }

        void BuildBackdrop()
        {
            var bg = new UiColorRect { Color = new Color(0.06f, 0.05f, 0.08f) };
            bg.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(bg);
            Add(bg);
            var tex = UiKit.Texture("keyart_clean.jpg");
            if (tex != null)
            {
                keyart = UiKit.Cover(tex);
                // pivot_offset = size * (0.36, 0.42): where the push-in grows from
                keyart.style.transformOrigin = new TransformOrigin(Length.Percent(PUSH_PIVOT.x * 100f), Length.Percent(PUSH_PIVOT.y * 100f), 0f);
                Add(keyart);
            }
            var shade = UiKit.GradientRect(new[]
            {
                (0f, new Color(0f, 0f, 0f, 0.55f)), (0.26f, new Color(0f, 0f, 0f, 0f)), (0.5f, new Color(0f, 0f, 0f, 0f)),
                (0.76f, new Color(0f, 0f, 0f, 0.62f)), (1f, new Color(0f, 0f, 0f, 0.92f)),
            });
            UiKit.FullRect(shade);
            Add(shade);
        }

        // ---------------------------------------------------------------- guest login

        void BuildGuest()
        {
            guestUi = new VisualElement { name = "GuestStep", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(guestUi);
            Add(guestUi);
            // the boot screen's logo, at its place and size: small in the top-right corner
            var lg = Loading.MakeLogo("Logo", viewport);
            if (lg != null)
                guestUi.Add(lg);
            // "GuestColumn": 780 px wide in the middle, its foot 8 px over the screen's bottom edge, as tall as it
            // needs (anchors 0.5 / 1, offsets -390 / -8 / 390 / -8, grow_vertical BEGIN: it grows upwards)
            var col = new UiBox(true) { name = "GuestColumn", Alignment = UiBox.AlignmentMode.End };
            col.Separation = 8;
            UiKit.Anchor(col, 0.5f, 1f, 0.5f, 1f, -390f, -8f, 390f, -8f);
            col.style.top = StyleKeyword.Auto;
            col.style.marginTop = StyleKeyword.Null;
            col.pickingMode = PickingMode.Ignore;
            guestUi.Add(col);
            guestBtn = MakeGuestButton();
            col.AddChild(guestBtn);
            col.AddChild(UiKit.Spacer(4f));
            bool restore = Services.TryGet<IRestoreLink>(out var link) && link.Enabled();
            var note = UiKit.Shadowed(UiKit.Label(restore ? GUEST_NOTE_BACK : GUEST_NOTE, 18, new Color(1f, 1f, 1f, 0.88f), "semi"),
                new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.7f));
            note.name = "GuestNote";
            note.style.whiteSpace = WhiteSpace.Normal;              // autowrap_mode WORD_SMART
            note.style.unityTextAlign = TextAnchor.UpperCenter;     // horizontal_alignment CENTER
            col.AddChild(note);
            var consent = new UiBox(false) { name = "Consent", Alignment = UiBox.AlignmentMode.Center };
            consent.Separation = 0;
            consent.pickingMode = PickingMode.Ignore;
            // (not login.gd's "... accept the Terms of Use and the Privacy Notice": the notice tells, it is not a deal to accept)
            consent.AddChild(Plain("By playing you accept the "));
            consent.AddChild(Link("Terms of Use", "TermsLink", () => OpenDoc("TERMS OF USE", TermsSections())));
            consent.AddChild(Plain(". The "));
            consent.AddChild(Link("Privacy Notice", "PrivacyLink", () => OpenDoc("PRIVACY NOTICE", PrivacySections())));
            consent.AddChild(Plain(" says what we keep."));
            col.AddChild(consent);
            // The version, small in the top-left corner on a little dark plate (the only screen that shows it). In the
            // live-test build it ends in its marker, BuildInfo.LiveTestSuffix (LiveTestBuild.Label) [sp-release], in the
            // test-world build in TestWorldSuffix (TestWorldBuild.Label).
            var ver = UiKit.Label("v" + TestWorldBuild.Label(LiveTestBuild.Label(BuildInfo.Version)), 14, new Color(1f, 1f, 1f, 0.9f), "semi");
            ver.name = "Version";
            var plate = new StyleBoxFlat
            {
                BgColor = new Color(0.05f, 0.07f, 0.12f, 0.72f),
                ContentMarginLeft = 8f, ContentMarginRight = 8f, ContentMarginTop = 2f, ContentMarginBottom = 2f,
            };
            UiKit.SetLabelStyle(ver, plate);
            ver.style.position = Position.Absolute;   // position = (14, 10), as big as its text
            ver.style.left = 14f;
            ver.style.top = 10f;
            var corner = new VisualElement { name = "VersionCorner", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(corner);
            corner.Add(ver);
            guestUi.Add(corner);
            UiKit.KeepClearOfCutout(corner);
            UiKit.FadeIn(guestUi, GUEST_FADE_S, GUEST_DELAY_S);
        }

        /// <summary>_guest_button: "PLAY AS GUEST: the big yellow slab with the guest glyph before the caption
        /// (centred as one)."</summary>
        UiButton MakeGuestButton()
        {
            const string text = "PLAY AS GUEST";
            const int sizePx = 36;
            var b = UiKit.HeroButton(text, sizePx, new Vector2(480f, 84f));
            b.name = "GuestButton";
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_SHRINK_CENTER);
            b.Pressed += OpenProfile;
            var glyph = UiKit.Icon("v_guest", 46f, UiKit.INK);
            var cap = (Label)UiKit.Child(b, "Caption");
            float x0 = GuestGlyphX(UiKit.StringWidth("heavy", text, sizePx));
            UiKit.Anchor(glyph, 0f, 0f, 0f, 0f, x0, 19f, x0 + 46f, 19f + 46f);   // position (x0, 19), size 46
            b.Add(glyph);
            cap.style.unityTextAlign = TextAnchor.MiddleLeft;   // horizontal_alignment LEFT
            cap.style.left = x0 + 60f;                          // offset_left = x0 + 60
            return b;
        }

        /// <summary>Where the guest glyph starts in PLAY AS GUEST for a caption `textW` px wide: the glyph (46 px),
        /// 14 px and the caption centred as one in the slab left of its chevrons (480 - 84 * 0.25 px), roundf.</summary>
        public static float GuestGlyphX(float textW)
        {
            double avail = 480.0 - 84.0 * 0.25;
            return (float)Math.Round((avail - (46.0 + 14.0 + textW)) * 0.5, MidpointRounding.AwayFromZero);
        }

        /// <summary>_plain: the consent line's own words: 18 px semi, light, a dark shadow, a touch target tall.</summary>
        static Label Plain(string text)
        {
            var l = UiKit.Shadowed(UiKit.Label(text, 18, new Color(1f, 1f, 1f, 0.8f), "semi"), new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.7f));
            l.style.unityTextAlign = TextAnchor.MiddleLeft;    // vertical_alignment CENTER
            l.style.whiteSpace = WhiteSpace.Pre;               // one line, its last space kept before the link (NoWrap drops it)
            UiLayout.SetCustomMinimumSize(l, new Vector2(0f, UiKit.TOUCH_MIN));
            return l;
        }

        static readonly PolyCanvas linkCanvas = new PolyCanvas();

        /// <summary>_link: "A link in the consent line: accent text with an underline, a full touch target tall." A tap
        /// plays "ui_click" and opens `open`.</summary>
        static UiButton Link(string text, string nodeName, Action open)
        {
            var b = new UiButton { name = nodeName };
            b.text = text;
            b.focusable = false;   // focus_mode = FOCUS_NONE
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(18);
            foreach (var st in new[] { "font_color", "font_hover_color", "font_focus_color" })
                b.AddThemeColorOverride(st, UiKit.ACCENT);
            foreach (var st in new[] { "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(st, new Color(1f, 0.9f, 0.6f));
            b.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.6f));
            b.AddThemeConstantOverride("outline_size", 3);
            foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            float w = UiKit.StringWidth("bold", text, 18);
            float height = UiKit.Ascent("bold", 18) + UiKit.Descent("bold", 18);
            float descent = UiKit.Descent("bold", 18);
            b.Draw += mgc =>
            {
                var size = b.Size;
                DrawUnderline(linkCanvas, size, w, height, descent);
                linkCanvas.Paint(mgc);
            };
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                open();
            };
            return b;
        }

        /// <summary>The link's draw: a 1.5 px line in the accent (85 %) under the text, `w` wide and centred, 3 px under
        /// the baseline of a line `height` tall (its `descent` under the baseline) centred in a button of `size`.</summary>
        public static void DrawUnderline(PolyCanvas ci, Vector2 size, float w, float height, float descent)
        {
            float y = (size.y + height) * 0.5f - descent + 3f;
            float x = (size.x - w) * 0.5f;
            ci.DrawLine(new Vector2(x, y), new Vector2(x + w, y), UiColor.WithAlpha(UiKit.ACCENT, 0.85f), 1.5f);
        }

        // ---------------------------------------------------------------- the popups

        /// <summary>_open_doc: "Terms of Use / Privacy Notice: the lobby's popup look (light header strip with the X,
        /// the dark body), the text scrolling in the body, OK under it."</summary>
        public void OpenDoc(string title, List<(string title, string text)> sections)
        {
            CloseModal();
            modal = new VisualElement { name = "Modal" };
            UiLayout.SetMouseFilter(modal, UiLayout.MOUSE_FILTER_STOP);
            UiKit.FullRect(modal);
            Add(modal);
            fade.BringToFront();     // move_child(_fade, -1)
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.74f) };
            shade.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(shade);
            modal.Add(shade);
            var vs = viewport;
            float w = Mathf.Min(1000f, vs.x - 64f);
            float h = Mathf.Min(660f, vs.y - 40f);
            var frame = new UiBox(true);
            frame.Separation = 0;
            UiKit.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f, -w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f);
            modal.Add(frame);
            var head = UiKit.PopupHeader(title, 26, 54f);
            ((UiButton)UiKit.Child(head, "Close")).Pressed += CloseModal;
            frame.AddChild(head);
            var body = UiKit.PopupBody();
            UiLayout.SetSizeFlagsVertical(body, UiLayout.SIZE_EXPAND_FILL);
            frame.AddChild(body);
            var v = new UiBox(true);
            v.Separation = 12;
            body.AddChild(v);
            var scroll = new UiScroll { name = "DocScroll" };   // horizontal_scroll_mode DISABLED (the port's only mode)
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(scroll);
            v.AddChild(scroll);
            var text = new UiBox(true);
            UiLayout.SetSizeFlagsHorizontal(text, UiLayout.SIZE_EXPAND_FILL);
            text.Separation = 6;
            scroll.Add(text);
            AddDocSections(text, sections);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(200f, 56f));
            ok.name = "ModalOk";
            ok.Pressed += CloseModal;
            row.AddChild(ok);
            v.AddChild(row);
            UiKit.FadeIn(modal, DOC_FADE_S);
        }

        /// <summary>A document's parts in its column `text` (_open_doc's loop, and the settings' open_doc's): a titled one
        /// under a 4 px spacer and its section header (19), then a wrapped label in semi 18 for each of its lines (a titled
        /// one's white at 0.9, an untitled one's dim).</summary>
        internal static void AddDocSections(UiBox text, List<(string title, string text)> sections)
        {
            foreach (var s in sections)
            {
                if (s.title != "")
                {
                    text.AddChild(UiKit.Spacer(4f));
                    text.AddChild(UiKit.Section(s.title, 19));
                }
                foreach (string line in s.text.Split('\n'))
                {
                    var l = UiKit.Label(line, 18, s.title != "" ? new Color(1f, 1f, 1f, 0.9f) : UiKit.TEXT_DIM, "semi");
                    l.style.whiteSpace = WhiteSpace.Normal;     // autowrap_mode WORD_SMART
                    UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
                    text.AddChild(l);
                }
            }
        }

        /// <summary>_close_modal: the open popup goes.</summary>
        public void CloseModal()
        {
            if (modal == null)
                return;
            modal.RemoveFromHierarchy();
            modal = null;
        }

        /// <summary>_confirm_quit: "QUIT THE GAME?" in the normal popup frame, as in the lobby
        /// (LobbyDialogs.QuitPopup). Back, its X or CANCEL closes it; QUIT quits the game (QuitGame).</summary>
        public void ConfirmQuit()
        {
            CloseModal();
            modal = LobbyDialogs.QuitPopup(this, CloseModal, () => QuitGame?.Invoke(), QUIT_TEXT);
            fade.BringToFront();     // move_child(_fade, -1)
        }

        static double Clamp01(double v) => v < 0.0 ? 0.0 : v > 1.0 ? 1.0 : v;
    }
}
