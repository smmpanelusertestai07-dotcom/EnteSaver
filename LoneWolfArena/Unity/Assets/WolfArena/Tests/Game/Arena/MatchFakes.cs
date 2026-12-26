using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// A HUD for a counted match's tests (arena.gd's calls on hud.gd): every call the arena makes, in order, as one line
    /// ("ShowRoundBanner 1|CARGO CAGE|"), and the properties it sets. What the arena reads back (ResultWon, BreakStep)
    /// answers what the test sets.
    /// </summary>
    sealed class MatchHud : IHud
    {
        public readonly List<string> Calls = new List<string>();
        public readonly List<string> Feed = new List<string>();     // each kill feed line: killer|weapon name|weapon icon
        public bool Won;                // ResultWon(): the result band says VICTORY
        public int Binds;
        public IArenaView BoundArena;
        bool matchOver;

        static string N(float f) => f.ToString(CultureInfo.InvariantCulture);
        static string N(int i) => i.ToString(CultureInfo.InvariantCulture);

        public event Action PausePressed { add { } remove { } }

        public void Bind(IPlayerControls player, IArenaView arena)
        {
            Binds++;
            BoundArena = arena;
        }

        public void ReloadLayout() { }
        public void ReleaseAll() => Calls.Add("ReleaseAll");
        public bool ControlsShown() => true;

        public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") =>
            Calls.Add("ShowCenter " + text + "|" + N(seconds) + "|" + N(fsize) + "|" + sub);

        public void ShowRoundBanner(int roundIndex, string area, string sub = "") =>
            Calls.Add("ShowRoundBanner " + N(roundIndex) + "|" + area + "|" + sub);

        public void SkipRoundBanner() => Calls.Add("SkipRoundBanner");

        public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") =>
            Calls.Add("ShowBreak " + title + "|" + N(mine) + "|" + N(theirs) + "|" + N(won) + "|" + N(nextRound) + "|" + area + "|" + sub);

        public string BreakStep() => "";
        public int BreakScore(bool mine) => 0;

        public void ShowResult(string title, string sub = "", float delay = -1f) =>
            Calls.Add("ShowResult " + title + "|" + sub + "|" + N(delay));

        public string ResultTitle() => "";
        public bool ResultWon() => Won;

        public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => Calls.Add("OpenWeaponPick");

        public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => Calls.Add("WatchWeaponPick");

        public void CloseWeaponPick() => Calls.Add("CloseWeaponPick");
        public string WeaponPicking() => "";

        public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "")
        {
                Calls.Add("AddKillFeed " + killer + "|" + victim + "|" + verb);
                Feed.Add(killer + "|" + weaponName + "|" + weaponIcon);
            }

        public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName, string weaponIcon,
            bool headshot, bool mine, string verb = "") => Calls.Add("AddTeamFeed");

        public void KnockBanner(string victimName) => Calls.Add("KnockBanner " + victimName);
        public void KillBanner(string victimName, bool headshot) => Calls.Add("KillBanner " + victimName + "|" + (headshot ? "head" : "body"));
        public void OutBanner(string victimName, string cause) => Calls.Add("OutBanner " + victimName + "|" + cause);
        public string BannerKind() => "";
        public void ConfirmKill(Vector3 pos) => Calls.Add("ConfirmKill");
        public void Reveal(IFighterView f, float seconds = 2.5f) => Calls.Add("Reveal");
        public void ShotHeard(IFighterView f) => Calls.Add("ShotHeard");
        public void GunAlert(IFighterView f) => Calls.Add("GunAlert");
        public void Footstep(IFighterView f) => Calls.Add("Footstep");
        public bool OnScreen(Vector3 p) => false;
        public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) => Calls.Add("AddDamageDir");
        public float ButtonDistance(Vector2 pos) => 0f;
        public float FireScale() => 1f;
        public string HitKind() => "";
        public Rect ScoreRect() => default;
        public string SpectateFriendState(IFighterView who) => "";
        public bool SpectateAddFriend() => false;

        public bool MatchOver
        {
            get => matchOver;
            set
            {
                matchOver = value;
                Calls.Add("MatchOver " + (value ? "true" : "false"));
            }
        }

        public float TipsTime { get; set; }
        public int FeedLines { get; set; } = 1;
        public bool EditorMode { get; set; }
        public string SelectedId { get; set; } = "";
        public GDict Layout { get; } = new GDict();
        public Rect EditorPanel { get; set; }
    }

    /// <summary>autoload/audio.gd as the arena calls it: each call as "Name sound volume_db [pitch]".</summary>
    sealed class MatchAudio : IAudio
    {
        public readonly List<string> Calls = new List<string>();

        static string N(double d) => d.ToString(CultureInfo.InvariantCulture);

        public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) =>
            Calls.Add("Play " + soundName + " " + N(volumeDb) + (pitch == 1.0 ? "" : " " + N(pitch)));

        public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
            Calls.Add("PlayAt " + soundName + " " + N(volumeDb));

        public void PlayMusic(string soundName, double volumeDb = -3.0) => Calls.Add("PlayMusic " + soundName);
        public void StopMusic() => Calls.Add("StopMusic");
        public void DuckMusic(double db) => Calls.Add("DuckMusic " + N(db));
        public void PlayAmbience(string soundName, double volumeDb = -10.0) => Calls.Add("PlayAmbience " + soundName + " " + N(volumeDb));
        public void StopAmbience() => Calls.Add("StopAmbience");
    }

    /// <summary>The log Game.mark prints to: its lines in order.</summary>
    sealed class MatchLog : ILog
    {
        public readonly List<string> Lines = new List<string>();

        public void Print(string line) => Lines.Add(line);
        public void Warn(string line) => Lines.Add("WARN " + line);
        public void Error(string line) => Lines.Add("ERROR " + line);
    }

    /// <summary>A user folder with nothing in it and nothing written (a new install's GameState, with no Guard).</summary>
    sealed class EmptyFiles : IFileStore
    {
        public string Root => "";
        public string Abs(string userPath) => userPath;
        public bool Exists(string userPath) => false;
        public string ReadText(string userPath) => null;
        public byte[] ReadBytes(string userPath) => null;
        public bool WriteText(string userPath, string text) => false;
        public bool WriteBytes(string userPath, byte[] data) => false;
        public bool Rename(string fromUserPath, string toUserPath) => false;
        public bool Remove(string userPath) => false;
        public string[] List(string userDirPath) => Array.Empty<string>();
    }

    /// <summary>A user folder in memory that counts how often each file was written (a save writes a file beside the old one and
    /// puts it in its place: GameState.WriteJson).</summary>
    sealed class KeptFiles : IFileStore
    {
        readonly Dictionary<string, string> text = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<string> written = new List<string>();

        /// <summary>How often `userPath` was written so far.</summary>
        public int Written(string userPath) => written.FindAll(p => p == userPath).Count;

        public string Root => "";
        public string Abs(string userPath) => userPath;
        public bool Exists(string userPath) => text.ContainsKey(userPath);
        public string ReadText(string userPath) => text.TryGetValue(userPath, out string t) ? t : null;

        public byte[] ReadBytes(string userPath) =>
            text.TryGetValue(userPath, out string t) ? System.Text.Encoding.UTF8.GetBytes(t) : null;

        public bool WriteText(string userPath, string t)
        {
            if (t == null)
                return false;
            text[userPath] = t;
            written.Add(userPath);
            return true;
        }

        public bool WriteBytes(string userPath, byte[] data) =>
            data != null && WriteText(userPath, System.Text.Encoding.UTF8.GetString(data));

        public bool Rename(string fromUserPath, string toUserPath)
        {
            if (!text.TryGetValue(fromUserPath, out string t))
                return false;
            text.Remove(fromUserPath);
            return WriteText(toUserPath, t);
        }

        public bool Remove(string userPath) => text.Remove(userPath);
        public string[] List(string userDirPath) => Array.Empty<string>();
    }
}
