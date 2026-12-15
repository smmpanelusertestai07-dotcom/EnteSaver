// TODO(settings3): a stand-in for the settings lane's SettingsPanel.EditHud (settings_panel.gd edit_hud), which is not in
// this branch's base: the in-match menu sets it (PauseMenu.OpenSettings) before the settings are built, and the HUD
// page's CUSTOM opens the HUD editor over the match through it. Delete this file (and its .meta) when the settings lane's
// SettingsPanel is merged in (main has it): the type then has EditHud twice, so the merge does not compile until this
// one goes (CS0102).
using System;

namespace WolfArena.UI
{
    public sealed partial class SettingsPanel
    {
        /// <summary>edit_hud: "Set by the in-match menu (PauseMenu): CUSTOM then opens the editor over the match" (set it
        /// before Ready, which builds the HUD page).</summary>
        public Action EditHud { get; set; }
    }
}
