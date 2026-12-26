// INBOX and SUPPORT's one door, new in Unity (no Godot source: OWNER CHANGE 23 Dec): the page with the messages the game's
// server keeps for this player and the questions he asks the team (InboxPage). It opens from the lobby's envelope
// (InboxButton) and from SETTINGS > ACCOUNT > SUPPORT (AddSettingsRow), both through LobbyHooks.OpenInbox, which App sets
// (IntegrationHooks). What the page needs from the game goes through IInboxLink: GameInboxLink is the game's, tests give
// their own.
// Node names: the settings row's SupportOpen.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>What the INBOX page and the lobby's envelope need from the game.</summary>
    public interface IInboxLink
    {
        /// <summary>This phone's account ("" none yet): what was typed is kept for it alone.</summary>
        string MyId { get; }
        /// <summary>The server's clock now, unix ms.</summary>
        long NowMs { get; }
        /// <summary>ServerApi.InboxUnread and SupportUnread: 0 to 10, -1 while that part is switched off (or not known yet).</summary>
        int InboxUnread { get; }
        int SupportUnread { get; }
        /// <summary>ServerApi.FetchNotes and ReadNotes.</summary>
        void Notes(Action<NotesAnswer> done);
        void NotesRead(long n, long c);
        /// <summary>ServerApi.FetchSupport, SendSupport (with this phone's model) and ReadSupport.</summary>
        void Questions(Action<SupportList> done);
        void Send(long id, string topic, string refId, string words, Action<SupportSent> done);
        void AnswersRead(long id, long at);
        /// <summary>The game shows its money parts (CoinsPage.MoneyShown; the owner's rule: a money part switched off is hidden,
        /// not greyed, and nothing speaks of it).</summary>
        bool MoneyShown { get; }
        /// <summary>TRANSACTIONS' rows (ServerApi.FetchTx): the player's own orders, withdrawals and paid rooms, and whether they
        /// could be read (no: only the orders this phone itself keeps).</summary>
        void Money(Action<List<object>, bool> done);
        /// <summary>Whether the game has the page a message leads to now.</summary>
        bool Leads(NoteGo go);
        /// <summary>Opens that page over `lobby` (in the INBOX's place; the update's in the phone's browser).</summary>
        void Follow(Lobby lobby, NoteGo go, string id);
    }

    /// <summary>The game's IInboxLink: Services' ServerApi, the phone and the lobby's pages (no ServerApi registered: as with no
    /// network).</summary>
    public sealed class GameInboxLink : IInboxLink
    {
        static ServerApi Api => Services.TryGet<ServerApi>(out var s) ? s : null;

        public string MyId
        {
            get
            {
                ICloudLink cloud = Api?.Cloud;
                if (cloud == null)
                    Services.TryGet(out cloud);
                return cloud?.MyId ?? "";
            }
        }

        public long NowMs => (Services.TryGet<IClock>(out var clock) ? clock.UnixMs : 0) + (Api?.ServerOffset ?? 0);

        public int InboxUnread => Api?.InboxUnread ?? -1;

        public int SupportUnread => Api?.SupportUnread ?? -1;

        public void Notes(Action<NotesAnswer> done)
        {
            ServerApi api = Api;
            if (api == null)
                done?.Invoke(NotesRules.AnswerOf(false, null, "net", 0));
            else
                api.FetchNotes(done);
        }

        public void NotesRead(long n, long c) => Api?.ReadNotes(n, c);

        public void Questions(Action<SupportList> done)
        {
            ServerApi api = Api;
            if (api == null)
                done?.Invoke(SupportRules.ListOf(false, null, "net", 0));
            else
                api.FetchSupport(done);
        }

        public void Send(long id, string topic, string refId, string words, Action<SupportSent> done)
        {
            ServerApi api = Api;
            if (api == null)
                done?.Invoke(SupportRules.SentOf(false, null, "net", 0));
            else
                api.SendSupport(id, topic, refId, words, Services.TryGet(out IPlatform phone) ? phone.Model : "", done);
        }

        public void AnswersRead(long id, long at) => Api?.ReadSupport(id, at);

        public bool MoneyShown => CoinsPage.MoneyShown();

        public void Money(Action<List<object>, bool> done)
        {
            ServerApi api = Api;
            if (api == null)
                done?.Invoke(new List<object>(), false);
            else
                api.FetchTx((ok, err) => done?.Invoke(api.Tx, ok));
        }

        public bool Leads(NoteGo go)
        {
            switch (go)
            {
                // (the money parts are hidden while the owner has them switched off: CoinsPage.MoneyShown, RoomsHooks.PaidShown)
                case NoteGo.Coins: return LobbyHooks.OpenCoins != null && CoinsPage.MoneyShown();
                case NoteGo.Transactions: return CoinsPage.MoneyShown();
                case NoteGo.Room: return RoomsHost.Ready && RoomsHooks.PaidShown(Api);
                case NoteGo.Update: return UpdateLink() != "";
                case NoteGo.Cup: return CupsHooks.Shown();
                default: return false;
            }
        }

        public void Follow(Lobby lobby, NoteGo go, string id)
        {
            if (lobby == null || !Leads(go))
                return;
            switch (go)
            {
                case NoteGo.Coins:
                    LobbyHooks.OpenCoins(lobby, "");
                    break;
                case NoteGo.Transactions:
                    CoinsTx.Open(CoinsFrame.For(lobby));
                    break;
                case NoteGo.Room:
                    RoomsHost.OpenPaid(lobby);      // (the room this phone is in, else the paid rooms' list)
                    break;
                case NoteGo.Update:
                    if (Services.TryGet(out IPlatform phone))
                        phone.OpenUrl(UpdateLink());
                    break;
                case NoteGo.Cup:
                    CupsPage.Open(lobby, id);
                    break;
            }
        }

        /// <summary>The game's download page ("" for none): ServerApi.UpdateUrl keeps only an address of the game's own site.</summary>
        static string UpdateLink() => Api?.UpdateUrl() ?? "";
    }

    /// <summary>
    /// What a player typed for the team and did not send, and what he picked with it: kept while the game runs, so that a net
    /// that fails or a page left by mistake loses nothing; never on disk. For one account: another one starts with none. And
    /// which of them are on their way to the server now: he can leave the page before its answer comes.
    /// </summary>
    public static class InboxDrafts
    {
        static readonly Dictionary<string, (string words, string pick, string why)> kept = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        static readonly HashSet<(string account, string key)> away = new HashSet<(string, string)>();
        static string owner = "";

        /// <summary>The place of a new question's words (its topic) or of a reply's (its question's id).</summary>
        public static string KeyOf(long id, string topic) => id > 0 ? "#" + GStr.Format("%d", id) : topic ?? "";

        public static string Words(string account, string key) => Of(account, key).words;

        public static string Pick(string account, string key) => Of(account, key).pick;

        /// <summary>Why they did not go when he sent them, until he changes them ("" he has not tried).</summary>
        public static string Why(string account, string key) => Of(account, key).why;

        static (string words, string pick, string why) Of(string account, string key) =>
            owner == (account ?? "") && kept.TryGetValue(key, out var d) ? d : ("", "", "");

        public static void Keep(string account, string key, string words, string pick)
        {
            if (owner != (account ?? ""))
            {
                kept.Clear();
                owner = account ?? "";
            }
            if (string.IsNullOrEmpty(words) && string.IsNullOrEmpty(pick))
                kept.Remove(key);
            else
                kept[key] = (words ?? "", pick ?? "", "");
        }

        /// <summary>They are on their way (Go), until the server's answer (Came) says that they went, and nothing of them is kept,
        /// or that they did not, and why.</summary>
        public static bool Away(string account, string key) => away.Contains((account ?? "", key));

        public static void Go(string account, string key) => away.Add((account ?? "", key));

        public static void Came(string account, string key, bool went, string why)
        {
            away.Remove((account ?? "", key));
            if (owner != (account ?? ""))
                return;
            if (went)
                kept.Remove(key);
            else if (kept.TryGetValue(key, out var d))
                kept[key] = (d.words, d.pick, why ?? "");
        }

        /// <summary>Nothing of them is kept any more.</summary>
        public static void Drop(string key) => kept.Remove(key);

        public static void Clear()
        {
            kept.Clear();
            away.Clear();
            owner = "";
        }
    }

    public static class InboxHooks
    {
        /// <summary>The settings row's help line.</summary>
        public const string ROW_NOTE = "A question or a problem? Write to the team, and read its answer here";
        /// <summary>The meta that marks the settings row new in Unity (no Godot source): the tests that hold the ACCOUNT page to
        /// Godot's leave it out.</summary>
        public const string NEW_IN_UNITY = MyReports.NEW_IN_UNITY;

        /// <summary>The game's link; tests set their own (null again: the game's).</summary>
        public static IInboxLink Link;

        static readonly GameInboxLink game = new GameInboxLink();

        public static IInboxLink LinkNow() => Link ?? game;

        /// <summary>SETTINGS > ACCOUNT > SUPPORT (only over the lobby: the page is the lobby's).</summary>
        public static void AddSettingsRow(SettingsPanel panel)
        {
            if (panel.InMatch)
                return;
            UiButton open = UiKit.Button("OPEN", 18, "light", new Vector2(170f, 52f));
            open.name = "SupportOpen";
            open.Pressed += () =>
            {
                if (panel.parent is Lobby lobby)
                    LobbyHooks.OpenInbox?.Invoke(lobby, InboxPage.SUPPORT);
            };
            UiPanel row = panel.Plate("Support", open, ROW_NOTE);
            UiLayout.SetSizeFlagsHorizontal(open, UiLayout.SIZE_SHRINK_END);    // at the row's end (the note takes the rest)
            UiLayout.SetMeta(row, NEW_IN_UNITY, true);
            panel.Body.AddChild(row);
        }

        /// <summary>Tests only: the game's link, nothing typed.</summary>
        public static void ResetForTests()
        {
            Link = null;
            InboxDrafts.Clear();
        }
    }
}
