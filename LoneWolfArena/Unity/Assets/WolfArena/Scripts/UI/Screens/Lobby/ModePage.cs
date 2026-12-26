using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// SELECT MODE's page in the game's own arrangement (Tools/ported_from/look.txt; the rules are lobby_dialogs.gd's:
    /// LobbyDialogs, LobbyRules). At the left a list of big words (ModeList): what PLAY can play first (Mode_&lt;m&gt; in
    /// PAGE_MODES: LONE WOLF, MONSOON BAY, GUN COUNTER, TRAINING GROUND; a small line under each says who plays there, its own
    /// picture stands at its right end; the chosen one a framed card with the teal bar), under a wave line the other ways
    /// (ModeWays: CUPS, CUSTOM ROOM with its count of open rooms, and in one row TRAINING and HOW TO PLAY). A tap only picks. At
    /// the right ONE large picture of the pick (ModePicture: the arena's name, the sides and the rounds, the "?" of a mode's
    /// picture help Help_&lt;m&gt;), under it the team (TypeTiles; MONSOON BAY and GUN COUNTER have one each), the bots' level where
    /// bots play (LevelTiles), and PLAY (ModePlay), the lobby's own PLAY with its rules. FREE and PAID have their place beside the
    /// team where the levels are not (EntryTiles, LobbyRules.ENTRY_SHOWN).
    /// </summary>
    public sealed partial class ModePage : UiBox
    {
        /// <summary>The list's share of the page's width.</summary>
        public const float LIST_W = 0.27f;

        /// <summary>The first row: the page's name at the left, the X at the right.</summary>
        const float TOP_H = 60f;

        /// <summary>A mode's row in the list, the row under the picture, the room between the page's parts.</summary>
        public const float MODE_H = 84f;
        const float FOOT_H = 112f, GAP = 14f;

        /// <summary>How the row under the picture is shared: the tiles 6 of its 9 parts (a team of three tiles 3, of four 4; the
        /// levels 3; FREE and PAID 2), PLAY 3.</summary>
        const float TILES_SHARE = 6f, PLAY_SHARE = 3f, ENTRY_SHARE = 2f;

        /// <summary>The cut of the picture's upper left corner.</summary>
        const float PICTURE_CUT = 22f;

        /// <summary>A mode's picture in its row: the share of the row's width it takes at the right, how far at least it comes out of
        /// the row's colour (as far as the row's words reach: FallOf), how much of that colour stays on it, and its strength in a row
        /// that is not the chosen one.</summary>
        public const float ROW_ART = 0.55f, ROW_FALL = 67f, ROW_VEIL = 0.04f, ROW_QUIET = 0.85f;

        /// <summary>The words of a row: where they begin, and their sizes.</summary>
        const float ROW_LEFT = 22f;
        const int TITLE_SIZE = 32, HINT_SIZE = 17;

        /// <summary>The frame of the chosen row, beside its teal bar.</summary>
        public const float ROW_FRAME = 2f;

        /// <summary>The picture of each mode's row (the small copies, sharp at a row's height) and the part of it: one of our people
        /// from the knees up; TRAINING GROUND's with her target; the land in the water; the counter.</summary>
        public static (string path, Rect part) RowArtOf(string m)
        {
            switch (m)
            {
                case "training": return (UiKit.LOOK_DIR + "practice_small.jpg", new Rect(61f, 0f, 396f, 210f));
                case LobbyRules.BAY: return (UiKit.LOOK_DIR + "bay_small.jpg", new Rect(0f, 0f, 512f, 256f));
                case LobbyRules.COUNTER: return (UiKit.LOOK_DIR + "counter_small.jpg", new Rect(0f, 0f, 512f, 256f));
                default: return ("mode_lonewolf.jpg", new Rect(272f, 25f, 360f, 190f));
            }
        }

        readonly Lobby lobby;
        readonly LobbyDialogs dialogs;
        readonly List<UiButton> rows = new List<UiButton>();
        readonly VisualElement picture, tiles;
        readonly Canvas2D art;
        readonly PlayPlate play;
        UiButton help;
        string helpOf = "";

        /// <summary>The arena's name and the mode's facts on the picture.</summary>
        public Label Arena { get; }
        public Label Facts { get; }

        /// <summary>The page's PLAY and the reason on it.</summary>
        public UiButton Play => play.Button;
        public Label PlayReason => play.Reason;

        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        /// <summary>What the page shows: what PLAY plays.</summary>
        static string Mode() => LobbyRules.Picked(Game);

        internal ModePage(Lobby lobby, LobbyDialogs dialogs) : base(false)
        {
            this.lobby = lobby;
            this.dialogs = dialogs;
            name = "ModePage";
            Separation = (int)GAP + 4;
            AddChild(MakeList());

            var show = new UiBox(true) { name = "ModeShow" };
            show.Separation = (int)GAP;
            UiLayout.SetSizeFlagsHorizontal(show, UiLayout.SIZE_EXPAND_FILL);
            show.style.flexBasis = 0f;
            AddChild(show);
            var top = new VisualElement { name = "ModeTop", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(top, new Vector2(0f, TOP_H - GAP));
            show.AddChild(top);

            picture = new VisualElement { name = "ModePicture", pickingMode = PickingMode.Ignore };
            picture.style.minHeight = 160f;
            UiLayout.SetSizeFlagsVertical(picture, UiLayout.SIZE_EXPAND_FILL);
            art = new Canvas2D { name = "ModePictureDraw" };
            art.Draw += DrawPicture;
            picture.Add(art);
            Arena = OnPicture("ModeArena", GStr.ToUpper(LobbyRules.ARENA), 36, "heavy", 40f);
            Facts = OnPicture("ModeFacts", "", 18, "semi", 14f);
            show.AddChild(picture);

            var foot = new VisualElement { name = "ModeFoot", pickingMode = PickingMode.Ignore };
            foot.style.flexDirection = FlexDirection.Row;
            foot.style.height = FOOT_H;
            foot.style.flexShrink = 0f;
            tiles = new VisualElement { name = "ModeTiles", pickingMode = PickingMode.Ignore };
            tiles.style.flexDirection = FlexDirection.Row;
            Share(tiles, TILES_SHARE);
            foot.Add(tiles);
            play = new PlayPlate("ModePlay", "ModePlayReason", 52, new Vector2(200f, FOOT_H));
            Share(play.Button, PLAY_SHARE);
            play.Button.Pressed += () =>
            {
                dialogs.CloseModal();
                lobby.PressStart();
            };
            foot.Add(play.Button);
            show.AddChild(foot);
        }

        /// <summary>`parts` of its row's width, whatever it holds.</summary>
        static void Share(VisualElement e, float parts)
        {
            e.style.flexGrow = parts;
            e.style.flexShrink = 1f;
            e.style.flexBasis = 0f;
        }

        // ---------------------------------------------------------------- the list

        UiBox MakeList()
        {
            var list = new UiBox(true) { name = "ModeList" };
            list.Separation = 8;
            list.style.width = Length.Percent(LIST_W * 100f);
            var title = UiKit.Label("MODES", 30, UiKit.TEXT, "heavy");
            title.name = "ModeTab";
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetCustomMinimumSize(title, new Vector2(0f, TOP_H - 8f));
            list.AddChild(title);
            var modes = new UiBox(true) { name = "ModeRows" };
            modes.Separation = 8;
            list.AddChild(modes);
            foreach (string m in LobbyRules.PAGE_MODES)
                modes.AddChild(ModeRow(m));
            var line = new VisualElement { name = "ModeLine", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(line, new Vector2(0f, 14f));
            var wave = new Canvas2D { name = "ModeLineDraw" };
            wave.Draw += ci => UiKit.DrawHazard(ci, new Rect(Vector2.zero, ci.Size), 8f, UiColor.WithAlpha(UiKit.ACCENT_LINE, 0.7f), Color.clear);
            line.Add(wave);
            list.AddChild(line);
            var ways = new UiBox(true) { name = "ModeWays" };
            ways.Separation = 6;
            if (CupsHooks.Shown())                  // (not in Godot: only while the game's server has the cups on, design/CUPS.txt)
                ways.AddChild(dialogs.ModeWay("cups", CupsRules.TITLE, "v_trophy"));
            var pair = new UiBox(false) { name = "WayPair" };          // (two short words share one row)
            pair.Separation = 6;
            foreach (var w in LobbyRules.MODE_WAYS)
            {
                UiButton b = dialogs.ModeWay(w.kind, w.text, w.icon);
                if (w.kind == "training" || w.kind == "help")
                    pair.AddChild(HalfRow(b));
                else
                    ways.AddChild(b);
            }
            ways.AddChild(pair);
            list.AddChild(ways);
            return list;
        }

        /// <summary>A way's button at half the list's width: its icon and its word a little smaller and nearer to each other.</summary>
        static UiButton HalfRow(UiButton b)
        {
            b.CustomMinimumSize = new Vector2(0f, b.CustomMinimumSize.y);
            Share(b, 1f);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);      // (the row gives a child its share by this flag)
            b.AddThemeFontSizeOverride(20);
            b.AddThemeConstantOverride("icon_max_width", 22);
            b.AddThemeConstantOverride("h_separation", 8);
            foreach (string state in new[] { "normal", "disabled", "pressed", "hover_pressed", "hover" })
                if (b.GetThemeStylebox(state) is StyleBoxFlat box)
                {
                    box = (StyleBoxFlat)box.Duplicate();
                    box.ContentMarginLeft = 14f;
                    box.ContentMarginRight = 6f;
                    b.AddThemeStyleboxOverride(state, box);
                }
            return b;
        }

        /// <summary>A mode's row: its big word (ModeTitle) over who plays there (ModeHint); a tap picks it and the page shows
        /// it.</summary>
        UiButton ModeRow(string m)
        {
            var b = lobby.DrawnButton("Mode_" + m, (ci, c) => DrawRow(ci, m, string.Equals(Mode(), m, StringComparison.Ordinal), c.IsPressed() || c.IsHovered()));
            b.CustomMinimumSize = new Vector2(0f, MODE_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            var title = InRow(UiKit.Label(LobbyRules.PickName(m), TITLE_SIZE, UiKit.TEXT, "heavy"), 9f, 40f);
            title.name = "ModeTitle";
            b.Add(title);
            var hint = InRow(UiKit.Label(LobbyRules.ModeHint(m, LobbyHooks.BayOpen), HINT_SIZE, UiColor.WithAlpha(UiKit.TEXT, 0.75f), "semi"), 49f, 26f);
            hint.name = "ModeHint";
            b.Add(hint);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                dialogs.Choose(m);
            };
            rows.Add(b);
            return b;
        }

        // a row's words: a long one runs into the picture's soft edge, so they have a shadow
        static Label InRow(Label l, float top, float height)
        {
            UiKit.Shadowed(UiKit.Ellipsis(l), new Vector2(0f, 1f), new Color(0f, 0f, 0f, 0.7f));
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.left = ROW_LEFT;
            l.style.right = 10f;
            l.style.top = top;
            l.style.height = height;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            return l;
        }

        /// <summary>How far the picture of a row `w` wide comes out of the row's colour: to where the row's words end.</summary>
        public static float FallOf(string m, float w)
        {
            float words = ROW_LEFT + Mathf.Max(UiKit.StringWidth("heavy", LobbyRules.PickName(m), TITLE_SIZE), UiKit.StringWidth("semi", LobbyRules.ModeHint(m, LobbyHooks.BayOpen), HINT_SIZE));
            float art = w - Mathf.Round(w * (1f - ROW_ART));
            return Mathf.Clamp(words - (w - art), ROW_FALL, art);
        }

        static readonly Vector2[] plate = new Vector2[5], line = new Vector2[6], frame = new Vector2[6], corner = new Vector2[3], veil = new Vector2[4];
        static readonly Color[] veilCols = new Color[4];

        /// <summary>A mode's row, as the kit's side tabs: the chosen one a card with the teal bar in a teal frame, another one darker with a
        /// light lower edge (a card's colour under the finger, `hot`); at its right end the mode's own picture, which comes out of the
        /// row's colour: strong in the chosen row, a little quieter in another. One whose picture is not in has its icon there.</summary>
        public static void DrawRow(ICanvas2D ci, string m, bool chosen, bool hot)
        {
            var s = ci.Size;
            Color on = chosen ? hot ? UiColor.Lightened(UiColor.WithAlpha(UiKit.LINE, 0.13f), 0.08f) : UiColor.WithAlpha(UiKit.LINE, 0.13f) : hot ? UiColor.WithAlpha(UiKit.CARD, 0.7f) : UiKit.TAB_DARK;
            UiKit.HeroPoints(new Rect(Vector2.zero, s), 10f, plate);
            ci.DrawColoredPolygon(plate, on);
            var art = RowArtOf(m);
            float x = Mathf.Round(s.x * (1f - ROW_ART)), fall = FallOf(m, s.x);
            if (Lobby.DrawArt(ci, art.path, art.part, new Rect(x, 0f, s.x - x, s.y), new Color(1f, 1f, 1f, chosen ? 1f : ROW_QUIET)))
            {
                Color solid = UiColor.WithAlpha(UiColor.Lerp(UiKit.PAGE_BOTTOM, UiColor.WithAlpha(on, 1f), on.a), 1f);     // (as it looks on the page)
                veil[0] = new Vector2(x, 0f);
                veil[1] = new Vector2(x + fall, 0f);
                veil[2] = new Vector2(x + fall, s.y);
                veil[3] = new Vector2(x, s.y);
                veilCols[0] = veilCols[3] = solid;
                veilCols[1] = veilCols[2] = UiColor.WithAlpha(solid, ROW_VEIL);
                ci.DrawPolygon(veil, veilCols);
                ci.DrawRect(new Rect(x + fall, 0f, s.x - x - fall, s.y), veilCols[1]);
            }
            else if (LobbyRules.IsWay(m))
            {
                string icon = string.Equals(m, LobbyRules.BAY, StringComparison.Ordinal) ? LobbyRules.BAY_WAY.icon : LobbyRules.COUNTER_WAY.icon;
                HudDraw.Icon(ci, UiKit.IconTexture(icon), new Vector2(s.x - s.y * 0.5f, s.y * 0.5f), new Vector2(s.y, s.y) * 0.6f,
                    UiColor.WithAlpha(UiKit.ACCENT_LINE, chosen ? 0.9f : 0.6f));
            }
            if (!chosen)
            {
                ci.DrawRect(new Rect(0f, s.y - 2f, s.x, 2f), UiColor.WithAlpha(UiKit.LINE, 0.16f));
                return;
            }
            UiKit.HeroPoints(new Rect(ROW_FRAME * 0.5f, ROW_FRAME * 0.5f, s.x - ROW_FRAME, s.y - ROW_FRAME), 10f, plate);
            for (int i = 0; i < 5; i++)
                frame[i] = plate[i];
            frame[5] = plate[0];
            ci.DrawPolyline(frame, UiKit.ACCENT, ROW_FRAME, true);
            UiKit.DrawTabSelected(ci, s);
        }

        // ---------------------------------------------------------------- the picture

        Label OnPicture(string node, string text, int size, string font, float bottom)
        {
            var l = UiKit.Shadowed(UiKit.Label(text, size, UiKit.TEXT, font), new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.6f));
            l.name = node;
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.left = 22f;
            l.style.bottom = bottom;
            picture.Add(l);
            return l;
        }

        /// <summary>The mode's art over the whole picture, darker towards the foot where the words stand, the house cut (the
        /// page's own ground over the corner) and a thin cream line inside the edge, as on a painted sign.</summary>
        void DrawPicture(ICanvas2D ci)
        {
            var s = ci.Size;
            var game = Game;
            string m = Mode();
            Lobby.DrawModeArt(ci, m, new Rect(Vector2.zero, s), LobbyRules.PickType(game, m), GameMaps.OfPractice(game));
            float from = Mathf.Max(s.y * 0.5f, s.y - 200f);
            veil[0] = new Vector2(0f, from);
            veil[1] = new Vector2(s.x, from);
            veil[2] = s;
            veil[3] = new Vector2(0f, s.y);
            veilCols[0] = veilCols[1] = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0f);
            veilCols[2] = veilCols[3] = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.92f);
            ci.DrawPolygon(veil, veilCols);
            corner[0] = Vector2.zero;
            corner[1] = new Vector2(PICTURE_CUT, 0f);
            corner[2] = new Vector2(0f, PICTURE_CUT);
            ci.DrawColoredPolygon(corner, Ground());
            UiKit.HeroPoints(new Rect(5f, 5f, s.x - 10f, s.y - 10f), PICTURE_CUT - 2f, plate);
            for (int i = 0; i < 5; i++)
                line[i] = plate[i];
            line[5] = plate[0];
            ci.DrawPolyline(line, UiColor.WithAlpha(UiKit.LINE, 0.4f), 1.5f, true);
        }

        /// <summary>The page's ground at the picture's corner (UiKit.DrawPageBg's ramp there).</summary>
        Color Ground()
        {
            Rect at = picture.worldBound;
            Vector2 vs = lobby.layout.size;
            float k = vs.x > 0f && vs.y > 0f ? 0.4f * at.x / vs.x + 0.6f * at.y / vs.y : 0.2f;
            return UiColor.Lerp(UiKit.PAGE_TOP, UiKit.PAGE_BOTTOM, float.IsNaN(k) ? 0.2f : Mathf.Clamp01(k));
        }

        // ---------------------------------------------------------------- what follows the choice

        /// <summary>The page shows the chosen mode, its team and the bot's level (opened, or something was picked).</summary>
        public void Refresh()
        {
            var game = Game;
            string m = Mode(), type = LobbyRules.PickType(game, m);
            foreach (UiButton b in rows)
            {
                bool chosen = string.Equals(b.name, "Mode_" + m, StringComparison.Ordinal);
                UiLayout.SetMeta(b, "on", chosen);
                lobby.RedrawOf(b);
            }
            bool team = string.Equals(type, "duo", StringComparison.Ordinal) || string.Equals(type, "squad", StringComparison.Ordinal);
            Facts.text = LobbyRules.ModeFacts(m, type, team ? Loading.TeamRoundsToWin() : game != null ? game.RoundsToWin() : GameState.ROUNDS_TO_WIN, LobbyHooks.BayOpen);
            if (!string.Equals(helpOf, m, StringComparison.Ordinal))
            {
                Drop(help);
                helpOf = m;
                help = LobbyRules.IsWay(m) ? null : dialogs.HelpButton(m);      // (the picture help knows the modes: ModeHelp.PAGES)
                if (help != null)
                    picture.Add(help);
            }
            art.QueueRedraw();
            FillTiles(m, type);
            FillHalls(m);
        }

        void Drop(VisualElement e)
        {
            if (e == null)
                return;
            lobby.ForgetDrawn(e);
            e.RemoveFromHierarchy();
        }

        /// <summary>The tiles under the picture for a mode: the team's types; the bots' levels where bots play, or the place where
        /// FREE and PAID will stand.</summary>
        void FillTiles(string m, string type)
        {
            for (int i = tiles.childCount - 1; i >= 0; i--)
                Drop(tiles[i]);
            IReadOnlyList<string> types = LobbyRules.BoxTypes(m);
            UiBox team = Group("TEAM", "TypeTiles", types.Count);
            foreach (string t in types)
                team.AddChild(dialogs.TypeTile(m, t, string.Equals(t, type, StringComparison.Ordinal), true));
            if (LobbyRules.HasLevel(m, LobbyHooks.BayOpen))
            {
                UiBox levels = Group("BOT LEVEL", "LevelTiles", GameState.DIFFICULTY_NAMES.Count);
                for (int i = 0; i < GameState.DIFFICULTY_NAMES.Count; i++)
                    levels.AddChild(dialogs.LevelTile(i, true));
                return;
            }
            UiBox entry = Group("ENTRY", "EntryTiles", ENTRY_SHARE);
            entry.AddChild(EntryTile("free", "FREE", true));
            entry.AddChild(EntryTile("paid", "PAID", false));
            UiLayout.SetVisible(entry.parent, LobbyRules.ENTRY_SHOWN);
            if (LobbyRules.ENTRY_SHOWN)
                return;
            var empty = new VisualElement { name = "EntryPlace", pickingMode = PickingMode.Ignore };
            Share(empty, ENTRY_SHARE);
            empty.style.marginRight = GAP;                  // (as a group of tiles there)
            tiles.Add(empty);
        }

        /// <summary>A group of tiles, `parts` of the row wide: its small caption over them. Returns the tiles' row.</summary>
        UiBox Group(string caption, string node, float parts)
        {
            var g = new VisualElement { name = node + "Group", pickingMode = PickingMode.Ignore };
            Share(g, parts);
            g.style.marginRight = GAP;
            var l = UiKit.Label(caption, 15, UiKit.TEXT_DIM, "heavy");
            l.style.height = FOOT_H - LobbyRules.TILE_H;
            g.Add(l);
            var row = new UiBox(false) { name = node };
            row.Separation = 6;
            row.style.height = LobbyRules.TILE_H;
            g.Add(row);
            tiles.Add(g);
            return row;
        }

        UiButton EntryTile(string kind, string word, bool lit)
        {
            var b = lobby.DrawnButton("Entry_" + kind, (ci, btn) =>
            {
                LobbyDialogs.DrawTile(ci, btn, lit, 1f);
                HudDraw.Text(ci, word, ci.Size * 0.5f, 22, UiKit.TEXT, 1, 0, "heavy");
            });
            b.CustomMinimumSize = new Vector2(0f, LobbyRules.TILE_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetMeta(b, "on", lit);
            return b;
        }

        // ---------------------------------------------------------------- PLAY

        /// <summary>PLAY as the lobby's (LobbyDialogs.FollowModePage): asleep while a match is looked for, dimmed with the reason
        /// when the choice cannot start now, INVITE A FRIEND for a DUEL without one.</summary>
        internal void Gate(bool matching, string why)
        {
            bool invite = LobbyRules.IsInvite(why);
            play.Waiting = matching;
            play.Button.Disabled = matching;
            play.Caption = matching ? LobbyRules.MATCHING : invite ? LobbyRules.INVITE : LobbyRules.PLAY;
            play.Show(matching || invite ? "" : why);
        }

        /// <summary>A frame of the page: PLAY is drawn again, its water moves. Allocates nothing.</summary>
        internal void Step() => play.Button.MarkDirtyRepaint();
    }
}
