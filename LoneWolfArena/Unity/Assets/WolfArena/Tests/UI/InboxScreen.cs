// tests only: Assets/WolfArena/Tests/UI/InboxScreen.cs (EditMode, WolfArena.UI.Tests).
// The INBOX page over a lobby on a live panel, with a stand-in for the game's side of it (FakeInboxLink): what the server says
// goes through the game's own rules (NotesRules, SupportRules), as ServerApi hands it to the page. Nothing is sent anywhere.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The page's link as a test sets it: each question of the page is counted and answered at once with what is set,
    /// or kept (Hold) until the test answers it.</summary>
    sealed class FakeInboxLink : IInboxLink
    {
        /// <summary>15 Dec 2026, 19:05 in India: the server's clock.</summary>
        public const long NOW = 1797341700000;
        public const long MIN = 60000, HOUR = 60 * MIN, DAY = 24 * HOUR;
        public const string ORDER = "WA0123456789ABCDEF01234567", ORDER2 = "WAFEDCBA9876543210FEDCBA98", WITHDRAWAL = "WD0123456789ABCDEF", ROOM = "0123456789abcdef";

        public string MyId { get; set; } = "me";
        public long NowMs { get; set; } = NOW;
        public int InboxUnread { get; set; }
        public int SupportUnread { get; set; }
        public bool MoneyShown { get; set; } = true;

        /// <summary>The answers are kept until the test hands them out.</summary>
        public bool Hold;
        /// <summary>The counts stay when something is said to be read: the test sets them, as the server's answer does later.</summary>
        public bool ReadLater;

        public NotesAnswer NotesSaid = NotesOf(0, 0);
        public SupportList ListSaid = ListOf(5);
        public SupportSent SentSaid;
        public List<object> Tx = new List<object>();
        /// <summary>TRANSACTIONS could be read (false: Tx is only what this phone itself keeps).</summary>
        public bool TxRead = true;
        public Action<NotesAnswer> NotesDone;
        public Action<SupportList> ListDone;
        public Action<SupportSent> SentDone;
        public Action<List<object>> MoneyDone;
        public int NotesAsked, ListAsked, MoneyAsked;
        public readonly List<string> Read = new List<string>();
        public readonly List<string> Sent = new List<string>();
        public readonly List<NoteGo> Followed = new List<NoteGo>();
        public readonly HashSet<NoteGo> NoPage = new HashSet<NoteGo>();

        public void Notes(Action<NotesAnswer> done)
        {
            NotesAsked++;
            if (Hold)
                NotesDone = done;
            else
                done(NotesSaid);
        }

        public void NotesRead(long n, long c)
        {
            Read.Add("notes " + GStr.Format("%d %d", n, c));
            if (!ReadLater)
                InboxUnread = 0;
        }

        public void Questions(Action<SupportList> done)
        {
            ListAsked++;
            if (Hold)
                ListDone = done;
            else
                done(ListSaid);
        }

        public void Send(long id, string topic, string refId, string words, Action<SupportSent> done)
        {
            Sent.Add(GStr.Format("%d|%s|%s|%s", id, topic, refId, words));
            if (Hold || SentSaid == null)
                SentDone = done;
            else
                done(SentSaid);
        }

        public void AnswersRead(long id, long at)
        {
            Read.Add("answers " + GStr.Format("%d %d", id, at));
            if (!ReadLater)
                SupportUnread = 0;
        }

        public void Money(Action<List<object>, bool> done)
        {
            MoneyAsked++;
            if (Hold)
                MoneyDone = rows => done(rows, TxRead);
            else
                done(Tx, TxRead);
        }

        public bool Leads(NoteGo go) => go != NoteGo.None && !NoPage.Contains(go);

        public void Follow(Lobby lobby, NoteGo go, string id) => Followed.Add(go);

        // ------------------------------------------------------------------ what the server says

        public static GDict Note(string id, string title, string body, string go, long at, bool read = true) =>
            new GDict { ["id"] = id, ["title"] = title, ["body"] = body, ["go"] = go, ["at"] = at, ["read"] = read };

        public static NotesAnswer NotesOf(long n, long c, params GDict[] notes) =>
            NotesRules.AnswerOf(true, new GDict { ["notes"] = new List<object>(notes), ["n"] = n, ["c"] = c, ["keep_days"] = 30L }, "", 200);

        public static NotesAnswer NoNotes(string err, int code) => NotesRules.AnswerOf(false, null, err, code);

        public static GDict Me(long at, string words) => new GDict { ["who"] = "me", ["at"] = at, ["words"] = words };

        public static GDict Team(long at, string words) => new GDict { ["who"] = "team", ["at"] = at, ["words"] = words };

        /// <summary>A question whose newest change is its newest message.</summary>
        public static GDict Ticket(long id, string topic, string state, bool unread, string refId, params GDict[] msgs) => new GDict
        {
            ["id"] = id, ["topic"] = topic, ["ref"] = refId, ["state"] = state, ["at"] = msgs[0].Get("at"), ["upd"] = msgs[msgs.Length - 1].Get("at"),
            ["unread"] = unread, ["msgs"] = new List<object>(msgs),
        };

        public static SupportList ListOf(long left, params GDict[] tickets) => SupportRules.ListOf(true, new GDict
        {
            ["open_max"] = 2L, ["left_today"] = left, ["keep_days"] = 90L, ["tickets"] = new List<object>(tickets),
        }, "", 200);

        public static SupportList NoList(string err, int code) => SupportRules.ListOf(false, null, err, code);

        public static SupportSent SentOk(long id, long left) => SupportRules.SentOf(true, new GDict { ["id"] = id, ["left_today"] = left }, "", 200);

        public static SupportSent NotSent(string err, int code) => SupportRules.SentOf(false, null, err, code);

        static GDict Row(long at, string kind, long d, string id, string reason) =>
            new GDict { ["at"] = at, ["kind"] = kind, ["d"] = d, ["w"] = 0L, ["ref"] = id, ["reason"] = reason };

        static GDict Order(string oid, string state, string inr, long coins, long at) =>
            new GDict { ["oid"] = oid, ["inr"] = inr, ["coins"] = coins, ["state"] = state, ["utr"] = null, ["pack"] = "p", ["created"] = at };

        /// <summary>TRANSACTIONS of a player who bought coins twice (one order expired), withdrew once and played one paid room.</summary>
        public static List<object> SomeMoney()
        {
            GDict bought = Row(NOW - HOUR, "buy", 50, ORDER, "Coins bought");
            bought["order"] = Order(ORDER, "paid", "50.00", 50, NOW - HOUR);
            GDict sent = Row(NOW - 3 * HOUR, "withdraw", -100, WITHDRAWAL, "Withdrawal");
            sent["withdrawal"] = new GDict { ["upi"] = "name@bank", ["state"] = "requested", ["note"] = "" };
            return ServerApi.TxItems(new List<object> { bought, Row(NOW - 2 * HOUR, "refund", 10, ROOM, "Refund: NIGHT ROOM (host closed the room)"), sent },
                new List<object> { Order(ORDER2, "expired", "10.00", 10, NOW - DAY) });
        }
    }

    /// <summary>A lobby on a live panel, `w` x `h`, with the fake link; the page opens over it.</summary>
    sealed class InboxScreen : IDisposable
    {
        public readonly SmalluiServices Phone = new SmalluiServices();
        public readonly FakeInboxLink Link = new FakeInboxLink();
        public readonly GodotWindow Window;
        public readonly Lobby Lobby;
        readonly Vector2 size;
        bool over;

        public InboxPage Page { get; private set; }

        public InboxScreen(int w = 1280, int h = 720)
        {
            size = new Vector2(w, h);
            LobbyHooks.ResetForTests();
            InboxHooks.ResetForTests();
            KeyboardLift.FakeHeight = -1;
            InboxHooks.Link = Link;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Window = new GodotWindow(Phone.Fonts, w, h);
            Lobby = new Lobby();
            Lobby.Ready(size);
            Window.Show(Lobby);
        }

        public void Dispose()
        {
            if (over)
                return;
            over = true;
            KeyboardLift.FakeHeight = -1;
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            InboxHooks.ResetForTests();
            LobbyHooks.ResetForTests();
            Window.Dispose();
            Phone.Dispose();
        }

        public InboxPage Open(string tab = "")
        {
            Page = InboxPage.Open(Lobby, tab);
            Settle();
            return Page;
        }

        /// <summary>SUPPORT at a topic's page.</summary>
        public InboxWrite Form(string topic)
        {
            Open(InboxPage.SUPPORT);
            Page.ShowForm(topic);
            return Written();
        }

        /// <summary>SUPPORT at the talk of the question `id`.</summary>
        public InboxWrite Talk(long id)
        {
            Open(InboxPage.SUPPORT);
            Tap("SupportRow_" + GStr.Format("%d", id));
            return Written();
        }

        /// <summary>The page's box, in this window.</summary>
        public InboxWrite Written()
        {
            if (Page.Write != null)
                Page.Write.Window = () => size;
            Settle();
            return Page.Write;
        }

        /// <summary>The page as it stands after a few frames.</summary>
        public void Settle() => EveryPage.Settle(Lobby);

        public VisualElement Modal => Lobby.Dialogs.Modal;

        public VisualElement Find(string name) => Modal?.Q(name);

        /// <summary>`name` is on the page and to be seen.</summary>
        public bool Shows(string name)
        {
            VisualElement e = Find(name);
            if (e == null)
                return false;
            for (; e != null; e = e.hierarchy.parent)
            {
                if (!UiLayout.IsVisible(e))
                    return false;
            }
            return true;
        }

        public string Text(string name) => Modal?.Q<Label>(name)?.text;

        /// <summary>The words of every label of that name, in the page's order.</summary>
        public List<string> Texts(string name, VisualElement under = null)
        {
            var seen = new List<string>();
            (under ?? Modal).Query<Label>(name).ForEach(l => seen.Add(l.text));
            return seen;
        }

        /// <summary>A finger's tap on it.</summary>
        public void Tap(string name)
        {
            VisualElement e = Find(name);
            Assert.That(e, Is.Not.Null, name + " is on the page");
            Settle();
            Press.TapOn(e, true);
            Settle();
        }

        /// <summary>The player types: the whole text of the box is `words` now.</summary>
        public void Type(string words)
        {
            Page.Write.Words.Text = words;
            Page.Write.Words.EmitTextChanged();
        }
    }
}
