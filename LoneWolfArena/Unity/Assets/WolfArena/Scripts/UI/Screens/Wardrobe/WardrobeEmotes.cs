// WARDROBE > EMOTES (Unity only): the twelve emotes, each a small picture with its name (a tap: he makes it, on the podium),
// and under them the wheel of a match and the lobby with its eight places. The emote shown lies in the teal place; a tap on
// another place lays it there, and the one that lay there changes places with it. Saved at once, so this page has no EQUIP.
// A small teal dot marks those that lie on the wheel; another one takes the place that is tapped and the one there goes off it.
// PLAY AFTER A WIN under the words is ticked for the one he makes when he has won a match (its tile has a marigold corner); the
// tick taken away: the cheer. All of them are everybody's from the start. The page's frame, its tabs and the stage are Wardrobe.cs.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI
{
    internal sealed class WardrobeEmotes
    {
        public const string KIND = "emotes", CAPTION = "EMOTES";
        public const string HINT = "TAP A PLACE ON THE WHEEL TO PUT IT THERE.", OFF = "PICK A PLACE FOR IT.", AFTER_WIN = "PLAY AFTER A WIN", HELD = "In a match and in the lobby: hold the face button, slide, let go.";
        public const int COLUMNS = 4;
        public const float DOT = 10f, CORNER = 24f;
        public const float WHEEL = 158f;                          // the wheel's radius
        public static readonly Vector2 TILE = new Vector2(123f, 126f);
        static readonly string[] BR = { "br" };
        static readonly Vector2[] corner = { Vector2.zero, new Vector2(CORNER, 0f), new Vector2(0f, CORNER) };
        static readonly Vector2[] tick = new Vector2[3];

        readonly Lobby lobby;
        readonly Func<IWardrobeStage> stage;
        readonly UiButton[] tiles = new UiButton[Emotes.Count];
        EmoteWheelView wheel;
        Label shownName, hint;
        UiButton afterWin;

        public WardrobeEmotes(Lobby owner, Func<IWardrobeStage> on)
        {
            lobby = owner;
            stage = on;
        }

        /// The emote shown (the last one tapped).
        public int Shown { get; private set; } = Emotes.Wave;

        /// The page's lower part while it is open (else null).
        public VisualElement Box { get; private set; }

        /// The wheel on it.
        public EmoteWheelView Wheel => wheel;

        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        public static string TileNode(int emote) => "Emote_" + Emotes.Id(emote);

        /// The lower part: the wheel, and what to do with it beside it.
        public VisualElement Make()
        {
            var row = new UiBox(false) { name = "EmotePlaces", Separation = 18 };
            wheel = new EmoteWheelView(WHEEL, 13);
            wheel.Picked += Lay;
            row.AddChild(wheel);
            var words = new UiBox(true) { Separation = 8, Alignment = UiBox.AlignmentMode.Center };
            UiLayout.SetSizeFlagsHorizontal(words, UiLayout.SIZE_EXPAND_FILL);
            shownName = UiKit.Label("", 26, UiKit.ACCENT_LINE, "heavy");
            shownName.name = "EmoteShown";
            words.AddChild(shownName);
            hint = Line(HINT, 17, UiKit.TEXT, "bold");
            hint.name = "EmoteHint";
            words.AddChild(hint);
            words.AddChild(Line(HELD, 15, UiKit.TEXT_DIM, "semi"));
            afterWin = lobby.DrawnButton("EmoteAfterWin", (ci, b) => DrawAfterWin(ci, b.IsPressed(), ForAWin(Shown)));
            afterWin.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            UiLayout.SetSizeFlagsHorizontal(afterWin, UiLayout.SIZE_EXPAND_FILL);
            afterWin.Pressed += TickAfterWin;
            words.AddChild(afterWin);
            row.AddChild(words);
            Box = row;
            Follow();
            return row;
        }

        static Label Line(string text, int size, Color col, string face)
        {
            var l = UiKit.Label(text, size, col, face);
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        public void Forget()
        {
            Box = null;
            wheel = null;
            shownName = hint = null;
            afterWin = null;
        }

        /// One emote's tile.
        public UiButton Tile(int e, UiButtonGroup group, Action changed)
        {
            var t = lobby.DrawnButton(TileNode(e), (ci, b) => DrawTile(ci, e, b.ButtonPressed, OnWheel(e), ForAWin(e)));
            t.ToggleMode = true;
            t.ButtonGroup = group;
            t.ButtonPressed = e == Shown;
            t.CustomMinimumSize = TILE;
            tiles[e] = t;
            t.Toggled += _ => lobby.RedrawOf(t);
            t.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                Shown = e;
                Follow();
                changed();
                stage()?.PlayEmote(e);
            };
            return t;
        }

        static bool OnWheel(int e) => Array.IndexOf(Game?.EmoteWheelNow() ?? EmoteWheel.Read(""), e) >= 0;

        static bool ForAWin(int e) => (Game?.VictoryEmoteNow() ?? WinnersEmote.FIRST) == e;

        // the tick row: a box with a tick in it, the words beside it (as the TEAM box's)
        static void DrawAfterWin(ICanvas2D ci, bool down, bool on)
        {
            Vector2 s = ci.Size;
            if (down)
                ci.DrawRect(new Rect(Vector2.zero, s), new Color(1f, 1f, 1f, 0.08f));
            var box = new Rect(0f, s.y * 0.5f - 12f, 24f, 24f);
            if (on)
            {
                ci.DrawRect(box, UiKit.ACCENT);
                tick[0] = box.position + new Vector2(5f, 12f);
                tick[1] = box.position + new Vector2(10f, 18f);
                tick[2] = box.position + new Vector2(19f, 6f);
                ci.DrawPolyline(tick, UiKit.INK, 3f, true);
            }
            else
            {
                ci.DrawRect(box, new Color(0f, 0f, 0f, 0.5f));
                ci.DrawRect(box, new Color(1f, 1f, 1f, 0.5f), false, 2f);
            }
            HudDraw.Text(ci, AFTER_WIN, new Vector2(36f, s.y * 0.5f), 17, UiKit.TEXT, 0, 0, "bold");
        }

        // the shown one after a win from now on; it was that one: the cheer again
        void TickAfterWin()
        {
            var g = Game;
            if (g == null)
                return;
            UiKit.Play("ui_click", -4.0);
            g.SetVictoryEmote(ForAWin(Shown) ? Emotes.None : Shown);
            lobby.RedrawOf(afterWin);
            RedrawTiles();
        }

        void RedrawTiles()
        {
            foreach (UiButton t in tiles)
                lobby.RedrawOf(t);
        }

        /// One emote's tile; `on`: it lies on the wheel (the small mark in its corner), `win`: he makes it after a win (the other corner).
        public static void DrawTile(ICanvas2D ci, int e, bool shown, bool on, bool win)
        {
            Vector2 s = ci.Size;
            ci.DrawColoredPolygon(UiKit.ChamferPoints(new Rect(Vector2.zero, s), 10f, BR), shown ? UiKit.CARD : WardrobeRules.ITEM_BG);
            HudDraw.Icon(ci, EmoteWheelDraw.Picture(e), new Vector2(s.x * 0.5f, s.y * 0.42f), new Vector2(s.y * 0.72f, s.y * 0.72f), UiKit.TEXT);
            HudDraw.Text(ci, Emotes.Name(e), new Vector2(s.x * 0.5f, s.y - 17f), 17, shown ? UiKit.ACCENT_LINE : UiKit.TEXT, 1, 0, "heavy");
            if (shown)
                ci.DrawRect(new Rect(1.5f, 1.5f, s.x - 3f, s.y - 3f), UiKit.ACCENT, false, 3f);
            else
                ci.DrawRect(new Rect(0.5f, 0.5f, s.x - 1f, s.y - 1f), new Color(1f, 1f, 1f, 0.1f), false, 1f);
            if (win)
                ci.DrawColoredPolygon(corner, UiKit.GOLD);
            if (on)
                ci.DrawCircle(new Vector2(s.x - DOT * 1.5f, DOT * 1.5f), DOT * 0.5f, UiKit.ACCENT, true, -1f, true);
        }

        /// The shown emote goes into place `field`.
        void Lay(int field)
        {
            var g = Game;
            if (g == null)
                return;
            UiKit.Play("ui_select", -6.0);
            g.LayEmote(field, Shown);
            Follow();
            RedrawTiles();                                       // (one may be off the wheel now)
        }

        void Follow()
        {
            if (wheel == null)
                return;
            var g = Game;
            if (g != null)
                wheel.Wheel = g.EmoteWheelNow();
            wheel.Marked = Array.IndexOf(wheel.Wheel, Shown);
            hint.text = wheel.Marked >= 0 ? HINT : OFF;
            lobby.RedrawOf(afterWin);
            shownName.text = Emotes.Name(Shown);
        }
    }
}
