// PROFILE's HISTORY, this game's own (the Godot game has the rows alone, and a row against another player opens their card): the
// chosen match beside the list, in the name card's place, with all that is saved of it (GameState.HistoryEntry). The other
// player's card opens from there. The newest match is chosen first.
// Tests: Tests/UI/ProfileMatchTests.cs.
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    public sealed partial class SocialProfile
    {
        UiBox matchBox;                  // "ChosenMatch"
        int chosen = -1;                 // its row (-1: none)

        /// <summary>The chosen match's column ("ChosenMatch"; null: closed).</summary>
        public UiBox ChosenMatch => matchBox;

        /// <summary>The list's row whose match shows beside it (-1: none).</summary>
        public int ChosenRow => chosen;

        /// <summary>The name card, or on HISTORY the chosen match in its place.</summary>
        void ShowColumn()
        {
            bool match = Tab == "history" && chosen >= 0;
            UiLayout.SetVisible(cardBox, !match);
            UiLayout.SetVisible(matchBox, match);
        }

        /// <summary>A row is chosen: it is marked, and its match shows beside the list; the list stays as it is.</summary>
        void Choose(int row)
        {
            IList history = SocialTexts.Items(Game.Profile, "history");
            if (row < 0 || row >= history.Count)
                return;
            if (chosen >= 0 && UiKit.Child(list, GStr.Format("HistoryRow_%d", chosen)) is UiButton was)
                StyleRow(was, false);
            chosen = row;
            if (UiKit.Child(list, GStr.Format("HistoryRow_%d", row)) is UiButton now)
                StyleRow(now, true);
            FillMatch(history[row] as GDict ?? new GDict());
        }

        static void StyleRow(UiButton b, bool on)
        {
            Color white = new Color(1f, 1f, 1f, 1f);
            foreach (var (state, off, lit) in new[] { ("normal", 0.05f, 0.22f), ("hover", 0.1f, 0.26f), ("pressed", 0.25f, 0.3f),
                ("hover_pressed", 0.25f, 0.3f) })
            {
                bool teal = on || state.EndsWith("pressed", StringComparison.Ordinal);
                var st = UiKit.Chamfer(UiColor.WithAlpha(teal ? UiKit.ACCENT : white, on ? lit : off), 8, 0, null, 12f, BR);
                st.ContentMarginLeft = 0f;
                st.ContentMarginTop = 0f;
                st.ContentMarginBottom = 0f;
                st.ContentMarginRight = ROW_RIGHT;
                b.AddThemeStyleboxOverride(state, st);
            }
        }

        void FillMatch(GDict e)
        {
            matchBox.Clear();
            string r = GV.Str(e.Get("result", "lost"));
            Color col = SocialTexts.ResultColor(r);
            string[] texts = SocialTexts.HistoryTexts(e, Game);
            string when = SocialTexts.TimeAgo(SocialTexts.Num(e.Get("t", 0L), 0), s.Env.Now());

            // the result with the rounds, the mode and how long ago
            var head = new UiPanel { name = "MatchHead" };
            var hs = UiKit.Box(new Color(0.085f + 0.12f * col.r, 0.08f + 0.12f * col.g, 0.075f + 0.12f * col.b, 0.97f), 0, 0, Color.clear, 16f);
            hs.BorderWidthLeft = 5;
            hs.BorderColor = col;
            hs.ContentMarginTop = 8f;
            hs.ContentMarginBottom = 10f;
            head.AddThemeStyleboxOverride("panel", hs);
            matchBox.AddChild(head);
            var hv = SocialKit.VBox(-2);
            head.Add(hv);
            var top = SocialKit.HBox(12);
            hv.AddChild(top);
            var word = UiKit.Label(SocialTexts.RESULT_WORDS.TryGetValue(r, out string w) ? w : "DEFEAT", 36, col, "heavy");
            word.name = "MatchResult";
            UiLayout.SetSizeFlagsHorizontal(word, UiLayout.SIZE_EXPAND_FILL);
            top.AddChild(word);
            var score = UiKit.Label(GStr.Format("%d - %d", SocialTexts.Num(e.Get("score", 0L), 0), SocialTexts.Num(e.Get("enemy_score", 0L), 0)),
                34, UiKit.TEXT, "number");
            score.name = "MatchScore";
            score.style.unityTextAlign = TextAnchor.MiddleRight;
            top.AddChild(score);
            var mode = UiKit.Ellipsis(UiKit.Label(texts[1] + (e.Get("local", false) is bool local && local ? " · LOCAL" : "")
                + (when != "" ? "  ·  " + when : ""), 16, UiKit.TEXT_DIM, "bold"));
            mode.name = "MatchWhen";
            hv.AddChild(mode);

            var body = new UiPanel();
            var st = UiKit.Chamfer(new Color(0.085f, 0.08f, 0.075f, 0.97f), 14, 1, new Color(1f, 1f, 1f, 0.08f), 16f, BR);
            st.ContentMarginTop = 12f;
            st.ContentMarginBottom = 16f;
            st.BorderWidthTop = 0;
            body.AddThemeStyleboxOverride("panel", st);
            matchBox.AddChild(body);
            var v = SocialKit.VBox(12);
            body.Add(v);
            string line = SocialTexts.MatchLine(e);
            if (line != "")
            {
                var l = SocialKit.Wrapped(line, 18, UiKit.TEXT, "semi", cardW - 34f);
                l.name = "MatchLine";
                v.AddChild(l);
            }

            // against whom, or with whom
            var row = SocialKit.HBox(12);
            v.AddChild(row);
            var who = UiKit.Ellipsis(UiKit.Label(texts[0], 22, UiKit.TEXT, "bold"));
            who.name = "MatchWho";
            who.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(who, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(who);
            string id = GV.Str(e.Get("id", ""));
            if (Game.IsPlayerId(id))
            {
                var card = UiKit.Button("PLAYER CARD", 17, "light", new Vector2(144f, 56f));
                card.name = "MatchPlayer";
                long matchT = Math.Max(SocialTexts.Num(e.Get("t", 0L), 0), 0);       // (HistoryEntry keeps it a time)
                card.Pressed += () => OpenPlayer(id, "", matchT);        // [sp-zones] (its REPORT names this match: ctx "history")
                row.AddChild(card);
            }

            var numbers = SocialKit.HBox(8);
            v.AddChild(numbers);
            foreach (var (k, cap, node) in new[] { ("kills", "KILLS", "MatchKills"), ("damage", "DAMAGE", "MatchDamage"), ("headshots", "HEADSHOTS", "MatchHeadshots") })
            {
                var plate = new UiPanel();
                var ps = UiKit.Chamfer(new Color(1f, 1f, 1f, 0.05f), 6, 0, null, 10f, BR);
                ps.ContentMarginTop = 6f;
                ps.ContentMarginBottom = 6f;
                plate.AddThemeStyleboxOverride("panel", ps);
                UiLayout.SetSizeFlagsHorizontal(plate, UiLayout.SIZE_EXPAND_FILL);
                UiLayout.SetCustomMinimumSize(plate, new Vector2(96f, 0f));
                var c = SocialKit.VBox(-4);
                plate.Add(c);
                var val = UiKit.Label(SocialTexts.Thousands(SocialTexts.Num(e.Get(k, 0L), 0)), 30, UiKit.TEXT, "number");
                val.name = node;
                c.AddChild(val);
                c.AddChild(UiKit.Label(cap, 13, UiKit.TEXT_DIM, "bold"));
                numbers.AddChild(plate);
            }
            string bots = SocialTexts.MatchBots(e);
            if (bots != "")
            {
                var b = UiKit.Label(bots, 15, UiKit.TEXT_DIM, "bold");
                b.name = "MatchBots";
                v.AddChild(b);
            }
        }
    }
}
