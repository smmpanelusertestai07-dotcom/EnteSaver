using System;
using System.Collections.ObjectModel;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/settings_online.gd (pin 19eeff1; main has it as the pin), class SettingsOnline: "SettingsPanel's ONLINE tab
    /// (its TAB_KEYS row: chat, friend_chat, show_career, challenges_from, friend_requests, paid_invites, vibration,
    /// direct_connect)":
    ///  - CHAT IN MATCHES ON / OFF (NetChat: quick messages and text with the opponent; here with the player's own team,
    ///    Core.Rules' TalkReach, and its row says so);
    ///  - FRIENDS CHAT FRIENDS ONLY / OFF (NetChat: messages from friends; blocked players never);
    ///  - SHOW MY CAREER ON / OFF (the player card's career summary, Cloud card v3);
    ///  - DUEL CHALLENGES FROM EVERYONE / FRIENDS ONLY / NOBODY (Cloud.challenge_allowed: the others are declined at once
    ///    and never shown) and FRIEND REQUESTS ON / OFF (Cloud.requests_allowed: off, they are ignored and never shown),
    ///    PAID CHALLENGE INVITES ON / OFF (other hosts' INVITE ALL ONLINE of a paid custom room: off, none pops up;
    ///    LobbyCoins, the invite's MUTE) and OUT OF A MATCH vibration ON / OFF (a buzz when a challenge or a friend
    ///    request reaches the lobby);
    ///  - DIRECT CONNECTION ON / OFF (NetDirect, Godot's last row, CONNECTION): the match state goes straight to the
    ///    other phone; NOT in the port's tab (below).
    /// Every row is a change on the panel (SettingsPanel.Apply: at once, saved a moment later); the panel's RESET puts
    /// the eight back (TAB_KEYS[4]). The column leaves the tab out while a match runs (LOBBY_ONLY): its switches act
    /// from the next match on.
    /// The rows and words are Godot's but one row, CHAT IN MATCHES' note and the hint. The owner's rule (OWNER CHANGE
    /// 5 Dec 22:40: online matches go through the match server; NetDirect is not ported) leaves DIRECT CONNECTION's row
    /// out (_build_direct: the CONNECTION section and "Direct connection"): the port has no direct path, so the switch
    /// would change nothing and its note would promise what the game never does. direct_connect stays a setting as
    /// Godot's (GameState reads, checks and saves it with the others, and RESET still puts TAB_KEYS[4]'s eight back), so
    /// an old save keeps its choice and nothing reads it. The hint and the CHAT notes speak of chat and voice, which leave
    /// the phone encrypted (a friend's own chat end-to-end).
    /// Not as Godot (the owner's rule W03, Unity only: a money part switched off is hidden, not greyed): "Paid challenge
    /// invites" shows only while the paid rooms do (CoinsPopups.PaidInvitesShown), also when that changes while the page is
    /// open (CoinsPopups.RowWhilePaid); paid_invites stays a setting all the same.
    /// Not in Godot (Tools/ported_from/unity_only.txt, OWNER CHANGE 15 Dec): after Godot's rows the tab has CRASH REPORTS
    /// (SettingsCrash: Send crash reports OFF / ON), the crash reporter's own choice, not one of TAB_KEYS[4], and it ends
    /// with REPORTS (MyReports.AddSettingsRows: My reports, its rows marked MyReports.NEW_IN_UNITY).
    /// </summary>
    public static class SettingsOnline
    {
        /// <summary>DUEL CHALLENGES FROM's choices, "by Game.CHALLENGES_* value" (GameState.CHALLENGES_EVERYONE,
        /// _FRIENDS, _NOBODY).</summary>
        public static readonly ReadOnlyCollection<string> CHALLENGE_CHOICES = Array.AsReadOnly(new[] { "EVERYONE", "FRIENDS ONLY", "NOBODY" });

        /// <summary>The tab's hint along the bottom (Godot's began "No account:": the game's server keeps one, its coins').</summary>
        public const string HINT = "Chat and voice leave your phone encrypted; our servers pass them on.";

        static GameState Game => Services.Get<GameState>();

        /// <summary>build(panel): the tab's rows into the panel's body, top to bottom: CHAT (Chat in matches, Friends chat:
        /// OFF / FRIENDS ONLY, "Toggle_friend_chat"), PROFILE (Show my career), WHO CAN REACH YOU (Duel challenges from:
        /// EVERYONE / FRIENDS ONLY / NOBODY, "Toggle_challenges_from"; Friend requests; Paid challenge invites;
        /// Vibration out of a match), CRASH REPORTS (SettingsCrash.Build: Send crash reports), REPORTS
        /// (MyReports.AddSettingsRows: My reports), then the hint (no CONNECTION: the owner's rule above).</summary>
        public static void Build(SettingsPanel panel)
        {
            var body = panel.Body;
            var settings = Game.Settings;
            body.AddChild(UiKit.Section("CHAT"));
            body.AddChild(panel.Plate("Chat in matches", panel.Toggle("chat"),
                "Quick messages and text with your team, encrypted"));
            var fc = SettingsPanel.Choices(new[] { "OFF", "FRIENDS ONLY" }, GV.Truthy(settings.Get("friend_chat")) ? 1 : 0,
                v => panel.Apply("friend_chat", v == 1));
            fc.name = "Toggle_friend_chat";
            body.AddChild(panel.Plate("Friends chat", fc, "Messages from your friends only; blocked players never reach you"));
            body.AddChild(UiKit.Section("PROFILE"));
            body.AddChild(panel.Plate("Show my career", panel.Toggle("show_career"),
                "Other players see your matches, wins, kills, K/D and headshot rate on your player card"));
            body.AddChild(UiKit.Section("WHO CAN REACH YOU"));
            var duel = SettingsPanel.Choices(CHALLENGE_CHOICES, (int)GV.Int(settings.Get("challenges_from")),
                v => panel.Apply("challenges_from", (long)v));
            duel.name = "Toggle_challenges_from";
            body.AddChild(panel.Plate("Duel challenges from", duel, "Anyone else is declined at once; nothing pops up for you"));
            var requests = body.AddChild(panel.Plate("Friend requests", panel.Toggle("friend_requests"),
                "Off: new friend requests are ignored and never shown"));
            // [sp-coins] not as Godot (W03): only while the paid rooms show
            CoinsPopups.RowWhilePaid(requests, () => panel.Plate("Paid challenge invites", panel.Toggle("paid_invites"),
                "Hosts of paid custom rooms can invite every player online; off: their invites never pop up"));
            body.AddChild(panel.Plate("Vibration out of a match", panel.Toggle("vibration"),
                "A buzz when a duel challenge or a friend request comes in while you are in the lobby"));
            SettingsCrash.Build(panel);
            MyReports.AddSettingsRows(panel);       // REPORTS: My reports (new in Unity: Report/MyReports.cs)
            panel.Hint.text = HINT;
        }
    }
}
