using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/pause_menu.gd, class PauseMenu: the in-match menu behind the HUD's gear (and Android back). The settings open
    /// straight away (SettingsPanel, in a match) with QUIT MATCH at the foot of their tab column; it asks first, all but
    /// the target dummy (QuitQuestion). The settings' X (or back) closes the menu and the match goes on; the arena stands
    /// still while it is open (Arena.OpenPause). QUIT MATCH records a counted match as LEFT (Arena.RecordLeft), then goes
    /// to the lobby. Emits Closed when it goes away. The HUD editor over the match (the HUD page's CUSTOM) and the match's
    /// HUD hidden under the menu are PauseMenu.HudEditor.cs. The online team host's warning's source (a TEAM INVITE match's
    /// host) comes with its lane: the warning is read from GameState.TeamMatch as host_of_team does.
    /// </summary>
    public sealed partial class PauseMenu : VisualElement
    {
        public const string HOST_WARNING = "YOU ARE THE HOST: QUITTING ENDS THE MATCH FOR YOUR TEAMMATE";
        public const string HOST_WARNING_ALL = "YOU ARE THE HOST: QUITTING ENDS THE MATCH FOR EVERYONE";
        public const string QUIT_CAPTION = "QUIT MATCH";
        public const string QUIT_COUNTED = "Quit this match? It counts as a defeat and shows as LEFT in HISTORY.";
        public const string QUIT_NOT_BEGUN = "Quit this match? It has not begun yet: nothing is counted.";
        /// <summary>A cup's match, and a paid room's once the room counts it (not Godot's: MatchStake).</summary>
        public const string QUIT_CUP = "Quit this match? You lose it, and it counts in your cup.";
        public const string QUIT_ENTRY = "Quit this match? The other side wins and your entry is lost.";
        /// <summary>The same while a mate of his is still in the match.</summary>
        public const string QUIT_CUP_TEAM = "Quit this match? Your team plays on without you, and it counts in your cup.";
        public const string QUIT_ENTRY_TEAM = "Quit this match? Your team plays on without you, and your entry stays in.";

        /// <summary>The QUIT MATCH button's font colours (font, hover, pressed).</summary>
        public static readonly Color QuitColor = new Color(1f, 0.55f, 0.5f);
        public static readonly Color QuitHoverColor = new Color(1f, 0.65f, 0.6f);

        SettingsPanel settings;
        UiButton quit;
        bool closing;
        Vector2 viewport;
        Func<QuitState> state;
        Action recordLeft;
        Action leave;

        /// <summary>What QUIT MATCH asks about the match: its mode id, whether it is online, the target dummy's, counted, the cup or
        /// the entry that goes with it, and whether a mate of his plays on.</summary>
        public readonly struct QuitState
        {
            public readonly string Mode;
            public readonly bool Online, Practice, Counted, Mates;
            public readonly MatchStake Stake;

            public QuitState(string mode, bool online, bool practice, bool counted, MatchStake stake = MatchStake.None,
                bool mates = false)
            {
                Mode = mode;
                Online = online;
                Practice = practice;
                Counted = counted;
                Stake = stake;
                Mates = mates;
            }
        }

        /// <summary>What quitting loses besides the match: a cup's match counts in the cup from its lobby on (who waits there has won
        /// it), a paid room's entry once its match is `begun`, past the room's lobby (before that every entry comes back).</summary>
        public static MatchStake StakeOf(MatchStake match, bool begun) =>
            match == MatchStake.Entry && !begun ? MatchStake.None : match;

        /// <summary>signal closed: the menu went away.</summary>
        public event Action Closed;

        /// <summary>The settings shown (null once they closed).</summary>
        public SettingsPanel Settings => settings;

        /// <summary>The QUIT MATCH button.</summary>
        public UiButton Quit => quit;

        public bool IsClosing => closing;

        /// <summary>
        /// host_of_team(): this phone hosts an online team match whose end its quitting is for the others too (a TEAM
        /// INVITE match whose bots run here, or an all-human one it referees).
        /// </summary>
        public static bool HostOfTeam(GDict teamMatch)
        {
            if (teamMatch == null) return false;
            return GV.Truthy(teamMatch.Get("online", false)) && (GV.Truthy(teamMatch.Get("coop", false)) || GV.Truthy(teamMatch.Get("multi", false)))
                && GV.Truthy(teamMatch.Get("host", false));
        }

        /// <summary>asks_before_quit(mode_id, online, practice): every match but TRAINING GROUND's target dummy (and, as
        /// `practice`, a warm-up: it counts for nothing).</summary>
        public static bool AsksBeforeQuit(string modeId, bool online, bool practice = false) =>
            online || !string.Equals(modeId, "training", StringComparison.Ordinal) || !practice;

        /// <summary>
        /// quit_question(asks, counted, host_warning): what QUIT MATCH asks first: null (the target dummy: it quits at
        /// once), else the question's text and the host's warning ("" for none). A `stake` says what goes with the match,
        /// counted on this phone or not (not in Godot).
        /// </summary>
        public static (string text, string warning)? QuitQuestion(bool asks, bool counted, string hostWarning = "",
            MatchStake stake = MatchStake.None, bool mates = false)
        {
            if (!asks) return null;
            string text = stake == MatchStake.Cup ? (mates ? QUIT_CUP_TEAM : QUIT_CUP)
                : stake == MatchStake.Entry ? (mates ? QUIT_ENTRY_TEAM : QUIT_ENTRY) : counted ? QUIT_COUNTED : QUIT_NOT_BEGUN;
            return (text, hostWarning);
        }

        /// <summary>
        /// Builds the menu: the shade, then the settings in a match and QUIT MATCH under their tabs (_ready, _open_settings).
        /// `leave` runs when the match is left (QUIT MATCH's answer: the arena records it, then the lobby).
        /// </summary>
        public void Ready(Vector2 viewport, Arena arena, Action leave)
        {
            MatchHud = arena.Hud;             // the scene's hud (_hide_match_hud: PauseMenu.HudEditor.cs)
            Ready(viewport, () => new QuitState(arena.Mode, arena.Online, arena.Practice || arena.WarmUp || arena.Lesson, arena.Counted), arena.RecordLeft, leave);
        }

        /// <summary>Ready with the match's state and its record_left given (a test's, or any other match).</summary>
        public void Ready(Vector2 viewport, Func<QuitState> state, Action recordLeft, Action leave)
        {
            FrameMarks.Set(FrameMarks.Page);
            this.viewport = viewport;
            this.state = state;
            this.recordLeft = recordLeft;
            this.leave = leave;
            name = "PauseMenu";
            UiKit.FullRect(this);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            HideMatchHud();
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.5f) };
            UiKit.FullRect(shade);
            UiLayout.SetMouseFilter(shade, UiLayout.MOUSE_FILTER_IGNORE);
            Add(shade);
            OpenSettings();
        }

        // The settings with QUIT MATCH in their tab column, above HOW TO PLAY (-136 ..) and RESET (a child of the panel).
        void OpenSettings()
        {
            if (closing) return;
            settings = new SettingsPanel { name = "Settings" };
            settings.EditHud = OpenHudEditor;     // (before Ready, which builds the HUD page)
            settings.Ready(viewport, true);
            settings.Closed += () =>
            {
                settings = null;          // (it saved itself)
                Close();
            };
            Add(settings);
            quit = UiKit.Button(QUIT_CAPTION, 19, "dark", new Vector2(SettingsPanel.MENU_W - 48f, UiKit.TOUCH_MIN));
            quit.name = "Quit";
            quit.AddThemeColorOverride("font_color", QuitColor);
            quit.AddThemeColorOverride("font_hover_color", QuitHoverColor);
            quit.AddThemeColorOverride("font_pressed_color", QuitHoverColor);
            UiKit.Anchor(quit, 0f, 1f, 0f, 1f, 24f, -146f - UiKit.TOUCH_MIN, SettingsPanel.MENU_W - 24f, -146f);
            quit.Pressed += OnQuit;
            settings.Add(quit);
        }

        // _on_quit: the question first (all but the dummy), else out at once.
        void OnQuit()
        {
            string warning = "";
            if (Services.TryGet<WolfArena.Save.GameState>(out var game) && HostOfTeam(game.TeamMatch))
                warning = GV.Truthy(game.TeamMatch.Get("multi", false)) ? HOST_WARNING_ALL : HOST_WARNING;
            QuitState st = state();
            bool asks = warning.Length > 0 || AsksBeforeQuit(st.Mode, st.Online, st.Practice);
            var q = QuitQuestion(asks, st.Counted, warning, st.Stake, st.Mates);
            if (q == null || settings == null)
            {
                QuitNow();
                return;
            }
            var v = settings.Ask(QUIT_CAPTION, q.Value.text, "QUIT", QuitNow, true);
            if (q.Value.warning.Length > 0 && v != null)
            {
                var l = UiKit.Label(q.Value.warning, 17, new Color(1f, 0.8f, 0.45f), "bold");
                l.name = "QuitWarning";
                l.style.whiteSpace = WhiteSpace.Normal;
                UiLayout.SetCustomMinimumSize(l, new Vector2(540f, 0f));
                v.AddChild(l);       // (under the question; the band's buttons are below it: HudQuestion's column)
            }
        }

        // _quit_now: leaves the match (a counted one goes into HISTORY as LEFT), then the lobby.
        void QuitNow()
        {
            if (closing) return;
            recordLeft?.Invoke();
            if (settings != null && Services.TryGet<WolfArena.Save.GameState>(out var game))
                game.SaveSettings();         // (the panel saves only when it closes itself)
            leave?.Invoke();
        }

        /// <summary>Android back: the settings take it (and close the menu with them); a menu without them closes.</summary>
        public void GoBack()
        {
            if (closing) return;
            if (settings != null) settings.GoBack();
            else Close();
            EditorBack();                         // the HUD editor over the settings takes it (they are covered)
        }

        /// <summary>Each frame (the settings' timers; unscaled time: the match is paused while the menu is open).</summary>
        public void Process(double delta) => settings?.Process(delta);

        /// <summary>_close: closes the menu (the settings' X or back, or the arena: the end of a round, the results).</summary>
        public void Close()
        {
            if (closing) return;
            closing = true;
            if (settings != null && Services.TryGet<WolfArena.Save.GameState>(out var game))
                game.SaveSettings();         // closed from outside: the panel did not save itself
            RestoreMatchHud();
            RemoveFromHierarchy();
            Closed?.Invoke();
        }
    }
}
