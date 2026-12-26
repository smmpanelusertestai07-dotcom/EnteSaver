// CUPS, new in Unity (no Godot source; design/CUPS.txt): the tournaments that run by themselves. At the left the cups (name, day
// and hour in India's time, FREE or the entry, the places left), at the right the chosen one: its picture, HOW IT GOES (with an
// entry also HOW IT PAYS), its players, table or tree, his own matches and the rules, and at the foot what he does next: sign
// up, check in, find a match, play. The game's server runs the cup (server/src/cups.js); this page asks it again by itself as
// often as the moment needs (CupsRules.AgainS) and stands still in between: nothing is built or allocated while nothing changes.
// His match starts from here through the same door a room uses (CupsMatch.cs); a page that closes leaves the door.
// In a cup of teams the first of the four makes the team and sends its code to his friends; they come with I HAVE A CODE, which
// turns the foot into the field for it. While he types, nothing of the page is built anew under his finger.
// Node names: CupsList, Cup_<n>; CupSide, CupTabs, CupContent; CupHow, CupWho, CupMine, CupRules; CupFoot, CupHead, CupSub, CupAct,
// CupLeave, CupCode, CupCodeField; CupsNone (EmptySub); CupsLine. What is in them: CupsDraw.cs.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class CupsPage
    {
        /// <summary>The page's mark on its modal.</summary>
        public const string META = "cups_page";
        public const string HOW = "how", WHO = "who", MINE = "mine", RULES = "rules";
        const long FOLLOW_MS = 250, LIST_MS = 60000, RETRY_MS = 5000, NOTE_MS = 7000, LONGEST_MS = 150000;
        /// <summary>The list's part of the page's width.</summary>
        const float LIST_W = 0.29f;
        const float FOOT_H = 96f;
        /// <summary>A match that began is asked for this long (s): the server says when it is over.</summary>
        const double PLAYING_S = 1800.0, LATE_S = 10.0;

        static readonly string[] TAB_KEYS = { HOW, WHO, MINE, RULES };

        readonly Lobby lobby;
        readonly ICupsLink link;
        readonly VisualElement modal;
        readonly UiBox cards, side;
        readonly UiBox body;

        List<CupCard> list;                         // null: none yet
        string listSaid = "", viewSaid = "";        // what the page shows: the server's words without its clock
        bool listAsked, viewAsked, stepping;
        long listAt, viewAt, noteTill;
        string note = "", typed = "";
        bool looking, door, gone, go, typing, good;
        UiScroll content, listScroll;
        Label head, sub;
        UiButton act, leave, have;
        UiLineEdit field;

        /// <summary>The chosen cup ("" none yet) and its page as the server said it last (null: not here yet).</summary>
        public string Cid { get; private set; } = "";
        public CupView View { get; private set; }
        public string Tab { get; private set; } = "";
        /// <summary>A league: this phone tells the server that he is ready for a match.</summary>
        public bool Looking => looking;

        /// <summary>Opens the page over `lobby` (one page or popup at a time: LobbyDialogs), at the cup `cid` ("": the first one he is
        /// in, else the first). `go`: he tapped the call to it (CupBar): he is checked in, or goes to his match, at once.</summary>
        public static CupsPage Open(Lobby lobby, string cid = "", bool go = false)
        {
            if (lobby == null)
                return null;
            var p = new CupsPage(lobby, CupsHooks.LinkNow()) { go = go };
            if (CupsData.IsId(cid))
                p.Choose(cid);
            p.AskList();
            return p;
        }

        /// <summary>The page open over `lobby` now, or null.</summary>
        public static CupsPage Of(Lobby lobby)
        {
            VisualElement m = lobby?.Dialogs.Modal;
            return m != null ? UiLayout.GetMeta(m, META) as CupsPage : null;
        }

        CupsPage(Lobby lobby, ICupsLink link)
        {
            this.lobby = lobby;
            this.link = link;
            body = lobby.Dialogs.OpenPage(CupsRules.TITLE, false).body;
            modal = lobby.Dialogs.Modal;
            UiLayout.SetMeta(modal, META, this);
            var h = new UiBox(false) { name = "CupsBody" };
            h.Separation = 16;
            Fill(h);
            body.AddChild(h);
            listScroll = SocialKit.Scroll("CupsList");
            listScroll.style.width = Length.Percent(LIST_W * 100f);
            cards = new UiBox(true) { name = "CupsCards" };
            cards.Separation = 8;
            UiLayout.SetSizeFlagsHorizontal(cards, UiLayout.SIZE_EXPAND_FILL);
            listScroll.Add(cards);
            h.AddChild(listScroll);
            side = Fill(new UiBox(true) { name = "CupSide" });
            side.Separation = 8;
            h.AddChild(side);
            side.AddChild(MidLine(CupsRules.LOADING));
            LobbyOnline.CupEnded = DoorEnded;
            lobby.Dialogs.ModalClosed += Closed;
            modal.RegisterCallback<DetachFromPanelEvent>(_ => Gone());
            body.schedule.Execute(Follow).Every(FOLLOW_MS);
        }

        /// <summary>Whether this page is still the one the lobby shows, on the screen (an answer of the server can come after it was
        /// closed, or after the lobby went).</summary>
        bool Alive => ReferenceEquals(lobby.Dialogs.Modal, modal) && modal.panel != null;

        void Closed()
        {
            if (!ReferenceEquals(lobby.Dialogs.Modal, modal))
                Gone();
        }

        // the page went: the door is left with it (once his seat is there the match loads, and there is no door any more)
        void Gone()
        {
            if (gone)
                return;
            gone = true;
            lobby.Dialogs.ModalClosed -= Closed;
            StopLooking();
            if (LobbyOnline.CupEnded == (Action<string, string>)DoorEnded)
                LobbyOnline.CupEnded = null;
            if (AtDoor)
            {
                CupsHooks.Played = "";
                link.LeaveDoor();
            }
        }

        bool AtDoor => View?.Next != null && link.AtDoor(View.Next.Gid);

        /// <summary>He types a friend's code now.</summary>
        public bool Typing => typing && View != null && CupsRules.CanCode(View);

        // ---------------------------------------------------------------- the server is asked

        /// <summary>Four times a second: asks again when it is time, and shows it when the door opened or closed. Allocates nothing
        /// else.</summary>
        public void Follow()
        {
            if (!Alive)
                return;
            long now = link.NowMs;
            if (!listAsked && (now >= listAt || listAt - now > LONGEST_MS))
                AskList();
            if (Cid.Length != 0 && !viewAsked && !stepping && (now >= viewAt || viewAt - now > LONGEST_MS))
            {
                if (looking)
                    Step(CupsRules.READY);
                else
                    AskView();
            }
            bool at = AtDoor, told = note.Length != 0 && now >= noteTill;
            if (at == door && !told)
                return;
            door = at;
            if (told)
                note = "";
            ShowFoot();
        }

        void AskList()
        {
            listAsked = true;
            link.List(TakeList);
        }

        void TakeList(CupsAnswer a)
        {
            listAsked = false;
            if (a.Ok)
                CupBar.Heard(a.List, link.NowMs);       // (also when he has closed the page by now)
            if (!Alive)
                return;
            listAt = link.NowMs + (a.Ok ? LIST_MS : RETRY_MS);
            if (!a.Ok)
            {
                // (a page that shows a cup keeps it: the list is asked for again soon, a cup of his is asked for by itself)
                if (a.Off || (list == null && View == null && Cid.Length == 0))
                    ShowNone(a.Off ? CupsRules.NO_CUPS : a.Err == "net" ? CupsRules.NO_NET : CupsRules.FAILED,
                        a.Off ? CupsRules.NO_CUPS_SUB : a.Err == "net" ? CupsRules.NO_NET_SUB : CupsRules.FAILED_SUB);
                return;
            }
            bool paid = link.PaidShown;
            list = a.List.FindAll(c => c.Free || paid || c.Me.Length != 0);
            if (list.Count == 0 && View == null)
            {
                ShowNone(CupsRules.NO_CUPS, CupsRules.NO_CUPS_SUB);
                return;
            }
            string said = Said(a.Data) + (paid ? "+" : "");
            if (said != listSaid)
            {
                listSaid = said;
                ShowCards();
            }
            if (Cid.Length == 0)
                Choose((list.Find(c => c.Mine && !c.Over) ?? list.Find(c => !c.Over) ?? list[0]).Cid);
        }

        void AskView()
        {
            viewAsked = true;
            string cid = Cid;
            link.One(cid, a =>
            {
                viewAsked = false;
                TakeView(cid, a, "");
            });
        }

        // an answer with the cup's page in it: asked for, or after a step of his (`what`)
        void TakeView(string cid, CupsAnswer a, string what)
        {
            if (!Alive || cid != Cid)
                return;
            long now = link.NowMs;
            if (!a.Ok)
            {
                viewAt = now + RETRY_MS;
                typing |= what == CupsRules.JOIN && typed.Length != 0 && (a.Err == "code" || a.Err == "team");      // (the digits stay: one may be wrong)
                looking &= a.Err == "net" || a.Err == "slow";      // (a passing one: it goes on asking)
                if (View == null)
                    ShowLine(a.Off || a.Err == "none" ? CupsRules.ErrorText(what, "none", null, null) : a.Err == "net" ? CupsRules.NO_NET : CupsRules.FAILED);
                else
                    Note(CupsRules.ErrorText(what, a.Err, a.Data, View));
                return;
            }
            View = a.View;
            if (!CupsRules.CanCode(View))
            {
                typed = "";                         // (he has a team now, or the sign-up is over: the field goes, and does not come back by itself)
                typing = false;
            }
            if (what.Length != 0 && what != CupsRules.READY)
                note = "";
            looking &= CupsRules.ActOf(View, false, true) == CupAct.Waiting || View.Next != null;
            viewAt = now + (long)(CupsRules.AgainS(View, looking, now) * 1000.0);
            if (what == CupsRules.JOIN || what == CupsRules.LEAVE || what == CupsRules.CHECK_IN)
                listAt = 0;                         // (his card says it too)
            if (what == CupsRules.JOIN && View.Card.Teams)
                Tab = WHO;                          // (his team, with its code)
            string said = Said(a.Data);
            if ((said != viewSaid && !Typing) || content == null)
            {
                viewSaid = said;
                ShowCup();
            }
            CupAct does = CupsRules.ActOf(View, AtDoor, looking);
            if (looking && View.Next != null)
                Enter();
            else if (go && (does == CupAct.Check || does == CupAct.Play))
            {
                go = false;
                Press();
            }
            else
                ShowFoot();
            go = false;
        }

        /// <summary>One step of his: CupsRules.JOIN (`team`: with a friend's code), LEAVE, CHECK_IN or READY.</summary>
        public void Step(string what, string team = "")
        {
            if (stepping || Cid.Length == 0)
                return;
            stepping = true;
            string cid = Cid;
            if (what == CupsRules.JOIN)
                typed = team;
            if (what != CupsRules.READY)
                ShowFoot();
            link.Step(cid, what, View?.Card.Entry ?? 0, team, a =>
            {
                stepping = false;
                if (what == CupsRules.JOIN)
                    CupBar.AskAgain();                  // (the same: the bar calls him to his check-in)
                TakeView(cid, a, what);
            });
        }

        // the server's answer without its clock: the same words are not drawn again
        static string Said(GDict data)
        {
            if (data == null)
                return "";
            GDict d = data.Duplicate();
            d.Erase("now");
            return GodotJson.Stringify(d);
        }

        // ---------------------------------------------------------------- what he does

        /// <summary>Another cup (a waiting door is left).</summary>
        public void Choose(string cid)
        {
            if (cid == Cid)
                return;
            Stop();
            Cid = cid;
            View = null;
            Tab = "";
            note = viewSaid = typed = "";
            typing = false;
            content = null;
            viewAt = 0;
            ShowCards();
            ShowLine(CupsRules.LOADING);
            AskView();
        }

        /// <summary>The big button.</summary>
        public void Press()
        {
            if (View == null || stepping)
                return;
            if (Typing)
            {
                if (CupsData.IsCode(typed))
                    SignUp(typed);
                return;
            }
            switch (CupsRules.ActOf(View, AtDoor, looking))
            {
                case CupAct.Join:
                case CupAct.Queue:
                    SignUp("");
                    break;
                case CupAct.Send:
                    SendCode();
                    break;
                case CupAct.Check:
                    Step(CupsRules.CHECK_IN);
                    break;
                case CupAct.Ready:
                    looking = true;
                    Step(CupsRules.READY);
                    ShowFoot();
                    break;
                case CupAct.Play:
                    Enter();
                    break;
                case CupAct.See:
                    ShowCup(WHO);
                    break;
            }
        }

        void SignUp(string team)
        {
            if (View.Card.Free)
                Step(CupsRules.JOIN, team);
            else
                AskEntry(team);
        }

        void SendCode()
        {
            if (!link.Send(View))
                Note("COPIED. SEND IT TO YOUR FRIENDS.", true);
        }

        // I HAVE A CODE: the foot is the field for it
        void TypeCode()
        {
            if (View == null || stepping || !CupsRules.CanCode(View))
                return;
            typing = true;
            note = "";
            ShowFoot();
            UiLineEdit f = field;
            f.schedule.Execute(() => f.Focus());
        }

        // a sign-up with an entry is asked once more, with what it costs (the page comes back after it)
        void AskEntry(string team)
        {
            CupView v = View;
            string cid = Cid;
            Lobby l = lobby;
            link.BeforePaid(l, () => l.Dialogs.Confirm("SIGN UP FOR " + v.Card.Name,
                GStr.Format(v.Card.Teams ? "Your entry is %d coins, each of the four pays his own. It comes back if you leave before the start, if your team gets no place, or if the cup is called off."
                    : "The entry is %d coins. It comes back if you leave before the start, or if the cup is called off.", (long)v.Card.Entry),
                "SIGN UP", () => Again(l, cid, v, CupsRules.JOIN, team), () => Again(l, cid, v, "")), () => Again(l, cid, v, ""));
        }

        // LEAVE before the start, STOP at the door
        void PressLeave()
        {
            if (View == null)
                return;
            if (Typing)
            {
                typing = false;
                typed = note = "";
                ShowCup();                          // (what the server said while he typed)
                return;
            }
            // (STOP works while a call is under way)
            if (AtDoor || looking)
            {
                Stop();
                ShowFoot();
                return;
            }
            if (stepping)
                return;
            CupView v = View;
            string cid = Cid;
            Lobby l = lobby;
            l.Dialogs.Confirm("LEAVE " + v.Card.Name + "?", (v.Card.Teams ? "Your team needs another player then, or it has no place." : "Your place goes to the next player.") + (v.Card.Free ? "" : " Your entry comes back at once."),
                "LEAVE", () => Again(l, cid, v, CupsRules.LEAVE), () => Again(l, cid, v, ""));
        }

        // the page as it was, after a question that stood in its place, and the step he said yes to
        static void Again(Lobby lobby, string cid, CupView v, string step, string team = "")
        {
            CupsPage p = Open(lobby, cid);
            if (p == null)
                return;
            p.View = p.View ?? v;
            p.ShowCup();
            if (step.Length != 0)
                p.Step(step, team);
        }

        // the server hears it too, or it could call him to a match in the next seconds (what it says to that is not needed)
        void StopLooking()
        {
            if (looking && Cid.Length != 0)
                link.Step(Cid, CupsRules.STOP, 0, "", _ => { });
            looking = false;
        }

        void Stop()
        {
            StopLooking();
            if (!AtDoor)
                return;
            CupsHooks.Played = "";
            link.LeaveDoor();
        }

        // to the door of his match
        void Enter()
        {
            CupNext n = View.Next;
            looking = false;
            double leftS = n.Playing ? PLAYING_S : Math.Max(0.0, (n.Late - link.NowMs) / 1000.0) + LATE_S;
            string why = link.Enter(n.Gid, n.Vs, leftS);
            if (why.Length != 0)
                Note(why);
            else
                CupsHooks.Played = Cid;
            door = AtDoor;
            ShowFoot();
        }

        // it ended without a match (LobbyOnline.CupEnded): the page says why and asks the server how it stands
        void DoorEnded(string err, string why)
        {
            CupsHooks.Played = "";
            if (!Alive)
                return;
            viewAt = 0;
            if (why.Length != 0)
                Note(why);
        }

        void Note(string text, bool isGood = false)
        {
            note = text;
            good = isGood;
            noteTill = link.NowMs + NOTE_MS;
            ShowFoot();
        }

        // ---------------------------------------------------------------- what is shown

        static T Fill<T>(T e) where T : VisualElement
        {
            UiLayout.SetSizeFlagsHorizontal(e, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(e, UiLayout.SIZE_EXPAND_FILL);
            e.style.flexBasis = 0f;
            e.style.minWidth = 0f;
            return e;
        }

        static Label MidLine(string text)
        {
            Label l = SocialKit.Wrapped(text, 22, UiKit.TEXT_DIM, "bold");
            l.name = "CupsLine";
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            return Fill(l);
        }

        // no list: the whole page says why (it asks again by itself)
        void ShowNone(string text, string more)
        {
            Stop();
            list = null;
            View = null;
            Cid = listSaid = viewSaid = "";
            content = null;
            lobby.ForgetDrawn(cards);
            cards.Clear();
            side.Clear();
            var v = Fill(new UiBox(true) { name = "CupsNone", Alignment = UiBox.AlignmentMode.Center });
            v.Separation = 6;
            v.AddChild(SocialKit.EmptyState(text));
            Label l = SocialKit.Wrapped(more, 18, UiKit.TEXT_DIM, "semi");
            l.name = "EmptySub";
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            v.AddChild(l);
            side.AddChild(v);
        }

        // the chosen cup's side with one line in it
        void ShowLine(string text)
        {
            content = null;
            side.Clear();
            side.AddChild(MidLine(text));
        }

        void ShowCards()
        {
            if (list == null)
                return;
            lobby.ForgetDrawn(cards);
            cards.Clear();
            long now = link.NowMs;
            for (int i = 0; i < list.Count; i++)
            {
                CupCard c = list[i];
                UiButton b = CupsDraw.Card(lobby, i, c, c.Cid == Cid, now);
                b.Pressed += () => Choose(c.Cid);
                cards.AddChild(b);
            }
            UiKit.DragScroll(listScroll, cards);           // (a finger drag that starts on a card moves the list, and opens nothing)
        }

        void ShowCup(string tab)
        {
            Tab = tab;
            content = null;
            ShowCup();
        }

        /// <summary>The chosen cup, anew (where he had scrolled to stays).</summary>
        void ShowCup()
        {
            if (View == null)
                return;
            float at = content != null ? content.ScrollVertical : 0f;
            CupCard c = View.Card;
            if (Tab.Length == 0)
                Tab = c.Began || (c.Teams && c.Mine) ? WHO : HOW;
            side.Clear();
            side.AddChild(CupsDraw.Picture(c, link.NowMs));
            if (View.Next != null)
                side.AddChild(CupsDraw.Versus(View));
            else if (!c.Began && c.Phase != CupsRules.OFF)
                side.AddChild(CupsDraw.Facts(View, link.NowMs));
            string who = !c.Began ? c.Teams ? "TEAMS" : "PLAYERS" : c.League ? "TABLE" : "TREE";
            UiBox tabs = UiKit.Segmented(new[] { "HOW IT GOES", who, "MY MATCHES", "RULES" }, Array.IndexOf(TAB_KEYS, Tab), i => ShowTab(TAB_KEYS[i]), 18, 150f);
            tabs.name = "CupTabs";
            side.AddChild(tabs);
            content = SocialKit.Scroll("CupContent");
            UiLayout.SetSizeFlagsHorizontal(content, UiLayout.SIZE_EXPAND_FILL);
            side.AddChild(content);
            if (c.Began && View.Rounds.Count == 0 && CupsDraw.MyRow(View, link.MyId) is VisualElement mine)
                side.AddChild(mine);
            MakeFoot();
            ShowContent();
            if (at > 0f)
            {
                UiScroll sc = content;
                sc.schedule.Execute(() => sc.ScrollVertical = at);
            }
            ShowFoot();
        }

        public void ShowTab(string tab)
        {
            Tab = tab;
            ShowContent();
            ShowFoot();
        }

        void ShowContent()
        {
            content.Clear();
            content.ScrollVertical = 0f;
            var col = new UiBox(true) { name = Tab == HOW ? "CupHow" : Tab == WHO ? "CupWho" : Tab == MINE ? "CupMine" : "CupRules" };
            col.Separation = 6;
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            content.Add(col);
            switch (Tab)
            {
                case HOW:
                    UiBox lines = col;
                    if (View.PayNow != null)
                    {
                        var h = new UiBox(false);
                        h.Separation = 18;
                        lines = Fill(new UiBox(true));
                        lines.Separation = 6;
                        h.AddChild(lines);
                        VisualElement pay = CupsDraw.Pay(View);
                        UiLayout.SetCustomMinimumSize(pay, new Vector2(340f, 0f));
                        UiLayout.SetSizeFlagsVertical(pay, UiLayout.SIZE_SHRINK_BEGIN);
                        h.AddChild(pay);
                        col.AddChild(h);
                    }
                    foreach (string s in CupsRules.HowLines(View))
                        lines.AddChild(CupsDraw.Bullet("CupLine", s, 0));
                    break;
                case WHO:
                    if (!View.Card.Began && CupsDraw.Team(View) is VisualElement team)
                        col.AddChild(team);
                    if (View.Rounds.Count > 0)
                        col.AddChild(CupsDraw.Tree(View));
                    else
                        CupsDraw.Players(col, View, link.MyId);
                    break;
                case MINE:
                    CupsDraw.Matches(col, View);
                    break;
                default:
                    IReadOnlyList<string> rules = CupsRules.Rules(View.Card);
                    for (int i = 0; i < rules.Count; i++)
                        col.AddChild(CupsDraw.Bullet("CupRule", rules[i], i + 1));
                    break;
            }
            UiKit.DragScroll(content, col);                // (.. on a row, a result or a box of the tree too)
        }

        // ---------------------------------------------------------------- the foot: where he stands, and the one button

        void MakeFoot()
        {
            var foot = new UiPanel { name = "CupFoot" };
            foot.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.TAB_DARK, 10, 0, Color.clear, 16f, CupsDraw.BR));
            UiLayout.SetCustomMinimumSize(foot, new Vector2(0f, FOOT_H));
            var h = new UiBox(false);
            h.Separation = 12;
            foot.AddChild(h);
            var words = Fill(new UiBox(true) { Alignment = UiBox.AlignmentMode.Center });
            words.Separation = 2;
            h.AddChild(words);
            head = UiKit.Ellipsis(UiKit.Label("", 24, UiKit.TEXT, "heavy"));
            head.name = "CupHead";
            words.AddChild(head);
            field = SocialKit.TextField(CupsRules.CODE_HINT, CupsRules.CODE_LEN, 22, digitsOnly: true);
            field.name = "CupCodeField";
            UiLayout.SetCustomMinimumSize(field, new Vector2(150f, UiKit.TOUCH_MIN));
            field.Text = typed;
            field.TextChanged += t =>
            {
                typed = t;
                note = "";
                ShowFoot();
            };
            field.TextSubmitted += _ => Press();
            words.AddChild(field);
            sub = SocialKit.Wrapped("", 16, UiKit.TEXT_DIM, "semi");
            sub.name = "CupSub";
            words.AddChild(sub);
            leave = UiKit.Button("LEAVE", 20, "ghost", new Vector2(120f, 60f));
            leave.name = "CupLeave";
            UiLayout.SetSizeFlagsVertical(leave, UiLayout.SIZE_SHRINK_CENTER);
            leave.Pressed += PressLeave;
            h.AddChild(leave);
            have = UiKit.Button(CupsRules.HAVE_CODE, 20, "ghost", new Vector2(190f, 60f));
            have.name = "CupCode";
            UiLayout.SetSizeFlagsVertical(have, UiLayout.SIZE_SHRINK_CENTER);
            have.Pressed += TypeCode;
            h.AddChild(have);
            act = UiKit.HeroButton("", 32, new Vector2(330f, 80f));
            act.name = "CupAct";
            UiLayout.SetSizeFlagsVertical(act, UiLayout.SIZE_SHRINK_CENTER);
            act.Pressed += Press;
            h.AddChild(act);
            side.AddChild(foot);
        }

        void ShowFoot()
        {
            if (View == null || content == null)
                return;
            bool at = AtDoor, type = Typing;
            CupLine line = CupsRules.StateOf(View, at, looking);
            CupAct a = CupsRules.ActOf(View, at, looking);
            head.text = line.Head;
            head.style.color = line.Mood > 0 ? UiKit.ACCENT_LINE : UiKit.TEXT;
            UiLayout.SetVisible(head, !type);
            UiLayout.SetVisible(field, type);
            sub.text = note.Length != 0 ? note : type ? "" : line.Sub;
            sub.style.color = note.Length == 0 ? UiKit.TEXT_DIM : good ? UiKit.ACCENT_LINE : UiKit.BAD;
            UiLayout.SetVisible(sub, sub.text.Length != 0);
            // (the table or the tree is open already: a button to it would do nothing)
            UiLayout.SetVisible(act, type || (a != CupAct.None && !(a == CupAct.See && Tab == WHO)));
            UiKit.SetCaption(act, type ? "JOIN" : CupsRules.ActText(a, View));
            act.Disabled = stepping || (type ? !CupsData.IsCode(typed) : a == CupAct.Waiting || a == CupAct.Stand);
            UiLayout.SetVisible(have, !type && CupsRules.CanCode(View));
            have.Disabled = stepping;
            bool stop = at || looking;
            UiLayout.SetVisible(leave, type || stop || CupsRules.CanLeave(View));
            leave.text = type ? "BACK" : stop ? "STOP" : "LEAVE";
            leave.Disabled = stepping && !stop;
        }
    }
}
