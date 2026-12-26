// INBOX and SUPPORT, one page of the lobby with two side tabs, new in Unity (no Godot source: OWNER CHANGE 23 Dec).
//   INBOX    the messages the game's server keeps for this player (what became of his coins, withdrawals and rooms, and the
//            team's messages to everybody): the newest first, what he has not read marked NEW, its day and time in India's
//            clock; a tap goes on to the page of the game a message is about. They are read once they were shown.
//   SUPPORT  help without an e-mail or a phone number: MY QUESTIONS (WAITING FOR US, ANSWERED, CLOSED), then HOW CAN WE HELP?
//            with eight topics. A topic says what helps at once, lets him pick the order, withdrawal or paid room it is about,
//            and sends his words to the team (InboxWrite). A question opens as a talk with a reply box while it is not closed.
// The words, rules and calls are the server lane's (NotesRules, SupportRules, ServerApi.Notes.cs and .Support.cs), asked for
// through IInboxLink (InboxHooks). Back (the X, Android's) goes from a topic or a talk to SUPPORT's first page, then closes.
// Node names: InboxTab, SupportTab (UnreadBadge); InboxRows (InboxRow_<n>: InboxTitle, InboxNew, InboxBody, InboxWhen), InboxKeep;
// SupportHome (SupportRow_<id>: SupportTopic, SupportLast, SupportWhen, SupportState; SupportAll; SupportTopic_<code>);
// SupportForm (SupportHelp, SupportPick_<n>, SupportPickLine), SupportTalk (SupportMsg_<n>), SupportClosed, SupportAskNew;
// SupportWrite (InboxWrite); PageLine (LOADING..., what could not be loaded), EmptyState (EmptyText, EmptyLink), EmptySub.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class InboxPage
    {
        /// <summary>The two tabs.</summary>
        public const string INBOX = "inbox", SUPPORT = "support";
        public const int FOLLOW_MS = 250;
        /// <summary>MY QUESTIONS shows this many, the rest after SHOW ALL.</summary>
        public const int MINE_SHOWN = 3;
        /// <summary>A topic's tile, and how many stand side by side.</summary>
        public const float TILE_H = 88f;
        public const int TILES_A_ROW = 4;
        /// <summary>The widest a message of a talk gets.</summary>
        public const float BUBBLE_W = 620f;
        const float ROW_PAD = 14f;                  // a plate's margin at its left and right
        const string META = "inbox_page";
        static readonly string[] BR = { "br" };

        readonly Lobby lobby;
        readonly IInboxLink link;
        readonly LobbyDialogs.Page page;
        readonly VisualElement modal;
        readonly UiButton inboxTab, supportTab;
        int inboxSeen = -2, supportSeen = -2;       // the counts the tabs show

        NotesAnswer notes;                          // the last answer (null: none yet)
        bool notesAsked, notesTold;                 // it is asked for; what it has was shown, and is said to be read
        readonly HashSet<string> fresh = new HashSet<string>();     // the messages marked NEW until he leaves the tab
        SupportList list;
        bool listAsked, showAll;
        List<object> money;                         // TRANSACTIONS' rows, for the lists to pick from (null: not in yet)
        bool moneyAsked, moneyRead;                 // it is asked for; `money` is all of it (no: it could not be read)

        /// <summary>The tab that is open.</summary>
        public string Tab { get; private set; } = "";
        /// <summary>SUPPORT's page: "" its first one, a topic's code (a new question) or "#12" (that question's talk).</summary>
        public string At { get; private set; } = "";
        /// <summary>Where the player writes (null: nowhere on this page).</summary>
        public InboxWrite Write { get; private set; }

        VisualElement around, over;                 // what the page shows beside the box, hidden while he types
        UiBox picks, talk;
        UiScroll talkScroll, homeScroll;
        float homeAt;                               // how far SUPPORT's first page was scrolled when he left it
        VisualElement talkState;
        long talkId;
        string talkTopic = "";

        /// <summary>Opens the page over `lobby` (one page or popup at a time: LobbyDialogs) at `tab`; "" the one with something
        /// unread, INBOX first.</summary>
        public static InboxPage Open(Lobby lobby, string tab = "")
        {
            if (lobby == null)
                return null;
            var p = new InboxPage(lobby, InboxHooks.LinkNow());
            int a = p.link.InboxUnread, b = p.link.SupportUnread;
            if (tab != INBOX && tab != SUPPORT)
                tab = a < 0 || (a == 0 && b > 0) ? SUPPORT : INBOX;
            p.Show(tab == INBOX && a < 0 ? SUPPORT : tab);
            return p;
        }

        /// <summary>The page open over `lobby` now, or null.</summary>
        public static InboxPage Of(Lobby lobby)
        {
            VisualElement m = lobby?.Dialogs.Modal;
            return m != null ? UiLayout.GetMeta(m, META) as InboxPage : null;
        }

        InboxPage(Lobby lobby, IInboxLink link)
        {
            this.lobby = lobby;
            this.link = link;
            page = lobby.Dialogs.OpenPage("", true);
            modal = lobby.Dialogs.Modal;
            UiLayout.SetMeta(modal, META, this);
            lobby.Dialogs.OnBack = Back;
            inboxTab = SideTab(NotesRules.TITLE, INBOX, "InboxTab");
            supportTab = SideTab(SupportRules.TITLE, SUPPORT, "SupportTab");
            Follow();
            page.body.schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        UiButton SideTab(string text, string tab, string node)
        {
            UiButton b = UiKit.SideTab(text, false, 22, new Vector2(0f, 64f));
            b.name = node;
            b.Pressed += () => Show(tab);
            page.tabs.AddChild(b);
            return b;
        }

        /// <summary>Whether this page is still the one the lobby shows, on the screen (an answer of the server can come after it was
        /// closed, or after the lobby went).</summary>
        bool Alive => ReferenceEquals(lobby.Dialogs.Modal, modal) && modal.panel != null;

        /// <summary>The counts, as the lobby's poll and this page's own calls say them: each tab's red circle, no INBOX tab while
        /// that part is off, and the open tab asked for again when something new came. Allocates nothing while they stay.</summary>
        public void Follow() => TakeCounts(false, false);

        /// <summary>`notesCame`, `listCame`: that list just came in, its count with it: what is new is in it already.</summary>
        void TakeCounts(bool notesCame, bool listCame)
        {
            int a = link.InboxUnread, b = link.SupportUnread;
            if (a == inboxSeen && b == supportSeen)
                return;
            bool newNote = !notesCame && inboxSeen >= 0 && a > inboxSeen, newAnswer = !listCame && supportSeen >= 0 && b > supportSeen;
            inboxSeen = a;
            supportSeen = b;
            UiLayout.SetVisible(inboxTab, a >= 0);
            page.tabs.Sort();
            InboxDraw.Count(inboxTab, a, 14f, 20f);
            InboxDraw.Count(supportTab, b, 14f, 20f);
            if (Tab == INBOX && a < 0)
                Show(SUPPORT);
            else if (Tab == INBOX && newNote)
                AskNotes();
            else if (Tab == SUPPORT && newAnswer)
                AskList();
        }

        /// <summary>A tab, at its first page, read again.</summary>
        public void Show(string tab)
        {
            Tab = tab;
            UiKit.StyleSideTab(inboxTab, tab == INBOX);
            UiKit.StyleSideTab(supportTab, tab == SUPPORT);
            page.title.text = tab == INBOX ? NotesRules.TITLE : SupportRules.TITLE;
            if (tab == INBOX)
            {
                fresh.Clear();
                ShowNotes();
                AskNotes();
            }
            else
            {
                if (!moneyRead)
                    money = null;                   // (ShowHome asks for it again where it needs it)
                ShowHome();
                AskList();
            }
        }

        /// <summary>The X and Android back: the phone's keyboard goes first, then a topic or a talk goes back to SUPPORT's first
        /// page, any other page closes.</summary>
        public void Back()
        {
            if (Write != null && Write.Typing)
                Write.PutKeysAway();
            else if (Tab == SUPPORT && At != "")
                ShowHome();
            else
                lobby.Dialogs.CloseModal();
        }

        // ---------------------------------------------------------------- what every page has

        /// <summary>The page's content anew: an empty column named `node` filling it.</summary>
        UiBox NewView(string node, int separation)
        {
            if (homeScroll != null)
                homeAt = homeScroll.ScrollVertical;
            homeScroll = null;
            page.body.Clear();
            Write = null;
            around = over = null;
            picks = talk = null;
            talkScroll = null;
            talkState = null;
            talkId = 0;
            var v = new UiBox(true) { name = node };
            v.Separation = separation;
            Fill(v);
            page.body.AddChild(v);
            return v;
        }

        /// <summary>It takes the room left in its box, both ways (its own content does not ask for more).</summary>
        static T Fill<T>(T e) where T : VisualElement
        {
            UiLayout.SetSizeFlagsHorizontal(e, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(e, UiLayout.SIZE_EXPAND_FILL);
            e.style.flexBasis = 0f;
            return e;
        }

        static Label Text(string text, int size, Color color, string kind, string node)
        {
            Label l = SocialKit.Wrapped(text, size, color, kind);
            l.name = node;
            return l;
        }

        /// <summary>One line in the middle of the page: LOADING...</summary>
        static Label MidLine(string text)
        {
            Label l = Text(text, 22, UiKit.TEXT_DIM, "bold", "PageLine");
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            return Fill(l);
        }

        /// <summary>Nothing to show: the lists' own empty look, `sub` in plain words under it, and TRY AGAIN with `again`.</summary>
        static UiBox Nothing(string text, string sub, System.Action again = null)
        {
            var v = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center };
            v.Separation = 6;
            Fill(v);
            UiBox empty = SocialKit.EmptyState(text, again != null ? "TRY AGAIN" : "");
            if (again != null && UiLayout.GetMeta(empty, "link") is UiButton b)
                b.Pressed += again;
            v.AddChild(empty);
            if (sub != "")
            {
                Label l = Text(sub, 18, UiKit.TEXT_DIM, "semi", "EmptySub");
                l.style.unityTextAlign = TextAnchor.UpperCenter;
                l.style.maxWidth = 640f;
                UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_SHRINK_CENTER);
                v.AddChild(l);
            }
            return v;
        }

        static UiScroll ListIn(UiBox view, string node, int separation, out UiBox rows)
        {
            UiScroll sc = SocialKit.Scroll(node + "Scroll");
            Fill(sc);
            view.AddChild(sc);
            rows = new UiBox(true) { name = node };
            rows.Separation = separation;
            UiLayout.SetSizeFlagsHorizontal(rows, UiLayout.SIZE_EXPAND_FILL);
            sc.Add(rows);
            return sc;
        }

        /// <summary>A plate in the lists' look.</summary>
        static StyleBoxFlat RowBox(Color color)
        {
            StyleBoxFlat st = UiKit.Chamfer(color, 6, 0, Color.clear, ROW_PAD, BR);
            st.ContentMarginTop = 8f;
            st.ContentMarginBottom = 8f;
            return st;
        }

        /// <summary>A row that opens something: the plate as a button, lighter under the finger, teal while held.</summary>
        static UiButton RowButton(string node, float height)
        {
            var b = new UiButton { name = node, focusable = false };
            b.CustomMinimumSize = new Vector2(0f, height);
            StyleRow(b, false);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Pressed += () => UiKit.Play("ui_click", -4.0);
            return b;
        }

        static void StyleRow(UiButton b, bool on)
        {
            StyleBoxFlat normal = RowBox(on ? UiColor.WithAlpha(UiKit.ACCENT, 0.16f) : UiKit.ROW);
            if (on)
            {
                normal.SetBorderWidthAll(2);
                normal.BorderColor = UiKit.ACCENT;
            }
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = UiColor.Lightened(normal.BgColor, 0.08f);
            var down = (StyleBoxFlat)normal.Duplicate();
            down.BgColor = UiColor.WithAlpha(UiKit.LINE, 0.16f);
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("pressed", down);
            b.AddThemeStyleboxOverride("hover_pressed", down);
        }

        /// <summary>A row's content over its button (touches pass to it).</summary>
        static UiBox Inside(UiButton b, int separation)
        {
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = separation;
            UiKit.FullRect(h);
            h.style.left = 16f;
            h.style.right = 14f;
            h.style.unityTextAlign = TextAnchor.MiddleLeft;     // (a button's own words stand in its middle)
            b.Add(h);
            return h;
        }

        /// <summary>A column of a row that takes the width left (its lines end in "..." or wrap inside it).</summary>
        static UiBox Column(UiBox row, int separation)
        {
            var c = new UiBox(true) { pickingMode = PickingMode.Ignore, Alignment = UiBox.AlignmentMode.Center };
            c.Separation = separation;
            UiLayout.SetSizeFlagsHorizontal(c, UiLayout.SIZE_EXPAND_FILL);
            c.style.flexBasis = 0f;
            c.style.minWidth = 0f;
            row.AddChild(c);
            return c;
        }

        /// <summary>NEW, for what he has not read.</summary>
        static Label NewMark(string node)
        {
            Label l = UiKit.Label("NEW", 17, UiKit.ON_ACCENT, "heavy");
            l.name = node;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            StyleBoxFlat box = UiKit.Box(UiKit.DOT, 3, 0, null, 7f);
            box.ContentMarginTop = 0f;
            box.ContentMarginBottom = 0f;
            SocialKit.LabelBox(l, box);
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_SHRINK_CENTER);
            return l;
        }

        // ---------------------------------------------------------------- INBOX

        void AskNotes()
        {
            if (notesAsked)
                return;
            notesAsked = true;
            link.Notes(a =>
            {
                notesAsked = false;
                if (!Alive)
                    return;
                if (a.Ok || notes == null || !notes.Ok)     // (a list once read stays when the net fails later)
                {
                    notes = a;
                    notesTold = false;
                    if (Tab == INBOX && !a.Off)
                        ShowNotes();
                }
                if (a.Off && Tab == INBOX)
                    Show(SUPPORT);
                TakeCounts(true, false);
            });
        }

        void ShowNotes()
        {
            UiBox v = NewView("InboxView", 8);
            At = "";
            if (notes == null)
                v.AddChild(MidLine(NotesRules.LOADING));
            else if (!notes.Ok)
                v.AddChild(Nothing(notes.Text, "", AskNotesAgain));
            else if (notes.Rows.Count == 0)
                v.AddChild(Nothing(NotesRules.EMPTY, link.MoneyShown ? NotesRules.EMPTY_SUB : NotesRules.EMPTY_SUB_FREE));
            else
                FillNotes(v);
        }

        void AskNotesAgain()
        {
            notes = null;
            ShowNotes();
            AskNotes();
        }

        void FillNotes(UiBox v)
        {
            UiScroll sc = ListIn(v, "InboxRows", 6, out UiBox rows);
            long now = link.NowMs;
            bool first = !notesTold, unread = false;
            notesTold = true;
            for (int i = 0; i < notes.Rows.Count; i++)
            {
                NoteRow n = notes.Rows[i];
                if (first && !n.Read)
                {
                    unread = true;
                    fresh.Add(n.Id);
                }
                rows.AddChild(NoteRowOf(n, i, now, fresh.Contains(n.Id)));
            }
            UiKit.DragScroll(sc, rows);
            v.AddChild(Text(GStr.Format(NotesRules.KEEP_FMT, (long)notes.KeepDays), 17, UiKit.TEXT_DIM, "semi", "InboxKeep"));
            if (unread)                     // (they are on the screen now: up to the newest of this list, not one that came since)
                link.NotesRead(notes.N, notes.C);
        }

        UiPanel NoteRowOf(NoteRow n, int i, long now, bool isNew)
        {
            var row = new UiPanel { name = "InboxRow_" + GStr.Format("%d", (long)i) };
            StyleBoxFlat st = RowBox(UiKit.ROW);
            st.ContentMarginLeft = 18f;
            if (isNew)
            {
                st.BorderWidthLeft = 4;
                st.BorderColor = UiKit.TEXT;
            }
            row.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(row, new Vector2(0f, 64f));
            var h = new UiBox(false);
            h.Separation = 12;
            row.AddChild(h);
            UiBox col = Column(h, 2);
            var head = new UiBox(false);
            head.Separation = 10;
            col.AddChild(head);
            Label title = UiKit.Label(n.Title, 20, UiKit.TEXT, "bold");
            title.name = "InboxTitle";
            head.AddChild(title);
            if (isNew)
                head.AddChild(NewMark("InboxNew"));
            if (n.Body != "")
                col.AddChild(Text(n.Body, 17, UiColor.WithAlpha(UiKit.TEXT, 0.82f), "semi", "InboxBody"));
            Label when = UiKit.Label(NotesRules.WhenText(n.At, now), 17, UiKit.TEXT_DIM, "semi");
            when.name = "InboxWhen";
            UiLayout.SetSizeFlagsVertical(when, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(when);
            NoteGo go = NotesRules.GoOf(n.Go, out string id);
            if (go != NoteGo.None && link.Leads(go))
            {
                h.AddChild(InboxDraw.Chevron());
                UiKit.OnTap(row, () =>
                {
                    if (!Alive)
                        return;
                    UiKit.Play("ui_click", -4.0);
                    link.Follow(lobby, go, id);
                });
            }
            return row;
        }

        // ---------------------------------------------------------------- SUPPORT's first page

        void AskList()
        {
            if (listAsked)
                return;
            listAsked = true;
            link.Questions(a =>
            {
                listAsked = false;
                if (!Alive)
                    return;
                if (a.Ok || list == null || !list.Ok || a.Off || a.Shut)
                    list = a;
                if (Tab == SUPPORT)
                    ListCame();
                TakeCounts(false, true);
            });
        }

        /// <summary>The questions are in (again): the page shown now with them. Where he writes his words stay.</summary>
        void ListCame()
        {
            if (At == "")
                ShowHome();
            else if (list.Off || list.Shut)
                ShowHome();
            else if (talkId > 0)
            {
                SupportTicket t = Ticket(talkId);
                if (t == null && list.Ok)
                {
                    WordsGoOn(talkId, talkTopic, "");
                    ShowHome();             // (it is not there any more)
                }
                else if (t != null && SupportRules.CanReply(t) != (Write != null))
                    ShowTalk(t);            // (closed meanwhile, or open again)
                else if (t != null)
                {
                    FillTalk(t);
                    if (Write != null && !Write.Busy)
                        Write.Refuse(SupportRules.ReplyRefusal(list));
                }
            }
            else if (Write != null && !Write.Busy)
                Write.Refuse(SupportRules.AskRefusal(list));
        }

        SupportTicket Ticket(long id)
        {
            if (list == null)
                return null;
            foreach (SupportTicket t in list.Tickets)
            {
                if (t.Id == id)
                    return t;
            }
            return null;
        }

        /// <summary>The foot of SUPPORT: who answers complaints (Login.Officer) and where to write without the game.</summary>
        static Label Complaints()
        {
            Label l = Text(SupportRules.Complaints(Login.Officer(), CoinsTexts.CONTACT), 17, UiKit.TEXT_DIM, "semi", "SupportComplaints");
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            return l;
        }

        void ShowHome()
        {
            UiBox v = NewView("SupportHome", 8);
            At = "";
            if (list == null)
            {
                v.AddChild(MidLine(SupportRules.LOADING));
                return;
            }
            if (list.Off)
            {
                v.AddChild(Nothing(SupportRules.OffText(), SupportRules.OffSub()));
                v.AddChild(Complaints());
                return;
            }
            if (list.Shut)
            {
                v.AddChild(Nothing(list.Text, ""));
                v.AddChild(Complaints());
                return;
            }
            UiScroll sc = ListIn(v, "SupportRows", 8, out UiBox rows);
            if (!list.Ok)
                rows.AddChild(FailedRow());
            if (list.Tickets.Count > 0)
            {
                rows.AddChild(UiKit.Section(SupportRules.MINE));
                long now = link.NowMs;
                int shown = showAll ? list.Tickets.Count : Mathf.Min(MINE_SHOWN, list.Tickets.Count);
                for (int i = 0; i < shown; i++)
                    rows.AddChild(TicketRow(list.Tickets[i], now));
                if (shown < list.Tickets.Count)
                {
                    UiButton all = SocialKit.LinkButton(GStr.Format(SupportRules.ALL_FMT, (long)list.Tickets.Count), 18);
                    all.name = "SupportAll";
                    UiLayout.SetSizeFlagsHorizontal(all, UiLayout.SIZE_SHRINK_BEGIN);
                    all.Pressed += () =>
                    {
                        showAll = true;
                        ShowHome();
                    };
                    rows.AddChild(all);
                }
            }
            if (list.Tickets.Count > 0)
                rows.AddChild(UiKit.Spacer(2f));
            rows.AddChild(UiKit.Section(SupportRules.TOPICS_HEAD));
            UiBox line = null;
            int tiles = 0;
            foreach (KeyValuePair<string, string> topic in SupportRules.TOPICS)
            {
                if (!TopicShown(topic.Key))
                    continue;
                if (tiles++ % TILES_A_ROW == 0)
                {
                    line = new UiBox(false);
                    line.Separation = 10;
                    rows.AddChild(line);
                }
                line.AddChild(TopicTile(topic.Key, topic.Value));
            }
            for (; tiles % TILES_A_ROW != 0; tiles++)       // (a last row that is not full: its tiles as wide as the others)
            {
                var free = new VisualElement { pickingMode = PickingMode.Ignore };
                UiLayout.SetSizeFlagsHorizontal(free, UiLayout.SIZE_EXPAND_FILL);
                free.style.flexBasis = 0f;
                free.style.paddingLeft = ROW_PAD;           // (a tile has its plate's margins)
                free.style.paddingRight = ROW_PAD;
                line.AddChild(free);
            }
            rows.AddChild(UiKit.Spacer(2f));
            rows.AddChild(Complaints());
            UiKit.DragScroll(sc, rows);
            homeScroll = sc;
            if (homeAt > 0f)
                ScrollTo(sc, homeAt);                       // (back from a question or a topic: where he was)
            if (!link.MoneyShown && money == null)
                AskMoney();
        }

        /// <summary>The three topics about money are there while the game shows its money parts. While the owner has those
        /// switched off nothing speaks of them, here neither, but to a player who has an order, a withdrawal or a paid room of his
        /// own from before: he can ask about it at any time.</summary>
        bool TopicShown(string topic) =>
            !SupportRules.HasPicks(topic) || link.MoneyShown || SupportRules.PicksOf(topic, money).Count > 0;

        /// <summary>The questions could not be read: why, and TRY AGAIN (the topics help without them).</summary>
        UiPanel FailedRow()
        {
            var row = new UiPanel { name = "SupportFailed" };
            row.AddThemeStyleboxOverride("panel", RowBox(UiKit.ROW));
            var h = new UiBox(false);
            h.Separation = 12;
            row.AddChild(h);
            Column(h, 0).AddChild(Text(list.Text, 18, UiKit.BAD, "bold", "PageLine"));
            UiButton again = UiKit.Button("TRY AGAIN", 18, "light", new Vector2(170f, UiKit.TOUCH_MIN));
            again.name = "SupportAgain";
            again.Pressed += () =>
            {
                list = null;
                Show(SUPPORT);
            };
            h.AddChild(again);
            return row;
        }

        UiButton TopicTile(string code, string words)
        {
            UiButton b = RowButton("SupportTopic_" + code, TILE_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.style.flexBasis = 0f;
            UiBox h = Inside(b, 14);
            h.AddChild(InboxDraw.TopicMark(code, 40f));
            Column(h, 0).AddChild(Text(words, 21, UiKit.TEXT, "heavy", "TopicWords"));
            b.Pressed += () => ShowForm(code);
            return b;
        }

        UiButton TicketRow(SupportTicket t, long now)
        {
            UiButton b = RowButton("SupportRow_" + GStr.Format("%d", t.Id), 68f);
            UiBox h = Inside(b, 14);
            UiBox col = Column(h, 1);
            var head = new UiBox(false) { pickingMode = PickingMode.Ignore };
            head.Separation = 10;
            col.AddChild(head);
            Label topic = UiKit.Label(SupportRules.TopicWord(t.Topic), 20, UiKit.TEXT, "bold");
            topic.name = "SupportTopic";
            head.AddChild(topic);
            if (t.Unread)
                head.AddChild(NewMark("SupportNew"));
            if (t.Msgs.Count > 0)
            {
                SupportMsg m = t.Msgs[t.Msgs.Count - 1];
                Label last = UiKit.Ellipsis(UiKit.Label((m.Mine ? SupportRules.ME : SupportRules.TEAM) + ": " + m.Words.Replace('\n', ' '), 17, UiKit.TEXT_DIM, "semi"));
                last.name = "SupportLast";
                col.AddChild(last);
            }
            Label when = UiKit.Label(NotesRules.WhenText(t.Upd, now), 17, UiKit.TEXT_DIM, "semi");
            when.name = "SupportWhen";
            UiLayout.SetSizeFlagsVertical(when, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(when);
            h.AddChild(InboxDraw.StatePill(t.State));
            h.AddChild(InboxDraw.Chevron());
            b.Pressed += () =>
            {
                SupportTicket open = Ticket(t.Id);
                if (open != null)
                    ShowTalk(open);
            };
            return b;
        }

        // ---------------------------------------------------------------- a new question

        /// <summary>A topic: what helps at once and what it is about on the left, the words on the right.</summary>
        public void ShowForm(string topic)
        {
            UiBox v = NewView("SupportForm", 0);
            At = topic;
            var h = new UiBox(false);
            h.Separation = 26;
            Fill(h);
            v.AddChild(h);
            var left = new UiBox(true) { name = "SupportAbout" };
            left.style.width = Length.Percent(46f);
            UiLayout.SetSizeFlagsVertical(left, UiLayout.SIZE_FILL);
            h.AddChild(left);
            UiScroll sc = ListIn(left, "SupportAboutRows", 8, out UiBox rows);
            rows.AddChild(UiKit.Section(SupportRules.TopicWord(topic)));
            rows.AddChild(HelpOf(topic));
            if (SupportRules.HasPicks(topic))
            {
                rows.AddChild(UiKit.Spacer(2f));
                rows.AddChild(UiKit.Section(SupportRules.PICK_HEAD, 17));
                picks = new UiBox(true) { name = "SupportPicks" };
                picks.Separation = 6;
                rows.AddChild(picks);
            }
            UiKit.DragScroll(sc, rows);
            around = left;
            var write = new InboxWrite(SupportRules.WordsHeadOf(topic), SupportRules.WORDS_HINT, InboxWrite.FORM_H, link.MyId, topic);
            UiLayout.SetSizeFlagsHorizontal(write, UiLayout.SIZE_EXPAND_FILL);
            write.style.flexBasis = 0f;
            write.TypingChanged += HideAround;
            write.Sent += words => Send(write, 0, topic, words);
            h.AddChild(write);
            Write = write;
            write.Refuse(SupportRules.AskRefusal(list));
            if (picks != null)
            {
                FillPicks();
                AskMoney();
            }
        }

        void HideAround()
        {
            bool typing = Write != null && Write.Typing;
            if (around != null)
                UiLayout.SetVisible(around, !typing);
            if (over != null)
                UiLayout.SetVisible(over, !typing);
            (around?.hierarchy.parent as UiBox)?.Sort();
        }

        static UiPanel HelpOf(string topic)
        {
            var plate = new UiPanel { name = "SupportHelp" };
            StyleBoxFlat st = RowBox(UiKit.ROW);
            st.ContentMarginTop = 12f;
            st.ContentMarginBottom = 12f;
            plate.AddThemeStyleboxOverride("panel", st);
            var v = new UiBox(true);
            v.Separation = 10;
            plate.AddChild(v);
            foreach (string line in SupportRules.HelpOf(topic))
            {
                var row = new UiBox(false);
                row.Separation = 10;
                v.AddChild(row);
                var dot = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.34f), pickingMode = PickingMode.Ignore };
                UiLayout.SetCustomMinimumSize(dot, new Vector2(6f, 6f));
                UiLayout.SetSizeFlagsVertical(dot, UiLayout.SIZE_SHRINK_BEGIN);
                dot.style.top = 8f;
                row.AddChild(dot);
                Column(row, 0).AddChild(Text(line, 17, UiKit.TEXT, "semi", "SupportHelpLine"));
            }
            return plate;
        }

        void AskMoney()
        {
            if (moneyAsked)
                return;
            moneyAsked = true;
            link.Money((rows, read) =>
            {
                moneyAsked = false;
                money = rows ?? new List<object>();
                moneyRead = read;
                if (!Alive || Tab != SUPPORT)
                    return;
                if (picks != null)
                    FillPicks();
                else if (At == "" && !link.MoneyShown)
                    ShowHome();
            });
        }

        /// <summary>The player's own orders, withdrawals or paid rooms: one can be picked, a second tap lets it go.</summary>
        void FillPicks()
        {
            picks.Clear();
            List<SupportPick> own = SupportRules.PicksOf(At, money);
            string line = money == null ? SupportRules.LOADING : SupportRules.PickLine(At, own.Count, moneyRead);
            long now = link.NowMs;
            var buttons = new List<UiButton>();
            for (int i = 0; i < own.Count; i++)
            {
                SupportPick p = own[i];
                UiButton b = RowButton("SupportPick_" + GStr.Format("%d", (long)i), UiKit.TOUCH_MIN);
                UiLayout.SetMeta(b, "ref", p.Ref);
                StyleRow(b, p.Ref == Write.Pick);
                UiBox h = Inside(b, 10);
                UiBox col = Column(h, 0);
                Label title = UiKit.Ellipsis(UiKit.Label(p.Title, 18, UiKit.TEXT, "bold"));
                title.name = "SupportPickTitle";
                col.AddChild(title);
                col.AddChild(UiKit.Ellipsis(UiKit.Label(NotesRules.WhenText(p.At, now), 17, UiKit.TEXT_DIM, "semi")));
                Label state = UiKit.Label(p.State, 17, UiKit.TEXT_DIM, "bold");
                UiLayout.SetSizeFlagsVertical(state, UiLayout.SIZE_SHRINK_CENTER);
                h.AddChild(state);
                b.Pressed += () =>
                {
                    if (Write == null || Write.Busy)
                        return;
                    Write.Pick = Write.Pick == p.Ref ? "" : p.Ref;
                    foreach (UiButton x in buttons)
                        StyleRow(x, UiLayout.GetMeta(x, "ref") as string == Write.Pick);
                };
                buttons.Add(b);
                picks.AddChild(b);
            }
            if (line != "")
                picks.AddChild(Text(line, 17, UiKit.TEXT_DIM, "semi", "SupportPickLine"));
            if (picks.hierarchy.parent is UiBox rows && rows.GetFirstAncestorOfType<UiScroll>() is UiScroll sc)
                UiKit.DragScroll(sc, rows);
        }

        // ---------------------------------------------------------------- sending

        void Send(InboxWrite write, long id, string topic, string words)
        {
            string me = link.MyId, pick = id > 0 ? "" : write.Pick, key = InboxDrafts.KeyOf(id, topic);
            InboxDrafts.Go(me, key);
            write.SetBusy(true);
            link.Send(id, topic, pick, words, a =>
            {
                InboxDrafts.Came(me, key, a.Ok, a.Text);
                InboxPage now = Of(lobby);              // (he can have closed this page meanwhile, and opened it again)
                bool open = now != null && now.Alive;
                if (!a.Ok && !(open && now.WritesAt(key)))
                    PillFx.Toast?.Invoke(lobby, SupportRules.NOT_SENT_NOTE, SupportRules.NOT_SENT_TAP, () => OpenAt(lobby, id, topic), "v_info", SocialKit.TOAST_TOP);
                if (open)
                    now.SentCame(a, id, topic, pick, words);
            });
        }

        /// <summary>He looks at the box where these words are written.</summary>
        bool WritesAt(string key) => Tab == SUPPORT && Write != null && At == key;

        /// <summary>A message's answer, on the page that is open by then: its box says what became of it, SUPPORT's first page has the
        /// question at once.</summary>
        void SentCame(SupportSent a, long id, string topic, string pick, string words)
        {
            bool here = WritesAt(InboxDrafts.KeyOf(id, topic));
            if (a.Ok)
                Added(a, id, topic, pick, words);
            if (here && a.Ok)
                ShowTalk(Ticket(a.Id), a.Text);
            else if (here)
            {
                Write.SetBusy(false);
                Write.Say(a.Text, false);
            }
            else if (a.Ok && Tab == SUPPORT && At == "")
                ShowHome();
            AskList();                                  // (what the server has now: also after a refusal)
        }

        /// <summary>The words that did not go, in their box again: a new question's page, or its question's talk (SUPPORT's first page
        /// while the questions are not in yet).</summary>
        static void OpenAt(Lobby lobby, long id, string topic)
        {
            InboxPage p = Of(lobby);
            if (p == null)
                p = Open(lobby, SUPPORT);
            else
                p.Show(SUPPORT);
            if (id <= 0)
                p.ShowForm(topic);
            else if (p.Ticket(id) is SupportTicket t)
                p.ShowTalk(t);
        }

        /// <summary>What was sent, in the list at once (the server's own follows). The same message sent again after its answer was
        /// lost can be there already: the server keeps it once.</summary>
        void Added(SupportSent a, long id, string topic, string pick, string words)
        {
            if (list == null || !list.Ok)
                list = new SupportList { Ok = true };
            list.LeftToday = a.LeftToday;
            long now = link.NowMs;
            string clean = SupportRules.CleanWords(words);
            SupportTicket t = Ticket(a.Id);
            if (t == null)
                t = new SupportTicket { Id = a.Id, Topic = topic, Ref = SupportRules.RefOf(pick), At = now };
            else
                list.Tickets.Remove(t);
            t.State = SupportRules.OPEN;
            t.Upd = now;
            SupportMsg last = t.Msgs.Count > 0 ? t.Msgs[t.Msgs.Count - 1] : null;
            if (last == null || !last.Mine || last.Words != clean)
                t.Msgs.Add(new SupportMsg { Mine = true, At = now, Words = clean });
            list.Tickets.Insert(0, t);
            homeAt = 0f;                                    // (it is the first of MY QUESTIONS now)
        }

        // ---------------------------------------------------------------- a question's talk

        /// <summary>A question: its topic and state, the talk, and where to write on (or that it is closed). `said`: the line under
        /// the box (a message just sent).</summary>
        public void ShowTalk(SupportTicket t, string said = "")
        {
            UiBox v = NewView("SupportTalk", 10);
            At = InboxDrafts.KeyOf(t.Id, t.Topic);
            talkId = t.Id;
            talkTopic = t.Topic;
            var head = new UiBox(false) { name = "SupportTalkHead" };
            head.Separation = 14;
            UiLayout.SetCustomMinimumSize(head, new Vector2(0f, 34f));
            v.AddChild(head);
            Label topic = UiKit.Label(SupportRules.TopicWord(t.Topic), 24, UiKit.TEXT, "heavy");
            topic.name = "SupportTopic";
            UiLayout.SetSizeFlagsVertical(topic, UiLayout.SIZE_SHRINK_CENTER);
            head.AddChild(topic);
            talkState = new VisualElement { pickingMode = PickingMode.Ignore };
            UiLayout.SetSizeFlagsVertical(talkState, UiLayout.SIZE_SHRINK_CENTER);
            head.AddChild(talkState);
            string about = SupportRules.RefText(t.Ref);
            if (about != "")
            {
                Label l = UiKit.Label(about, 17, UiKit.TEXT_DIM, "semi");
                l.name = "SupportRef";
                UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_SHRINK_CENTER);
                head.AddChild(l);
            }
            Label number = UiKit.Label(SupportRules.NumberText(t.Id), 17, UiKit.TEXT_DIM, "semi");
            number.name = "SupportNumber";
            UiLayout.SetSizeFlagsVertical(number, UiLayout.SIZE_SHRINK_CENTER);
            head.AddChild(number);
            talkScroll = ListIn(v, "SupportTalkRows", 10, out UiBox rows);
            rows.style.paddingRight = 14f;          // (his own messages end at the right: clear of the list's bar)
            talk = rows;
            around = head;
            over = talkScroll;
            if (SupportRules.CanReply(t))
            {
                var write = new InboxWrite("", SupportRules.REPLY_HINT, InboxWrite.TALK_H, link.MyId, At);
                UiLayout.SetSizeFlagsHorizontal(write, UiLayout.SIZE_EXPAND_FILL);
                write.TypingChanged += HideAround;
                write.Sent += words => Send(write, t.Id, t.Topic, words);
                v.AddChild(write);
                Write = write;
                write.Refuse(SupportRules.ReplyRefusal(list));
                if (said != "")
                    write.Say(said, true);
            }
            else
                v.AddChild(ClosedRow(t));
            FillTalk(t);
        }

        void FillTalk(SupportTicket t)
        {
            talkState.Clear();
            talkState.Add(InboxDraw.StatePill(t.State));
            talk.Clear();
            long now = link.NowMs;
            for (int i = 0; i < t.Msgs.Count; i++)
                talk.AddChild(Bubble(t.Msgs[i], i, now));
            UiKit.DragScroll(talkScroll, talk);
            ScrollTo(talkScroll, 1e9f);                     // (the newest message in sight)
            if (t.Unread)
            {
                t.Unread = false;
                link.AnswersRead(t.Id, t.LastAnswer);       // (up to the newest one shown here)
            }
        }

        /// <summary>A new list scrolled to `y`, once it is laid out (its bar's place takes a frame more).</summary>
        static void ScrollTo(UiScroll sc, float y)
        {
            int frames = 0;
            sc.schedule.Execute(() =>
            {
                frames++;
                sc.ScrollVertical = y;
            }).Every(0).Until(() => frames >= 3);
        }

        /// <summary>One message: who and when over its words; the player's on the right, the team's on the left.</summary>
        static UiBox Bubble(SupportMsg m, int i, long now)
        {
            var col = new UiBox(true) { name = "SupportMsg_" + GStr.Format("%d", (long)i) };
            col.Separation = 4;
            int side = m.Mine ? UiLayout.SIZE_SHRINK_END : UiLayout.SIZE_SHRINK_BEGIN;
            var head = new UiBox(false);
            head.Separation = 10;
            UiLayout.SetSizeFlagsHorizontal(head, side);
            head.AddChild(UiKit.Label(m.Mine ? SupportRules.ME : SupportRules.TEAM, 17, m.Mine ? UiKit.ACCENT_LINE : CoinsDraw.GREEN, "bold"));
            Label when = UiKit.Label(NotesRules.WhenText(m.At, now), 17, UiKit.TEXT_DIM, "semi");
            UiLayout.SetSizeFlagsVertical(when, UiLayout.SIZE_SHRINK_CENTER);
            head.AddChild(when);
            col.AddChild(head);
            var p = new UiPanel();
            p.Panel = UiKit.Box(UiKit.BUBBLE, 0, 1, m.Mine ? UiColor.WithAlpha(UiKit.LINE, 0.16f) : UiColor.WithAlpha(CoinsDraw.GREEN, 0.5f), 12f);
            UiLayout.SetSizeFlagsHorizontal(p, side);
            Label l = UiKit.Label(m.Words, 18, UiKit.TEXT, "semi");
            l.name = "SupportMsgWords";
            l.style.whiteSpace = WhiteSpace.PreWrap;        // its line breaks as he made them
            float widest = 0f;
            foreach (string line in m.Words.Split('\n'))
                widest = Mathf.Max(widest, UiKit.StringWidth("semi", line, 18));
            UiLayout.SetCustomMinimumSize(l, new Vector2(Mathf.Min(widest + 4f, BUBBLE_W), 0f));
            l.style.maxWidth = BUBBLE_W;                    // (Hindi and emoji count 0 in the width measured here: SocialChat)
            p.AddChild(l);
            col.AddChild(p);
            return col;
        }

        UiPanel ClosedRow(SupportTicket t)
        {
            var row = new UiPanel { name = "SupportClosed" };
            row.AddThemeStyleboxOverride("panel", RowBox(UiKit.ROW));
            var h = new UiBox(false);
            h.Separation = 12;
            row.AddChild(h);
            UiBox col = Column(h, 2);
            col.AddChild(Text(SupportRules.CLOSED_LINE, 19, UiKit.TEXT, "bold", "SupportClosedLine"));
            col.AddChild(Text(GStr.Format(SupportRules.KEEP_FMT, (long)(list?.KeepDays ?? SupportRules.KEEP_DAYS)), 17, UiKit.TEXT_DIM, "semi", "SupportKeep"));
            UiButton ask = UiKit.Button(SupportRules.ASK_NEW, 20, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
            ask.name = "SupportAskNew";
            ask.Pressed += () => ShowForm(WordsGoOn(t.Id, t.Topic, t.Ref));
            h.AddChild(ask);
            return row;
        }

        /// <summary>What he had typed into a question that is closed or gone goes on into a new one of its topic (about the same
        /// thing), unless he has begun such a one already. Returns that topic.</summary>
        string WordsGoOn(long id, string of, string about)
        {
            string topic = SupportRules.IsTopic(of) ? of : "other", me = link.MyId, old = InboxDrafts.KeyOf(id, of), words = InboxDrafts.Words(me, old);
            if (words != "" && InboxDrafts.Words(me, topic) == "")
            {
                InboxDrafts.Keep(me, topic, words, about);
                InboxDrafts.Drop(old);
            }
            return topic;
        }
    }
}
