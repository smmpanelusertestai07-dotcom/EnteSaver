// scripts/how_to_play.gd (main b2353d6; the file's last commit 65f9cbc), all of it: HOW TO PLAY, the game's help
// (smallui lane).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// how_to_play.gd, class HowToPlay: "HOW TO PLAY: the game's help, in our own words (no tutorial levels, no web
    /// page). SETTINGS opens it from the HOW TO PLAY button under its tabs, in the lobby and in a match (SettingsPanel
    /// `open_help()`): MODES across the top, then MOVE &amp; LOOK beside ITEMS and THE MATCH." The lobby's HOW TO PLAY
    /// page shows it too (LobbyHooks.HelpContent("")). Node names: HowToScroll (the page), HowToModes (the two modes
    /// side by side). Not Godot's: under the help a part LICENCES (HowToLicences: LicencesPart below), where the game shows
    /// the notices the licences of its parts ask for.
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

        /// <summary>A card says what one does in at most this many letters (Godot's cards had up to 330: nobody read them).</summary>
        public const int CARD_LETTERS = 90;

        /// <summary>how_to_play.gd MODES: "MODES spans the width on top" (the two modes side by side).</summary>
        public static readonly Group MODES = new Group("MODES",
            new Item("v_crosshair", "TRAINING GROUND", "Against bots, in the hall you choose. SOLO is first to {rounds}, DUO and SQUAD first to {team}."),
            new Item("v_player", "LONE WOLF", "Against real players online. SOLO and DUEL are first to {rounds}, DUO and SQUAD first to {team}."));

        /// <summary>how_to_play.gd GROUPS: "the other groups fill two columns under it" (the first on the left, the
        /// others on the right).</summary>
        public static readonly ReadOnlyCollection<Group> GROUPS = Array.AsReadOnly(new[]
        {
            new Group("MOVE & LOOK",
                new Item("stance_sprint", "MOVE", "Left thumb on the joystick. Push it past the ring to sprint."),
                new Item("v_eye", "LOOK  ·  FREE LOOK", "Drag on the right side to turn. The eye button (SETTINGS, CONTROLS) looks around freely."),
                new Item("v_fire", "FIRE", "Red crosshair: press FIRE. Flick up while firing for one headshot."),
                new Item("v_scope", "SCOPE", "Aim down the red dot, or the sniper scope with a sniper rifle."),
                new Item("stance_crouch", "CROUCH · PRONE · JUMP", "Crouch and prone make you a smaller target; jump onto crates."),
                new Item("v_reload", "RELOAD", "Tap RELOAD beside FIRE. It reloads by itself when the magazine is empty."),
                new Item("v_fist", "SWITCH  ·  SIDEARM  ·  FISTS", "SWITCH goes from gun to WREN 9 sidearm and back. Fists out you run 20 % faster.")),
            new Group("ITEMS",
                new Item("v_medkit", "MEDKIT  x2", "+75 HP over 4 seconds. You walk slower; firing cancels it. Not in the water."),
                new Item("v_wall", "SHIELD WALL  x2", "One tap: a wall of sand bags before you. It takes 600 damage and stands for 45 seconds."),
                new Item("item_grenade", "FRAG GRENADE  x1", "Tap it, then FIRE to throw. Up to 130 damage (a vest stops a quarter), 3 s fuse.")),
            new Group("THE MATCH",
                new Item("v_player", "FIRST TO {rounds} ROUNDS", "200 HP each, Lv2 helmet and vest. Win {rounds} rounds to win the match, {team} in DUO and SQUAD."),
                new Item("weapon_sidearm", "THE KIT", "The gun, the WREN 9 sidearm (17 rounds, two spare magazines) and your fists, every round."),
                new Item("v_timer", "PICK THE GUN", "Every 2 rounds one side, in turns, picks the gun for both. It then rests for 4 rounds."),
                new Item("v_zone", "THE FLOOD", "After 20 seconds the water closes in: stay on dry ground. At time-out more HP wins.")),
        });

        /// <summary>
        /// The game's licence notices for the part LICENCES at the foot of the page: [title, text] each. Those without a title
        /// are read as the part opens; each other text opens under a button with its title. App's Licences gives them before the
        /// first scene loads (they name the parts that ship); null in the UI's own tests: the page ends as Godot's.
        /// </summary>
        public static Func<List<(string title, string text)>> Notices;

        /// <summary>LICENCES' own words: its heading, what is in it, and its button closed and open.</summary>
        public const string LICENCES = "LICENCES", LICENCES_LINE = "What the game is made of, who made its parts, and their licences.",
            LICENCES_SHOW = "SHOW", LICENCES_HIDE = "HIDE";

        /// <summary>So much stays free between the page and its scroll bar (not in Godot, where the cards and SHOW touch it).</summary>
        public const float BAR_GAP = 16f;

        /// <summary>how_to_play.gd page: "The whole page in a scroll box that fills the height it is given (a finger drag
        /// that starts on an item scrolls it)."</summary>
        public static UiScroll Page()
        {
            var scroll = new UiScroll { name = "HowToScroll" };
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            // horizontal_scroll_mode SCROLL_MODE_DISABLED: UiScroll's only mode
            UiKit.StyleScroll(scroll);
            var body = new UiBox(true);
            body.style.marginRight = BAR_GAP;
            UiLayout.SetSizeFlagsHorizontal(body, UiLayout.SIZE_EXPAND_FILL);
            body.Separation = 6;
            scroll.Add(body);
            scroll.RegisterCallback<AttachToPanelEvent>(e => AddLesson(body, scroll.GetFirstAncestorOfType<Lobby>()));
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
            if (Notices != null)
                body.AddChild(new LicencesPart(scroll, body));
            UiKit.DragScroll(scroll, body);
            return scroll;
        }

        /// <summary>What PLAY THE LESSON is, beside its button.</summary>
        public const string LESSON_LINE = "One short round: move, aim, fire, wall. It ends in a win.";

        /// <summary>PLAY THE LESSON over the page `body` where it is open in a lobby: the led first round again (not Godot's). Over a
        /// match, and in no lobby, there is none.</summary>
        public static void AddLesson(UiBox body, Lobby lobby)
        {
            if (lobby == null || body.Q("HowToLesson") != null)
                return;
            var row = new UiBox(false) { name = "HowToLesson", Separation = 16 };
            UiButton play = UiKit.Button(LobbyRules.LESSON_TITLE, 22, "primary", new Vector2(280f, 54f));
            play.name = "PlayLesson";
            play.Pressed += () => lobby.StartLesson();
            row.AddChild(play);
            Label line = UiKit.Label(LESSON_LINE, 18, UiKit.TEXT, "semi");
            line.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetSizeFlagsHorizontal(line, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetSizeFlagsVertical(line, UiLayout.SIZE_SHRINK_CENTER);
            line.style.flexBasis = 0f;                  // (the room right of the button)
            row.AddChild(line);
            body.Insert(0, row);
        }

        /// <summary>
        /// LICENCES at the foot of the page (not Godot's: its notice goes to the phone's log alone, and a release of this game
        /// writes no such line there; Tools/ported_from/gap_keep.txt): a heading, a line and SHOW. Open it has what the game is
        /// made of and a button for each further text, which opens under its button, one at a time; what was opened comes to the
        /// top of the page. The texts are loaded and laid out when they are opened, not with the page. Node names: HowToLicences,
        /// HowToLicencesShow, HowToLicencesOpen, HowToLicence0... (the buttons), HowToLicenceText.
        /// </summary>
        sealed class LicencesPart : UiBox
        {
            /// <summary>The most letters of one label: a longer text goes into several, cut between two lines (one element of UI
            /// Toolkit draws at most 65,535 vertices, four a letter).</summary>
            const int LABEL_MAX = 4000;

            readonly UiScroll scroll;
            readonly VisualElement body;
            readonly UiButton show;
            UiBox open;                 // what SHOW opened (null: closed)
            UiBox text;                 // the open text (null: none) and the button it is under
            UiButton textOf;

            public LicencesPart(UiScroll scroll, VisualElement body) : base(true)
            {
                this.scroll = scroll;
                this.body = body;
                name = "HowToLicences";
                Separation = 6;
                UiLayout.SetSizeFlagsHorizontal(this, UiLayout.SIZE_EXPAND_FILL);
                AddChild(UiKit.Spacer(6f));
                AddChild(UiKit.Section(LICENCES, 18));
                var row = new UiBox(false) { Separation = 12 };
                Label line = Words(LICENCES_LINE, UiKit.TEXT);
                UiLayout.SetSizeFlagsVertical(line, UiLayout.SIZE_SHRINK_CENTER);
                line.style.flexBasis = 0f;          // WrapsInItsShare: the room left of the button
                row.AddChild(line);
                show = UiKit.Button(LICENCES_SHOW, 17, "light", new Vector2(150f, UiKit.TOUCH_MIN));
                show.name = "HowToLicencesShow";
                show.Pressed += Toggle;
                row.AddChild(show);
                AddChild(row);
            }

            /// <summary>SHOW, HIDE.</summary>
            void Toggle()
            {
                if (open != null)
                {
                    open.RemoveFromHierarchy();
                    open = text = null;
                    textOf = null;
                    show.text = LICENCES_SHOW;
                    return;
                }
                open = new UiBox(true) { name = "HowToLicencesOpen", Separation = 6 };
                UiLayout.SetSizeFlagsHorizontal(open, UiLayout.SIZE_EXPAND_FILL);
                int titles = 0;
                foreach (var (title, said) in Notices())
                {
                    if (title.Length == 0)
                    {
                        AddWords(open, said, UiKit.TEXT);
                        continue;
                    }
                    var b = UiKit.Button(GStr.ToUpper(title), 16, "dark", new Vector2(0f, UiKit.TOUCH_MIN));
                    b.name = "HowToLicence" + titles.ToString(CultureInfo.InvariantCulture);
                    titles++;
                    b.Pressed += () => ShowText(b, said);
                    open.AddChild(b);
                }
                AddChild(open);
                UiKit.DragScroll(scroll, this);
                show.text = LICENCES_HIDE;
                BringUp(this, open);
            }

            /// <summary>A text's button: its text under it, the one that was open gone; a second tap closes it.</summary>
            void ShowText(UiButton b, string said)
            {
                bool close = textOf == b;
                text?.RemoveFromHierarchy();
                text = null;
                textOf = null;
                if (close)
                    return;
                text = new UiBox(true) { name = "HowToLicenceText", Separation = 0 };
                UiLayout.SetSizeFlagsHorizontal(text, UiLayout.SIZE_EXPAND_FILL);
                AddWords(text, said, UiKit.TEXT_DIM);
                textOf = b;
                open.Insert(open.IndexOf(b) + 1, text);
                open.Sort();
                BringUp(b, text);
            }

            /// <summary>`said` in labels of at most LABEL_MAX letters, cut between two lines (one longer line stays whole).</summary>
            static void AddWords(UiBox to, string said, Color color)
            {
                for (int from = 0; from < said.Length;)
                {
                    int end = said.Length;
                    if (end - from > LABEL_MAX)
                    {
                        int cut = said.LastIndexOf('\n', from + LABEL_MAX, LABEL_MAX);
                        if (cut <= from)
                            cut = said.IndexOf('\n', from + LABEL_MAX);
                        if (cut > from)
                            end = cut;
                    }
                    to.AddChild(Words(said.Substring(from, end - from), color));
                    from = end + 1;             // (without the line break between two labels)
                }
            }

            static Label Words(string said, Color color)
            {
                Label l = UiKit.Label(said, 15, color, "semi");
                l.style.whiteSpace = WhiteSpace.Normal;
                UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
                return l;
            }

            /// <summary>The page moves until `top` stands at its top (as far as the page goes), once `added` is laid out.</summary>
            void BringUp(VisualElement top, VisualElement added)
            {
                EventCallback<GeometryChangedEvent> laidOut = null;
                laidOut = _ =>
                {
                    added.UnregisterCallback(laidOut);
                    scroll.ScrollVertical = top.ChangeCoordinatesTo(body, Vector2.zero).y;
                };
                added.RegisterCallback(laidOut);
            }
        }

        /// <summary>how_to_play.gd rounds_text: "A help text with {rounds} filled in (the rounds a match is played
        /// to)."</summary>
        public static string RoundsText(string t)
            => t.Replace("{rounds}", GameState.ROUNDS_TO_WIN.ToString(CultureInfo.InvariantCulture))
                .Replace("{team}", Loading.TEAM_ROUNDS_TO_WIN.ToString(CultureInfo.InvariantCulture));     // (not in Godot: a DUO's or a SQUAD's)

        /// <summary>how_to_play.gd _item: one help line, its icon in a round dark plate, the title in the accent over
        /// the wrapped text, on a faint chamfered plate.</summary>
        public static UiPanel MakeItem(string iconName, string title, string text)
        {
            var p = new UiPanel();
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 6, 0, Color.clear, 10f, new[] { "br" });
            st.ContentMarginTop = 5f;
            st.ContentMarginBottom = 5f;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new UiBox(false);
            h.Separation = 12;
            var ic = new UiPanel();
            var ics = UiKit.Box(new Color(0f, 0f, 0f, 0.72f), 21, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 0f);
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
            v.AddChild(UiKit.Label(title, 17, UiKit.TEXT, "bold"));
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
