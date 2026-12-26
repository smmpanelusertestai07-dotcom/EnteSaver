// What the CUPS page shows of a cup (CupsPage.cs), new in Unity (no Godot source; design/CUPS.txt): a cup's card in the list at
// the left, its picture, what it pays, its players or table, its tree, the player's own matches and the rules. All of it is
// built when an answer of the server brought something new, never in a frame.
// Node names: CupName, CupWhen, CupEntry, CupTag (a card); CupPicture, CupTitle, CupFacts; CupFact, CupFactValue; CupPay, CupPayRow;
// CupLine; CupTeam, CupTeamCode, CupMate, CupMateName, CupMateCheck; CupRow, CupRowName, CupRowPoints; CupRound, CupNode (his own: CupNodeMine); CupResult; CupRule.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    static class CupsDraw
    {
        public const float CARD_H = 84f, PICTURE_H = 132f, FACT_H = 74f;
        const float ROW_H = 40f, MY_ROW_H = 48f, PAY_ROW_H = 52f;

        internal static readonly string[] BR = { "br" };

        // ---------------------------------------------------------------- the list's cards

        /// <summary>A cup in the list: its name and what it costs, its day and hour and one tag (CupsRules.TagText).</summary>
        public static UiButton Card(Lobby lobby, int i, CupCard c, bool chosen, long now)
        {
            UiButton b = lobby.DrawnButton("Cup_" + GStr.Format("%d", (long)i), (ci, btn) => DrawCard(ci, btn, chosen, c.Mine));
            b.CustomMinimumSize = new Vector2(0f, CARD_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.Add(At(UiKit.Ellipsis(UiKit.Label(c.Name, 24, UiKit.TEXT, "heavy")), "CupName", 12f, 16f, 96f));
            b.Add(At(UiKit.Ellipsis(UiKit.Label(CupsRules.WhenText(c.Start, now), 17, UiKit.TEXT, "semi")), "CupWhen", 47f, 16f, 150f));
            VisualElement entry = Entry(c, 20);
            entry.name = "CupEntry";
            Corner(b, entry, 13f);
            bool his = c.Mine && c.Phase != CupsRules.OFF;
            Label tag = UiKit.Label(CupsRules.TagText(c), 17, !his ? UiKit.TEXT_DIM : c.Next != null || (c.Phase == CupsRules.CHECK && !c.Checked) ? UiKit.GOLD : UiKit.ACCENT_LINE, "heavy");
            tag.name = "CupTag";
            tag.pickingMode = PickingMode.Ignore;
            Corner(b, tag, 47f);
            return b;
        }

        static void Corner(VisualElement card, VisualElement e, float top)
        {
            e.style.position = Position.Absolute;
            e.style.top = top;
            e.style.right = 14f;
            card.Add(e);
        }

        /// <summary>FREE, or a coin and the entry.</summary>
        public static VisualElement Entry(CupCard c, int size)
        {
            if (!c.Free)
                return CoinsDraw.CoinLine(GStr.Format("%d", (long)c.Entry), size, UiKit.TEXT);
            Label l = UiKit.Label(CupsRules.FREE, size, UiKit.ACCENT_LINE, "heavy");
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        static Label At(Label l, string node, float top, float left, float right)
        {
            l.name = node;
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.top = top;
            l.style.left = left;
            l.style.right = right;
            l.style.unityTextAlign = TextAnchor.UpperLeft;
            return l;
        }

        static readonly Vector2[] plate = new Vector2[5];

        // (the mode page's rows: Lobby/ModePage.cs DrawRow)
        static void DrawCard(ICanvas2D ci, UiButton b, bool chosen, bool mine)
        {
            Vector2 s = ci.Size;
            bool hot = b.IsPressed() || b.IsHovered();
            UiKit.HeroPoints(new Rect(Vector2.zero, s), 10f, plate);
            if (chosen)
            {
                ci.DrawColoredPolygon(plate, hot ? UiColor.Lightened(UiKit.CARD, 0.08f) : UiKit.CARD);
                UiKit.DrawTabSelected(ci, s);
                return;
            }
            ci.DrawColoredPolygon(plate, hot ? UiColor.WithAlpha(UiKit.CARD, 0.7f) : UiKit.TAB_DARK);
            if (mine)
                ci.DrawRect(new Rect(0f, 0f, 4f, s.y), UiKit.ACCENT);
            ci.DrawRect(new Rect(0f, s.y - 2f, s.x, 2f), new Color(1f, 1f, 1f, 0.16f));
        }

        // ---------------------------------------------------------------- the cup's head

        /// <summary>The game's own picture of a 1 against 1 with the cup's name and facts on it.</summary>
        public static VisualElement Picture(CupCard c)
        {
            var v = new VisualElement { name = "CupPicture", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(v, new Vector2(0f, PICTURE_H));
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            var art = new Canvas2D { name = "CupPictureDraw" };
            art.Draw += ci =>
            {
                var r = new Rect(Vector2.zero, ci.Size);
                Lobby.DrawModeArt(ci, "lonewolf", r);
                ci.DrawRect(r, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.34f));
                ci.DrawRect(new Rect(0f, r.height - 66f, r.width, 66f), UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.62f));
                ci.DrawRect(new Rect(0f, r.height - 3f, r.width, 3f), UiKit.ACCENT);
            };
            v.Add(art);
            v.Add(OnPicture("CupTitle", c.Name, 36, "heavy", 28f));
            v.Add(OnPicture("CupFacts", CupsRules.FactsText(c), 17, "semi", 9f));
            return v;
        }

        static Label OnPicture(string node, string text, int size, string font, float bottom)
        {
            Label l = UiKit.Shadowed(UiKit.Ellipsis(UiKit.Label(text, size, UiKit.TEXT, font)), new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.6f));
            l.name = node;
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.left = 18f;
            l.style.right = 18f;
            l.style.bottom = bottom;
            return l;
        }

        // ---------------------------------------------------------------- the facts, and the match he is called to

        /// <summary>ENTRY, PLACE 1 WINS, SEATS and STARTS side by side, before the cup begins.</summary>
        public static UiBox Facts(CupView v, long now)
        {
            var row = new UiBox(false) { name = "CupFactRow", pickingMode = PickingMode.Ignore };
            row.Separation = 8;
            foreach (CupFact f in CupsRules.Facts(v, now))
            {
                var box = new UiPanel { name = "CupFact" };
                StyleBoxFlat st = UiKit.Chamfer(UiKit.TAB_DARK, 8, 0, Color.clear, 14f, BR);
                st.ContentMarginTop = st.ContentMarginBottom = 6f;
                box.AddThemeStyleboxOverride("panel", st);
                UiLayout.SetCustomMinimumSize(box, new Vector2(0f, FACT_H));
                var col = new UiBox(true) { pickingMode = PickingMode.Ignore };
                col.Separation = 0;
                box.AddChild(col);
                col.AddChild(UiKit.Ellipsis(Quiet(f.Label, 17)));
                VisualElement value = f.Mark == 1 ? CoinsDraw.CoinLine(f.Value, 34, UiKit.TEXT) : f.Mark == 2 ? CoinsDraw.GemLine(f.Value, 34, UiKit.TEXT)
                    : (VisualElement)UiKit.Ellipsis(UiKit.Label(f.Value, 34, UiKit.TEXT, "heavy"));
                value.name = "CupFactValue";
                value.pickingMode = PickingMode.Ignore;
                col.AddChild(value);
                row.AddChild(Wide(box));
            }
            return row;
        }

        /// <summary>YOU against him, big, with the round it is: what stands on the page while his match is called or on.</summary>
        public static UiPanel Versus(CupView v)
        {
            var p = new UiPanel { name = "CupVersus" };
            StyleBoxFlat st = UiKit.Chamfer(UiKit.CARD, 12, 0, Color.clear, 20f, BR);
            st.BorderWidthLeft = 6;
            st.BorderColor = UiKit.ACCENT;
            st.ContentMarginTop = st.ContentMarginBottom = 8f;
            p.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(p, new Vector2(0f, 104f));
            var col = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center, pickingMode = PickingMode.Ignore };
            col.Separation = 2;
            p.AddChild(col);
            Label round = UiKit.Label(CupsRules.MatchText(v), 18, UiKit.ACCENT_LINE, "heavy");
            round.style.unityTextAlign = TextAnchor.MiddleCenter;
            col.AddChild(round);
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = 18;
            col.AddChild(h);
            h.AddChild(Big(v.Card.Teams ? "YOUR TEAM" : "YOU", TextAnchor.MiddleRight));
            h.AddChild(UiKit.Label("VS", 24, UiKit.GOLD, "heavy"));
            Label his = Big(v.Next.Vs, TextAnchor.MiddleLeft);
            his.name = "CupVersusName";
            h.AddChild(his);
            return p;
        }

        static Label Big(string text, TextAnchor at)
        {
            Label l = Wide(UiKit.Ellipsis(UiKit.Label(text, 42, UiKit.TEXT, "heavy")));
            l.style.unityTextAlign = at;
            return l;
        }

        /// <summary>His own row of the table or the places, under the list, so that it is there however far he scrolled (null: he is not
        /// in it, or it is so short that he sees it anyway).</summary>
        public static UiPanel MyRow(CupView v, string myId)
        {
            if (v.Players.Count <= 5)
                return null;
            foreach (CupPlayer p in v.Players)
                if (myId.Length != 0 && string.Equals(p.Id, myId, StringComparison.Ordinal))
                {
                    UiPanel row = PlayerRow(p, p.Place > 0 ? GStr.Format("%d", (long)p.Place) : "", v.Card.League, true);
                    row.name = "CupMyRow";
                    return row;
                }
            return null;
        }

        // ---------------------------------------------------------------- lines

        /// <summary>One line of the rules (`n` over 0: its number).</summary>
        public static UiBox Bullet(string node, string text, int n)
        {
            var h = new UiBox(false) { name = node, pickingMode = PickingMode.Ignore };
            h.Separation = 10;
            Label mark = UiKit.Label(n > 0 ? GStr.Format("%d", (long)n) : "\u2022", n > 0 ? 16 : 22, UiKit.ACCENT_LINE, "heavy");
            mark.style.unityTextAlign = TextAnchor.UpperRight;
            UiLayout.SetCustomMinimumSize(mark, new Vector2(n > 0 ? 24f : 14f, 0f));
            UiLayout.SetSizeFlagsVertical(mark, UiLayout.SIZE_SHRINK_BEGIN);
            h.AddChild(mark);
            h.AddChild(Wide(SocialKit.Wrapped(text, n > 0 ? 17 : 19, UiKit.TEXT, "semi")));
            return h;
        }

        static T Wide<T>(T e) where T : VisualElement
        {
            UiLayout.SetSizeFlagsHorizontal(e, UiLayout.SIZE_EXPAND_FILL);
            e.style.flexBasis = 0f;
            e.style.minWidth = 0f;
            return e;
        }

        static Label Quiet(string text, int size = 15, string font = "bold")
        {
            Label l = UiKit.Label(text, size, UiKit.TEXT_DIM, font);
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        // (his own row: teal over the whole width, with a bar at its left)
        static UiPanel Row(string node, bool bright, float h = ROW_H)
        {
            var p = new UiPanel { name = node };
            StyleBoxFlat st = UiKit.Chamfer(bright ? UiColor.WithAlpha(UiKit.ACCENT, 0.35f) : UiKit.ROW, 6, 0, Color.clear, 12f, BR);
            st.ContentMarginTop = 2f;
            st.ContentMarginBottom = 2f;
            if (bright)
            {
                st.BorderWidthLeft = 6;
                st.BorderColor = UiKit.ACCENT;
                h = Math.Max(h, MY_ROW_H);
            }
            p.AddThemeStyleboxOverride("panel", st);
            UiLayout.SetCustomMinimumSize(p, new Vector2(0f, h));
            return p;
        }

        // ---------------------------------------------------------------- what it pays (only with an entry)

        /// <summary>PRIZES: each place's prize with the players there are now, and with all of them (of a cup of teams what each of the
        /// four wins).</summary>
        public static void Pay(UiBox col, CupView v)
        {
            CupPay a = v.PayNow, b = v.PayFull;
            bool both = b != null && b.Players != a.Players && !v.Card.Began;
            bool teams = v.Card.Teams;
            col.AddChild(PayRow("CupPayHead", teams ? "PLACE, EACH" : "PLACE", Players(a, teams), both ? Players(b, teams) : "", true));
            int n = both ? Math.Max(a.Places.Count, b.Places.Count) : a.Places.Count;
            for (int i = 0; i < n; i++)
                col.AddChild(PayRow("CupPayRow", GStr.Format("%d", (long)(i + 1)), Prize(a, i), both ? Prize(b, i) : "", false));
        }

        static string Players(CupPay p, bool teams) =>
            teams ? GStr.Format("%d TEAMS", (long)p.Players) : p.Players == 1 ? "1 PLAYER" : GStr.Format("%d PLAYERS", (long)p.Players);

        static string Prize(CupPay p, int i) => i < p.Places.Count && p.Places[i] > 0 ? GStr.Format("%d", (long)p.Places[i]) : "-";

        static UiPanel PayRow(string node, string place, string now, string full, bool head)
        {
            UiPanel row = head ? Head(node) : Row(node, false, PAY_ROW_H);
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = 8;
            row.AddChild(h);
            h.AddChild(Wide(head ? Quiet(place, 17) : Middle(UiKit.Label(place, 28, UiKit.TEXT, "heavy"))));
            h.AddChild(PayCell(now, head));
            if (full.Length != 0)
                h.AddChild(PayCell(full, head));
            return row;
        }

        static VisualElement PayCell(string text, bool head) =>
            head ? Wide(Quiet(text, 17)) : text == "-" ? Wide(Middle(Quiet(text, 28))) : (VisualElement)Wide(CoinsDraw.GemLine(text, 28, UiKit.TEXT));

        static Label Middle(Label l)
        {
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            return l;
        }

        // (the line of names over a table)
        static UiPanel Head(string node)
        {
            var p = new UiPanel { name = node };
            StyleBoxFlat none = UiKit.Chamfer(Color.clear, 0, 0, Color.clear, 12f, BR);
            none.ContentMarginTop = none.ContentMarginBottom = 0f;
            p.AddThemeStyleboxOverride("panel", none);
            return p;
        }

        // ---------------------------------------------------------------- the players, the table

        /// <summary>His team in a cup of teams: its code while a friend is missing, big enough to read it out, and the four: who is there,
        /// and who has checked in (null: he is in none).</summary>
        public static UiPanel Team(CupView v)
        {
            if (v.Code.Length == 0)
                return null;
            var p = new UiPanel { name = "CupTeam" };
            StyleBoxFlat st = UiKit.Chamfer(UiKit.CARD, 10, 0, Color.clear, 16f, BR);
            st.BorderWidthLeft = 6;
            st.BorderColor = UiKit.ACCENT;
            st.ContentMarginTop = st.ContentMarginBottom = 8f;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = 14;
            p.AddChild(h);
            if (CupsRules.Short(v))
            {
                var left = new UiBox(true) { pickingMode = PickingMode.Ignore, Alignment = UiBox.AlignmentMode.Center };
                left.Separation = 0;
                left.AddChild(Quiet("TEAM CODE", 17));
                Label code = UiKit.Label(v.Code.Substring(0, 3) + " " + v.Code.Substring(3), 34, UiKit.ACCENT_LINE, "heavy");
                code.name = "CupTeamCode";
                code.pickingMode = PickingMode.Ignore;
                left.AddChild(code);
                h.AddChild(left);
            }
            var four = Wide(new UiGrid { Columns = 2, HSeparation = 14, VSeparation = 4, pickingMode = PickingMode.Ignore });
            bool check = v.Card.Phase == CupsRules.CHECK || v.Card.Phase == CupsRules.SET;
            for (int i = 0; i < v.Card.Side; i++)
            {
                CupMate m = i < v.Mates.Count ? v.Mates[i] : null;
                var one = Wide(new UiBox(false) { name = "CupMate", pickingMode = PickingMode.Ignore });
                one.Separation = 8;
                Label name = Wide(UiKit.Ellipsis(m == null ? Quiet("EMPTY", 17) : UiKit.Label(m.Name, 19, m.Me ? UiKit.ACCENT_LINE : UiKit.TEXT, "heavy")));
                name.name = "CupMateName";
                one.AddChild(name);
                if (m != null && m.Checked && check)
                {
                    Label at = UiKit.Label("CHECKED IN", 17, UiKit.ACCENT_LINE, "heavy");
                    at.name = "CupMateCheck";
                    at.pickingMode = PickingMode.Ignore;
                    one.AddChild(at);
                }
                four.Add(one);
            }
            h.AddChild(four);
            return p;
        }

        /// <summary>Who is in: before the start the names (the waiting list after them), then the table or the places.</summary>
        public static void Players(UiBox col, CupView v, string myId)
        {
            bool began = v.Card.Began, teams = v.Card.Teams;
            if (v.Players.Count == 0)
            {
                col.AddChild(Quiet(teams ? "NO TEAM YET" : "NO PLAYER YET", 18));
                return;
            }
            bool league = v.Card.League && began;
            if (league)
                col.AddChild(TableRow("CupTableHead", "", teams ? "TEAM" : "PLAYER", "PLAYED", "WON", "POINTS", "", false, true));
            bool waits = false;
            int n = 0;
            foreach (CupPlayer p in v.Players)
            {
                if (p.St == CupsRules.WAIT && !waits)
                {
                    waits = true;
                    col.AddChild(Quiet(teams ? "NO PLACE YET" : "WAITING LIST", 16));
                    n = 0;
                }
                n++;
                string place = began ? p.Place > 0 ? GStr.Format("%d", (long)p.Place) : "" : GStr.Format("%d", (long)n);
                bool me = myId.Length != 0 && string.Equals(p.Id, myId, StringComparison.Ordinal);
                col.AddChild(PlayerRow(p, place, league, me));
            }
        }

        static UiPanel PlayerRow(CupPlayer p, string place, bool league, bool me)
        {
            string prize = p.Prize > 0 ? GStr.Format("%d", (long)p.Prize) : "";
            return league
                ? TableRow("CupRow", place, p.Name, GStr.Format("%d", (long)p.Games), GStr.Format("%d", (long)p.Wins), CupsRules.PointsText(p.Points), prize, me, false)
                : TableRow("CupRow", place, p.Name, "", "", "", prize, me, false, p.Heads > 0 && p.Place == 0 ? GStr.Format("%d OF 4", (long)p.Heads) : "");
        }

        static UiPanel TableRow(string node, string place, string name, string games, string wins, string points, string prize, bool me, bool head, string heads = "")
        {
            UiPanel row = head ? Head(node) : Row(node, me);
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = 8;
            row.AddChild(h);
            h.AddChild(Cell(place, 40f, head, UiKit.ACCENT_LINE));
            Label l = UiKit.Ellipsis(head ? Quiet(name) : UiKit.Label(name, 18, UiKit.TEXT, "bold"));
            l.name = "CupRowName";
            h.AddChild(Wide(l));
            if (games.Length != 0)
            {
                h.AddChild(Cell(games, 78f, head, UiKit.TEXT));
                h.AddChild(Cell(wins, 58f, head, UiKit.TEXT));
                Label pts = Cell(points, 78f, head, UiKit.TEXT);
                pts.name = "CupRowPoints";
                h.AddChild(pts);
            }
            if (heads.Length != 0)
                h.AddChild(Quiet(heads, 17));
            if (prize.Length != 0)
                h.AddChild(CoinsDraw.GemLine(prize, 18, UiKit.TEXT));
            return row;
        }

        static Label Cell(string text, float w, bool head, Color col)
        {
            Label l = head ? Quiet(text) : UiKit.Label(text, 18, col, "heavy");
            l.pickingMode = PickingMode.Ignore;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetCustomMinimumSize(l, new Vector2(w, 0f));
            return l;
        }

        // ---------------------------------------------------------------- the tree

        /// <summary>A knock-out's tree: a column for each round, the final at the right with the match for place 3 under it.</summary>
        public static UiBox Tree(CupView v)
        {
            var h = new UiBox(false) { name = "CupTree" };
            h.Separation = 12;
            int rounds = v.Rounds.Count;
            for (int r = 0; r < rounds; r++)
            {
                var col = new UiBox(true) { name = "CupRound" };
                col.Separation = 6;
                h.AddChild(Wide(col));
                col.AddChild(Quiet(CupsRules.RoundText(r + 1, rounds)));
                for (int i = 0; i < v.Rounds[r].Count; i++)
                {
                    var room = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center };
                    UiLayout.SetSizeFlagsVertical(room, UiLayout.SIZE_EXPAND_FILL);
                    room.AddChild(Node(v.Rounds[r][i], CupsRules.OpenText(v, r, i, 0), CupsRules.OpenText(v, r, i, 1)));
                    col.AddChild(room);
                }
                if (r == rounds - 1 && v.Third != null)
                {
                    col.AddChild(Quiet("PLACE 3"));
                    col.AddChild(Node(v.Third, CupsRules.OpenText(v, r, 0, 0), CupsRules.OpenText(v, r, 0, 1)));
                }
            }
            return h;
        }

        // (his own box is the bright one with the bar, as his row in a table; an open side says who can come: `openA`, `openB`)
        static UiPanel Node(CupNode n, string openA, string openB)
        {
            bool mine = n.Me >= 0;
            var p = new UiPanel { name = mine ? "CupNodeMine" : "CupNode" };
            StyleBoxFlat st = UiKit.Chamfer(mine ? UiKit.CARD : UiKit.ROW, 6, 0, Color.clear, 10f, BR);
            st.ContentMarginTop = st.ContentMarginBottom = 3f;
            if (mine)
            {
                st.BorderWidthLeft = 5;
                st.BorderColor = UiKit.ACCENT;
            }
            p.AddThemeStyleboxOverride("panel", st);
            var c = new UiBox(true);
            c.Separation = 0;
            p.AddChild(c);
            c.AddChild(Side(n.A, n.RoundsA, n, 0, openA));
            c.AddChild(Side(n.B, n.RoundsB, n, 1, openB));
            return p;
        }

        static UiBox Side(string name, int rounds, CupNode n, int side, string open)
        {
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = 6;
            bool won = n.Over && n.Win == side, lost = n.Over && n.Win != side;
            Label l = UiKit.Ellipsis(UiKit.Label(name.Length != 0 ? name : n.Over ? "FREE PASS" : open, 16, lost || name.Length == 0 ? UiKit.TEXT_DIM : UiKit.TEXT, won ? "heavy" : "semi"));
            h.AddChild(Wide(l));
            if (n.Over && n.A.Length != 0 && n.B.Length != 0)
                h.AddChild(UiKit.Label(GStr.Format("%d", (long)rounds), 16, won ? UiKit.ACCENT_LINE : UiKit.TEXT_DIM, "heavy"));
            UiLayout.SetCustomMinimumSize(h, new Vector2(0f, 24f));
            return h;
        }

        // ---------------------------------------------------------------- his own matches

        public static void Matches(UiBox col, CupView v)
        {
            if (v.Results.Count == 0)
            {
                col.AddChild(Quiet("NO MATCH PLAYED YET", 18));
                return;
            }
            foreach (CupResult r in v.Results)
            {
                UiPanel row = Row("CupResult", false, 44f);
                var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
                h.Separation = 10;
                row.AddChild(h);
                h.AddChild(Wide(UiKit.Ellipsis(UiKit.Label("AGAINST " + r.Vs, 19, UiKit.TEXT, "bold"))));
                h.AddChild(UiKit.Label(CupsRules.ResultText(r), 18, r.Won ? UiKit.ACCENT_LINE : UiKit.TEXT_DIM, "heavy"));
                col.AddChild(row);
            }
        }
    }
}
