// PauseMenu.HudEditor (smallui lane) = scripts/pause_menu.gd's HUD editor part (_open_hud_editor, _hide_match_hud,
// _restore_match_hud) and scripts/hud_editor_overlay.gd, all of it. CUSTOM on the HUD page of the settings in the
// in-match menu opens the custom HUD editor over the match (SettingsPanel.EditHud, set before the settings build that
// page); its BACK (and Android back) closes it back to the settings, a second BACK discarding unsaved changes; a layout
// SAVEd there counts in this match at once (the match's HUD reloads it when the editor closes). While the menu is open
// the match's HUD is hidden (a hidden HUD draws nothing and takes no finger: online, the fighter takes no input under
// the menu) and it shows again when the menu goes.
// IHud has no visibility of its own (CanvasItem.visible): HudShown and ShowHud read and set it, set from
// App/SmalluiHooks.cs (the HUD's Visible; without them the menu leaves the match's HUD as it is, the arena's
// OpenPause having released its fingers). Godot hands Android back to every node: the settings, covered by the editor
// (a later sibling), leave it to the editor; here PauseMenu.GoBack hands it on (EditorBack).
using System;
using UnityEngine.UIElements;
using WolfArena.Game;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/hud_editor_overlay.gd: "The custom HUD editor over a match: CUSTOM on the HUD page of the settings in the
    /// in-match menu (PauseMenu) opens it on top of the match, as the reference lets its HUD be edited mid-match.
    /// Everything is the lobby's editor (scripts/hud_editor.gd); BACK (and Android back) closes it back to the settings
    /// instead of going to the lobby (a second BACK still discards unsaved changes), and it works while a TRAINING GROUND
    /// match is paused. SAVE applies to the match at once (the menu reloads the HUD's layout when the editor closes).
    /// Emits `closed` when it goes away." (Its name is HudEditor's, "HudEditor"; process_mode ALWAYS is UI Toolkit's
    /// own: it runs while the match's time stands still.)
    /// </summary>
    public sealed class HudEditorOverlay : HudEditor
    {
        /// <summary>signal closed: the editor went away (back to the settings).</summary>
        public event Action Closed;

        /// <summary>_on_back: unsaved changes ask first (a second BACK discards them), then closed and gone.</summary>
        protected override void OnBack()
        {
            if (Dirty && !BackArmed)
            {
                BackArmed = true;
                SelectionLabel.text = UNSAVED;
                return;
            }
            Closed?.Invoke();
            Free();
        }
    }

    public sealed partial class PauseMenu
    {
        /// <summary>The match HUD's visibility (CanvasItem.visible; IHud has none): set from App/SmalluiHooks.cs.
        /// Null: the menu leaves the HUD as it is.</summary>
        public static Func<IHud, bool> HudShown;

        /// <summary>Shows or hides the match's HUD (a hidden HUD draws nothing and takes no finger): set with HudShown.</summary>
        public static Action<IHud, bool> ShowHud;

        IHud hud;                      // _hud: the match's HUD while the menu is open
        bool hudWasVisible;
        HudEditorOverlay editor;       // _editor: the HUD editor over the match, while open
        bool exitWatched;

        /// <summary>The match's HUD (the scene's `hud`): the arena's (Ready with the arena), or a test's, set before Ready.</summary>
        public IHud MatchHud { get; set; }

        /// <summary>The HUD editor over the match (null while none is open).</summary>
        public HudEditorOverlay Editor => editor;

        // _open_hud_editor: "CUSTOM (the settings' HUD page) in a match: the editor over it (back or BACK closes it again,
        // to the settings)."
        void OpenHudEditor()
        {
            if (closing || editor != null)
                return;
            var ed = new HudEditorOverlay();
            ed.Closed += () =>
            {
                editor = null;
                if (Alive(hud))
                    hud.ReloadLayout();           // a layout SAVEd there counts in this match at once
            };
            editor = ed;
            Add(ed);
            ed.Ready(viewport);
        }

        // _hide_match_hud (as the menu opens): the scene's HUD remembered, hidden while the menu is open.
        void HideMatchHud()
        {
            hud = Alive(MatchHud) ? MatchHud : null;
            hudWasVisible = false;
            if (!exitWatched)
            {
                exitWatched = true;
                RegisterCallback<DetachFromPanelEvent>(_ => RestoreMatchHud());      // _exit_tree
            }
            if (hud == null || HudShown == null || ShowHud == null)
                return;
            hudWasVisible = HudShown(hud);
            ShowHud(hud, false);
        }

        // _restore_match_hud (the menu closing or leaving the tree): the HUD shown again if it was.
        void RestoreMatchHud()
        {
            if (Alive(hud) && hudWasVisible)
                ShowHud?.Invoke(hud, true);
            hud = null;
        }

        // Android back while the editor is open over the settings (covered, they leave it to the editor).
        void EditorBack()
        {
            if (!closing && editor != null)
                editor.GoBack();
        }

        // is_instance_valid: a HUD that is a destroyed Unity object is gone (the results' _hide_match_hud asks it too).
        internal static bool Alive(IHud h) => h != null && !(h is UnityEngine.Object o && o == null);
    }
}
