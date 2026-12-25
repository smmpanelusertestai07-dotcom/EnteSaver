// The HUD tests' stand-ins (hud lane): a player that logs what the HUD asks of it (IPlayerControls, IKitView) and
// raises its hits and damage, a fighter, an arena that tells the HUD what it reads (IArenaView) and logs CHANGE GUN,
// and a user:// with nothing in it for a GameState whose settings and saved layout the tests fill in.
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.UI.Hud.Tests
{
    /// The player: logs each call the HUD makes ("SetFiring True", "AddLook 10 -5 fire", ...) and shows what the test
    /// sets. With NotYet the members the arena lane's Player still lacks throw as its do (NotSupportedException).
    public class FakeControls : IPlayerControls
    {
        public readonly List<string> Log = new List<string>();
        public bool NotYet;
        public Vector2 Move;
        public bool AliveNow = true;
        public int StanceNow;
        public bool RoomForStance = true;    // false: the toggles find no room (Fighter.set_stance refuses)
        public bool AdsNow, HealingNow, FiringNow, SprintingNow, HoldFireNow, ReloadingNow;
        public int CurrentNow;
        public string[] Kit = { "ar", "fists", "sidearm" };
        public int AmmoNow = 30, MagNow = 30, ReserveNow = 120, MedkitsNow = 2, ShieldsNow = 1, GrenadesNow = 1;
        public string ReadyItemNow = "";
        public float HpNow = 200f;
        public bool ScopedNow, FreeLookingNow, OnTargetNow;
        public string ScopeNow = "reddot";
        public float ReloadNow, HealNow, SpreadNow;      // how far the reload and the medkit are (0..1), the spread (degrees)

        static string N(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        T Later<T>(string member, T value)
        {
            if (NotYet)
                throw new NotSupportedException("WolfArena: Player." + member + " comes with unity/arena STEP 2c");
            return value;
        }

        void Act(string member, string logged)
        {
            if (NotYet)
                throw new NotSupportedException("WolfArena: Player." + member + " comes with unity/arena STEP 2c");
            Log.Add(logged);
        }

        /// The player's fighter (none unless a test gives one: DUO / SQUAD's tests, the team arena's member).
        public IFighterView FighterNow;
        public IFighterView Fighter => FighterNow;

        public Vector2 MoveDir
        {
            get => Move;
            set => Move = value;
        }

        public void SetSprint(bool on) => Log.Add("SetSprint " + on);
        /// The look drags as they came (AddLook's and AddFreeLook's), not rounded for the log.
        public readonly List<Vector2> Drags = new List<Vector2>();

        public void AddLook(Vector2 relPx, bool fromFireButton = false)
        {
            Drags.Add(relPx);
            Log.Add("AddLook " + N(relPx.x) + " " + N(relPx.y) + (fromFireButton ? " fire" : ""));
        }
        public void LookBegin() => Log.Add("LookBegin");
        public void LookEnd() => Log.Add("LookEnd");
        public void SetFiring(bool on) => Act(nameof(SetFiring), "SetFiring " + on);
        public void ToggleAds() => Act(nameof(ToggleAds), "ToggleAds");
        public void DoJump() => Log.Add("DoJump");
        public bool ToggleCrouch()
        {
            Log.Add("ToggleCrouch");
            if (!RoomForStance)
                return false;
            StanceNow = StanceNow == 1 ? 0 : 1;
            return true;
        }

        public bool ToggleProne()
        {
            Log.Add("ToggleProne");
            if (!RoomForStance)
                return false;
            StanceNow = StanceNow == 2 ? 0 : 2;
            return true;
        }
        public void DoReload() => Act(nameof(DoReload), "DoReload");
        public void SelectWeapon(int index) => Act(nameof(SelectWeapon), "SelectWeapon " + index);
        public void UseMedkit() => Act(nameof(UseMedkit), "UseMedkit");
        public void UseShield() => Act(nameof(UseShield), "UseShield");
        public bool BlockedNow;
        public Vector3 BlockedAtNow;
        public bool CrosshairBlocked => BlockedNow;
        public Vector3 CrosshairBlockedAt => BlockedAtNow;
        public void UseGrenade() => Act(nameof(UseGrenade), "UseGrenade");
        public void PutAwayItem()
        {
            Act(nameof(PutAwayItem), "PutAwayItem");
            ReadyItemNow = "";
        }
        public void ForgetAimHold() => Act(nameof(ForgetAimHold), "ForgetAimHold");
        public void StartFreeLook() => Log.Add("StartFreeLook");
        public void AddFreeLook(Vector2 relPx)
        {
            Drags.Add(relPx);
            Log.Add("AddFreeLook " + N(relPx.x) + " " + N(relPx.y));
        }
        public void EndFreeLook() => Log.Add("EndFreeLook");
        public bool IsFreeLooking() => FreeLookingNow;
        public void CancelInput() => Log.Add("CancelInput");
        public bool Alive => AliveNow;
        public float Hp => Later(nameof(Hp), HpNow);
        public int Ammo => Later(nameof(Ammo), AmmoNow);
        public int Mag => Later(nameof(Mag), MagNow);
        public int Reserve => Later(nameof(Reserve), ReserveNow);
        public bool Infinite => Later(nameof(Infinite), false);
        public bool Reloading => Later(nameof(Reloading), ReloadingNow);
        public float ReloadProgress() => Later(nameof(ReloadProgress), ReloadNow);
        public int Current => Later(nameof(Current), CurrentNow);
        public string WeaponId(int index) => Later(nameof(WeaponId), index >= 0 && index < Kit.Length ? Kit[index] : "");
        public int Stance => StanceNow;
        public bool Sprinting => SprintingNow;
        public bool Ads => AdsNow;
        public bool IsScoped() => Later(nameof(IsScoped), ScopedNow);
        public string ScopeType() => Later(nameof(ScopeType), ScopeNow);
        public bool Healing => HealingNow;
        public float HealProgress() => Later(nameof(HealProgress), HealNow);
        public int Medkits => Later(nameof(Medkits), MedkitsNow);
        public int Shields => Later(nameof(Shields), ShieldsNow);
        public int Grenades => Later(nameof(Grenades), GrenadesNow);
        public string ReadyItem => ReadyItemNow;
        public bool CrosshairOnTarget => Later(nameof(CrosshairOnTarget), OnTargetNow);
        public float CurrentSpread() => Later(nameof(CurrentSpread), SpreadNow);
        public bool Firing => FiringNow;
        public bool HoldFire => HoldFireNow;
        public Camera CameraNow;
        public Camera Camera => CameraNow;

        public event Action<IFighterView, float, bool, Vector3, bool> HitLanded;
        public event Action<float, Vector3, bool, IFighterView> Damaged;
        public event Action<int> StanceRefused;
        public event Action WallRefused;

        /// The player's hit_landed, as the combat lane's Player raises it.
        public void Hit(IFighterView target, float amount, bool headshot, Vector3 pos, bool killed) =>
            HitLanded?.Invoke(target, amount, headshot, pos, killed);

        /// stance_refused.emit(STAND): the tick's jump found no room to stand up.
        public void RefuseStance() => StanceRefused?.Invoke(0);

        /// There is no room for the shield wall.
        public void RefuseWall() => WallRefused?.Invoke();

        /// The player's damaged.
        public void Hurt(float amount, Vector3 fromPos, bool headshot, IFighterView attacker) =>
            Damaged?.Invoke(amount, fromPos, headshot, attacker);
    }

    /// A fighter as the HUD reads it (IFighterView): a name, alive, its HP, where it stands.
    public sealed class FakeFighter : IFighterView
    {
        public string Name = "BOT REX";
        public bool AliveNow = true;
        public float HpNow = 200f;
        public Vector3 At;

        public string DisplayName => Name;
        public bool IsPlayer => false;
        public bool Alive => AliveNow;
        public float Hp => HpNow;
        public int Team => -1;
        public string PlayerId => "";
        public Vector3 Position => At;
        public float DrawnYawGodot => 0f;
    }

    /// A player that also shows its kit (IKitView): each slot's rounds and whether the gun is being picked.
    public sealed class FakeKitControls : FakeControls, IKitView
    {
        public int[] AmmoIn = { 30, -1, 17 };
        public int[] ReserveIn = { 120, -1, 34 };
        public bool Picking;

        public int KitSize => Kit.Length;
        public int AmmoOf(int index) => AmmoIn[index];
        public int ReserveOf(int index) => ReserveIn[index];
        public bool AwaitingPick => Picking;
    }

    /// The arena as the HUD reads it: the phase, the round, the target dummy, the scoreboard's rows (RowsNotYet: they
    /// throw as the arena lane's still do); CHANGE GUN and the pause logged.
    public class FakeArena : IArenaView
    {
        public readonly List<string> Log = new List<string>();
        public int PhaseNow = 1;
        public bool PracticeNow;
        public string Picked = "";
        public float PrepLeftNow, StageLeftNow;
        public int ScorePlayerNow, ScoreBotNow, RoundsToWinNow = 5;
        public string PickNoteNow = "";
        public IFighterView BotNow;
        public GDict EliminatedByNow = new GDict();
        public readonly List<IFighterView> FightersNow = new List<IFighterView>();
        public readonly List<GDict> Rows = new List<GDict>();
        public bool RowsNotYet;
        public int RoundNow = 1;
        public bool OnlineNow;
        /// watched_player_id(f) (null: "" for everyone).
        public Func<IFighterView, string> Watched;
        /// Repick throws NotSupportedException (an arena without CHANGE GUN).
        public bool RepickUnsupported;
        public string ZoneStateNow = "stationary", ZoneWarningNow = "";
        public float ZoneRadiusNow, ZoneNextNow;
        public Vector3 ZoneCenterNow;
        public bool InZoneNow = true;
        public Texture MinimapNow;
        public Rect[] ObstaclesNow = Array.Empty<Rect>();

        public int Phase => PhaseNow;
        public float PrepLeft => PrepLeftNow;
        public float TimeLeft => 0f;
        public float Elapsed => 0f;
        public float MatchTime => 0f;
        public int RoundIndex => RoundNow;
        public int RoundsToWin => RoundsToWinNow;
        public int ScorePlayer => ScorePlayerNow;
        public int ScoreBot => ScoreBotNow;
        public string PickedWeapon => Picked;
        public string PickNote => PickNoteNow;
        public string Mode => "training";
        public string ModeName => "TRAINING GROUND";
        public bool Practice => PracticeNow;
        public bool Online => OnlineNow;
        public int StageNow = 1;
        public int Stage() => StageNow;
        public float StageLeft() => StageLeftNow;
        public string ZoneState => ZoneStateNow;
        public float ZoneRadius => ZoneRadiusNow;
        public Vector3 ZoneCenter => ZoneCenterNow;
        public string ZoneWarning => ZoneWarningNow;
        public float ZoneNext() => ZoneNextNow;
        public Vector3? GoalNow;
        public Vector3? ZoneGoal => GoalNow;
        public bool InZone(Vector3 pos) => InZoneNow;
        public bool QuietStageChange() => false;
        public IReadOnlyDictionary<int, string> Picks => new Dictionary<int, string>();
        public IReadOnlyDictionary<string, int> PickCooldowns() => new Dictionary<string, int>();
        public string PreselectedPick() => "ar";
        public string LegalPick(string id) => id;
        public GDict EliminatedBy => EliminatedByNow;
        public string WatchedPlayerId(IFighterView f) => Watched != null ? Watched(f) : "";
        public IReadOnlyList<IFighterView> Fighters => FightersNow;
        public IFighterView Player => null;
        public IFighterView Bot => BotNow;
        public string MapName => "CARGO CAGE";
        public Rect MapRectNow = new Rect(-40f, -40f, 80f, 80f);
        public Rect MapRect => MapRectNow;
        public Texture MinimapTexture => MinimapNow;
        public IReadOnlyList<Rect> Obstacles => ObstaclesNow;
        public IReadOnlyList<GDict> ScoreboardRows() =>
            RowsNotYet ? throw new NotSupportedException("WolfArena: Arena.ScoreboardRows comes with unity/arena STEP 2b") : Rows;
        public void OpenPause() => Log.Add("OpenPause");
        public void RecordLeft() => Log.Add("RecordLeft");
        public void Repick()
        {
            if (RepickUnsupported)
                throw new NotSupportedException("WolfArena: no CHANGE GUN here");
            Log.Add("Repick");
        }
    }

    /// A fighter of DUO / SQUAD (IFighterView, ITeamFighterView): its team, knocked and its knock HP, whom it revives.
    public sealed class FakeTeamFighter : IFighterView, ITeamFighterView
    {
        public string Name = "MATE";
        public bool AliveNow = true, Me, KnockedNow;
        public float HpNow = 200f, KnockHpNow = 100f;
        public int TeamNow;
        public Vector3 At;
        public IFighterView RevivingNow;

        public string DisplayName => Name;
        public bool IsPlayer => Me;
        public bool Alive => AliveNow;
        public float Hp => HpNow;
        public int Team => TeamNow;
        public string PlayerId => "";
        public Vector3 Position => At;
        public float DrawnYawGodot => 0f;
        public bool Knocked => KnockedNow;
        public float KnockHp => KnockHpNow;
        public IFighterView Reviving => RevivingNow;
    }

    /// A team arena (ITeamArenaView over FakeArena): its members by team, their status, the revive and NEXT logged.
    /// [sp-voice] Whose voice each fighter is (ITeamVoiceIds, as the online match's seats: VoiceIds; none set: "" for
    /// everyone, as a match against bots).
    public sealed class FakeTeamArena : FakeArena, ITeamArenaView, ITeamVoiceIds
    {
        public int TeamSizeNow = 2, MyTeamNow;
        public readonly Dictionary<IFighterView, string> VoiceIds = new Dictionary<IFighterView, string>();
        public readonly List<IFighterView> Blue = new List<IFighterView>(), Orange = new List<IFighterView>();
        public readonly Dictionary<IFighterView, string> StatusNow = new Dictionary<IFighterView, string>();
        public readonly Dictionary<IFighterView, float> ReviveNow = new Dictionary<IFighterView, float>();
        public IFighterView Candidate, SpectatedNow, Leader;

        public int TeamSize => TeamSizeNow;
        public int MyTeam => MyTeamNow;
        public IReadOnlyList<IFighterView> Members(int team) => team == 0 ? Blue : Orange;
        public IFighterView TeamLeader(int team) => Leader;
        public string StatusOf(IFighterView f) =>
            f != null && StatusNow.TryGetValue(f, out string st) ? st
            : f == null || !f.Alive ? "out" : f is ITeamFighterView t && t.Knocked ? "knocked" : "up";
        public IFighterView ReviveCandidate(IFighterView f) => Candidate;
        public float ReviveProgress(IFighterView target) => target != null && ReviveNow.TryGetValue(target, out float p) ? p : -1f;
        public IFighterView Spectated() => SpectatedNow;
        public bool StartRevive(IFighterView f, IFighterView target)
        {
            Log.Add("StartRevive " + (target?.DisplayName ?? "-"));
            return true;
        }
        public void CancelRevive(IFighterView f) => Log.Add("CancelRevive");
        public void SpectateNext() => Log.Add("SpectateNext");
        public string VoiceIdOf(IFighterView f) => f != null && VoiceIds.TryGetValue(f, out string id) ? id : "";
    }

    /// user:// with nothing in it (the tests set the GameState's settings and layout themselves).
    public sealed class NoFiles : IFileStore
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
}
