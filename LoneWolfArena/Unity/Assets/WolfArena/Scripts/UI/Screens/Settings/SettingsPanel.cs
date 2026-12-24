using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/settings_panel.gd (pin 19eeff1), class SettingsPanel: "Settings: a full-screen modal in the reference's
    /// settings layout (our own words and pictures): a tab column on the left (IN-MATCH, DISPLAY, SOUND, then our
    /// ONLINE and ACCOUNT), the title SETTINGS and a close X (node "Close") top-right, and IN-MATCH's second row of
    /// sub-tabs (HUD, CONTROLS, SENSITIVITY, VIBRATION: node "SubTabs"). Pages are indices into TABS; MENU groups them
    /// into the column. Every change applies at once (Game.settings + Game.apply_settings(); graphics and visual
    /// effects also through Game.settings_changed, which the arena and the lobby follow); there is no save button:
    /// closing saves (Game.save_settings()) and emits `closed`." Questions (RESET, EXTREME, ...) open over the panel
    /// as node "Confirm" (buttons "ConfirmOk", "ConfirmCancel"); the documents and HOW TO PLAY as a page over it
    /// (node "Sheet", its header X "Close", "SheetOk"); back closes them first.
    /// The first of the three commits ported the panel itself (the column, the header, the sub-tab bar, RESET and its
    /// question, the hint, the questions, the pages over it, back, closing, the save a moment after each change and
    /// when the app goes to the background) with every page's constants, and the pages DISPLAY (graphics AUTO / LOW
    /// .. EXTREME with its picture tiles, frame rate, visual effects, the minimap) and VIBRATION; the second, a page a
    /// commit, the pages SENSITIVITY (the presets DEFAULT / HIGH and a 0-200 stepper a sensitivity), CONTROLS,
    /// INFORMATION (the preview pages: SettingsPanel.Preview.cs draws the picture and its text for the selected row),
    /// HUD and SOUND. HIT FEEDBACK (1.13) is not ported: the owner's decision of 4 Dec removes that page (the Godot
    /// lane's 1.14, settings v12: the hit look is fixed, a hit marker, the default colours, a red enemy outline), and
    /// INFORMATION gets its one row, Damage numbers (on / off). The third ports ONLINE (settings_online.gd:
    /// SettingsOnline) and ACCOUNT (settings_account.gd: SettingsAccount, with the cache row, CacheRow and
    /// cache_cleaner.gd's CacheCleaner, and DELETE MY DATA, stepped in Process while it runs). HOW TO PLAY's page is
    /// how_to_play.gd's (HowToPlay, ui lane STEP 3). In a match Godot asks with the HUD's band
    /// (HudQuestion): so does the port (AskQuestion: SettingsPanel.Band.cs). The smallui lane ports both: the band, and
    /// HOW TO PLAY's sheet, which OpenHelp fills with HowToPlay.Page(). The owner builds it
    /// (Ready), steps it once a frame (Process: the save timer) and hands it Android back (GoBack) and the app going
    /// to the background (AppPaused). AUTO graphics is the world lane's AutoGraphics service. The port's own addition:
    /// while a save of the Godot game could not be read (GameState.Unreadable: kept read-only, never written over), a
    /// line in the header, left of SETTINGS, says so with the files (PLAN 2.5b: "CarryOverNote").
    /// </summary>
    public sealed partial class SettingsPanel : VisualElement
    {
        // ---------------------------------------------------------------- the constants (every page's)

        /// <summary>"A change is written to settings.json this long after the last one (and when the app goes to the
        /// background, and when the panel closes): a setting survives the app being killed meanwhile."</summary>
        public const double SAVE_DELAY_S = 0.5;

        /// <summary>The graphics row's note for a level picked by hand: what that level really does. The pin's first three named
        /// a share of the screen ("70 % resolution"), which no level is any more (ArenaLookRules.Scale3D).</summary>
        public static readonly ReadOnlyCollection<string> GRAPHICS_NOTES = Array.AsReadOnly(new[]
        {
            "Low: the smallest 3D picture, no shadows or glow; runs best on older phones",
            "Medium: shadows and glow, a smaller 3D picture",
            "High: a sharp 3D picture and smooth edges",
            "Extreme: as High, sharper still, with lights on shots and blasts; for strong phones",
        });

        /// <summary>The pages. The pin's tenth, HIT FEEDBACK, is gone (the owner's decision of 4 Dec; settings_panel.gd
        /// 1.14 drops it too).</summary>
        public static readonly ReadOnlyCollection<string> TABS = Array.AsReadOnly(new[]
        {
            "DISPLAY", "SENSITIVITY", "CONTROLS", "SOUND", "ONLINE", "ACCOUNT", "HUD", "VIBRATION", "INFORMATION",
        });

        /// <summary>"The tab column top to bottom: [caption, its pages (indices into TABS; more than one: sub-tabs)].
        /// IN-MATCH's sub-tabs in the reference's order: HUD, CONTROLS, INFORMATION, SENSITIVITY, VIBRATION."</summary>
        public static readonly ReadOnlyCollection<(string caption, ReadOnlyCollection<int> pages)> MENU = Array.AsReadOnly(new[]
        {
            ("IN-MATCH", Array.AsReadOnly(new[] { 6, 2, 8, 1, 7 })),
            ("DISPLAY", Array.AsReadOnly(new[] { 0 })),
            ("SOUND", Array.AsReadOnly(new[] { 3 })),
            ("ONLINE", Array.AsReadOnly(new[] { 4 })),
            ("ACCOUNT", Array.AsReadOnly(new[] { 5 })),
        });

        /// <summary>"Column entries left out while a match runs (as the reference's in-match settings): ONLINE's
        /// switches act from the next match on, and ACCOUNT's DELETE MY DATA works only in the lobby."</summary>
        public static readonly ReadOnlyCollection<string> LOBBY_ONLY = Array.AsReadOnly(new[] { "ONLINE", "ACCOUNT" });

        /// <summary>"The settings each page shows, and its RESET puts back (HUD and ACCOUNT have none: no RESET)."
        /// INFORMATION's starts with damage_numbers (HITS, from the removed HIT FEEDBACK page). The rest of the v11 hit
        /// settings (hit_ring, outline_color, hit_marker, hit_marker_color, headshot_color, hit_sound,
        /// damage_color, damage_style, damage_direction: game.gd 1.14's REMOVED_V12) are on no page: a settings file
        /// that has them still loads, and GameState's settings v12 drops them there (GameState.REMOVED_V12). [sp-release]</summary>
        public static readonly ReadOnlyCollection<ReadOnlyCollection<string>> TAB_KEYS = Array.AsReadOnly(new[]
        {
            Array.AsReadOnly(new[] { "graphics_auto", "graphics", "fps", "visual_effects", "minimap_turns" }),
            Array.AsReadOnly(new[] { "sens_general", "sens_reddot", "sens_2x", "sens_sniper", "sens_freelook" }),
            Array.AsReadOnly(new[]
            {
                "aim_precision", "left_fire", "hold_fire_scope", "switch_button", "reload_button", "reload_on_crosshair",
                "freelook_button", "dynamic_joystick", "run_mode", "wall_quick",
            }),
            Array.AsReadOnly(new[] { "vol_sfx", "vol_music", "vol_voice", "push_to_talk" }),
            Array.AsReadOnly(new[] { "chat", "friend_chat", "show_career", "challenges_from", "friend_requests", "paid_invites", "vibration", "direct_connect" }),
            Array.AsReadOnly(new string[0]),
            Array.AsReadOnly(new string[0]),
            Array.AsReadOnly(new[] { "vibrate_footsteps", "vibrate_damage", "vibrate_shooting" }),
            Array.AsReadOnly(new[] { "damage_numbers", "dynamic_crosshair", "enemy_outline", "gunshot_alerts", "kill_badges" }),
        });

        /// <summary>"The pages with the preview picture on the left (SENSITIVITY, CONTROLS, INFORMATION)."</summary>
        public static readonly ReadOnlyCollection<int> PREVIEW_TABS = Array.AsReadOnly(new[] { 1, 2, 8 });

        /// <summary>"Settings the scene applies when they change (Game.settings_changed); the rest are read live." (The
        /// enemy outline is read live: CharacterModel.Line.cs.)</summary>
        public static readonly ReadOnlyCollection<string> SCENE_KEYS = Array.AsReadOnly(new[] { "visual_effects" });

        /// <summary>"Settings no tab shows: chosen elsewhere [...] or the game's own bookkeeping."</summary>
        public static readonly ReadOnlyCollection<string> NOT_SHOWN = Array.AsReadOnly(new[]
        {
            "settings_version", "mode", "difficulty", "practice", "duel", "last_pick", "graphics_auto_done", "team_size", "team_status",
            "team_fill", "mic_mode", "speaker_mode",
        });

        /// <summary>"INFORMATION's pictures (tests/shots_settings_pics.gd makes them; hud.png until then)." Damage numbers'
        /// is 1.14's (the owner's decision of 4 Dec): info_hit.png.</summary>
        public static readonly IReadOnlyDictionary<string, string> INFO_PIC = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "damage_numbers", "info_hit.png" },
            { "gunshot_alerts", "info_gunshot.png" },
        };

        public static readonly ReadOnlyCollection<string> GRAPHICS_CHOICES = Array.AsReadOnly(new[] { "AUTO", "LOW", "MEDIUM", "HIGH", "EXTREME" });

        /// <summary>"The minimap (setting minimap_turns: TURNS WITH VIEW true, NORTH UP false) and what each does."</summary>
        public static readonly ReadOnlyCollection<string> MINIMAP_NAMES = Array.AsReadOnly(new[] { "TURNS WITH VIEW", "NORTH UP" });
        public static readonly ReadOnlyCollection<string> MINIMAP_NOTES = Array.AsReadOnly(new[]
        {
            "The map turns as you look around: what is ahead of you is always up",
            "North stays up and your arrow turns on the map",
        });

        /// <summary>"The joystick (setting dynamic_joystick: DYNAMIC true, FIXED false) and what each does."</summary>
        public static readonly ReadOnlyCollection<string> JOYSTICK_NAMES = Array.AsReadOnly(new[] { "DYNAMIC", "FIXED" });
        public static readonly ReadOnlyCollection<string> JOYSTICK_NOTES = Array.AsReadOnly(new[]
        {
            "The stick starts where your thumb lands on the left and follows it",
            "The stick stays in its place",
        });

        /// <summary>"The VIBRATION rows (Game.VIBRATE_KEYS: the reference's): [title, setting, note]."</summary>
        public static readonly ReadOnlyCollection<(string title, string key, string note)> VIBRATION_ROWS = Array.AsReadOnly(new[]
        {
            ("Enemy footsteps", "vibrate_footsteps", "A light buzz with each step of an enemy running close by"),
            ("Taking damage", "vibrate_damage", "A buzz when you are hit"),
            ("Shooting", "vibrate_shooting", "A buzz with each shotgun or sniper shot, and on a kill"),
        });

        /// <summary>"The choices of the settings aim_precision and left_fire, by value, with aim precision's notes."</summary>
        public static readonly ReadOnlyCollection<string> PRECISION_NAMES = Array.AsReadOnly(new[] { "ASSISTED", "MANUAL IN SCOPE", "FULL MANUAL" });
        public static readonly ReadOnlyCollection<string> PRECISION_NOTES = Array.AsReadOnly(new[]
        {
            "The aim sticks to an enemy and holds the head or body you drag to",
            "No aim assist while aiming down a sight; assisted from the hip",
            "No aim assist: shots go exactly where you aim",
        });
        public static readonly ReadOnlyCollection<string> LEFT_FIRE_NAMES = Array.AsReadOnly(new[] { "OFF", "ALWAYS", "WHEN AIMING" });

        /// <summary>"What each left fire choice does (left to right as LEFT_FIRE_NAMES)."</summary>
        public static readonly ReadOnlyCollection<string> LEFT_FIRE_NOTES = Array.AsReadOnly(new[]
        {
            "No fire button on the left: fire with the right thumb",
            "A second fire button on the left, always on screen (it fires, it does not aim)",
            "The left fire button shows only while you aim down a sight",
        });

        /// <summary>"Sprint (setting run_mode, by value) and what each does." The notes are main's, past the pin (8b77165:
        /// with TAP or DRAG a swipe while sprinting turns only the camera; MIXED steers the run).</summary>
        public static readonly ReadOnlyCollection<string> RUN_MODE_NAMES = Array.AsReadOnly(new[] { "TAP", "DRAG", "MIXED" });
        public static readonly ReadOnlyCollection<string> RUN_MODE_NOTES = Array.AsReadOnly(new[]
        {
            "Tap the sprint button to run until you stop; sprinting or jumping, a drag turns only the camera",
            "Push the stick past its ring to sprint (no sprint button); sprinting or jumping, a drag turns only the camera",
            "The sprint button, or the stick pushed past its ring; sprinting too, a drag turns the run",
        });

        /// <summary>"The free look button (setting freelook_button: OFF, ON) and what each does." (OFF's note is main's,
        /// past the pin: 8b77165.)</summary>
        public static readonly ReadOnlyCollection<string> FREELOOK_NOTES = Array.AsReadOnly(new[]
        {
            "No eye button. Standing still, a drag turns the camera round you; running, a drag turns the run (see Run mode)",
            "Hold the eye button and drag to look round while you run; the run keeps its direction",
        });

        /// <summary>"The left fire choices left to right as values of the setting (0 always, 1 while aiming, 2 off:
        /// the values of version 5 keep their meaning)."</summary>
        public static readonly ReadOnlyCollection<long> LEFT_FIRE_VALUES = Array.AsReadOnly(new[] { 2L, 0L, 1L });

        /// <summary>"The Free Look row's note while the free look button is off (CONTROLS): the slider has no effect
        /// then."</summary>
        public const string FREELOOK_OFF_NOTE = "Only with the free look button: turn it on in CONTROLS";

        /// <summary>"The sensitivity rows top to bottom: [title, setting, note]."</summary>
        public static readonly ReadOnlyCollection<(string title, string key, string note)> SENS_ROWS = Array.AsReadOnly(new[]
        {
            ("General", "sens_general", "How fast the camera turns when you drag the right side"),
            ("Red Dot", "sens_reddot", "Turning while aiming down the red-dot sight"),
            ("2x Scope", "sens_2x", "Turning while aiming through a 2x scope"),
            ("Sniper Scope", "sens_sniper", "Turning while looking through the sniper scope"),
            ("Free Look", "sens_freelook", "Turning the camera with the eye button"),
        });

        /// <summary>"The rows show the stored numbers: the reference's scale, 0-200. DEFAULT is the defaults (the
        /// reference's); HIGH our quicker set, in the usual order (Red Dot >= General > 2x > Sniper)."</summary>
        public static readonly ReadOnlyCollection<string> PRESET_NAMES = Array.AsReadOnly(new[] { "DEFAULT", "HIGH" });
        public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, long>> SENS_PRESETS =
            new Dictionary<string, IReadOnlyDictionary<string, long>>(StringComparer.Ordinal)
            {
                { "DEFAULT", Sens(65, 85, 65, 75, 65) },
                { "HIGH", Sens(140, 150, 130, 110, 120) },
            };

        public const float MENU_W = 210f;
        public const string PIC_DIR = "res://assets/ui/settings/";

        /// <summary>"Where the HUD's widgets are in hud.png / hud_eye.png (fractions of the picture; r: radius in
        /// picture heights), as tests/shots_settings_pics.gd measured them. "center" is the crosshair."</summary>
        public static readonly IReadOnlyDictionary<string, (double x, double y, double r)> SPOTS =
            new Dictionary<string, (double x, double y, double r)>(StringComparer.Ordinal)
            {
                { "fire_r", (0.828, 0.687, 0.085) }, { "fire_l", (0.055, 0.64, 0.065) },
                { "scope", (0.955, 0.53, 0.061) }, { "freelook", (0.955, 0.4, 0.045) },
                { "reload", (0.875, 0.47, 0.043) }, { "swap", (0.81, 0.47, 0.043) },
                { "sprint", (0.17, 0.49, 0.057) }, { "joystick", (0.169, 0.75, 0.115) },
                { "center", (0.5, 0.5, 0.05) },
                { "wall", (0.738, 0.757, 0.053) }, { "minimap", (0.078, 0.137, 0.135) },
                { "top", (0.5, 0.2, 0.06) }, { "feed", (0.5, 0.77, 0.05) },
            };

        /// <summary>The page's colours: the kit's column (TAB_DARK) and rows (ROW), and only the settings': the
        /// unselected segment, the sub-tab bar and the open sub-tab's light grey.</summary>
        public static readonly Color COLUMN_BG = UiKit.TAB_DARK;
        public static readonly Color ROW_BG = UiKit.ROW;
        public static readonly Color SEG_OFF = new Color(0.051f, 0.043f, 0.055f, 0.95f);
        public static readonly Color SUBBAR_BG = new Color(0.192f, 0.184f, 0.196f, 0.9f);
        public static readonly Color SUBTAB_ON = new Color(0.906f, 0.906f, 0.906f);

        /// <summary>_ready's fade in: modulate:a from 0 to 1 over 0.18 s; open_sheet's over 0.15 s.</summary>
        public const float FADE_S = 0.18f;
        public const float SHEET_FADE_S = 0.15f;

        /// <summary>The pages' hints along the bottom: DISPLAY's, VIBRATION's, SENSITIVITY's, SOUND's.</summary>
        public const string DISPLAY_HINT = "In a match the 3D view draws a little smaller while frames run slow; the HUD stays sharp.";
        public const string VIBRATION_HINT = "Each switch buzzes once when you turn it on.";
        public const string SENSITIVITY_HINT = "0-200. Higher turns faster for the same swipe.";
        public const string SOUND_HINT = "0 mutes a channel. Changes are heard at once.";
        public const string HUD_IN_MATCH_HINT = "Leaving for the editor now would end this match: open it from the lobby.";

        /// <summary>voice_buttons.gd TONE_HOLD_MS: "MIC TEST's START held this long: the hidden test tone switch".</summary>
        public const int TONE_HOLD_MS = 3000;

        /// <summary>The MIC TEST meter's colour at no level (LevelMeter: green to yellow, ACCENT, at full level).</summary>
        public static readonly Color METER_LOW = new Color(0.36f, 0.85f, 0.42f);

        /// <summary>Visual effects' note (DISPLAY).</summary>
        public const string EFFECTS_NOTE = "All the sparks, and lights on shots and blasts from Extreme graphics; off helps weak phones";

        /// <summary>A switch turned on buzzes this long (Game.vibrate(40, kind): this is what it does).</summary>
        public const int BUZZ_MS = 40;

        /// <summary>The graphics picture tiles' and the minimap tiles' sizes (each tile 28 px taller for its caption).</summary>
        public static readonly Vector2 GRAPHICS_TILE = new Vector2(144f, 81f);
        public static readonly Vector2 MINIMAP_TILE = new Vector2(118f, 118f);

        static IReadOnlyDictionary<string, long> Sens(long general, long reddot, long x2, long sniper, long freelook) =>
            new Dictionary<string, long>(StringComparer.Ordinal)
            {
                { "sens_general", general }, { "sens_reddot", reddot }, { "sens_2x", x2 }, { "sens_sniper", sniper }, { "sens_freelook", freelook },
            };

        // ---------------------------------------------------------------- the panel

        UiBox body;
        UiScroll scroll;
        UiBox menu;
        readonly Dictionary<int, UiButton> menuButtons = new Dictionary<int, UiButton>();
        UiBox subbar;
        int current = 6;
        UiBox graphicsSeg;
        UiBox graphicsTiles;
        Label graphicsNote;
        Label minimapNote;
        Label cacheNote;                 // ACCOUNT's cache row's note (CacheRow)
        VisualElement askLayer;
        UiBox askCol;
        VisualElement sheet;
        Label hint;
        UiButton resetBtn;
        Canvas2D pane;                   // the preview pages' picture (_draw_preview in its Draw)
        Vector2 paneSize;                // its size as _layout sets it (Control.size: the picture's height follows it)
        UiRichText desc;
        VisualElement footer;
        Label carryOverNote;
        readonly Dictionary<string, UiBox> sensRows = new Dictionary<string, UiBox>(StringComparer.Ordinal);   // SENSITIVITY's steppers by setting
        UiBox presetSeg;                 // SENSITIVITY's DEFAULT / HIGH ("SensPreset")
        Canvas2D micLevel;               // SOUND's MIC TEST meter ("MicLevel") while the page shows it
        Canvas2D hudTile;                // the HUD page's picture of the player's layout ("HudTile")
        GDict hudSeen;                   // (_hud_seen) the layout it was drawn with (Game.hud_layout, is_same)
        string micNote = "";             // the meter's note under it (LevelMeter.note)
        Vector2 viewport;
        double saveLeft = -1.0;          // the SaveSoon timer: seconds left, < 0 stopped
        GameState followed;              // whose SettingsChanged the panel follows (null: none)
        bool closed;                     // queue_free()d: out of the tree for good

        static readonly PolyCanvas canvas = new PolyCanvas();     // the draw signals' scratch (one thread)

        /// <summary>"A task that must not be left halfway (DELETE MY DATA): back and the X do nothing meanwhile."</summary>
        public bool Busy { get; set; }

        /// <summary>"True when opened during a match (set by the pause menu)": the column leaves out LOBBY_ONLY.</summary>
        public bool InMatch { get; private set; }

        /// <summary>edit_hud: "Set by the in-match menu (PauseMenu): CUSTOM then opens the editor over the match" (set it
        /// before Ready, which builds the HUD page). In a match without it CUSTOM is a note: the lobby's editor would
        /// end the match.</summary>
        public Action EditHud { get; set; }

        /// <summary>signal closed: the panel closed (saved; it is out of the tree).</summary>
        public event Action Closed;

        static GameState Game => Services.Get<GameState>();
        static AutoGraphics Auto => Services.Get<AutoGraphics>();

        /// <summary>The page shown (an index into TABS).</summary>
        public int Current => current;

        /// <summary>The open question ("Confirm"), or null.</summary>
        public VisualElement Question => askLayer;

        /// <summary>The open page over the panel ("Sheet"), or null.</summary>
        public VisualElement Sheet => sheet;

        /// <summary>The page's rows ("the body": the scroll box's column).</summary>
        public UiBox Body => body;

        /// <summary>The scroll box of the page's rows.</summary>
        public UiScroll Scroll => scroll;

        /// <summary>The column's tabs by MENU index (LOBBY_ONLY's left out in a match).</summary>
        public IReadOnlyDictionary<int, UiButton> MenuButtons => menuButtons;

        /// <summary>IN-MATCH's sub-tab bar ("SubTabs").</summary>
        public UiBox SubTabs => subbar;

        /// <summary>The hint along the bottom.</summary>
        public Label Hint => hint;

        /// <summary>RESET ("Reset").</summary>
        public UiButton ResetButton => resetBtn;

        /// <summary>The preview pages' picture ("Preview") and its text ("PreviewText").</summary>
        public Canvas2D Pane => pane;
        public UiRichText PreviewText => desc;

        /// <summary>DISPLAY's graphics row ("GraphicsChoice"), its picture tiles ("GraphicsTiles") and its note.</summary>
        public UiBox GraphicsChoice => graphicsSeg;
        public UiBox GraphicsTiles => graphicsTiles;
        public Label GraphicsNote => graphicsNote;

        /// <summary>DISPLAY's minimap note.</summary>
        public Label MinimapNote => minimapNote;

        /// <summary>ACCOUNT's cache row's note (what CLEAR CACHE would free, then what it freed).</summary>
        public Label CacheNote => cacheNote;

        /// <summary>Seconds until the settings are written (the "SaveSoon" timer); negative while it is stopped.</summary>
        public double SaveLeft => saveLeft;

        /// <summary>The carry-over error in the header ("CarryOverNote"), or null: none.</summary>
        public Label CarryOverNote => carryOverNote;

        /// <summary>The carry-over error's words in the panel (PLAN 2.5b): CarryOver.NOTICE with the files GameState.Unreadable
        /// names ("&lt;file&gt;: &lt;why&gt;" lines), each once.</summary>
        public static string CarryOverText(IReadOnlyList<string> lines) =>
            CarryOver.NOTICE + " (" + string.Join(", ", CarryOverNotice.FileNames(lines)) + ")";

        /// <summary>
        /// _ready for a canvas of `viewport` (get_viewport_rect().size: UiRoot.CanvasSize) and whether a match runs:
        /// full screen, taking the touches, the shade and the page's backdrop, the column (its tabs, HOW TO PLAY, the
        /// player's name), the header (SETTINGS, the X), the sub-tab bar, the preview pane, the rows' scroll box, RESET
        /// and the hint; then the HUD page (IN-MATCH) as Godot opens it, and the panel fading in over 0.18 s.
        /// </summary>
        public void Ready(Vector2 viewport, bool inMatch = false)
        {
            this.viewport = viewport;
            InMatch = inMatch;
            name = "SettingsPanel";
            UiKit.FullRect(this);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            var shade = new UiColorRect { Color = new Color(0.02f, 0.015f, 0.025f, 0.82f) };
            UiKit.FullRect(shade);
            Add(shade);
            var bg = new VisualElement { name = "PageBg" };   // the full pages' backdrop (UI.draw_page_bg)
            UiLayout.SetMouseFilter(bg, UiLayout.MOUSE_FILTER_IGNORE);
            UiKit.FullRect(bg);
            bg.generateVisualContent += mgc =>
            {
                var s = bg.layout.size;
                if (!(s.x > 0f) || !(s.y > 0f)) return;
                UiKit.DrawPageBg(canvas, s);
                canvas.Paint(mgc);
            };
            Add(bg);
            // Left tab column.
            var col = new UiPanelBox();
            col.Panel = UiKit.Box(COLUMN_BG, 0, 0, Color.clear, 0f);
            UiKit.Anchor(col, 0f, 0f, 0f, 1f, 0f, 0f, MENU_W, 0f);     // PRESET_LEFT_WIDE, offset_right MENU_W
            UiLayout.SetMouseFilter(col, UiLayout.MOUSE_FILTER_IGNORE);
            Add(col);
            menu = new UiBox(true);
            menu.Separation = 6;
            At(menu, 8f, 68f);
            UiLayout.SetCustomMinimumSize(menu, new Vector2(MENU_W - 16f, 0f));
            Add(menu);
            for (int m = 0; m < MENU.Count; m++)
            {
                if (InMatch && LOBBY_ONLY.Contains(MENU[m].caption)) continue;
                var b = MenuButton(MENU[m].caption, m);
                menu.AddChild(b);
                menuButtons[m] = b;
            }
            // Under the tabs: HOW TO PLAY (the game's help, in the lobby and in a match), then the player.
            var help = UiKit.Button("HOW TO PLAY", 17, "ghost", new Vector2(MENU_W - 36f, UiKit.TOUCH_MIN));
            help.name = "HowToPlay";
            help.Icon = UiKit.IconTexture("v_info");
            help.ExpandIcon = true;
            help.AddThemeConstantOverride("icon_max_width", 22);
            UiKit.Anchor(help, 0f, 1f, 0f, 1f, 18f, -136f, MENU_W - 18f, -136f + UiKit.TOUCH_MIN);
            help.Pressed += OpenHelp;
            Add(help);
            var line = new UiColorRect { Color = new Color(1f, 1f, 1f, 0.12f) };
            UiKit.Anchor(line, 0f, 1f, 0f, 1f, 10f, -70f, MENU_W - 10f, -69f);
            UiLayout.SetMouseFilter(line, UiLayout.MOUSE_FILTER_IGNORE);
            Add(line);
            var who = UiKit.Label(GV.Str(Game.Profile.Get("name", "")), 18, UiKit.TEXT_DIM, "semi");
            who.name = "PlayerLine";
            UiKit.Ellipsis(who);
            UiKit.Anchor(who, 0f, 1f, 0f, 1f, 18f, -62f, MENU_W - 12f, -22f);
            who.style.unityTextAlign = TextAnchor.MiddleLeft;     // vertical_alignment CENTER
            Add(who);
            // Header: title + close.
            var title = UiKit.Label("SETTINGS", 26, UiKit.TEXT, "bold");
            UiKit.Anchor(title, 1f, 0f, 1f, 0f, -360f, 8f, -78f, 58f);
            title.style.unityTextAlign = TextAnchor.MiddleRight;
            Add(title);
            var close = UiKit.CloseButton(UiKit.TOUCH_MIN);
            close.name = "Close";
            UiKit.Anchor(close, 1f, 0f, 1f, 0f, -64f, 4f, -8f, 60f);
            close.Pressed += Close;
            Add(close);
            // The carry-over error (PLAN 2.5b, the port's own: Godot starts fresh over a save it cannot read): while a file
            // of the Godot game could not be read, it is kept read-only, so what the panel changes now is not written
            // over it (the settings file's case): a line in the header, left of SETTINGS, says so with the files.
            var unreadable = Game.Unreadable;
            if (unreadable.Count > 0)
            {
                carryOverNote = UiKit.Label(CarryOverText(unreadable), 16, UiKit.BAD, "semi");
                carryOverNote.name = "CarryOverNote";
                UiKit.Anchor(carryOverNote, 0f, 0f, 1f, 0f, MENU_W + 34f, 8f, -372f, 58f);
                carryOverNote.style.unityTextAlign = TextAnchor.MiddleLeft;
                carryOverNote.style.whiteSpace = WhiteSpace.Normal;
                carryOverNote.style.overflow = Overflow.Hidden;
                UiLayout.SetMouseFilter(carryOverNote, UiLayout.MOUSE_FILTER_IGNORE);
                Add(carryOverNote);
            }
            // IN-MATCH's sub-tabs.
            subbar = new UiBox(false) { name = "SubTabs" };
            subbar.Separation = 0;
            UiKit.Anchor(subbar, 0f, 0f, 1f, 0f, MENU_W + 34f, 66f, -40f, 66f + UiKit.TOUCH_MIN);
            subbar.generateVisualContent += mgc =>
            {
                var s = subbar.layout.size;
                if (!(s.x > 0f) || !(s.y > 0f)) return;
                canvas.DrawRect(new Rect(Vector2.zero, s), SUBBAR_BG);
                canvas.DrawRect(new Rect(0f, s.y - 1f, s.x, 1f), UiColor.WithAlpha(UiKit.ACCENT, 0.85f));
                canvas.Paint(mgc);
            };
            Add(subbar);
            // The preview pages' picture (_draw_preview) and its text. A Control placed by _layout (position and size):
            // not the canvas's own full-parent place.
            pane = new Canvas2D { name = "Preview" };
            pane.style.position = StyleKeyword.Null;
            pane.style.left = StyleKeyword.Null;
            pane.style.top = StyleKeyword.Null;
            pane.style.right = StyleKeyword.Null;
            pane.style.bottom = StyleKeyword.Null;
            UiLayout.SetMouseFilter(pane, UiLayout.MOUSE_FILTER_IGNORE);
            pane.Draw += DrawPreview;
            Add(pane);
            desc = new UiRichText { name = "PreviewText" };
            UiLayout.SetMouseFilter(desc, UiLayout.MOUSE_FILTER_IGNORE);
            desc.SetNormalFont("semi");
            desc.SetNormalFontSize(17);
            desc.SetDefaultColor(UiKit.TEXT);
            pane.Add(desc);
            // Content.
            scroll = new UiScroll();
            UiKit.Anchor(scroll, 0f, 0f, 1f, 1f);
            UiKit.StyleScroll(scroll);
            Add(scroll);
            body = new UiBox(true);
            UiLayout.SetSizeFlagsHorizontal(body, UiLayout.SIZE_EXPAND_FILL);
            body.Separation = 6;
            scroll.Add(body);
            // Bottom-left of the content: the square RESET, then a short hint.
            resetBtn = new UiButton { name = "Reset" };
            resetBtn.focusable = false;
            resetBtn.tooltip = "RESET";
            resetBtn.Icon = UiKit.IconTexture("v_reload");
            resetBtn.ExpandIcon = true;
            resetBtn.IconAlignment = UiButton.HorizontalAlignment.Center;
            resetBtn.AddThemeConstantOverride("icon_max_width", 30);
            var rs = UiKit.Chamfer(new Color(0.03f, 0.025f, 0.035f, 0.9f), 8, 1, new Color(1f, 1f, 1f, 0.25f), 10f, new[] { "br" });
            var rp = UiKit.Chamfer(UiColor.WithAlpha(UiKit.ACCENT, 0.35f), 8, 1, UiKit.ACCENT, 10f, new[] { "br" });
            resetBtn.AddThemeStyleboxOverride("normal", rs);
            resetBtn.AddThemeStyleboxOverride("hover", rs);
            resetBtn.AddThemeStyleboxOverride("pressed", rp);
            resetBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            UiKit.Anchor(resetBtn, 0f, 1f, 0f, 1f, MENU_W + 34f, -16f - UiKit.TOUCH_MIN, MENU_W + 34f + UiKit.TOUCH_MIN, -16f);
            resetBtn.Pressed += AskReset;
            Add(resetBtn);
            hint = UiKit.Label("", 15, UiKit.TEXT_DIM, "semi");
            UiKit.Anchor(hint, 0f, 1f, 1f, 1f, MENU_W + 34f + UiKit.TOUCH_MIN + 16f, -16f - UiKit.TOUCH_MIN, -40f, -16f);
            hint.style.unityTextAlign = TextAnchor.MiddleLeft;    // vertical_alignment CENTER
            hint.style.whiteSpace = WhiteSpace.Normal;            // autowrap_mode WORD_SMART
            Add(hint);
            // AUTO's pick can arrive while the panel is open (the measurement ends): DISPLAY shows it.
            Follow(true);
            RegisterCallback<AttachToPanelEvent>(_ => Follow(true));
            RegisterCallback<DetachFromPanelEvent>(_ => Follow(false));
            RegisterCallback<GeometryChangedEvent>(_ => Layout());    // resized.connect(_layout)
            ShowTab(6);
            UiKit.FadeIn(this, FADE_S);
        }

        /// <summary>Game.settings_changed.connect(_refresh_graphics) while the panel is in a tree (and until it closes).</summary>
        void Follow(bool on)
        {
            if (on && followed == null && !closed)
            {
                followed = Game;
                followed.SettingsChanged += RefreshGraphics;
            }
            else if (!on && followed != null)
            {
                followed.SettingsChanged -= RefreshGraphics;
                followed = null;
            }
        }

        /// <summary>A Control's position = (x, y) with no size of its own (Godot's offsets on both axes the same):
        /// the content's size, from that corner.</summary>
        static void At(VisualElement e, float x, float y)
        {
            e.style.position = Position.Absolute;
            e.style.left = x;
            e.style.top = y;
        }

        /// <summary>_process: one frame of `delta` seconds: SOUND's MIC TEST meter is drawn again (LevelMeter._process,
        /// the owner's frame here), "The HUD page's picture follows a layout saved while it shows (the editor over a
        /// match)": a GameState.HudLayout that is not the one it was drawn with (SaveHudLayout and DELETE MY DATA put a
        /// new one there: is_same) draws it again; and the SaveSoon timer (one shot, SAVE_DELAY_S: it fires once its time
        /// left drops below 0, as Godot's Timer, and writes the settings). (DELETE MY DATA's waits are the app's frame
        /// loop's: SettingsAccount.Step.) Allocates nothing.</summary>
        public void Process(double delta)
        {
            if (closed) return;
            if (micLevel != null)
                micLevel.QueueRedraw();
            if (hudTile != null && Services.TryGet(out GameState g) && !ReferenceEquals(hudSeen, g.HudLayout))
            {
                hudSeen = g.HudLayout;
                hudTile.QueueRedraw();
                HudTileRedraws++;
            }
            if (saveLeft < 0.0) return;
            saveLeft -= delta;
            if (saveLeft < 0.0)
            {
                saveLeft = -1.0;
                Game.PersistSettings();
            }
        }

        /// <summary>"A tab of the column: the kit's side tab (UI.side_tab, as FRIENDS' and PROFILE's tabs: a dark box
        /// with a light lower edge; the open one yellow with hazard stripes, a cut line and a notch)."</summary>
        UiButton MenuButton(string text, int m)
        {
            var b = UiKit.SideTab(text, false, 22, new Vector2(MENU_W - 16f, 58f));
            b.name = "Menu_" + text;
            b.Pressed += () =>
            {
                var pages = MENU[m].pages;
                ShowTab(pages.Contains(current) ? current : pages[0]);
            };
            return b;
        }

        /// <summary>"A sub-tab (IN-MATCH's second row): light grey when selected, with hazard stripes along its right
        /// and bottom edges and a cut top-left corner (the reference's), else plain text on the bar."</summary>
        UiButton SubButton(int page)
        {
            var b = new UiButton { name = "Sub_" + TABS[page] };
            b.ToggleMode = true;
            b.ButtonPressed = page == current;
            b.focusable = false;
            b.text = TABS[page];
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            // (Godot shares the row equally; from a basis of 0 the open tab would have its style's margins more than the others)
            b.style.flexBasis = Length.Percent(100f / MENU[MenuOf(page)].pages.Count);
            b.CustomMinimumSize = new Vector2(0f, UiKit.TOUCH_MIN);
            b.AddThemeFontOverride("bold");
            b.AddThemeFontSizeOverride(19);
            var off = new StyleBoxEmpty();
            var on = UiKit.Chamfer(SUBTAB_ON, 10, 0, Color.clear, 8f, new[] { "tl" });
            on.ContentMarginBottom = 12f;
            b.AddThemeStyleboxOverride("normal", off);
            b.AddThemeStyleboxOverride("hover", off);
            b.AddThemeStyleboxOverride("pressed", on);
            b.AddThemeStyleboxOverride("hover_pressed", on);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.AddThemeColorOverride("font_color", UiKit.TEXT);
            b.AddThemeColorOverride("font_hover_color", UiKit.ACCENT);
            b.AddThemeColorOverride("font_pressed_color", UiKit.INK);
            b.AddThemeColorOverride("font_hover_pressed_color", UiKit.INK);
            b.Draw += mgc =>
            {
                if (!b.ButtonPressed) return;
                var s = b.Size;
                var stripes = new Color(0.08f, 0.07f, 0.06f);
                UiKit.DrawHazard(canvas, new Rect(0f, s.y - 6f, s.x, 6f), 5f, stripes, UiKit.ACCENT);
                UiKit.DrawHazard(canvas, new Rect(s.x - 6f, 0f, 6f, s.y - 6f), 5f, stripes, UiKit.ACCENT);
                canvas.Paint(mgc);
            };
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                ShowTab(page);
            };
            return b;
        }

        /// <summary>"A setting changed on the panel: it applies at once (the scene reads most of them live; it
        /// re-applies SCENE_KEYS on settings_changed)." A switch of VIBRATE_KEYS turned on buzzes once (what it does);
        /// the settings are written a moment later (SaveSoon).</summary>
        public void Apply(string key, object value)
        {
            var game = Game;
            game.Settings[key] = value;
            game.ApplySettings();
            if (SCENE_KEYS.Contains(key))
                game.EmitSettingsChanged();
            string kind = KindOf(key);
            if (kind != null && GV.Truthy(value))
                Vibrate(BUZZ_MS, kind);    // a short buzz: this is what it does
            if (prows.ContainsKey(sel))
                RefreshPreview();               // the picture and its text follow the selected row's value
            SaveSoon();
        }

        /// <summary>Game.VIBRATE_KEYS.find_key(key): the buzz kind whose switch `key` is (null: none).</summary>
        static string KindOf(string key)
        {
            foreach (var pair in GameState.VIBRATE_KEYS)
                if (string.Equals(pair.Value, key, StringComparison.Ordinal)) return pair.Key;
            return null;
        }

        /// <summary>game.gd vibrate(ms, kind): a buzz of `kind` when its switch is on, on a phone.</summary>
        static void Vibrate(int ms, string kind)
        {
            if (!Game.VibrationOn(kind)) return;
            if (Services.TryGet<IPlatform>(out var platform) && platform.HasFeature("mobile"))
                platform.Vibrate(ms);
        }

        /// <summary>"Writes the settings SAVE_DELAY_S after the last change (one write for a slider dragged along)."
        /// Nothing once the panel closed (it saved then).</summary>
        public void SaveSoon()
        {
            if (!closed)
                saveLeft = SAVE_DELAY_S;
        }

        /// <summary>"The MENU entry that holds page `page`."</summary>
        public static int MenuOf(int page)
        {
            for (int m = 0; m < MENU.Count; m++)
                if (MENU[m].pages.Contains(page)) return m;
            return 0;
        }

        /// <summary>_show_tab: page `i` (an index into TABS, clamped): its column tab open, IN-MATCH's sub-tabs when it
        /// has them, its rows built afresh (scrolled to the top), its hint, RESET where the page has settings (TAB_KEYS),
        /// the preview pane on the preview pages; a finger drag on the rows scrolls them (a tap still presses).</summary>
        public void ShowTab(int i)
        {
            FrameMarks.Set(FrameMarks.Page);
            current = Mathf.Clamp(i, 0, TABS.Count - 1);
            int m = MenuOf(current);
            foreach (var pair in menuButtons)
                UiKit.StyleSideTab(pair.Value, pair.Key == m);
            subbar.Clear();
            var pages = MENU[m].pages;
            UiLayout.SetVisible(subbar, pages.Count > 1);
            if (pages.Count > 1)
                foreach (int p in pages)
                    subbar.AddChild(SubButton(p));
            EndMicTest();                       // (the page's meter leaves: LevelMeter._exit_tree)
            body.Clear();
            sensRows.Clear();
            prows.Clear();
            prowOrder.Clear();
            hudTile = null;
            sel = "";
            presetSeg = null;
            graphicsSeg = null;
            graphicsTiles = null;
            graphicsNote = null;
            minimapNote = null;
            cacheNote = null;
            footer?.RemoveFromHierarchy();
            footer = null;
            hint.text = "";
            UiLayout.SetVisible(hint, true);
            UiLayout.SetVisible(resetBtn, TAB_KEYS[current].Count > 0);
            UiLayout.SetVisible(pane, PREVIEW_TABS.Contains(current));
            Layout();
            scroll.ScrollVertical = 0f;
            switch (current)
            {
                case 0: BuildDisplay(); break;
                case 1: BuildSensitivity(); break;
                case 2: BuildControls(); break;
                case 3: BuildSound(); break;
                case 4: SettingsOnline.Build(this); break;
                case 5: SettingsAccount.Build(this); break;
                case 6: BuildHud(); break;
                case 7: BuildVibration(); break;
                case 8: BuildInformation(); break;
            }
            if (prowOrder.Count > 0)
                Select(prowOrder[0]);
            // A finger drag that starts on a row scrolls the tab (a tap still presses); a slider keeps its own drag,
            // so moving one never scrolls the list.
            UiKit.DragScroll(scroll, body);
            StopOnSliders(body);
        }

        static void StopOnSliders(VisualElement parent)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent[i];
                if (c is UiSlider) UiLayout.SetMouseFilter(c, UiLayout.MOUSE_FILTER_STOP);
                StopOnSliders(c);
            }
        }

        /// <summary>_layout: "Places the content, the preview pane and its text for this page and screen": the rows
        /// right of the column, under the header (and the sub-tab bar), over RESET; on a preview page the picture
        /// first (0.38 of the room, 330 to 520 px wide).</summary>
        void Layout()
        {
            if (scroll == null) return;
            var vs = layout.width > 0f ? layout.size : viewport;
            float left = MENU_W + 34f;
            float top = UiLayout.IsVisible(subbar) ? 132f : 76f;
            float bottom = 16f + UiKit.TOUCH_MIN + 12f;
            float x = left;
            if (UiLayout.IsVisible(pane))
            {
                float w = Mathf.Clamp((vs.x - left - 40f) * 0.38f, 330f, 520f);
                float h = Mathf.Min(vs.y - top - bottom, w * 0.8f + 90f);
                Place(pane, left, top, w, h);
                paneSize = new Vector2(w, h);
                float picH = PicH(paneSize);
                Place(desc, 12f, picH + 8f, w - 24f, h - picH - 12f);
                pane.QueueRedraw();
                x = left + w + 8f;
            }
            UiKit.Anchor(scroll, 0f, 0f, 1f, 1f, x, top, -40f, -bottom);
        }

        /// <summary>A Control's position and size set by code (no anchors).</summary>
        static void Place(VisualElement e, float x, float y, float w, float h)
        {
            e.style.position = Position.Absolute;
            e.style.left = x;
            e.style.top = y;
            e.style.width = w;
            e.style.height = h;
        }

        // ---------------------------------------------------------------- rows and pictures

        /// <summary>"A setting row on its own dark plate (the reference's): the title, an optional dim help line under
        /// it, the control at the right end." With a note the title's column takes the row's free width (the note
        /// wraps in it) and the control keeps its own width at the right end (a slider shares the room).</summary>
        internal UiPanel Plate(string title, VisualElement control, string note = "")
        {
            var row = UiKit.PlateRow(title, control, note);
            row.AddThemeStyleboxOverride("panel", RowStyle(false));
            DarkSegments(control);
            if (note != "")
            {
                var v = row[0][0];
                UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
                v.style.flexBasis = 0f;                               // from its minimum size, as Godot's box
                v[v.childCount - 1].style.width = StyleKeyword.Null;  // the note fills the column
                if (!UiLayout.HasMeta(control, "slider"))
                    UiLayout.SetSizeFlagsHorizontal(control, UiLayout.SIZE_SHRINK_END);
                else
                    control.style.flexBasis = 0f;                     // (it and the title's column: half of the row each)
            }
            return row;
        }

        /// <summary>_row_style: the row's plate (outlined in yellow when selected: the preview pages).</summary>
        public static StyleBoxFlat RowStyle(bool selected)
        {
            var st = UiKit.Chamfer(ROW_BG, 6, selected ? 2 : 0, selected ? UiKit.ACCENT : Color.clear, 14f, new[] { "br" });
            st.ContentMarginTop = 6f;
            st.ContentMarginBottom = 6f;
            return st;
        }

        /// <summary>"The reference's segments: the chosen one light grey, the others near-black" (SEG_OFF, a lighter
        /// border), at the row's right end.</summary>
        static void DarkSegments(VisualElement c)
        {
            if (!(c is UiBox h) || h.Vertical) return;
            bool seg = false;
            for (int i = 0; i < h.childCount; i++)
            {
                if (!(h[i] is UiButton b) || !b.ToggleMode || b.ButtonGroup == null) continue;
                if (!(b.GetThemeStylebox("normal") is StyleBoxFlat st)) continue;
                var dark = (StyleBoxFlat)st.Duplicate();
                dark.BgColor = SEG_OFF;
                dark.BorderColor = new Color(1f, 1f, 1f, 0.35f);
                b.AddThemeStyleboxOverride("normal", dark);
                seg = true;
            }
            if (seg)
                h.Alignment = UiBox.AlignmentMode.End;    // at the row's right end
        }

        /// <summary>"An indented sub-row (the reference's: a grey bar on its left)."</summary>
        static UiBox Indent(VisualElement c)
        {
            var h = new UiBox(false);
            h.Separation = 10;
            var bar = new UiColorRect { Color = new Color(1f, 1f, 1f, 0.18f) };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(4f, 0f));
            UiLayout.SetMouseFilter(bar, UiLayout.MOUSE_FILTER_IGNORE);
            h.AddChild(bar);
            UiLayout.SetSizeFlagsHorizontal(c, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(c);
            return h;
        }

        /// <summary>_tiles: a row of picture tiles (one picked: a ButtonGroup), each `tile` big with its caption under
        /// it (28 px): the picture (a dark plate when missing), framed in yellow when picked, the caption in semi 16
        /// (smaller, down to 11, until it fits the tile), yellow when picked. A tap plays "ui_select" and calls
        /// `onChange` with the tile's index.</summary>
        static UiBox Tiles(IReadOnlyList<string> names, IReadOnlyList<string> pics, int selected, Action<int> onChange, Vector2 tile)
        {
            var h = new UiBox(false);
            h.Separation = 16;
            var group = new UiButtonGroup { AllowUnpress = false };
            for (int i = 0; i < names.Count; i++)
            {
                var b = new UiButton();
                b.ToggleMode = true;
                b.ButtonGroup = group;
                b.ButtonPressed = i == selected;
                b.focusable = false;
                b.CustomMinimumSize = tile + new Vector2(0f, 28f);
                b.tooltip = names[i];
                foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                    b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
                var tex = UiKit.Texture(PIC_DIR + pics[i]);
                string caption = names[i];
                b.Draw += mgc => DrawTile(mgc, b, tex, tile, caption);
                int idx = i;
                b.Pressed += () =>
                {
                    UiKit.Play("ui_select", -6.0);
                    onChange(idx);
                };
                h.AddChild(b);
            }
            return h;
        }

        /// <summary>The tile's font size: 16, smaller (not below 11) while the caption is wider than the tile.</summary>
        public static int TileCaptionSize(string caption, float width)
        {
            int fs = 16;
            while (fs > 11 && UiKit.StringWidth("semi", caption, fs) > width)
                fs--;
            return fs;
        }

        static void DrawTile(MeshGenerationContext mgc, UiButton b, Texture2D tex, Vector2 tile, string caption)
        {
            var size = b.Size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            var r = new Rect(new Vector2(2f, 2f), tile - new Vector2(4f, 4f));
            if (tex != null) canvas.DrawTextureRectRegion(tex, r, new Rect(0f, 0f, 1f, 1f), Color.white);
            else canvas.DrawRect(r, new Color(0.14f, 0.12f, 0.15f));
            if (b.ButtonPressed) canvas.DrawRect(new Rect(Vector2.one, tile - new Vector2(2f, 2f)), UiKit.ACCENT, false, 3f);
            else canvas.DrawRect(new Rect(Vector2.one, tile - new Vector2(2f, 2f)), new Color(1f, 1f, 1f, 0.22f), false, 1f);
            canvas.Paint(mgc);
            // draw_string(font, (0, tile.y + 21), caption, CENTER, size.x, fs): the baseline there, centred (floored)
            int fs = TileCaptionSize(caption, size.x);
            var font = UiKit.Fonts.FontAsset("semi");
            if (font == null) return;
            float w = UiKit.StringWidth("semi", caption, fs);
            float x = w <= size.x ? Mathf.Floor((size.x - w) / 2f) : 0f;
            float ppp = b.scaledPixelsPerPoint > 0f ? b.scaledPixelsPerPoint : 1f;
            var top = new Vector2(x, tile.y + 21f - UiKit.Ascent("semi", fs));
            Canvas2D.DrawText(mgc, Canvas2D.Escape(caption), top, Mathf.Round(fs * ppp), b.ButtonPressed ? UiKit.ACCENT : UiKit.TEXT, font);
        }

        // ---------------------------------------------------------------- DISPLAY

        void BuildDisplay()
        {
            var s = Game.Settings;
            body.AddChild(UiKit.Section("GRAPHICS"));
            if (SpeedTest != null && !InMatch)
                body.AddChild(SpeedTestRow());
            int sel = GV.Truthy(s.Get("graphics_auto")) ? 0 : (int)GV.Int(s.Get("graphics")) + 1;
            graphicsSeg = UiKit.Segmented(GRAPHICS_CHOICES, sel, OnGraphics, 17, 96f);
            graphicsSeg.name = "GraphicsChoice";
            for (int i = 1; i < graphicsSeg.childCount; i++)
            {
                var b = (UiButton)graphicsSeg[i];
                int level = i - 1;
                b.Draw += mgc =>
                {
                    // AUTO's pick: a short accent bar under its caption
                    var g = Game.Settings;
                    if (!GV.Truthy(g.Get("graphics_auto")) || GV.Int(g.Get("graphics")) != level) return;
                    var sz = b.Size;
                    canvas.DrawRect(new Rect(sz.x * 0.3f, sz.y - 8f, sz.x * 0.4f, 3f), UiKit.ACCENT);
                    canvas.Paint(mgc);
                };
            }
            var row = Plate("Graphics", graphicsSeg, "-");
            graphicsNote = NoteOf(row);
            body.AddChild(row);
            // Our arena at each level, as picture tiles (a tap picks that level, as the segment does).
            var pics = new List<string>();
            for (int i = 0; i < GameState.GRAPHICS_NAMES.Count; i++)
                pics.Add("gfx_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png");
            graphicsTiles = Tiles(GameState.GRAPHICS_NAMES, pics, (int)GV.Int(s.Get("graphics")), v => OnGraphics(v + 1), GRAPHICS_TILE);
            graphicsTiles.name = "GraphicsTiles";
            body.AddChild(Indent(Plate("Preview", graphicsTiles, "How the arena looks at each level")));
            RefreshGraphics();
            var fpsOpts = FpsChoices();
            var labels = new List<string>();
            int fpsSel = 0;
            for (int k = 0; k < fpsOpts.Count; k++)
            {
                labels.Add(fpsOpts[k].ToString(System.Globalization.CultureInfo.InvariantCulture) + " FPS");
                if (fpsOpts[k] <= GV.Int(s.Get("fps")))
                    fpsSel = k;       // a saved rate this screen can't show: the fastest it can
            }
            var fpsSeg = UiKit.Segmented(labels, fpsSel, v => SetFps(fpsOpts[v]), 17, 104f);
            fpsSeg.name = "FpsChoice";
            body.AddChild(Plate("Frame rate", fpsSeg, FpsNote(fpsOpts)));
            body.AddChild(Plate("Visual effects", Toggle("visual_effects"), EFFECTS_NOTE));
            body.AddChild(UiKit.Spacer(4f));
            body.AddChild(UiKit.Section("MINIMAP"));
            bool turns = GV.Truthy(s.Get("minimap_turns"));
            var mm = Tiles(MINIMAP_NAMES, new[] { "map_turn.png", "map_north.png" }, turns ? 0 : 1, SetMinimap, MINIMAP_TILE);
            mm.name = "Toggle_minimap_turns";
            var mmRow = Plate("Minimap", mm, MINIMAP_NOTES[turns ? 0 : 1]);
            minimapNote = NoteOf(mmRow);
            body.AddChild(mmRow);
            hint.text = DISPLAY_HINT;
        }

        /// <summary>A test build's speed test (App/SpeedTest sets it; null in a release build: no row): it starts it and returns
        /// "", or why it cannot now. (No Godot source.)</summary>
        public static Func<string> SpeedTest;

        UiPanel SpeedTestRow()
        {
            var b = UiKit.Button("SPEED TEST (1 MINUTE)", 18, "light", new Vector2(270f, 52f));
            b.name = "SpeedTest";
            var row = Plate("Speed test", b, "Finds what is slow on this phone");
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_SHRINK_END);
            var note = NoteOf(row);
            b.Pressed += () =>
            {
                Game.PersistSettings();         // (a change of a moment ago: the page goes with its scene)
                string why = SpeedTest?.Invoke();
                note.text = string.IsNullOrEmpty(why) ? "The hall opens now ..." : why;
            };
            return row;
        }

        /// <summary>Game.fps_choices(): the frame rates this screen offers (GameState.FpsOptionsFor its refresh rate;
        /// 30 and 60 where it is not known).</summary>
        public static List<long> FpsChoices()
        {
            double hz = Services.TryGet<IPlatform>(out var platform) ? platform.ScreenRefreshRate : -1.0;
            return GameState.FpsOptionsFor(hz);
        }

        /// <summary>"The frame-rate row's note: which rates this screen can't show, if any."</summary>
        public static string FpsNote(IReadOnlyList<long> shown)
        {
            var missing = new List<string>();
            foreach (long f in GameState.FPS_OPTIONS)
            {
                bool has = false;
                foreach (long s in shown) has |= s == f;
                if (!has) missing.Add(f.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (missing.Count == 0)
                return "Higher is smoother, lower saves battery";
            return string.Join(" and ", missing) + " FPS " + (missing.Count == 1 ? "needs" : "need") + " a faster screen";
        }

        /// <summary>"A graphics choice: 0 AUTO, then LOW .. EXTREME. EXTREME asks first (it can heat the phone); until
        /// the answer the row keeps showing the current choice."</summary>
        public void OnGraphics(int i)
        {
            var s = Game.Settings;
            if (i == GRAPHICS_CHOICES.Count - 1 && !(GV.Int(s.Get("graphics")) == i - 1 && !GV.Truthy(s.Get("graphics_auto"))))
            {
                RefreshGraphics();
                AskQuestion("EXTREME GRAPHICS", "Extreme can make the phone hot and empty the battery faster, and frames may drop. Use it anyway?",
                    "USE EXTREME", () => SetGraphics(i));
                return;
            }
            SetGraphics(i);
        }

        void SetGraphics(int i)
        {
            var game = Game;
            if (i == 0)
            {
                Auto.StartAutoGraphics();
            }
            else
            {
                Auto.StopAutoGraphics();
                game.Settings["graphics"] = (long)(i - 1);
            }
            game.ApplySettings();
            game.EmitSettingsChanged();     // the arena / lobby re-apply graphics at once
            RefreshGraphics();
            SaveSoon();
        }

        void SetFps(long f)
        {
            var game = Game;
            if (f == GV.Int(game.Settings.Get("fps"))) return;
            game.Settings["fps"] = f;
            game.ApplySettings();
            if (GV.Truthy(game.Settings.Get("graphics_auto")))
            {
                Auto.StartAutoGraphics();   // AUTO picks again for the new frame rate
                game.EmitSettingsChanged();
            }
            SaveSoon();
        }

        /// <summary>"The graphics row as the settings are now: AUTO or the level selected, AUTO's pick marked (accent
        /// caption and bar) and named in the note; the picture of the level in use framed." Unity's own: the note of a level
        /// picked by hand says when it is more than this phone can hold, and when a match went down from it (AutoGraphics).</summary>
        void RefreshGraphics()
        {
            if (graphicsSeg == null) return;
            var s = Game.Settings;
            bool auto = GV.Truthy(s.Get("graphics_auto"));
            int level = Mathf.Clamp((int)GV.Int(s.Get("graphics")), 0, GameState.GRAPHICS_NAMES.Count - 1);
            for (int i = 0; i < graphicsSeg.childCount; i++)
            {
                var b = (UiButton)graphicsSeg[i];
                b.ButtonPressed = i == (auto ? 0 : level + 1);    // set_pressed_no_signal
                var col = auto && i == level + 1 ? UiKit.ACCENT : UiKit.TEXT;
                b.AddThemeColorOverride("font_color", col);
                b.AddThemeColorOverride("font_hover_color", col);
                b.MarkDirtyRepaint();
            }
            if (graphicsTiles != null)
            {
                for (int i = 0; i < graphicsTiles.childCount; i++)
                {
                    var t = (UiButton)graphicsTiles[i];
                    t.ButtonPressed = i == level;
                    t.MarkDirtyRepaint();
                }
            }
            if (graphicsNote != null)
            {
                string picked = GameState.GRAPHICS_NAMES[level];
                if (auto && Auto.AutoGraphicsPending)
                    graphicsNote.text = "AUTO: " + picked + " for now, checking this phone";
                else if (auto)
                    graphicsNote.text = "AUTO picked " + picked + " for this phone";
                else if (Game.GraphicsPick > level)
                    graphicsNote.text = GameState.GRAPHICS_NAMES[(int)Game.GraphicsPick] + " WAS TOO SLOW ON THIS PHONE."
                        + (Game.GraphicsPickFailed < SlowPictures.TRIES ? " TRIED AGAIN AT THE NEXT START." : "");
                else if (ThisPhone.Draws(level) < level)
                    graphicsNote.text = "THIS PHONE DRAWS " + picked + " AS " + GameState.GRAPHICS_NAMES[ThisPhone.Draws(level)] + ".";
                else if (level > ThisPhone.Most())
                    graphicsNote.text = "TOO HEAVY FOR THIS PHONE. AUTO WOULD TAKE "
                        + GameState.GRAPHICS_NAMES[PerfGovernor.ThisDeviceLevel()] + ".";
                else
                    graphicsNote.text = GRAPHICS_NOTES[level];
            }
        }

        /// <summary>"The minimap choice: 0 TURNS WITH VIEW, 1 NORTH UP (read live by the HUD's minimap)."</summary>
        void SetMinimap(int v)
        {
            Apply("minimap_turns", v == 0);
            if (minimapNote != null)
                minimapNote.text = MINIMAP_NOTES[v];
        }

        /// <summary>"The dim note under a UI.plate_row's title."</summary>
        static Label NoteOf(VisualElement row)
        {
            var v = row[0][0];
            return v[v.childCount - 1] as Label;
        }

        // ---------------------------------------------------------------- ACCOUNT (SettingsAccount builds the page)

        /// <summary>cache_row: "The cache row (ACCOUNT, TOOLS): what CLEAR CACHE would free now, the button (node
        /// ClearCache)." CacheCleaner works on the game's IFileStore (none: nothing to clear).</summary>
        internal UiPanel CacheRow()
        {
            var clearBtn = UiKit.Button("CLEAR", 18, "light", new Vector2(170f, 52f));
            clearBtn.name = "ClearCache";
            clearBtn.Pressed += AskClearCache;
            var row = Plate("Cache", clearBtn, GStr.Format("Shader cache, old logs, leftover temporary files: %s",
                CacheCleaner.SizeText(CacheCleaner.Scan(Files()).bytes)));
            UiLayout.SetSizeFlagsHorizontal(clearBtn, UiLayout.SIZE_SHRINK_END);    // at the row's end (the note takes the rest)
            cacheNote = NoteOf(row);
            return row;
        }

        /// <summary>_ask_clear_cache: "CLEAR CACHE asks first (what goes, what stays), then says how much it freed."</summary>
        void AskClearCache()
        {
            long bytes = CacheCleaner.Scan(Files()).bytes;
            if (bytes == 0)
            {
                cacheNote.text = "Nothing to clear";
                return;
            }
            AskQuestion("CLEAR CACHE", GStr.Format("Delete %s: the shader cache (rebuilt as you play, the next match may stutter for a moment), "
                + "old logs and leftover temporary files? Your profile, settings, player ID and HUD layout stay.", CacheCleaner.SizeText(bytes)),
                "CLEAR", () =>
                {
                    string freed = CacheCleaner.SizeText(CacheCleaner.Clear(Files()));
                    if (cacheNote != null)
                        cacheNote.text = GStr.Format("Freed %s", freed);
                });
        }

        /// <summary>The game's files (user://), or null: none in this run.</summary>
        static IFileStore Files() => Services.TryGet(out IFileStore files) ? files : null;

        // ---------------------------------------------------------------- SENSITIVITY

        /// <summary>_build_sensitivity: the section SENSITIVITY with the presets DEFAULT / HIGH beside it ("SensPreset":
        /// the one the rows match pressed, none after a row moved off it), then a stepper row for each of SENS_ROWS
        /// (0-200, "Sens_&lt;key&gt;"); 2x Scope's note names the guns with that sight.</summary>
        void BuildSensitivity()
        {
            var head = new UiBox(false);
            head.Separation = 12;
            var sec = UiKit.Section("SENSITIVITY");
            UiLayout.SetSizeFlagsHorizontal(sec, UiLayout.SIZE_EXPAND_FILL);
            head.AddChild(sec);
            presetSeg = UiKit.Segmented(PRESET_NAMES, PresetIndex(), ApplyPreset, 16, 104f);
            presetSeg.name = "SensPreset";
            DarkSegments(presetSeg);
            head.AddChild(presetSeg);
            body.AddChild(head);
            foreach (var r in SENS_ROWS)
            {
                string note = r.note;
                if (r.key == "sens_2x")
                    note += " (" + string.Join(", ", GunsWithSight("2x")) + ")";
                SensRow(r.title, r.key, note);
            }
            hint.text = SENSITIVITY_HINT;
        }

        /// <summary>
        /// The pickable guns (Weapons.PICKABLE: SaveTables.PICKABLE) by id: Weapons.DEFS[id].name and the sight
        /// Player.sight_of gives that gun, as Godot read them for the golden (pages_context "guns"). CATCH-UP guns
        /// (PLAN 0.2): weapons.gd's DEFS are ported now (Weapons.DEFS, foundation STEP 2d) and so is Player.sight_of
        /// (Player.SightOf): GunsWithSight can read them, and this hand copy of what they give can go.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, (string name, string sight)> GUNS =
            new Dictionary<string, (string name, string sight)>(StringComparer.Ordinal)
            {
                { "ar", ("M4A1", "reddot") }, { "smg", ("MP40", "reddot") }, { "lever", ("M1887", "none") }, { "sg", ("M1014", "none") },
                { "pistol", ("BRUTE .50", "reddot") }, { "sniper", ("FALCON SR", "sniper") }, { "ak", ("AK47", "reddot") },
                { "groza", ("GROZA", "2x") }, { "bizon", ("BIZON", "reddot") }, { "m1917", ("M1917", "reddot") }, { "sks", ("SKS", "2x") },
                { "kar98k", ("KAR98K", "sniper") },
            };

        /// <summary>guns_with_sight: "The pickable guns' names that aim through `sight` (Player.sight_of)", in
        /// Weapons.PICKABLE's order.</summary>
        public static List<string> GunsWithSight(string sight)
        {
            var names = new List<string>();
            foreach (var id in WolfArena.Core.Rules.SaveTables.PICKABLE)
                if (GUNS.TryGetValue(id, out var gun) && gun.sight == sight)
                    names.Add(gun.name);
            return names;
        }

        /// <summary>_sens_row: a preview row with the setting's stepper (0-200, its slider 150 px at the least); the
        /// picture rings the button the row turns with (the right side's drag for General, SCOPE for the scopes, the
        /// eye button for Free Look). "Free look turns only with the eye button: without it the number changes
        /// nothing (it stays settable), the row is dimmed and its note says where the button is."</summary>
        void SensRow(string title, string key, string note)
        {
            var st = UiKit.Stepper(GV.Int(Game.Settings.Get(key)), 0, 200, v =>
            {
                Apply(key, (long)v);
                RefreshPreset();
            });
            st.name = "Sens_" + key;
            var slider = (UiSlider)UiLayout.GetMeta(st, "slider");
            slider.CustomMinimumSize = new Vector2(150f, slider.CustomMinimumSize.y);
            sensRows[key] = st;
            string spot = "swipe";
            string pic = "hud.png";
            string callout = "Drag here to turn";
            if (key == "sens_freelook")
            {
                spot = "freelook";
                pic = "hud_eye.png";
                callout = "Hold and drag to look around";
            }
            else if (key != "sens_general")
            {
                spot = "scope";
                callout = "Aim, then drag to turn";
            }
            bool idle = key == "sens_freelook" && !GV.Truthy(Game.Settings.Get("freelook_button"));
            if (idle)
                note = FREELOOK_OFF_NOTE;
            var row = Prow(key, title, st, () => PreviewInfo.Picture(pic, spot, callout, "", note));
            if (idle)
                row.style.opacity = 0.55f;          // modulate.a
        }

        /// <summary>_preset_index: "The preset the sensitivities match, or -1."</summary>
        public static int PresetIndex()
        {
            var s = Game.Settings;
            for (int i = 0; i < PRESET_NAMES.Count; i++)
            {
                bool same = true;
                foreach (var pair in SENS_PRESETS[PRESET_NAMES[i]])
                    if (GV.Int(s.Get(pair.Key)) != pair.Value)
                        same = false;
                if (same)
                    return i;
            }
            return -1;
        }

        /// <summary>_apply_preset: preset `i` (PRESET_NAMES) applied, each of its settings as a change on the panel;
        /// the rows show the numbers (their sliders moved without a signal).</summary>
        public void ApplyPreset(int i)
        {
            foreach (var pair in SENS_PRESETS[PRESET_NAMES[i]])
            {
                Apply(pair.Key, pair.Value);
                if (sensRows.TryGetValue(pair.Key, out var st))
                {
                    long shown = pair.Value;
                    ((UiSlider)UiLayout.GetMeta(st, "slider")).SetValueNoSignal(shown);
                    ((Label)st[0]).text = shown.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            RefreshPreset();
        }

        /// <summary>_refresh_preset: "The preset buttons show which preset the sliders match (none after a slider
        /// moved off it)."</summary>
        void RefreshPreset()
        {
            if (presetSeg == null)
                return;
            int at = PresetIndex();
            for (int i = 0; i < presetSeg.childCount; i++)
                ((UiButton)presetSeg[i]).ButtonPressed = i == at;     // set_pressed_no_signal
        }

        // ---------------------------------------------------------------- CONTROLS

        /// <summary>_build_controls: SHOOTING (aim precision, the left fire button, hold fire to scope), QUICK BUTTONS
        /// (the weapon switch, reload, the reload ring, the free look button), ITEMS (the quick wall) and MOVEMENT
        /// (the joystick, the run mode), each a preview row: its picture rings the HUD button the row changes, the
        /// text under it says what the value does.</summary>
        void BuildControls()
        {
            var s = Game.Settings;
            body.AddChild(UiKit.Section("SHOOTING"));
            int precision = Clampi(GV.Int(s.Get("aim_precision")), 0, PRECISION_NAMES.Count - 1);
            var aimSeg = UiKit.Segmented(PRECISION_NAMES, precision, SetPrecision, 14, 124f);
            aimSeg.name = "AimPrecision";
            Prow("aim", "Aim precision", aimSeg, () =>
            {
                int v = Clampi(GV.Int(Game.Settings.Get("aim_precision")), 0, PRECISION_NAMES.Count - 1);
                return PreviewInfo.Picture("hud.png", "fire_r", "Fire when the crosshair turns red", PRECISION_NAMES[v], PRECISION_NOTES[v]);
            });
            var leftFire = UiKit.Segmented(LEFT_FIRE_NAMES, LeftFireAt(), v => Apply("left_fire", LEFT_FIRE_VALUES[v]), 14, 108f);
            leftFire.name = "LeftFire";
            Prow("left_fire", "Left fire button", leftFire, () =>
            {
                int at = LeftFireAt();
                return PreviewInfo.Picture("hud.png", "fire_l", "Fire with your left thumb", LEFT_FIRE_NAMES[at], LEFT_FIRE_NOTES[at]);
            });
            SwitchProw("hold_fire_scope", "Hold fire to scope", "fire_r", "HOLD to look through the scope",
                "Sniper rifles: hold FIRE to look through the scope, let go to shoot", "Sniper rifles: FIRE shoots at once, SCOPE aims");
            body.AddChild(UiKit.Spacer(2f));
            body.AddChild(UiKit.Section("QUICK BUTTONS"));
            SwitchProw("switch_button", "Weapon switch button", "swap", "Swap the gun and the fists",
                "A SWITCH button beside RELOAD; it shows the weapon it swaps to", "No SWITCH button: tap a slot on the weapon panel");
            SwitchProw("reload_button", "Reload button", "reload", "TAP to reload",
                "A RELOAD button beside FIRE (tapping the weapon panel reloads too)", "No RELOAD button: tap the weapon panel to reload");
            SwitchProw("reload_on_crosshair", "Reload ring", "center", "Reloading",
                "The reload's progress shows as a ring around the crosshair", "No ring around the crosshair while reloading");
            Prow("freelook_button", "Free look button", Toggle("freelook_button"), () =>
                GV.Truthy(Game.Settings.Get("freelook_button"))
                    ? PreviewInfo.Picture("hud_eye.png", "freelook", "Hold and drag to look around", "ON", FREELOOK_NOTES[1])
                    : PreviewInfo.Picture("hud.png", "swipe", "Drag the right side to look around", "OFF", FREELOOK_NOTES[0]));
            body.AddChild(UiKit.Spacer(2f));
            body.AddChild(UiKit.Section("ITEMS"));      // (before MOVEMENT, where the reference has its throwables)
            SwitchProw("wall_quick", "Quick wall", "wall", "TAP to place the wall",
                "Tap WALL to place it at once; the gun stays in hand", "Tap WALL to take the wall in hand, then FIRE to place it");
            body.AddChild(UiKit.Spacer(2f));
            body.AddChild(UiKit.Section("MOVEMENT"));
            bool dynamic = GV.Truthy(s.Get("dynamic_joystick"));
            var joySeg = UiKit.Segmented(JOYSTICK_NAMES, dynamic ? 0 : 1, SetJoystick, 16, 130f);
            joySeg.name = "Toggle_dynamic_joystick";
            Prow("joystick", "Joystick", joySeg, () =>
            {
                int v = GV.Truthy(Game.Settings.Get("dynamic_joystick")) ? 0 : 1;
                return PreviewInfo.Picture("hud.png", "joystick", v == 0 ? "Move beyond the ring" : "The stick stays here",
                    JOYSTICK_NAMES[v], JOYSTICK_NOTES[v]);
            });
            int run = Clampi(GV.Int(s.Get("run_mode")), 0, RUN_MODE_NAMES.Count - 1);
            var runSeg = UiKit.Segmented(RUN_MODE_NAMES, run, SetRunMode, 16, 104f);
            runSeg.name = "RunMode";
            Prow("run_mode", "Run mode", runSeg, () =>
            {
                int v = Clampi(GV.Int(Game.Settings.Get("run_mode")), 0, RUN_MODE_NAMES.Count - 1);
                return PreviewInfo.Picture("hud.png", v == 1 ? "joystick" : "sprint", RUN_CALLOUTS[v], RUN_MODE_NAMES[v], RUN_MODE_NOTES[v]);
            });
        }

        /// <summary>The run mode row's callout by value (_build_controls' list).</summary>
        static readonly string[] RUN_CALLOUTS = { "Tap to sprint", "Push past the ring", "Tap, or push past the ring" };

        /// <summary>maxi(LEFT_FIRE_VALUES.find(int(left_fire)), 0): the left fire choice the setting is (OFF for a value
        /// it has no choice for).</summary>
        static int LeftFireAt() => Math.Max(LEFT_FIRE_VALUES.IndexOf(GV.Int(Game.Settings.Get("left_fire"))), 0);

        /// <summary>clampi for a setting's int.</summary>
        static int Clampi(long v, int lo, int hi) => (int)(v < lo ? lo : v > hi ? hi : v);

        /// <summary>_switch_prow: "An OFF / ON row of CONTROLS with its picture: the button `spot` ringed, the text for
        /// each value."</summary>
        void SwitchProw(string key, string title, string spot, string callout, string onText, string offText)
        {
            Prow(key, title, Toggle(key), () =>
            {
                bool on = GV.Truthy(Game.Settings.Get(key));
                return PreviewInfo.Picture("hud.png", spot, callout, on ? "ON" : "OFF", on ? onText : offText);
            });
        }

        /// <summary>_set_run_mode; _set_joystick: "0 DYNAMIC, 1 FIXED"; _set_precision.</summary>
        void SetRunMode(int v) => Apply("run_mode", (long)v);
        void SetJoystick(int v) => Apply("dynamic_joystick", v == 0);
        void SetPrecision(int v) => Apply("aim_precision", (long)v);

        // ---------------------------------------------------------------- INFORMATION

        /// <summary>The crosshair row's two choices (_build_information's list): DYNAMIC is true.</summary>
        static readonly string[] CROSSHAIR_NAMES = { "DYNAMIC", "FIXED" };

        /// <summary>
        /// _build_information: "IN-MATCH > INFORMATION (round 8): what the match tells you, built like CONTROLS (the
        /// picture on the left, the rows on the right, the selected row framed in yellow, its line under the picture).
        /// Of the hit feedback only the damage numbers are a choice; the hit marker, its sound, the damage direction and
        /// the red enemy outline are one fixed look (1.14: HudHits)." HITS: Damage numbers (Godot 1.14, the owner's
        /// decision of 4 Dec; its line names the fixed look's colours, as 1.14's does); CROSSHAIR: DYNAMIC / FIXED;
        /// ENEMIES: gunshot alerts, kill streak badges.
        /// </summary>
        void BuildInformation()
        {
            body.AddChild(UiKit.Section("HITS"));
            InfoProw("damage_numbers", "Damage numbers", "center", "Damage on the target",
                "The damage you deal rises in numbers from where you hit: yellow for the body, red and larger for the head",
                "No damage numbers");
            body.AddChild(UiKit.Spacer(2));
            body.AddChild(UiKit.Section("CROSSHAIR"));
            Prow("dynamic_crosshair", "Crosshair", SegBool("dynamic_crosshair", CROSSHAIR_NAMES), () =>
            {
                bool dyn = GV.Truthy(Game.Settings.Get("dynamic_crosshair"));
                return PreviewInfo.Picture("hud.png", "center", "Your crosshair", dyn ? "DYNAMIC" : "FIXED",
                    dyn ? "The ring widens while you move, jump or spray" : "The ring keeps one size");
            });
            body.AddChild(UiKit.Spacer(2));
            body.AddChild(UiKit.Section("ENEMIES"));
            InfoProw("enemy_outline", "Enemy outline", "center", "An enemy in sight",
                "A thin yellow line round enemies you can see. Costs a little speed.", "No line round enemies.");
            InfoProw("gunshot_alerts", "Gunshot alerts", "center", "Shots you cannot see",
                "Marks round the crosshair point to shooters off screen within 60 m; fainter further away", "No marks for gunshots off screen");
            InfoProw("kill_badges", "Kill streak badges", "top", "Your elimination",
                "An elimination badge with your name, DOUBLE and TRIPLE for a streak", "No elimination badge");
        }

        /// <summary>_info_prow: "An OFF / ON row of INFORMATION with its picture" (INFO_PIC's, else hud.png).</summary>
        void InfoProw(string key, string title, string spot, string callout, string onText, string offText)
        {
            Prow(key, title, Toggle(key), () =>
            {
                bool on = GV.Truthy(Game.Settings.Get(key));
                return PreviewInfo.Picture(INFO_PIC.TryGetValue(key, out var pic) ? pic : "hud.png", spot, callout, on ? "ON" : "OFF",
                    on ? onText : offText);
            });
        }

        /// <summary>_seg_bool: "Two choices for one on / off setting: the first is true" ("Toggle_&lt;key&gt;", dark
        /// segments).</summary>
        UiBox SegBool(string key, IReadOnlyList<string> names)
        {
            var seg = UiKit.Segmented(names, GV.Truthy(Game.Settings.Get(key)) ? 0 : 1, v => Apply(key, v == 0), 14, 112f);
            seg.name = "Toggle_" + key;
            DarkSegments(seg);
            return seg;
        }

        // ---------------------------------------------------------------- HUD

        /// <summary>
        /// _build_hud: the player's HUD as a picture ("HudTile": the arena with their layout drawn into it, framed in
        /// yellow under a MY HUD tab; 0.62 of the room right of the column, 420 to 760 px wide, 16:9 under the tab)
        /// with CUSTOM on it ("EditHud": the HUD editor), and beside it what the editor does. In a match CUSTOM opens
        /// the editor over the match (EditHud); opened in a match without it, the picture says "CUSTOM HUD: IN THE
        /// LOBBY" ("EditHudNote") and the hint why. The page has no setting (no RESET).
        /// </summary>
        void BuildHud()
        {
            var h = new UiBox(false);
            h.Separation = 22;
            var vs = layout.width > 0f ? layout.size : viewport;
            double tw = Clampd(((double)vs.x - MENU_W - 74.0) * 0.62, 420.0, 760.0);
            var tile = new Canvas2D { name = "HudTile" };
            tile.style.position = StyleKeyword.Null;      // a Control in the row: not the canvas's own full-parent place
            tile.style.left = StyleKeyword.Null;
            tile.style.top = StyleKeyword.Null;
            tile.style.right = StyleKeyword.Null;
            tile.style.bottom = StyleKeyword.Null;
            UiLayout.SetMouseFilter(tile, UiLayout.MOUSE_FILTER_STOP);    // a Control's own (drag_scroll passes it on)
            UiLayout.SetCustomMinimumSize(tile, new Vector2((float)tw, (float)(tw * 9.0 / 16.0 + 30.0)));
            var tex = UiKit.Texture(PIC_DIR + "arena.png");
            tile.Draw += ci => DrawHudTile(ci, tex);
            var center = new UiCenter();
            UiKit.Anchor(center, 0f, 0f, 1f, 1f, 0f, 30f, 0f, 0f);       // PRESET_FULL_RECT, offset_top 30
            tile.Add(center);
            if (InMatch && EditHud == null)
            {
                var note = UiKit.Label("CUSTOM HUD: IN THE LOBBY", 18, UiKit.TEXT, "bold");
                note.name = "EditHudNote";
                UiKit.Outlined(note, 5);
                center.Add(note);
            }
            else
            {
                center.Add(EditHudButton(InMatch ? EditHud : GotoHudEditor));
            }
            h.AddChild(tile);
            hudTile = tile;
            hudSeen = Services.TryGet(out GameState g) ? g.HudLayout : null;
            var side = new UiBox(true);
            side.Separation = 10;
            UiLayout.SetSizeFlagsHorizontal(side, UiLayout.SIZE_EXPAND_FILL);
            side.style.flexBasis = 0f;          // WrapsInItsShare (LobbyWallets): the room right of the picture
            side.AddChild(UiKit.Section("CUSTOM HUD"));
            foreach (var t in new[]
            {
                "Move every button where your thumbs want it.", "Make each one bigger or smaller, and see-through.",
                "SAVE in the editor uses it in your next match" + (InMatch ? " and in this one at once." : "."),
            })
            {
                var l = UiKit.Label(t, 17, UiKit.TEXT_DIM, "semi");
                l.style.whiteSpace = WhiteSpace.Normal;        // autowrap_mode WORD_SMART
                side.AddChild(l);
            }
            h.AddChild(side);
            body.AddChild(h);
            if (InMatch && EditHud == null)
                hint.text = HUD_IN_MATCH_HINT;
        }

        /// <summary>The HUD page's picture ("HudTile") while it shows, else null.</summary>
        public Canvas2D HudTile => hudTile;

        /// <summary>How often Process drew the HUD page's picture again for a layout saved while it showed (tests).</summary>
        public int HudTileRedraws { get; private set; }

        /// <summary>(_hud_seen) the layout the HUD page's picture was drawn with last: GameState.HudLayout itself once
        /// Process has seen a save (tests/shots_settings.gd: is_same(sp._hud_seen, Game.hud_layout)).</summary>
        public GDict HudSeen => hudSeen;

        /// <summary>
        /// draw_layout(ci, r): "The player's own HUD layout (HudLayout.current(): their saved places, sizes and
        /// see-through) drawn into `r` as if it were the screen, with the HUD's own drawing (HudDraw): the round buttons
        /// with their glyphs, the stick, the weapon panel's slots and the minimap's square; the buttons the settings
        /// turn off (HUD.button_enabled; SPRINT under the run mode DRAG) are left out." The HUD's (UI.Hud
        /// HUD.DrawLayout), which App's SmalluiHooks sets here; while none is set the tile shows the arena under its
        /// frame.
        /// </summary>
        public static Action<ICanvas2D, Rect> DrawLayout { get; set; }

        static readonly Vector2[] tabPoints = new Vector2[4];    // the MY HUD tab's corners (scratch: one thread)

        /// <summary>The HUD tile's drawing (_build_hud's draw signal): the arena picture under the tab's 30 px (a dark
        /// plate while it is missing), the player's layout over it (DrawLayout), a yellow frame, and "the header tab
        /// over the picture: a yellow trapezoid with the layout's name". Public for the tests, which draw it on a
        /// RecordingCanvas.</summary>
        public static void DrawHudTile(ICanvas2D ci, Texture2D tex)
        {
            var size = ci.Size;
            var r = new Rect(0f, 30f, size.x, (float)(size.y - 30.0));
            if (tex != null)
                ci.DrawTextureRect(tex, r, Color.white);
            else
                ci.DrawRect(r, new Color(0.14f, 0.12f, 0.15f));
            DrawLayout?.Invoke(ci, r);
            ci.DrawRect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), UiKit.ACCENT, false, 2f);    // r.grow(-1.0)
            float cx = size.x * 0.5f;
            tabPoints[0] = new Vector2(cx - 90f, 2f);
            tabPoints[1] = new Vector2(cx + 90f, 2f);
            tabPoints[2] = new Vector2(cx + 74f, 32f);
            tabPoints[3] = new Vector2(cx - 74f, 32f);
            ci.DrawColoredPolygon(tabPoints, UiKit.ACCENT);
            ci.DrawString("bold", new Vector2(cx - 90f, 25f), "MY HUD", HAlign.Center, 180f, 20, UiKit.INK);
        }

        /// <summary>_edit_hud_button: "CUSTOM (node EditHud): saves the settings, then `open` opens the editor (the
        /// lobby's scene, or in a match the in-match menu's editor over it)."</summary>
        UiButton EditHudButton(Action open)
        {
            var b = UiKit.Button("CUSTOM", 22, "primary", new Vector2(230f, 58f));
            b.name = "EditHud";
            b.Icon = UiKit.IconTexture("v_hud");
            b.ExpandIcon = true;
            b.AddThemeConstantOverride("icon_max_width", 26);
            b.Pressed += () =>
            {
                Game.SaveSettings();
                open?.Invoke();
            };
            return b;
        }

        /// <summary>Game.goto_hud_editor: the HUD editor's scene (App's ISceneFlow).</summary>
        static void GotoHudEditor()
        {
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoHudEditor();
        }

        // ---------------------------------------------------------------- SOUND

        /// <summary>_build_sound: GAME AUDIO (music, sound effects: 0-100 in steps of 5) and VOICE CHAT (push to talk,
        /// the other players' voice, the MIC TEST), with the page's hint.</summary>
        void BuildSound()
        {
            var s = Game.Settings;
            body.AddChild(UiKit.Section("GAME AUDIO"));
            var music = UiKit.Stepper(GV.Float(s.Get("vol_music")), 0, 100, v => Apply("vol_music", (long)v), 5.0);
            music.name = "Stepper_vol_music";
            body.AddChild(Plate("Music", music));
            var sfx = UiKit.Stepper(GV.Float(s.Get("vol_sfx")), 0, 100, v => Apply("vol_sfx", (long)v), 5.0);
            sfx.name = "Stepper_vol_sfx";
            body.AddChild(Plate("Sound effects", sfx));
            body.AddChild(UiKit.Spacer(2f));
            body.AddChild(UiKit.Section("VOICE CHAT"));
            body.AddChild(Plate("Push to talk", Toggle("push_to_talk"),
                "On: your mic sends only while you hold TALK. Off: it sends while you speak (MIC under your character, or in a match)"));
            var voice = UiKit.Stepper(GV.Float(s.Get("vol_voice")), 0, 100, v => Apply("vol_voice", (long)v), 5.0);
            voice.name = "Stepper_vol_voice";
            body.AddChild(Plate("Voice", voice, "The other players' voice (SPEAKER under your character, or in a match)"));
            body.AddChild(Plate("Mic test", MicTest(), "Speak and hear yourself: only on this phone, nothing is sent"));
            hint.text = SOUND_HINT;
        }

        /// <summary>
        /// voice_buttons.gd mic_test (VoiceButtons.cs ports the rest of that file; the MIC TEST, SOUND's row, is here):
        /// "MIC TEST: START asks for the microphone (once) and plays the own voice back here through the codec (local
        /// only, nothing is sent) with a level meter; STOP, or leaving the page, ends it." "The hidden test switch:
        /// START held for TONE_HOLD_MS swaps the microphone for the test tone for this session (phones with no
        /// microphone, such as the cloud test phones; the tone is what the others hear, and the voice log lines go to
        /// the system log) and back" (NetVoice.ToneSource). The hub is the app's NetVoice.Hub (its Net step makes it,
        /// where Godot's hub() makes one on demand): without one (a test) START does nothing.
        /// Godot 4.7.2's BaseButton ends a press with `pressed`, then `button_up` (its on_action_event), so a
        /// long press let go on the button is a press of START (or STOP) first, then the switch: mic_test's "no MIC TEST"
        /// return in `pressed` never meets a real press (its button_down puts the time back first), only a press emitted
        /// by code after a long press. The port keeps that order: button_down trickles down (it sees the press before
        /// the Button's Clickable takes it), button_up is a callback on the button after the Clickable's, whose `clicked`
        /// is the press (an element's callbacks run in the order they were registered, the Clickable's in Button's
        /// constructor, and it stops only the event's way on to other elements).
        /// </summary>
        UiBox MicTest()
        {
            var h = new UiBox(false) { name = "MicTest" };
            h.Separation = 10;
            var meter = new Canvas2D { name = "MicLevel" };
            meter.style.position = StyleKeyword.Null;     // a Control in the row: not the canvas's own full-parent place
            meter.style.left = StyleKeyword.Null;
            meter.style.top = StyleKeyword.Null;
            meter.style.right = StyleKeyword.Null;
            meter.style.bottom = StyleKeyword.Null;
            UiLayout.SetMouseFilter(meter, UiLayout.MOUSE_FILTER_STOP);   // a Control's own (drag_scroll passes it on)
            UiLayout.SetCustomMinimumSize(meter, new Vector2(150f, 18f));
            UiLayout.SetSizeFlagsVertical(meter, UiLayout.SIZE_SHRINK_CENTER);
            meter.Draw += ci => DrawMicLevel(ci, NetVoice.Hub, micNote);
            meter.RegisterCallback<DetachFromPanelEvent>(_ => StopMicLoop());     // _exit_tree
            micLevel = meter;
            micNote = "";
            var b = UiKit.Button("START", 16, "dark", new Vector2(104f, 44f));
            b.name = "MicTestButton";
            long held = 0;                    // when START went down (ms); -1: a long press switched the tone
            b.RegisterCallback<PointerDownEvent>(e =>                       // button_down
            {
                if (e.button == 0) held = UiTime.TicksMs;
            }, TrickleDown.TrickleDown);
            b.RegisterCallback<PointerUpEvent>(e =>                         // button_up: after the press it ends
            {
                if (e.button != 0) return;
                if (held > 0 && UiTime.TicksMs - held >= TONE_HOLD_MS)
                {
                    NetVoice.ToneSource = !NetVoice.ToneSource;
                    micNote = NetVoice.ToneSource ? "TEST TONE ON" : "TEST TONE OFF";
                    held = -1;
                }
                else
                {
                    held = 0;
                }
            });
            b.Pressed += () =>
            {
                if (held < 0)                 // the long press switched the tone: no MIC TEST (a press emitted by code)
                {
                    held = 0;
                    return;
                }
                var hub = NetVoice.Hub;
                if (hub == null) return;
                hub.TestLoop = !hub.TestLoop && hub.AskMic();
                if (!hub.TestLoop && !hub.MicAllowed())
                    micNote = "ALLOW THE MICROPHONE FIRST";
                b.text = hub.TestLoop ? "STOP" : "START";
            };
            h.AddChild(meter);
            h.AddChild(b);
            // [sp-voice, Unity only] the speaking indicator the others see on this player while the test runs (a faint
            // mic while silent): the same threshold, buzz and rings as in the lobby and the match. Marked new in Unity:
            // no node of Godot's (the Godot page cases leave it out)
            var talk = new TalkIndicator(NetVoice.ME, 44f) { name = "MicTalk", Idle = true };
            UiLayout.SetSizeFlagsVertical(talk, UiLayout.SIZE_SHRINK_CENTER);
            UiLayout.SetMeta(talk, MyReports.NEW_IN_UNITY, true);
            h.AddChild(talk);
            return h;
        }

        /// <summary>The MIC TEST's meter ("MicLevel") while SOUND shows it, else null.</summary>
        public Canvas2D MicLevel => micLevel;

        /// <summary>The MIC TEST meter's note (LevelMeter.note: "" none).</summary>
        public string MicNote => micNote;

        /// <summary>The page's meter goes (another page, the page built again, the panel closed): the MIC TEST ends
        /// with it.</summary>
        void EndMicTest()
        {
            if (micLevel == null) return;
            micLevel = null;
            micNote = "";
            StopMicLoop();
        }

        /// <summary>LevelMeter._exit_tree: hub.test_loop = false.</summary>
        static void StopMicLoop()
        {
            var hub = NetVoice.Hub;
            if (hub != null) hub.TestLoop = false;
        }

        /// <summary>LevelMeter._draw: "The microphone's level while MIC TEST runs (NetVoice.level), green to yellow; a
        /// note under it", with the open microphone's gate (NetVoice.GATE_OPEN) as a line; the note while the test
        /// is off, NetVoice.NO_INPUT_NOTE while it runs and the microphone gives nothing. `hub` null: no level.
        /// Public for the tests, which draw it on a RecordingCanvas.</summary>
        public static void DrawMicLevel(ICanvas2D ci, NetVoice hub, string note)
        {
            var size = ci.Size;
            bool loop = hub != null && hub.TestLoop;
            ci.DrawRect(new Rect(Vector2.zero, size), new Color(0f, 0f, 0f, 0.5f));
            double k = loop ? Clampd(hub.Level / 0.25, 0.0, 1.0) : 0.0;
            ci.DrawRect(new Rect(new Vector2(2f, 2f), new Vector2((float)((size.x - 4.0) * k), size.y - 4f)), UiColor.Lerp(METER_LOW, UiKit.ACCENT, (float)k));
            float gate = (float)(Clampd(NetVoice.GATE_OPEN / 0.25, 0.0, 1.0) * (size.x - 4.0) + 2.0);
            ci.DrawLine(new Vector2(gate, 0f), new Vector2(gate, size.y), new Color(1f, 1f, 1f, 0.6f), 1.5f);
            if (!string.IsNullOrEmpty(note) && !loop)
                HudDraw.Text(ci, note, new Vector2(0f, (float)(size.y + 12.0)), 12, UiKit.BAD, 0, 2);
            else if (loop && hub.NoInput)
                HudDraw.Text(ci, NetVoice.NO_INPUT_NOTE, new Vector2(0f, (float)(size.y + 12.0)), 12, UiKit.BAD, 0, 2);
        }

        // ---------------------------------------------------------------- VIBRATION

        void BuildVibration()
        {
            body.AddChild(UiKit.Section("ENEMIES NEARBY"));
            var r0 = VIBRATION_ROWS[0];
            body.AddChild(Plate(r0.title, Toggle(r0.key), r0.note));
            body.AddChild(UiKit.Spacer(2f));
            body.AddChild(UiKit.Section("YOU"));
            for (int i = 1; i < VIBRATION_ROWS.Count; i++)
                body.AddChild(Plate(VIBRATION_ROWS[i].title, Toggle(VIBRATION_ROWS[i].key), VIBRATION_ROWS[i].note));
            hint.text = VIBRATION_HINT;
        }

        /// <summary>_toggle: OFF / ON for a true-or-false setting ("Toggle_&lt;key&gt;"), dark segments.</summary>
        internal UiBox Toggle(string key)
        {
            var t = UiKit.Segmented(new[] { "OFF", "ON" }, GV.Truthy(Game.Settings.Get(key)) ? 1 : 0, v => Apply(key, v == 1), 17, 104f);
            t.name = "Toggle_" + key;
            DarkSegments(t);
            return t;
        }

        // ---------------------------------------------------------------- questions and pages

        /// <summary>"RESET asks before it puts the current tab back."</summary>
        public void AskReset()
        {
            string tab = TABS[current];
            AskQuestion("RESET " + tab, "Put every " + tab + " setting back to its default?", "RESET", ResetTab);
        }

        /// <summary>ask: "A question over the panel (the in-match QUIT MATCH asks with it too): ok_text runs on_ok,
        /// CANCEL (or back) only closes it; `danger` makes the OK button red (a step that cannot be undone)." Returns
        /// the question's column for a caller's extra line (above its last child, the buttons' row; in a match the
        /// band's, HudQuestion.Column, whose buttons are not in it: the line goes last, SettingsPanel.Band.cs).</summary>
        public UiBox Ask(string title, string text, string okText, Action onOk, bool danger = false)
        {
            AskQuestion(title, text, okText, onOk, danger);
            return askCol;
        }

        void AskQuestion(string title, string text, string okText, Action onOk, bool danger = false)
        {
            CloseAsk();
            if (InMatch) { AskBand(title, text, okText, onOk); return; }    // in a match: the band (smallui: SettingsPanel.Band.cs)
            var layer = new VisualElement { name = "Confirm" };
            UiKit.FullRect(layer);
            UiLayout.SetMouseFilter(layer, UiLayout.MOUSE_FILTER_STOP);
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.62f) };
            UiKit.FullRect(shade);
            layer.Add(shade);
            var center = new UiCenter();
            UiKit.FullRect(center);
            layer.Add(center);
            var box = UiKit.Panel(new Color(0.085f, 0.08f, 0.075f, 0.98f), 12, 1);
            center.Add(box);
            var v = new UiBox(true);
            v.Separation = 16;
            box.AddChild(v);
            v.AddChild(UiKit.Section(title, 24));
            var l = UiKit.Label(text, 19, UiKit.TEXT, "semi");
            l.style.whiteSpace = WhiteSpace.Normal;                     // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(l, new Vector2(540f, 0f));
            l.style.width = 540f;                                       // a wrapped Label is as wide as its minimum
            v.AddChild(l);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            var no = UiKit.Button("CANCEL", 18, "light", new Vector2(170f, 50f));
            no.name = "ConfirmCancel";
            no.Pressed += CloseAsk;
            var yes = UiKit.Button(okText, 18, danger ? "danger" : "primary", new Vector2(200f, 50f));
            yes.name = "ConfirmOk";
            yes.Pressed += () =>
            {
                CloseAsk();
                onOk?.Invoke();
            };
            row.AddChild(no);
            row.AddChild(yes);
            v.AddChild(row);
            Add(layer);
            askLayer = layer;
            askCol = v;
        }

        /// <summary>_close_ask: the open question goes (CANCEL, back, or before its OK runs).</summary>
        public void CloseAsk()
        {
            (askLayer as HudQuestion)?.Dismiss();     // (as CANCEL: renamed, hidden, gone)
            askLayer?.RemoveFromHierarchy();
            askLayer = null;
        }

        /// <summary>open_sheet: "A page over the panel (HOW TO PLAY, the Terms of Use, the Privacy Policy) in the popup
        /// look: the light header with the title and its X ("Close"), the dark body, at most `width` px wide and most
        /// of the screen tall. Returns the body's column, whose content should fill it (a scroll box that expands);
        /// open_doc adds an OK under it. Back and the X close it (close_sheet)." An open question stays on top.</summary>
        public UiBox OpenSheet(string title, float width = 1000f)
        {
            CloseSheet();
            sheet = new VisualElement { name = "Sheet" };
            UiKit.FullRect(sheet);
            UiLayout.SetMouseFilter(sheet, UiLayout.MOUSE_FILTER_STOP);
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.74f) };
            UiLayout.SetMouseFilter(shade, UiLayout.MOUSE_FILTER_IGNORE);
            UiKit.FullRect(shade);
            sheet.Add(shade);
            float w = Mathf.Min(width, viewport.x - 64f);
            float h = Mathf.Min(660f, viewport.y - 40f);
            var frame = new UiBox(true);
            frame.Separation = 0;
            UiKit.Anchor(frame, 0.5f, 0.5f, 0.5f, 0.5f, -w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f);
            sheet.Add(frame);
            var head = UiKit.PopupHeader(title, 26, 54f);
            ((UiButton)UiKit.Child(head, "Close")).Pressed += CloseSheet;
            frame.AddChild(head);
            var bodyPanel = UiKit.PopupBody();
            UiLayout.SetSizeFlagsVertical(bodyPanel, UiLayout.SIZE_EXPAND_FILL);
            frame.AddChild(bodyPanel);
            var v = new UiBox(true);
            v.Separation = 12;
            bodyPanel.AddChild(v);
            Add(sheet);
            askLayer?.BringToFront();      // a question stays on top
            UiKit.FadeIn(sheet, SHEET_FADE_S);
            return v;
        }

        /// <summary>close_sheet: the page over the panel goes.</summary>
        public void CloseSheet()
        {
            sheet?.RemoveFromHierarchy();
            sheet = null;
        }

        /// <summary>"HOW TO PLAY (the button under the tabs): the game's help as a page over the panel" (1060 px wide).
        /// Its content is how_to_play.gd's page (HowToPlay.Page()).</summary>
        public void OpenHelp()
        {
            OpenSheet("HOW TO PLAY", 1060f).AddChild(HowToPlay.Page());
        }

        /// <summary>open_doc: "A document (Login.terms_sections / privacy_sections: [title, text] sections) as a page over
        /// the panel, the text scrolling (node "DocScroll"), OK ("SheetOk") under it."</summary>
        public void OpenDoc(string title, List<(string title, string text)> sections)
        {
            var v = OpenSheet(title);
            var docScroll = new UiScroll { name = "DocScroll" };   // horizontal_scroll_mode DISABLED (the port's only mode)
            UiLayout.SetSizeFlagsVertical(docScroll, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(docScroll);
            v.AddChild(docScroll);
            var text = new UiBox(true);
            UiLayout.SetSizeFlagsHorizontal(text, UiLayout.SIZE_EXPAND_FILL);
            text.Separation = 6;
            docScroll.Add(text);
            Login.AddDocSections(text, sections);
            UiKit.DragScroll(docScroll, text);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(200f, 56f));
            ok.name = "SheetOk";
            ok.Pressed += CloseSheet;
            row.AddChild(ok);
            v.AddChild(row);
        }

        /// <summary>set_footer: "What a tab shows along the bottom instead of its hint (the ACCOUNT tab's links); the
        /// next tab takes it away." A page or a question open over the panel stays on top.</summary>
        public void SetFooter(VisualElement c)
        {
            UiLayout.SetVisible(hint, false);
            footer = c;
            UiKit.Anchor(c, 0f, 1f, 1f, 1f, MENU_W + 34f, -10f - UiKit.TOUCH_MIN, -40f, -10f);
            Add(c);
            sheet?.BringToFront();
            askLayer?.BringToFront();
        }

        /// <summary>_reset_tab: "RESET (once confirmed) puts the current tab's settings back to their defaults
        /// (DISPLAY: AUTO graphics picks afresh for this phone)."</summary>
        void ResetTab()
        {
            var game = Game;
            var keys = TAB_KEYS[current];
            foreach (var k in keys)
                game.Settings[k] = GameState.DEFAULT_SETTINGS[k];
            if (keys.Contains("graphics_auto"))
            {
                if (GV.Truthy(game.Settings.Get("graphics_auto"))) Auto.StartAutoGraphics();
                else Auto.StopAutoGraphics();
            }
            game.ApplySettings();
            bool scene = keys.Contains("graphics");
            foreach (var k in keys) scene |= SCENE_KEYS.Contains(k);
            if (scene)
                game.EmitSettingsChanged();
            ShowTab(current);
            SaveSoon();
        }

        /// <summary>close_panel: "Closes the panel the way its X does (saved, `closed` emitted, freed); nothing while a
        /// task runs (busy: DELETE MY DATA keeps its waiting screen). The lobby calls it when a match is found."</summary>
        public void ClosePanel() => Close();

        void Close()
        {
            if (Busy || closed) return;
            Follow(false);
            closed = true;
            EndMicTest();
            saveLeft = -1.0;
            Game.SaveSettings();
            Closed?.Invoke();
            RemoveFromHierarchy();
        }

        /// <summary>NOTIFICATION_APPLICATION_PAUSED / NOTIFICATION_WM_CLOSE_REQUEST: the settings are written ("the phone
        /// may end the app while it is in the background").</summary>
        public void AppPaused()
        {
            Game.PersistSettings();
        }

        /// <summary>Android back (NOTIFICATION_WM_GO_BACK_REQUEST, in the tree): "answers an open question first, then
        /// closes an open page, else closes the panel; never while something was opened on top of it (a challenge
        /// popup in the lobby: that one takes the back) or a task runs (busy)."</summary>
        public void GoBack()
        {
            if (hierarchy.parent == null) return;
            if (Covered() || Busy) return;
            if (askLayer != null) CloseAsk();       // back answers an open question first
            else if (sheet != null) CloseSheet();
            else Close();
        }

        /// <summary>covered: "True while a visible Control was put on top of this panel (a later sibling: the lobby's
        /// popup for a challenge or a friend request that came in meanwhile)." A later sibling that stands for a Godot
        /// CanvasLayer (UiLayout.IsCanvasLayer: the lobby's SearchLayer, always on top there) is no Control, as in
        /// Godot (`get_child(i) as Control` is null): without that, Android back over the lobby's SETTINGS asked to
        /// quit instead of closing the panel.</summary>
        public bool Covered()
        {
            var p = hierarchy.parent;
            if (p == null) return false;
            for (int i = p.hierarchy.IndexOf(this) + 1; i < p.hierarchy.childCount; i++)
            {
                VisualElement c = p.hierarchy[i];
                if (UiLayout.IsVisible(c) && !UiLayout.IsCanvasLayer(c)) return true;
            }
            return false;
        }
    }
}
