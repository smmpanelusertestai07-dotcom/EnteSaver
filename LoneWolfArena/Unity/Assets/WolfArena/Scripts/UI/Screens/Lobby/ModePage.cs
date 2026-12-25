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
    /// LobbyDialogs, LobbyRules). At the left a list of big words (ModeList): the modes first (Mode_&lt;m&gt; in MODE_ORDER, a
    /// small line under each says who plays there, its own picture stands at its right end; the chosen one a card with the teal
    /// bar), under a wave line the other ways to play (ModeWays: MONSOON BAY's walk, CUSTOM ROOM with its count of open rooms,
    /// TRAINING, HOW TO PLAY). At the right ONE large picture of the
    /// chosen mode (ModePicture: the arena's name, the sides and the rounds, the "?" of its picture help Help_&lt;m&gt;), under it
    /// the team (TypeTiles), for TRAINING GROUND the bot's level (LevelTiles), and PLAY (ModePlay), the lobby's own PLAY with its
    /// rules. FREE and PAID have their place beside the team where the levels are not (EntryTiles, LobbyRules.ENTRY_SHOWN).
    /// </summary>
    public sealed partial class ModePage : UiBox
    {
        /// <summary>The list's share of the page's width.</summary>
        public const float LIST_W = 0.27f;

        /// <summary>The first row: the page's name at the left, the X at the right.</summary>
        const float TOP_H = 60f;

        /// <summary>A mode's row in the list, the row under the picture, the room between the page's parts.</summary>
        const float MODE_H = 100f, FOOT_H = 112f, GAP = 14f;

        /// <summary>How the row under the picture is shared: the tiles 6 of its 9 parts (a team of three tiles 3, of four 4; the
        /// levels 3; FREE and PAID 2), PLAY 3.</summary>
        const float TILES_SHARE = 6f, PLAY_SHARE = 3f, ENTRY_SHARE = 2f;

        /// <summary>The cut of the picture's upper left corner.</summary>
        const float PICTURE_CUT = 22f;

        /// <summary>A mode's picture in its row: the share of the row's width it takes at the right, how far it comes out of the
        /// row's colour, how much of that colour stays on it, and its strength in a row that is not the chosen one.</summary>
        public const float ROW_ART = 0.45f, ROW_FALL = 67f, ROW_VEIL = 0.1f, ROW_QUIET = 0.55f;

        /// <summary>The picture of each mode's row (the small copies, sharp at a row's height) and the part of it: one of our people
        /// from the knees up; TRAINING GROUND's with her target.</summary>
        public static (string path, Rect part) RowArtOf(string m) => string.Equals(m, "training", StringComparison.Ordinal)
            ? (UiKit.LOOK_DIR + "practice_small.jpg", new Rect(61f, 0f, 396f, 210f))
            : ("mode_lonewolf.jpg", new Rect(272f, 25f, 360f, 190f));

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

        /// <summary>The mode the page shows: the chosen one.</summary>
        static string Mode()
        {
            var game = Game;
            return game != null ? game.Mode : GameState.DEFAULT_MODE;
        }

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
            foreach (string m in LobbyRules.MODE_ORDER)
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
            foreach (var w in LobbyRules.MODE_WAYS)
                ways.AddChild(dialogs.ModeWay(w.kind, w.text, w.icon));
            list.AddChild(ways);
            return list;
        }

        /// <summary>A mode's row: its big word (ModeTitle) over who plays there (ModeHint); a tap picks it and the page shows
        /// it.</summary>
        UiButton ModeRow(string m)
        {
            var game = Game;
            var b = lobby.DrawnButton("Mode_" + m, (ci, c) => DrawRow(ci, m, string.Equals(Mode(), m, StringComparison.Ordinal), c.IsPressed() || c.IsHovered()));
            b.CustomMinimumSize = new Vector2(0f, MODE_H);
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            var title = UiKit.Ellipsis(UiKit.Label(game != null ? game.ModeName(m) : GameState.MODE_NAMES[m], 36, UiKit.TEXT, "heavy"));
            title.name = "ModeTitle";
            InRow(title, 14f, 44f);
            b.Add(title);
            var hint = UiKit.Ellipsis(UiKit.Label(LobbyRules.ModeHint(m), 17, UiKit.TEXT_DIM, "semi"));
            hint.name = "ModeHint";
            InRow(hint, 60f, 26f);
            b.Add(hint);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                dialogs.Choose(m);
            };
            rows.Add(b);
            return b;
        }

        static void InRow(Label l, float top, float height)
        {
            l.pickingMode = PickingMode.Ignore;
            l.style.position = Position.Absolute;
            l.style.left = 22f;
            l.style.right = 10f;
            l.style.top = top;
            l.style.height = height;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
        }

        static readonly Vector2[] plate = new Vector2[5], line = new Vector2[6], corner = new Vector2[3], veil = new Vector2[4];
        static readonly Color[] veilCols = new Color[4];

        /// <summary>A mode's row, as the kit's side tabs: the chosen one a card with the teal bar, another one darker with a light
        /// lower edge (a card's colour under the finger, `hot`); at its right end the mode's own picture, which comes out of the
        /// row's colour: strong in the chosen row, quieter in another.</summary>
        public static void DrawRow(ICanvas2D ci, string m, bool chosen, bool hot)
        {
            var s = ci.Size;
            Color on = chosen ? hot ? UiColor.Lightened(UiKit.CARD, 0.08f) : UiKit.CARD : hot ? UiColor.WithAlpha(UiKit.CARD, 0.7f) : UiKit.TAB_DARK;
            UiKit.HeroPoints(new Rect(Vector2.zero, s), 10f, plate);
            ci.DrawColoredPolygon(plate, on);
            var art = RowArtOf(m);
            float x = Mathf.Round(s.x * (1f - ROW_ART)), fall = Mathf.Min(ROW_FALL, s.x - x);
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
            if (chosen)
                UiKit.DrawTabSelected(ci, s);
            else
                ci.DrawRect(new Rect(0f, s.y - 2f, s.x, 2f), new Color(1f, 1f, 1f, 0.16f));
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
            Lobby.DrawModeArt(ci, Mode(), new Rect(Vector2.zero, s), game != null ? game.TeamType() : "solo", GameMaps.OfPractice(game));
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
            ci.DrawPolyline(line, UiColor.WithAlpha(UiKit.TEXT, 0.4f), 1.5f, true);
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
            string m = Mode(), type = game != null ? game.TeamType(m) : "solo";
            foreach (UiButton b in rows)
            {
                bool chosen = string.Equals(b.name, "Mode_" + m, StringComparison.Ordinal);
                UiLayout.SetMeta(b, "on", chosen);
                lobby.RedrawOf(b);
            }
            bool team = string.Equals(type, "duo", StringComparison.Ordinal) || string.Equals(type, "squad", StringComparison.Ordinal);
            Facts.text = LobbyRules.ModeFacts(m, type, team ? Loading.TeamRoundsToWin() : game != null ? game.RoundsToWin() : GameState.ROUNDS_TO_WIN);
            if (!string.Equals(helpOf, m, StringComparison.Ordinal))
            {
                Drop(help);
                helpOf = m;
                help = dialogs.HelpButton(m);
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

        /// <summary>The tiles under the picture for a mode: the team's types; TRAINING GROUND's bot levels, or the place where
        /// FREE and PAID will stand.</summary>
        void FillTiles(string m, string type)
        {
            for (int i = tiles.childCount - 1; i >= 0; i--)
                Drop(tiles[i]);
            IReadOnlyList<string> types = LobbyRules.BoxTypes(m);
            UiBox team = Group("TEAM", "TypeTiles", types.Count);
            foreach (string t in types)
                team.AddChild(dialogs.TypeTile(m, t, string.Equals(t, type, StringComparison.Ordinal), true));
            if (string.Equals(m, "training", StringComparison.Ordinal))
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

        /// <summary>PLAY as the lobby's (LobbyDialogs.FollowModePage): greyed while a match is looked for, dimmed with the reason
        /// when the choice cannot start now, INVITE A FRIEND for a DUEL without one.</summary>
        internal void Gate(bool matching, string why)
        {
            bool invite = LobbyRules.IsInvite(why);
            play.Button.Disabled = matching;
            play.Caption = matching ? "MATCHING..." : invite ? LobbyRules.INVITE : LobbyRules.PLAY;
            play.Show(matching || invite ? "" : why);
        }

        /// <summary>A frame of the page: PLAY is drawn again, its water moves. Allocates nothing.</summary>
        internal void Step() => play.Button.MarkDirtyRepaint();
    }
}
