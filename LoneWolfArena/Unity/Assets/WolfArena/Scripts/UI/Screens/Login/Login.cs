using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
    /// with them (tests/login_check.gd holds the two together)." The port's notice states what this game does: its
    /// online matches run on the match server, and it has crash reports and REPORT A PLAYER (owner decision (d), 17 Dec
    /// 2026: PrivacySections, DRAFT FOR OWNER APPROVAL; LoginTests holds it to Godot's and to the game).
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

        // The Privacy Notice's numbers and names that come from Godot classes the port does not have yet (pin
        // 19eeff1): device_restore.gd MAX_AGE_MS (the server lane's DeviceRestore), net_chat.gd HISTORY_MAX (the
        // social lane's NetChat) and the hosts of net_direct.gd STUN_SERVERS (NetDirect is not ported: the port's
        // online matches go through the game's match server, so its notice names no STUN server; Godot's does, and
        // LoginTests' guard looks for these hosts). LoginTests holds each to Godot's value (Goldens/UI/login.json);
        // when a class comes in, privacy_sections reads it from there (as it reads cloud.gd's RELAY_KEEP_DAYS from the
        // relay lane's Cloud).
        public const long RESTORE_MAX_AGE_MS = 60L * 24 * 3600 * 1000;
        public const int CHAT_HISTORY_MAX = 50;
        public static readonly ReadOnlyCollection<string> STUN_HOSTS = Array.AsReadOnly(new[]
        {
            "stun.l.google.com", "stun1.l.google.com", "stun.cloudflare.com",
        });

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

        /// <summary>The host of a URL: Godot's url.get_slice("://", 1).get_slice("/", 0).get_slice(":", 0).</summary>
        public static string Host(string url)
        {
            int at = url.IndexOf("://", StringComparison.Ordinal);
            string rest = at >= 0 ? url.Substring(at + 3) : "";
            int slash = rest.IndexOf('/');
            if (slash >= 0)
                rest = rest.Substring(0, slash);
            int colon = rest.IndexOf(':');
            return colon >= 0 ? rest.Substring(0, colon) : rest;
        }

        /// <summary>
        /// privacy_sections: "The Privacy Notice as [title, text] sections, true to scripts/cloud.gd,
        /// scripts/server_api.gd and autoload/game.gd: the relay is Cloud.RELAY_URL, the server ServerApi.BASE_URL
        /// (every network address in the game's scripts is named: tests/login_check.gd), the ages
        /// Cloud.CARD_MAX_AGE_S and REQUEST_MAX_AGE_S, a restore copy's DeviceRestore.MAX_AGE_MS and FIELDS
        /// (tests/restore_unit.gd), the chat's limits NetChat.HISTORY_MAX, the voice NetVoice (the microphone only
        /// with MIC on, and only in a match, group or room; sent only while the player speaks or holds TALK)."
        /// Godot's sections and words but where this game does otherwise (owner decision (d), 17 Dec 2026: the port's
        /// online matches run on the match server; DRAFT FOR OWNER APPROVAL until the owner approves the words). Left
        /// out: Godot's "Matches, chat and voice are end-to-end encrypted" (the match server reads every match:
        /// design/MATCH_SERVER.txt WHY AND WHAT) and "Direct connection" (NetDirect and its STUN servers are not
        /// ported). The port's own: "The game's match server" (MATCH_SERVER.txt TICKETS, MATCHMAKING, RESULTS,
        /// ANTI-CHEAT, HOSTS AND STORAGE: MatchSearch, MatchSocket, which keeps the ticket in memory only; the integrity
        /// report a release build's asks carry, IntegrityReport.NoticeWords, exactly while its switch is on), "Chat and
        /// voice are end-to-end encrypted" (Godot's words of chat, which stays on the relay), "Reporting a player"
        /// (ReportRules, ServerApi.Report.cs; the server's keeping: server/README.txt REPORTS) and "Crash reports"
        /// (DiagReport, DiagQueue, SettingsCrash, ServerConfig.DiagUrl; the service's scrub, address key and keeping:
        /// server/diag/README.txt). Worded anew: the intro (the match server and the crash reports), what stays on the
        /// phone (no rejoin file: Cloud.SessionFile.cs writes none; the crash reporter's log lines and queue), the
        /// relay (the QUICK MATCH search is the match server's matchmaker, not the relay's), the server (what it is
        /// used for and when; a paid room's winner is the match server's: RefereeResult), what leaves the phone, what
        /// stays on the server after DELETE MY DATA, and PLAY WITHOUT INTERNET (the 21 Dec LAN fixes: what a JOIN sends,
        /// Lan.SeekMsg: main's login.gd sentence without "which version of the game you play", which this seek does not
        /// say yet; the host's ACCEPT, Lan.AnswerGuest: main's words; not yet main's tags to compare, LanTag and
        /// LanCheckTag). The numbers this game holds come from its classes; the ones
        /// only the servers hold (a report's 90 days, MY REPORTS' 30, the crash service's 30 and 180, the bans' 1 day,
        /// 7 days and for good) are written out. LoginTests holds the sections to Godot's (PRIVACY_TITLES,
        /// PRIVACY_REWORDED) and to what the game does (TheTextsSayWhatLoginCheckChecks, TheNoticeChangesWithTheMatchServer).
        /// </summary>
        public static List<(string title, string text)> PrivacySections()
        {
            string relay = Host(Cloud.RELAY_URL);
            long keepDays = Cloud.RELAY_KEEP_DAYS;
            string server = Host(ServerApi.BASE_URL);
            string diag = Host(ServerConfig.DiagUrl);
            long copyDays = RESTORE_MAX_AGE_MS / (24 * 3600 * 1000);
            long passMinutes = WolfArena.Net.Protocol.Match.MatchProtocol.TicketMaxLifeS / 60;
            long crashDays = DiagQueue.AGE_MAX_MS / (24 * 3600 * 1000);
            return new List<(string, string)>
            {
                ("", "Wolf Arena has no passwords and no e-mail sign-up: your phone makes a random key pair, and your "
                    + "player ID comes from it. Online play goes through the game's own relay, server and match server, and "
                    + "crash reports go to its own crash report service, all run on Cloudflare. This is everything the game "
                    + "keeps and everything it shares."),
                ("Stored only on this phone", "Your player name, profile picture, name card and outfit, your settings and "
                    + "control layout, your match stats, match history and level, your friends list, friend requests and "
                    + GStr.Format("blocked and muted players, your last %d chat messages with each friend, and the random key pair behind your player ID "
                    + "(your name, look, level and match counts also have an encrypted restore copy on the game's server, and "
                    + "the game's server keeps the results of your online matches: below). ", (long)CHAT_HISTORY_MAX)
                    + "So that a crash can be reported, the game also keeps its last log lines and the crash reports waiting "
                    + "to be sent (below). "
                    + "They stay in the game's private storage on this phone and are left "
                    + "out of phone backups. To spot edited saves, the game signs them with a key made from this phone's "
                    + "device ID; that ID never leaves the phone."),
                ("The game's relay", GStr.Format("While you play and the phone has internet, the game connects to its own relay "
                    + "(%s), signed in with your player ID. The relay only passes messages on between players' phones. "
                    + "While you are online it tells the players in the lobby your random player ID, name, outfit and public "
                    + "key, and whether you are in a match right now (only that, nothing about the match), so friends see you "
                    + "ONLINE or IN A MATCH. The relay keeps a few things for a limited time (it deletes each once it is %d "
                    + "days old): your player card (your player "
                    + "ID, name, outfit and public key, your name card (profile picture, banner and signature line) and level, "
                    + "your career summary (matches, wins, kills, K/D and headshot rate) unless you turn SHOW MY CAREER off "
                    + "(Settings, ONLINE), and the time you were last online), so friends can find you and send you requests "
                    + "while you are offline; friend requests and their answers until the other phone takes them; your last "
                    + "unread chat message to each friend; and while a public custom room you host is open, its card. "
                    + "Invites (duel challenges and TEAM INVITES) and friend requests carry no more than that: a TEAM INVITE's "
                    + "team size travels encrypted inside it. A custom room you create is PUBLIC unless "
                    + "you switch its ROOM TYPE to PRIVATE: while a public room is open, every "
                    + "player online can see its name, your name and player ID, its room ID, its mode and rules, how many "
                    + "players are in it, whether it has a password (never the password) and which version of the room "
                    + "messages your game uses; a private room is never listed. Like any internet service, the relay sees "
                    + "your phone's internet (IP) address while it is connected; it does not store it.", relay, keepDays)),
                ("The game's server: your account and coins", GStr.Format("COINS, PAID CUSTOM rooms, online matches and player "
                    + "reports use the game's own server (%s). "
                    + "There is no password: your phone signs what it sends with the key behind your player ID. The server "
                    + "keeps your account: your player ID, name and public key and which version of the game you play; your "
                    + "coins and their history (each change: welcome and daily coins, entry fees, refunds, prizes, purchases "
                    + "and withdrawals); and your paid challenge entries and their results (as a host: the room ID, name, team "
                    + "size, rules, entry fee and whether it has a password; for every player: the side they played on and the "
                    + "winner the match server reported). When you ask for a withdrawal of your winnings, it keeps that request "
                    + "with the UPI ID you give for it; at no other time does it have a UPI ID of yours. On Android 8 or newer, "
                    + "so that reinstalling the game on the same phone brings your progress back, it also keeps a restore copy "
                    + "of your name, outfit, profile picture, name card, level and match, win and kill counts with the player ID "
                    + "that made it (never the key behind it), encrypted on your phone with a key made from this phone's device "
                    + "ID, which never leaves the phone: the server cannot read it, and only this phone can find and open it (the "
                    + "game renews it while you play online and does not use a copy more than %d days old). A reinstall gives you "
                    + "a new player ID with that progress; coins move to it only with your recovery code. It uses your phone's "
                    + "internet (IP) address only for abuse limits (how many new accounts one address makes, and how many "
                    + "restore copies it asks for, in a day: it stores "
                    + "only a scrambled form of the address with the day, deleted after two days) and, apart from your online "
                    + "matches and reports (below), keeps nothing else about you. Your phone asks it only while the lobby is on "
                    + "screen, while you search for or play an online match and when you send a report or open MY REPORTS (and, "
                    + "the first time the game starts, for its restore copy). A paid room is always public: while it is open, players online can see its name, your name and "
                    + "player ID, its room ID, team size and entry fee, how many players paid and whether it has a password, and "
                    + "INVITE ALL ONLINE shows it in their lobbies (PAID CHALLENGE INVITES, Settings, ONLINE, turns these off "
                    + "for you). Your recovery code (COINS, ACCOUNT) is made once by the server, which keeps only a scrambled "
                    + "form of it; your phone keeps the code until you tap I SAVED IT and never sends it anywhere: only RESTORE "
                    + "COINS sends a code you type. BUY COINS: the server keeps each order (its number, the pack, the price, "
                    + "whether it was paid and the payment's UPI reference) and asks the payment service (TranzUPI) to make and "
                    + "check it; you pay in your own UPI app, so the game never sees your bank details.", server, copyDays)),
                ("The game's match server", GStr.Format("Every online match is played on the game's own match server, also "
                    + "run on Cloudflare. While you search for a match, your phone asks the game's server for a place in one: "
                    + "it sends what you want to play (the mode, or a custom room's code, your team and its rules, or a PAID "
                    + "CUSTOM room's challenge), which version of the match messages your game uses, your outfit and, in a "
                    + "group, your group's player IDs.%s The server answers with a place and a pass that works for %d minutes, "
                    + "which your phone keeps only in memory and gives to the match server over an encrypted connection. "
                    + "During the match your phone sends only what you do (the stick, where you look and the buttons you "
                    + "press), and the match server plays the match and decides everything in it: it reads the whole match, "
                    + "so matches are not end-to-end encrypted, but nobody else can read them. The other players of the match "
                    + "see your name, outfit and team. Like any internet service, the match server sees your phone's internet "
                    + "(IP) address while it is connected; it does not store it, and it deletes what it kept of a match once "
                    + "the match is over and the game's server has its result. The game's server keeps that result with your "
                    + "player ID: the mode and the winner and, for every player, the side they played on, their kills, deaths, "
                    + "damage and headshots, when they joined and left, how many of their moves came late or could not be "
                    + "used, and measures of their aim (how quickly and how sharply they hit, their headshots and long-range "
                    + "hits). From these it stops cheating by itself: it keeps a score for each player ID, a player whose aim "
                    + "looks helped plays only against others like them, and proven tampering, or an aim that keeps looking "
                    + "helped, gets a ban (1 day, then 7 days, then for good). A banned player cannot play online matches "
                    + "until the ban ends.", IntegrityReport.NoticeWords(), passMinutes)),
                ("Chat and voice are end-to-end encrypted", GStr.Format("Chat and voice are encrypted on the players' phones, "
                    + "with keys only they hold, before they leave them: the relay only passes on scrambled data, and they never "
                    + "go through the match server. A chat message to a friend is encrypted so that only your friend's phone "
                    + "can read it; while they are offline the relay keeps your last unread message for them, and their game "
                    + "deletes it from the relay once it has it. Only friends can message you, never a blocked player; "
                    + "Settings, ONLINE turns chat off. A report you send from a chat carries that player's last %d lines "
                    + "(below); no other chat line ever reaches the game's server.", (long)ReportRules.LINES_MAX)),
                ("Voice chat", "Your microphone is off unless you turn MIC on (under your character, or in a match), which "
                    + "asks for the microphone the first time. It is used only with MIC on while you are in an online match, "
                    + "group or room, and your voice is sent only while you speak (or while you hold TALK with PUSH TO TALK): "
                    + "to the players you chose (ALL or GROUP), end-to-end encrypted, and never stored or recorded, here or "
                    + "anywhere else. MIC TEST (Settings, SOUND) plays your voice back on this phone only."),
                ("Reporting a player", GStr.Format("REPORT (on a player in an online match's results or in a room) sends the "
                    + "game's server that player's ID, the reason you pick, where it happened (the match or the room, and "
                    + "when) and the words you add (up to %d characters); a report from a chat also carries that player's "
                    + "last %d chat lines. The server keeps a report 90 days with your player ID, and the game's operator "
                    + "reads it; the reported player is never told who reported them. Reports alone never ban anyone: the "
                    + "server can settle a report of cheating or quitting from the match server's results, the operator any "
                    + "other. MY REPORTS (Settings, ONLINE) shows your reports of the last 30 days and what became of them.",
                    (long)ReportRules.WORDS_MAX, (long)ReportRules.LINES_MAX)),
                ("Crash reports", GStr.Format("Unless you turn SEND CRASH REPORTS off (Settings, ONLINE), when something goes "
                    + "wrong (an error, a crash, a freeze, or the phone closing the game in the middle of play) the game makes "
                    + "a short report on this phone and sends it later, when the game starts again or comes back on screen, to "
                    + "its own crash report service (%s). A report says which version of the game it was, the phone's model, "
                    + "Android version, memory and graphics type, the screen the game was on, what went wrong and where in the "
                    + "game's code, how often it happened that day and the game's last log lines (never a line of the chat, "
                    + "voice or friends). It has no player ID, name, device ID, chat or location: the phone takes out e-mail "
                    + "and UPI addresses, internet addresses, long numbers and codes and the names of you, your friends and "
                    + "your recent opponents, and the service does it again. The service does not store your phone's "
                    + "internet (IP) address: to count reports per address it keeps only a scrambled form of it with the day, "
                    + "deleted after two days. It keeps a whole report 30 days, and how often each kind of crash happened until "
                    + "180 days after it last happened. Your phone makes at most %d reports a day and deletes one it could not "
                    + "send within %d days. Turning SEND CRASH REPORTS off deletes the reports waiting to be sent; DELETE MY "
                    + "DATA deletes them too and leaves SEND CRASH REPORTS off if you turned it off.",
                    diag, (long)DiagQueue.MADE_DAY_MAX, crashDays)),
                ("Play without internet", "PLAY WITHOUT INTERNET connects two phones on the same Wi-Fi, or on one phone's "
                    + "hotspot, straight to each other: no relay, no internet, and these games never leave the local network. "
                    + "While you HOST, phones on that network can see your name, outfit, player ID and public key so they can "
                    + "find you; nobody joins without the pairing code your screen shows and your ACCEPT, which shows you the "
                    + "name and tag of the phone that asks. While you JOIN, your phone asks that network who is hosting with a "
                    + "random number made for each search, never your player ID; your phone sends "
                    + "your name, outfit, player ID and public key only to the game you pick, when you type its code. The "
                    + "match, chat and voice included, is end-to-end encrypted with keys only the two phones hold. The game "
                    + "uses the Wi-Fi permissions only to find the other phone, never to know where you are."),
                ("What the game never does", "No password, no e-mail address or phone number, no ads, no analytics or "
                    + "tracking, no location, no contacts or camera, no microphone unless you turn MIC on, and nothing "
                    + "paid without you: BUY COINS is a UPI payment you make in your own UPI app. Apart from the game's relay, "
                    + "server, match server and crash report service and the phone you play with on your own network, nothing "
                    + "leaves your phone."),
                ("Remove everything", GStr.Format("DELETE MY DATA (Settings, ACCOUNT) deletes everything the game keeps on this phone, "
                    + "your player ID included, for good. With internet, it first asks the relay to delete your player card, the "
                    + "friend requests you sent or got that are still waiting there, your answers to them and the last chat "
                    + "message to and from each friend. Uninstall the game, or clear its data (Android Settings, Apps, Wolf Arena, "
                    + "Storage): that too deletes everything on this phone, your player ID included, but asks the relay and the "
                    + "server nothing, so the game reinstalled on the same phone brings your progress back from its restore copy, "
                    + "under a new player ID. Whatever the relay still "
                    + "keeps (after that, or when there was no internet), it deletes by itself once it is %d days old, your "
                    + "player card included (it is renewed only while you are online); an unread chat message may go sooner. "
                    + "From the game's server, DELETE MY DATA deletes only the restore copy (with no internet, the next time the "
                    + "game is online), so your progress does not come back on this phone. Either way your coin account stays "
                    + "on the server under your old player ID (its name, public key, coins and their history, and its challenge "
                    + "entries), and no game can sign in to it again once the key behind that ID is gone: only its recovery "
                    + "code, if you saved it, moves its coins (RESTORE COINS moves them to a new account and closes the old "
                    + "one). The results of your online matches, the score and bans of that player ID and the reports it sent "
                    + "or got stay on the server too (a report for 90 days). A crash report has no player ID, so nothing can "
                    + "find yours: the crash report service deletes them by itself (above).", keepDays)),
            };
        }

        /// <summary>terms_sections: "The Terms of Use as [title, text] sections: short, plain, our own words. What they
        /// say of the coins is what the game's server does (scripts/server_api.gd: the two wallets, the fee held, the
        /// refund, WITHDRAW checked and paid by hand); tests/login_check.gd keeps them to it."</summary>
        public static List<(string title, string text)> TermsSections()
        {
            return new List<(string, string)>
            {
                ("", "Short and plain: by playing Wolf Arena you accept these terms."),
                ("The game", "Wolf Arena is a shooter for phones: matches against bots, against players online, in custom "
                    + "rooms and on a local network. Playing is free; only PAID CUSTOM rooms ask an entry fee."),
                ("Play fair", "No cheats, hacks, modified game files or tools that give you an edge. A match in which the game "
                    + "detects tampering does not count."),
                ("Names and chat", "Pick a name that does not insult, threaten or pretend to be someone else. Keep chat "
                    + "decent: no insults, threats or spam, and do not flood players with invites, friend requests or messages."),
                ("Online play", "Online play goes through the game's own server. It can be slow or unavailable at times, and a "
                    + "match can drop; PRACTICE and PLAY WITHOUT INTERNET work without it."),
                ("Coins and diamonds", "COINS are bought with UPI (ADD COINS) and pay entry fees. When you join a PAID CUSTOM "
                    + "room, the game's server holds your fee (coins first, then diamonds); the winners' prize is paid in "
                    + "DIAMONDS. If the match does not start, or its players do not agree on a result, every fee comes back to the "
                    + "wallet it came from. A balance can be corrected after a fault or abuse."),
                ("Withdrawing", "Only diamonds can be withdrawn (1 diamond = Rs 1): WITHDRAW sends a request, which the game's "
                    + "operator checks and pays by hand to your UPI ID. A rejected request gives the diamonds back, with the reason. "
                    + "Coins and diamonds cannot be sold, traded or passed to another player, except coins sent as a gift with "
                    + "SEND COINS where the game offers it."),
                ("Adults only", "PAID CUSTOM rooms, buying coins and withdrawing diamonds are for adults (18+)."),
                ("Your progress", "Your progress is kept on this phone, your coins and diamonds on the game's server. On "
                    + "Android 8 or newer the server also keeps an encrypted copy of your progress, so the game reinstalled on the "
                    + "same phone brings it back, under a new player ID (see the Privacy Notice). DELETE MY DATA (Settings, "
                    + "ACCOUNT) deletes that copy too, and on an older phone there is none: then uninstalling the game, clearing its "
                    + "data or DELETE MY DATA loses your progress for good. Your coins move to a new player ID only with the "
                    + "recovery code (COINS, ACCOUNT), and your diamonds with them: keep it safe."),
                ("As is", "The game is provided as is, without any warranty: it can have faults and can be unavailable at times."),
                ("Changes", "These terms can change with an update of the game; the version in your game applies."),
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
            consent.AddChild(Plain("By playing you accept the "));
            consent.AddChild(Link("Terms of Use", "TermsLink", () => OpenDoc("TERMS OF USE", TermsSections())));
            consent.AddChild(Plain(" and the "));
            consent.AddChild(Link("Privacy Notice", "PrivacyLink", () => OpenDoc("PRIVACY NOTICE", PrivacySections())));
            col.AddChild(consent);
            // The version, small in the top-left corner on a little dark plate (the only screen that shows it): the one this
            // app is installed with, as it tells its server (BuildInfo.Reported). A release shows its own, a test build its
            // name with the mark at its end ("1.14.1-unity.2", "...-LIVETEST" [sp-release], "...-TESTWORLD").
            var ver = UiKit.Label("v" + BuildInfo.Reported, 14, new Color(1f, 1f, 1f, 0.9f), "semi");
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

        /// <summary>A document's [title, text] sections in its column `text` (_open_doc's loop, and the settings'
        /// open_doc's): a titled one under a 4 px spacer and its section header (19), each text wrapped in semi 18 (a
        /// titled one's white at 0.9, an untitled one's dim).</summary>
        internal static void AddDocSections(UiBox text, List<(string title, string text)> sections)
        {
            foreach (var s in sections)
            {
                if (s.title != "")
                {
                    text.AddChild(UiKit.Spacer(4f));
                    text.AddChild(UiKit.Section(s.title, 19));
                }
                var l = UiKit.Label(s.text, 18, s.title != "" ? new Color(1f, 1f, 1f, 0.9f) : UiKit.TEXT_DIM, "semi");
                l.style.whiteSpace = WhiteSpace.Normal;     // autowrap_mode WORD_SMART
                UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
                text.AddChild(l);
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
