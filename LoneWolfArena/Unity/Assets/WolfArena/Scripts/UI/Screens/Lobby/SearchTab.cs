using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/lobby_search.gd (main), class SearchTab: "while LONE WOLF searches for a match (the 1 vs 1 QUICK MATCH,
    /// NetMatch, or a DUO / SQUAD search, Cloud.group_start), a small dark plate hangs from the top centre of the lobby
    /// instead of a popup, so WARDROBE, SETTINGS, PROFILE, FRIENDS and chat stay usable behind it. It shows a short line
    /// (not as Godot: SEARCHING FOR PLAYERS, no estimated time; the caller may put its own there,
    /// e.g. CONNECTING...), the time searched counting up in big digits, for DUO / SQUAD "PLAYERS n/N", and a cancel X
    /// at its right end. A group member sees it without the X: only the leader cancels. The lobby makes one
    /// (Lobby.search_tab) and shows or hides it from what is searching (Lobby.search_kind); the tab itself only draws
    /// and counts." Round 8: "a yellow plate (UI.ACCENT) with dark text, the X in a darker square; the lobby music is
    /// ducked MUSIC_DUCK_DB while it searches, and match_found plays when the search hands over to the match
    /// (Cloud.session_started while the tab is shown)." New here: when somebody is found the tab says so for a moment (Found): OPPONENT
    /// FOUND, the clock stands, no X any more, the plate flashes from cream to teal and the phone buzzes. Node names: SearchTab,
    /// SearchLine, SearchTimer, SearchPlayers, SearchCancel, SearchFlash. Its frame (Step: the drop, the flash) and its texts allocate
    /// nothing but a new second's or count's words.
    /// </summary>
    public sealed class SearchTab : UiPanel
    {
        /// <summary>TAB_W: the tab's width; DROP_S: "the slide down from the top edge" (from DROP_FROM); MUSIC_DUCK_DB.</summary>
        public const float TAB_W = 340f;
        public const double DROP_S = 0.22;
        public const float DROP_FROM = -120f;
        public const double MUSIC_DUCK_DB = -6.0;

        /// <summary>The moment somebody is found: the plate is cream and teal again after FLASH_S, and the lobby is seen with it for FOUND_S at
        /// the most, then the match's page comes (Lobby.LoadMatch: the match loads meanwhile).</summary>
        public const double FLASH_S = 0.25, FOUND_S = 0.45;

        /// <summary>The line's size (Godot: 15), and the found word's.</summary>
        public const int LINE_SIZE = 17, FOUND_SIZE = 26;

        /// <summary>INK_DARK: the words on the yellow plate.</summary>
        public static readonly Color INK_DARK = UiKit.INK;

        /// <summary>The seconds searched (the caller sets it, e.g. NetMatch.elapsed, or counts frames into it).</summary>
        public double Elapsed;

        /// <summary>on_cancel: the X's action (null: a member's tab, no X).</summary>
        public Action OnCancel { get; private set; }

        public Label Line { get; }
        public Label Timer { get; }
        public Label Players { get; }
        public UiButton Cancel { get; }

        string status = "";         // the caller's own line ("" = SEARCHING FOR PLAYERS)
        bool shown;
        UiPanel flash;              // the cream plate over the teal one (null: never found anybody yet)
        double flashT = -1.0;       // its time (below 0: none runs)
        double dropT = -1.0;        // the drop's time (below 0: none running)
        long timerShown = -1;       // the whole seconds Timer shows
        int foundShown = -1, neededShown = -1;
        Cloud followed;             // the Cloud whose session_started plays match_found

        public SearchTab()
        {
            name = "SearchTab";
            UiLayout.SetVisible(this, false);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            // PRESET_CENTER_TOP, -TAB_W / 2 .. TAB_W / 2, offset_top 0, growing down (Lobby.PlaceTopTabs moves it beside the man's head)
            UiKit.Anchor(this, 0.5f, 0f, 0.5f, 0f, -TAB_W * 0.5f, 0f, TAB_W * 0.5f, 0f);
            style.bottom = StyleKeyword.Auto;
            style.marginBottom = StyleKeyword.Null;
            AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.76f), 14, 2, UiKit.ACCENT_EDGE, 10f, new[] { "bl", "br" }));
            var row = new UiBox(false) { name = "SearchRow", pickingMode = PickingMode.Ignore };
            row.Separation = 10;
            AddChild(row);
            var col = new UiBox(true) { name = "SearchColumn", pickingMode = PickingMode.Ignore };
            col.Separation = -4;
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(col);
            Line = CentredLabel("", LINE_SIZE, INK_DARK, "heavy", "SearchLine");
            col.AddChild(Line);
            Timer = CentredLabel("0:00", 38, INK_DARK, "heavy", "SearchTimer");
            col.AddChild(Timer);
            Players = CentredLabel("", 15, UiColor.WithAlpha(INK_DARK, 0.75f), "bold", "SearchPlayers");
            UiLayout.SetVisible(Players, false);
            col.AddChild(Players);
            Cancel = UiKit.CloseButton(UiKit.TOUCH_MIN);
            Cancel.name = "SearchCancel";
            // (the X in a darker square on the yellow plate)
            Cancel.AddThemeStyleboxOverride("normal", UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.92f), 4, 0, Color.clear, 0f));
            Cancel.AddThemeStyleboxOverride("hover", UiKit.Box(UiColor.WithAlpha(UiKit.CARD, 0.95f), 4, 0, Color.clear, 0f));
            UiLayout.SetSizeFlagsVertical(Cancel, UiLayout.SIZE_SHRINK_CENTER);
            Cancel.Pressed += () => OnCancel?.Invoke();     // (null from the frame somebody is found)
            row.AddChild(Cancel);
            RegisterCallback<DetachFromPanelEvent>(_ => Exit());
        }

        static Label CentredLabel(string text, int size, Color color, string kind, string nodeName)
        {
            var l = UiKit.Label(text, size, color, kind);
            l.name = nodeName;
            l.style.unityTextAlign = TextAnchor.UpperCenter;      // HORIZONTAL_ALIGNMENT_CENTER
            return l;
        }

        static IAudio Audio => Services.TryGet<IAudio>(out var a) ? a : null;

        /// <summary>is_shown.</summary>
        public bool IsShown => shown;

        /// <summary>Whether the drop from the top edge still runs.</summary>
        public bool Dropping => dropT >= 0.0;

        /// <summary>
        /// begin: "A search begins (or goes on): the tab drops in when it was hidden; `cancel` is the X's action (an
        /// invalid Callable hides the X: a group member's tab)." Shown: the time from 0:00, the caller's line cleared,
        /// the lobby music ducked MUSIC_DUCK_DB, the Cloud's session_started followed (match_found), and the slide down
        /// from DROP_FROM over DROP_S (cubic, easing out). Returns whether it was hidden.
        /// </summary>
        public bool Begin(Action cancel)
        {
            OnCancel = cancel;
            UiLayout.SetVisible(Cancel, cancel != null);
            if (shown)
                return false;
            shown = true;
            Elapsed = 0.0;
            status = "";
            UiLayout.SetVisible(this, true);
            Refresh();
            Audio?.DuckMusic(MUSIC_DUCK_DB);
            if (Services.TryGet<Cloud>(out var cloud) && cloud != null && cloud != followed)
            {
                Unfollow();
                followed = cloud;
                cloud.SessionStarted += OnFound;
            }
            dropT = 0.0;
            style.marginTop = DROP_FROM;
            return true;
        }

        /// <summary>end: "The search is over (matched, cancelled, stopped): the tab goes", the music back to its level.
        /// Returns whether it was shown.</summary>
        public bool End()
        {
            if (!shown)
                return false;
            shown = false;
            OnCancel = null;
            if (IsFound)
            {
                IsFound = false;
                Line.style.fontSize = LINE_SIZE;
                EndFlash();
            }
            dropT = -1.0;
            style.marginTop = 0f;
            UiLayout.SetVisible(this, false);
            Audio?.DuckMusic(0.0);
            return true;
        }

        /// <summary>Whether somebody is found and the tab says so (Found), until it goes.</summary>
        public bool IsFound { get; private set; }

        /// <summary>
        /// The search the player looks at has found somebody, `team` a DUO's or SQUAD's: from this frame the tab says so (OPPONENT FOUND, or
        /// MATCH FOUND), the time stands, the X is gone and does nothing any more, the plate is cream and turns teal again (not with the
        /// phone's animations off), and the phone buzzes if its lobby switch is on. Whoever shows the tab keeps it for FOUND_S at the most.
        /// False (and nothing happens) when the tab does not show.
        /// </summary>
        public bool Found(bool team)
        {
            if (!shown || IsFound)
                return false;
            IsFound = true;
            OnCancel = null;
            UiLayout.SetVisible(Cancel, false);
            UiLayout.SetVisible(Players, false);
            foundShown = neededShown = -1;          // (the next search's count is written again)
            Line.style.fontSize = FOUND_SIZE;
            Line.text = team ? LobbyRules.MATCH_FOUND : LobbyRules.OPPONENT_FOUND;
            PaidInvitePopup.Buzz();
            if (!CalmMotion.Calm)
                Flash();
            return true;
        }

        // the same plate in cream, over the teal one and under the words
        void Flash()
        {
            if (flash == null)
            {
                flash = new UiPanel { name = "SearchFlash", pickingMode = PickingMode.Ignore };
                flash.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.TEXT, 14, 0, Color.clear, 0f, new[] { "bl", "br" }));
                UiKit.FullRect(flash);
                Insert(0, flash);
            }
            UiLayout.SetVisible(flash, true);
            flash.style.opacity = 1f;
            flashT = 0.0;
        }

        void EndFlash()
        {
            flashT = -1.0;
            if (flash != null)
                UiLayout.SetVisible(flash, false);
        }

        /// <summary>_on_found: "The search handed over to its match (the session started while the tab is shown):
        /// match_found."</summary>
        void OnFound(bool host)
        {
            if (shown)
                Audio?.Play("match_found", -2.0);
        }

        /// <summary>_exit_tree: the music back to its level when the tab goes with the lobby while shown, and the
        /// Cloud no longer followed.</summary>
        public void Exit()
        {
            if (shown)
                Audio?.DuckMusic(0.0);
            Unfollow();
        }

        void Unfollow()
        {
            if (followed != null)
                followed.SessionStarted -= OnFound;
            followed = null;
        }

        /// <summary>set_status: "The caller's own small line ("" goes back to" SEARCHING FOR PLAYERS).</summary>
        public void SetStatus(string text) => status = text ?? "";

        /// <summary>set_players: "The DUO / SQUAD count (needed 0 hides it)."</summary>
        public void SetPlayers(int found, int needed)
        {
            if (found == foundShown && needed == neededShown)
                return;
            foundShown = found;
            neededShown = needed;
            string t = LobbyRules.PlayersText(found, needed);
            UiLayout.SetVisible(Players, t.Length != 0);
            if (!string.Equals(Players.text, t, StringComparison.Ordinal))
                Players.text = t;
        }

        /// <summary>refresh: "Redraws the texts (only what changed)": the caller's line or the tab's own, the time
        /// searched (its words made once a second).</summary>
        public void Refresh()
        {
            string l = status.Length != 0 ? status : LobbyRules.SEARCHING;
            if (!string.Equals(Line.text, l, StringComparison.Ordinal))
                Line.text = l;
            long s = (long)Math.Max(Elapsed, 0.0);
            if (s != timerShown)
            {
                timerShown = s;
                string tt = LobbyRules.TimerText(Elapsed);
                if (!string.Equals(Timer.text, tt, StringComparison.Ordinal))
                    Timer.text = tt;
            }
        }

        /// <summary>The drop's tween (create_tween: offset_top from DROP_FROM to 0 over DROP_S, TRANS_CUBIC EASE_OUT),
        /// stepped once a frame by the lobby after its own frame code, as Godot's tweens run; and the found plate's flash.</summary>
        public void Step(double delta)
        {
            if (flashT >= 0.0)
            {
                flashT += delta;
                if (flashT < FLASH_S)
                    flash.style.opacity = (float)(1.0 - flashT / FLASH_S);
                else
                    EndFlash();
            }
            if (dropT < 0.0)
                return;
            dropT += delta;
            style.marginTop = DropOffset(dropT);
            if (dropT >= DROP_S)
                dropT = -1.0;
        }

        /// <summary>The tab's offset_top `t` seconds into the drop: Tween TRANS_CUBIC EASE_OUT from DROP_FROM to 0
        /// (c * ((t / d - 1)^3 + 1) + b), 0 once it is over.</summary>
        public static float DropOffset(double t)
        {
            if (t >= DROP_S)
                return 0f;
            double k = Math.Max(t, 0.0) / DROP_S - 1.0;
            return (float)(-DROP_FROM * (k * k * k + 1.0) + DROP_FROM);
        }
    }
}
