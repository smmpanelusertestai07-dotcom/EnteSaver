// Not in Godot (Tools/ported_from/unity_only.txt: the speed work before the release): when the gun the player picked goes
// into the settings' file. arena.gd and team_arena.gd save all settings with every pick (_on_weapon_picked: save_settings:
// the file written, every setting applied again, everybody told), and a pick comes just before the fight or as it begins:
// writing a file held the picture up there.
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// <summary>
    /// The gun this phone's player picked last (the setting last_pick) as one match keeps it: in the settings with the pick,
    /// in their file once the round is over, the app goes to the background or ends, or the match is left. No other setting
    /// changed: the file is written without applying them all again or telling anybody (GameState.PersistSettings).
    /// </summary>
    sealed class KeptPick
    {
        GameState unwritten;            // whose file does not have the pick yet

        /// <summary>The player picked `id`, a gun he may pick. The same gun again changes nothing.</summary>
        public void Set(string id)
        {
            if (!Services.TryGet(out GameState game) || id == game.Settings.Get("last_pick") as string)
                return;
            game.Settings["last_pick"] = id;
            unwritten = game;
        }

        /// <summary>Writes the settings' file if it does not have the pick yet.</summary>
        public void Write()
        {
            unwritten?.PersistSettings();
            unwritten = null;
        }
    }
}
