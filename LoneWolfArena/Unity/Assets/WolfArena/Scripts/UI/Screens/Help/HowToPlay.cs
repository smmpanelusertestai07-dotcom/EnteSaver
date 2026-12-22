// scripts/how_to_play.gd (main b2353d6; the file's last commit 65f9cbc), all of it: HOW TO PLAY, the game's help
// (smallui lane).
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// how_to_play.gd, class HowToPlay: "HOW TO PLAY: the game's help, in our own words (no tutorial levels, no web
    /// page). SETTINGS opens it from the HOW TO PLAY button under its tabs, in the lobby and in a match (SettingsPanel
    /// `open_help()`): MODES across the top, then MOVE &amp; LOOK beside ITEMS and THE MATCH." The lobby's HOW TO PLAY
    /// page shows it too (LobbyHooks.HelpContent("")). Node names: HowToScroll (the page), HowToModes (the two modes
    /// side by side).
    /// </summary>
    public static class HowToPlay
    {
        /// <summary>One help line: [icon, title, text] (texts may hold {rounds}: GameState.ROUNDS_TO_WIN).</summary>
        public readonly struct Item
        {
            public readonly string Icon, Title, Text;

            public Item(string icon, string title, string text)
            {
                Icon = icon;
                Title = title;
                Text = text;
            }
        }

        /// <summary>A titled group of help lines.</summary>
        public readonly struct Group
        {
            public readonly string Title;
            public readonly ReadOnlyCollection<Item> Items;

            public Group(string title, params Item[] items)
            {
                Title = title;
                Items = Array.AsReadOnly(items);
            }
        }

        /// <summary>how_to_play.gd MODES: "MODES spans the width on top" (the two modes side by side).</summary>
        public static readonly Group MODES = new Group("MODES",
            new Item("v_crosshair", "TRAINING GROUND", "You against a bot (EASY, NORMAL or HARD: the team icon on the mode card), first to {rounds} rounds on CARGO CAGE; DUO and SQUAD put bot teammates beside you. TRAINING on the mode page is the TARGET DUMMY: it never goes down, no zone, no clock, nothing counted; the CHANGE GUN button beside the weapon panel switches guns."),
            new Item("v_player", "LONE WOLF", "Online against real players, first to {rounds}. The team icon on the mode card picks how: SOLO meets a random player online, DUEL your friend (invite one into your group), DUO and SQUAD play with your group. CUSTOM ROOM is on the mode page."));

        /// <summary>how_to_play.gd GROUPS: "the other groups fill two columns under it" (the first on the left, the
        /// others on the right).</summary>
        public static readonly ReadOnlyCollection<Group> GROUPS = Array.AsReadOnly(new[]
        {
            new Group("MOVE & LOOK",
                new Item("stance_sprint", "MOVE", "Left thumb on the joystick. Push it past the ring to sprint."),
                new Item("v_eye", "LOOK  ·  FREE LOOK", "Drag on the right side to turn the camera. With the free look button on (SETTINGS, CONTROLS), hold the eye and drag to look all around, even at your own face."),
                new Item("v_fire", "FIRE", "Hold the big button to shoot; keep holding and drag to aim while firing."),
                new Item("v_scope", "SCOPE", "Aim down the red dot, or the sniper scope with a sniper rifle."),
                new Item("stance_crouch", "CROUCH · PRONE · JUMP", "Crouch and prone make you a smaller target; jump onto crates."),
                new Item("v_reload", "RELOAD", "Tap RELOAD beside FIRE or the weapon panel (or it reloads by itself when the magazine is empty)."),
                new Item("v_fist", "SWITCH  ·  SIDEARM  ·  FISTS", "SWITCH goes gun, WREN 9 sidearm, fists and round again (it shows what comes next); or tap a small slot under the weapon panel. Fists out you run 15 % faster.")),
            new Group("ITEMS",
                new Item("v_medkit", "MEDKIT  x2", "+75 HP over 4 seconds. You walk slower; firing cancels it."),
                new Item("v_wall", "SHIELD WALL  x2", "Tap it, then FIRE: frozen-foam cover that soaks 600 damage for 45 seconds."),
                new Item("item_grenade", "FRAG GRENADE  x1", "Tap it, then FIRE to throw along the arc. Up to 130 damage (a vest stops a quarter), 3 s fuse.")),
            new Group("THE MATCH",
                new Item("v_player", "FIRST TO {rounds} ROUNDS", "1 vs 1, 200 HP each, Lv2 helmet and vest. Win {rounds} rounds to win the match."),
                new Item("weapon_sidearm", "THE KIT", "Every round, in every mode: the picked gun, the WREN 9 sidearm (12 rounds, two spare magazines, the quickest draw, light hits) and your fists. The sidearm comes with the gun once it is picked."),
                new Item("v_timer", "PICK THE GUN", "Every 2 rounds one side picks the gun you both use in the 15 s prep (12 guns, fixed attachments; the pick shows the chosen one's stats); the pick takes turns. A gun picked rests for the 4 rounds after."),
                new Item("v_zone", "SAFE ZONE", "A round has two stages on the clock: 20 s with the zone over the whole hall, then 90 s (SQUAD 120 s) while it closes to a spot. Outside it you lose HP; at time-out more HP wins.")),
        });

        /// <summary>how_to_play.gd page: "The whole page in a scroll box that fills the height it is given (a finger drag
        /// that starts on an item scrolls it)."</summary>
        public static UiScroll Page()
        {
            var scroll = new UiScroll { name = "HowToScroll" };
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            // horizontal_scroll_mode SCROLL_MODE_DISABLED: UiScroll's only mode
            UiKit.StyleScroll(scroll);
            var body = new UiBox(true);
            UiLayout.SetSizeFlagsHorizontal(body, UiLayout.SIZE_EXPAND_FILL);
            body.Separation = 6;
            scroll.Add(body);
            body.AddChild(UiKit.Section(MODES.Title, 18));
            var modes = new UiBox(false) { name = "HowToModes" };
            modes.Separation = 24;
            body.AddChild(modes);
            foreach (var it in MODES.Items)
            {
                var item = MakeItem(it.Icon, RoundsText(it.Title), RoundsText(it.Text));
                UiLayout.SetSizeFlagsHorizontal(item, UiLayout.SIZE_EXPAND_FILL);
                item.style.flexBasis = 0f;      // WrapsInItsShare (LobbyWallets): the two modes half the width each
                modes.AddChild(item);
            }
            body.AddChild(UiKit.Spacer(6f));
            var cols = new UiBox(false);
            UiLayout.SetSizeFlagsHorizontal(cols, UiLayout.SIZE_EXPAND_FILL);
            cols.Separation = 24;
            body.AddChild(cols);
            var left = new UiBox(true);
            var right = new UiBox(true);
            foreach (var col in new[] { left, right })
            {
                UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
                col.style.flexBasis = 0f;       // WrapsInItsShare
                col.Separation = 6;
                cols.AddChild(col);
            }
            for (int gi = 0; gi < GROUPS.Count; gi++)
            {
                var g = GROUPS[gi];
                var col = gi == 0 ? left : right;
                if (gi > 1)
                    col.AddChild(UiKit.Spacer(6f));
                col.AddChild(UiKit.Section(g.Title, 18));
                foreach (var it in g.Items)
                    col.AddChild(MakeItem(it.Icon, RoundsText(it.Title), RoundsText(it.Text)));
            }
            UiKit.DragScroll(scroll, body);
            return scroll;
        }

        /// <summary>how_to_play.gd rounds_text: "A help text with {rounds} filled in (the rounds a match is played
        /// to)."</summary>
        public static string RoundsText(string t)
            => t.Replace("{rounds}", GameState.ROUNDS_TO_WIN.ToString(CultureInfo.InvariantCulture));

        /// <summary>how_to_play.gd _item: one help line, its icon in a round dark plate, the title in the accent over
        /// the wrapped text, on a faint chamfered plate.</summary>
        public static UiPanel MakeItem(string iconName, string title, string text)
        {
            var p = new UiPanel();
            var st = UiKit.Chamfer(new Color(1f, 1f, 1f, 0.045f), 6, 0, Color.clear, 10f, new[] { "br" });
            st.ContentMarginTop = 5f;
            st.ContentMarginBottom = 5f;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new UiBox(false);
            h.Separation = 12;
            var ic = new UiPanel();
            var ics = UiKit.Box(new Color(0f, 0f, 0f, 0.45f), 21, 1, new Color(1f, 1f, 1f, 0.18f), 0f);
            ics.ContentMarginLeft = 7f;       // set_content_margin_all(7)
            ics.ContentMarginTop = 7f;
            ics.ContentMarginRight = 7f;
            ics.ContentMarginBottom = 7f;
            ic.AddThemeStyleboxOverride("panel", ics);
            UiLayout.SetSizeFlagsVertical(ic, UiLayout.SIZE_SHRINK_CENTER);
            ic.AddChild(UiKit.Icon(iconName, 28f, UiKit.TEXT));
            h.AddChild(ic);
            var v = new UiBox(true);
            v.Separation = -3;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.style.flexBasis = 0f;             // WrapsInItsShare: the room right of the icon
            v.AddChild(UiKit.Label(title, 17, UiKit.ACCENT, "bold"));
            var t = UiKit.Label(text, 15, UiKit.TEXT, "semi");
            t.style.whiteSpace = WhiteSpace.Normal;                  // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(t, new Vector2(380f, 0f));
            v.AddChild(t);
            h.AddChild(v);
            p.AddChild(h);
            return p;
        }
    }
}
