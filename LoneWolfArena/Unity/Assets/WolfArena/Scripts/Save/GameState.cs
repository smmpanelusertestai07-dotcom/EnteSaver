// CONTRACT (data lane fills it): Assets/WolfArena/Scripts/Save/GameState.cs, assembly WolfArena.Save (engine-free).
// The data half of autoload/game.gd (settings v11, profile v3, friends, blocks, records, the HUD layout file)
// and autoload/guard.gd's save signer, reading and writing the Godot game's own files byte-compatibly.
// The engine half of game.gd (scene changes, colours, graphics levels, vibration calls) lives in App / UI and
// uses this. Members mirror game.gd (snake_case -> PascalCase); add the rest the same way.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save
{
    public sealed class GameState
    {
        public const string SETTINGS_PATH = "user://settings.json";
        public const string PROFILE_PATH = "user://profile.json";
        public const string HUD_PATH = "user://hud_layout.json";
        public const string DEFAULT_MODE = "training";
        public const int ROUNDS_TO_WIN = 5;
        public const int SETTINGS_VERSION = 11;
        public const int PROFILE_VERSION = 3;
        public const int XP_PER_LEVEL = 500;

        public GameState(IFileStore files, IClock clock, Guard guard) => throw new NotImplementedException();

        public event Action SettingsChanged;                 // signal settings_changed
        public GDict Settings => throw new NotImplementedException();
        public GDict Profile => throw new NotImplementedException();
        public GDict HudLayout => throw new NotImplementedException();
        public GDict LastResult { get; set; }
        public GDict TeamMatch { get; set; }
        public GDict RoomRules { get; set; }
        public bool Online { get; set; }
        public string Mode { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public int TeamSize { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public bool Practice { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        public bool Duel { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

        public void LoadAll() => throw new NotImplementedException();         // game.gd _ready's loads, sanitize, migrate
        /// The carry-over guards (PLAN 2.5 b, c): a Godot file that could not be read or verified, or is newer
        /// than this build knows, is quarantined (<name>.unreadable-<ms>), kept read-only and never written;
        /// Unreadable holds "<file>: <why>" lines for the error the UI shows.
        public bool SettingsReadOnly => throw new NotImplementedException();
        public bool ProfileReadOnly => throw new NotImplementedException();
        public List<string> Unreadable => throw new NotImplementedException();
        public void SaveSettings() => throw new NotImplementedException();
        public void PersistSettings() => throw new NotImplementedException();
        public void ResetSettings() => throw new NotImplementedException();
        public void SaveProfile() => throw new NotImplementedException();
        public void SaveHudLayout(GDict layout) => throw new NotImplementedException();
        public string TeamType(string m = "") => throw new NotImplementedException();
        public void SetTeamType(string t) => throw new NotImplementedException();
        public string ModeName(string m = "") => throw new NotImplementedException();
        public int RoundsToWin(bool onlineMatch = false) => throw new NotImplementedException();
        public bool IsPlayerId(object id) => throw new NotImplementedException();
        public List<string> AvatarIds() => throw new NotImplementedException();
        public bool IsFriend(string id) => throw new NotImplementedException();
        public void AddFriend(string id, string friendName) => throw new NotImplementedException();
        public void RemoveFriend(string id) => throw new NotImplementedException();
        public bool IsBlocked(string id) => throw new NotImplementedException();
        public GDict BlockedIds() => throw new NotImplementedException();
        public void Block(string id, string who = "") => throw new NotImplementedException();
        public void Unblock(string id) => throw new NotImplementedException();
        public string RandomName() => throw new NotImplementedException();
        public string CleanName(string t) => throw new NotImplementedException();
        public string CleanText(string t, int maxLen) => throw new NotImplementedException();
        public bool VibrationOn(string kind) => throw new NotImplementedException();
        public void CountMatch(string m = DEFAULT_MODE) => throw new NotImplementedException();
        public void RecordMatch(GDict result) => throw new NotImplementedException();
        public string TeamMateName(GDict tm) => throw new NotImplementedException();
        public int Level() => throw new NotImplementedException();
        public double LevelProgress() => throw new NotImplementedException();
        public void Mark(string what) => throw new NotImplementedException();  // "[LoneWolf] <what>" once per run
        void Unused() => SettingsChanged?.Invoke();
    }

    /// PLAN 2.5's carry-over guards, for every lane that reads a file the Godot game wrote (the data lane fills
    /// it; relay, server, social and hud call it). Nothing here ever deletes or changes the original file.
    public static class CarryOver
    {
        /// True until the integrator ends the migration window (PLAN 2.5b): no new identity key, no reset
        /// profile, no settings written over an existing file this build could not read.
        public const bool MIGRATION_WINDOW = true;
        /// Copies user://<path> to <path>.unreadable-<unix ms>, logs "[LoneWolf] unreadable <path> <why>",
        /// remembers "<path>: <why>" for the UI's error, and returns the copy's user:// path.
        public static string Quarantine(IFileStore files, IClock clock, ILog log, string userPath, string why) => throw new NotImplementedException();
        /// Every "<path>: <why>" quarantined in this run (GameState.Unreadable shows them).
        public static List<string> Lines() => throw new NotImplementedException();
        /// PLAN 2.5c: a file is written back only when its version is not newer than this build knows.
        public static bool MayWrite(long versionRead, long versionKnown) => versionRead <= versionKnown;
    }

    /// autoload/guard.gd: the profile signer (HMAC-SHA256 with SHA-256("lw-arena|" + ANDROID_ID + "|" + secret)),
    /// masked numbers, the speed check and the APK signer check. The secret and signer list come from
    /// WolfArena.App.BuildKeys (written into the build slot at release build time, never in git; "dev"
    /// otherwise; a release build without a secret of 32+ characters fails: PLAN 2.5d).
    public sealed class Guard
    {
        public Guard(string uniqueId, string saveSecret, IList<string> signers) => throw new NotImplementedException();
        public event Action<string> Tampered;                // signal tampered(reason)
        public List<string> Flags => throw new NotImplementedException();
        public string SignatureState { get; set; } = "unchecked";
        public long NextMask() => throw new NotImplementedException();
        public long Checksum(long raw, long mask) => throw new NotImplementedException();
        public void Flag(string reason) => throw new NotImplementedException();
        public static int SpeedWindow(double ticksS, double wallS) => throw new NotImplementedException();
        public string SignText(string text) => throw new NotImplementedException();
        public GDict SignDict(GDict data) => throw new NotImplementedException();
        public GDict VerifyDict(GDict data) => throw new NotImplementedException();   // {"ok": bool, "data": GDict}
        public static List<byte[]> SignerDigests(string text) => throw new NotImplementedException();
        void Unused() => Tampered?.Invoke("");
    }
}
