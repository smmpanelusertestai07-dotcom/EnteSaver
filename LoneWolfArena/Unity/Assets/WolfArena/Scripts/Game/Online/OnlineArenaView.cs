// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineArenaView.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The online match on the match server as the HUD, the pause menu and the effects read it: the HUD's IArenaView (arena.gd's
// and team_arena.gd's state) over MatchView (the room's word: WELCOME, ROSTER, ROUND, YOUR STATE) and MatchOwnFighter, the
// round's flow as arena.gd and team_arena.gd show it, and every event the room tells (MatchTold) as the Godot game draws,
// plays and lists it. The room decides everything; nothing here decides a hit, a death, a pick or a winner.
// WHAT IT READS (the room's numbers; the clocks at the room's tick now, MatchClock.TickNow):
//   Phase                 ROUND's phase as arena.gd's Phase: the LOBBY and a PREP are PREP 0, the FIGHT 1, END and VOID
//                         END 2, the BREAK 3
//   PrepLeft, TimeLeft    the phase's seconds left (PREP), the fight's (RoundRules.FightTime with ROUND's stage2_s)
//   Elapsed, Stage(),     the fight's seconds (standing still from the round's decision), round_rules.gd's stage and
//   StageLeft()           top clock (MatchView.Stage, StageLeftS)
//   the zone              MatchView.ZoneAt: "stationary" through stage 1 (and in a round whose zone does not close),
//                         "shrinking", "closed"; team_arena.gd's warning (SAFE ZONE SHRINKS IN n s) and ZONE SHRINKING line
//                         with its beep (quiet_stage_change: the 1 vs 1 says nothing); the flood round it (ZoneWall)
//   the score             ROUND's scores: your team's (ScorePlayer) and the best other side's (ScoreBot)
//   RoundIndex, RoundsToWin  ROUND's round, WELCOME's rounds
//   Mode, ModeName        team_match's mode_id (ModeId), else the room's mode: "duo" / "squad" as LONE WOLF · DUO / SQUAD
//                         (team_arena.gd _spawn_fighters), the 1 vs 1 "lonewolf" as LONE WOLF
//   the fighters          one OnlineFighterView a roster slot (the player's own first); Bot: the 1 vs 1's opponent, a
//                         team match's first enemy
// THE PICK (design/MATCH_SERVER.txt PICK, ROUND's gun, picker and pick mask; arena.gd _start_prep and team_arena.gd's):
//   - a team match: every fighter picks in the PREP ("EVERY FIGHTER PICKS A GUN"), the panel on the player's last_pick,
//     PREP - 1 s, no cooldowns; a pick (or the panel's time out) keeps last_pick and goes as PICK (picking again before
//     the fight is the room's rule too);
//   - the 1 vs 1: the round's picker picks (the panel on preselected_pick(), the guns on cooldown marked, the rounds'
//     strip); the other one watches ("<NAME> IS PICKING THE WEAPON", then "<NAME> PICKED: <GUN>"); a round that keeps its
//     gun says "WEAPON: <GUN>";
//   - a room's fixed or drawn gun (GunMode Fixed, Random): no panel, "WEAPON: <GUN>";
//   - the fight closes a panel still open (the room took the gun the fighter had, or DEFAULT_PICK: a PICK in the fight
//     is NOT_NOW, so the Godot game's late pick of last_pick at the fight has no room counterpart);
//   - under the match's cover (Covered: OnlineCurtain) the panel waits and opens as the cover goes, for the PREP left;
//   - ERROR BAD_PICK (not offered, or on cooldown): the panel again on the first gun the room allows, for the PREP left;
//     ERROR NOT_NOW (wrong phase, or not yours): the panel closes. No new text: Godot never meets either.
// THE ROUND'S FLOW: a new round's PREP (the HUD's match_over off, the first match's tips), the countdown's beeps in its
// last 3 s, the FIGHT (the first one here: the match counted, GameState.CountMatch; round 1's band; "countdown_go"), the BREAK
// (show_break: VICTORY, DEFEAT or DRAW with the scores, the next round and its sub-line; the stings), the END (the HUD
// lets go; the match's band and stings come with the RESULT: THE END). The pause menu closes at the BREAK and the END
// (close_pause).
// THE END (the room's RESULT, which comes right after the END's ROUND; OnlineEnd drives the rest of the end):
//   TellEnded        arena.gd _end_round / team_arena.gd _end_team_round for the deciding round: TIME UP (the fight's
//                    clock ran out: the 1 vs 1's DRAW or HIGHER HP WINS: <NAME>, the team's DRAW, YOUR TEAM HAS MORE HP
//                    or THE OTHER TEAM HAS MORE HP, the score), the 1 vs 1's DEFEAT ELIMINATED <how> when the player is
//                    down, else VICTORY!, DEFEAT or DRAW with the score (_show_match_end), the round's sting; the other
//                    side left (RESULT OtherSideLeft): OPPONENT LEFT / YOU WIN (the 1 vs 1's VICTORY! band and sting
//                    too, as its remote's death ends the round); a VOID says nothing here (OnlineEnd's MATCH CALLED OFF)
//   the numbers      RESULT's per player (kills, deaths, damage, headshots, left) as team_arena_net.gd fin_from checks a
//                    "fin" (FinOf: out of range, the phone's own count instead): the scoreboard's and the results' tables
//                    show the room's numbers for everyone once it is in; accuracy is the player's own (shots and hits
//                    told); knocks and revives as told (RESULT has none)
//   FinalResult      _final_result: won (the RESULT's team), draw, invalid, XP (the 1 vs 1's arena.gd formula,
//                    team_arena.gd's for a team; none for a match not counted or voided), opponent_left (a forfeit win)
//   RecordDecided    _record_decided: once, a counted valid match into the profile (GameState.RecordMatch), when the
//                    results open or sooner when the app goes to the background at the END (AppPaused)
//   ShowResults      _show_results: the pause closes, the record, the results over the match (Screens.ShowResults(result,
//                    null): no Arena behind; the app's OnlineScreens opens flow's ResultsScreen with this view's rows)
//   RecordEnded      _end_as_ended's record: a counted match called off (a VOID), or over while this phone was away, as
//                    ENDED, no win, no loss
//   Invalidate       _on_tampered: the room banned this phone's socket: INTEGRITY CHECK FAILED, the match does not count
// THE EVENTS, as the Godot game draws them for its fighters:
//   SHOT     another's: remote_fighter.gd remote_shot (its model's kick, the tracer from the muzzle to where the room's
//            bullet stopped, the impact and its sound on the map or a wall, the whiz past the player's head, the muzzle
//            flash, the shot's sound there at 2 dB heard to 120 m, on_gunshot's reveal and shot mark for an enemy);
//            yours: fighter.gd perform_shot's drawing in two parts, for the room's word of it is 115 to 200 ms away.
//            On the input tick it goes out on (the prediction fires it: MatchClient.ShotPredicted, TellPredicted, Step)
//            MatchControls.OwnShot (the recoil kept, the HUD's noise clock), the model's kick, the tracer down the line it was
//            aimed along, the flash, the sound at -1 dB; the dust and the sound of the map it meets, when nobody seen
//            stands in its cone before it (WallAnswers); the fists' jab and swish. With the SHOT what the room alone
//            knows: the spark on a fighter with the player's red splash, a head's in yellow (its HITs come just before
//            it), the shield's hit on a wall, the hole in the map (and its dust and sound, if they waited); the fists'
//            spark and hit. One the room never made:
//            what its kick left in the aim goes again (TellRefusedShot). One it made that was not shown (no prediction, or
//            the prediction had none there): all of it with the SHOT. A shotgun's other pellets, which the SHOT does not
//            tell, are drawn in this phone's own cone round the line of the shot's own input tick (OtherPellets, ShotLine):
//            a picture, the hits stay the HITs'
//   HIT      yours: hit_landed for the hit marker, the numbers and the kill's confirmation (MatchControls.TellHit: a
//            shot's head part and body part, the kill with the last), the model's flinch (remote_fighter.gd
//            take_damage); a wall's hit is the shield's own
//   HURT     yours: damaged (MatchControls.TellDamaged: the flash and the damage's direction; the zone, a fall and
//            bleeding are the edge glow); ELIMINATED BY's damage counts it
//   DOWN     the kill feed (arena.gd _on_fighter_died's lines in the 1 vs 1, team_arena.gd _feed's with KNOCKED in
//            teams), the knock and kill banners (team_arena.gd _apply_knock / _apply_out at once; the 1 vs 1's kill or
//            out banner at the round's end the player won, arena.gd _end_round, whichever of the two the room's word
//            brings last), Effects.eliminated, ELIMINATED BY (the 1 vs 1)
//   REVIVED  the feed's REVIVED (team_arena.gd _apply_revive)
//   FRAG     fighter.gd's throw sound where it left the hand; its first bounce is heard off its way (OnlineFragSounds)
//   BOOM     grenade.gd _explode (0.25 m up: Effects.explosion, the explosion's sound at 4 dB heard to 140 m)
//   WALL*    shield_wall.gd's wall (ShieldWall, its boxes in the map's MotionWorld): up, worn to the room's HP (its
//            flash; at 0 it breaks), down; a new round's or an expired one goes quietly
//   NOISE    someone the room does not show (rounded to 2 m): on_gunshot's or on_footstep's marks on a stand-in fighter
//            placed there, and the sound (a footstep's as fighter.gd's loud run; a shot's, whose gun the room does not
//            say, as the round's gun where all have the same, in the 1 vs 1 and with a room's one gun, else as the M4A1's:
//            NOISE_SHOT_SOUND); a fighter the room shows makes its own steps here (OnlineFighters, its run's on_footstep:
//            Footstep)
// THE PAUSE (arena.gd open_pause / close_pause online, pause_menu.gd _process): the gear opens flow's PauseMenu through
// Screens (IMatchScreens: the app's OnlineScreens) and the match never stands still: the HUD lets go of everything and the
// controls take nothing while it is open; the end of a round (a BREAK) or of the match (END) closes it, as arena.gd
// _end_round and _show_results do (close_pause); QUIT MATCH records the match as LEFT (RecordLeft: a counted match before
// its result, with what was played so far), then the app's screens leave (NetarenaHooks: OnlineMatch.Leave, the lobby).
// Godot's pause menu hides the match's HUD while it is open (_hide_match_hud): the app's OnlineScreens gives flow's
// PauseMenu this view's Hud (PauseMenu.MatchHud), hidden and shown again through PauseMenu.HudShown / ShowHud.
// THE SET-UP (arena.gd _ready, which team_arena_net.gd keeps): ArenaSetup, the offline match's own step, on the match's
// map as the view is bound the first time: the lobby's music out, the hall's sound in, the graphics level (now and on
// Game.settings_changed), the frame-rate governor, the minimap's picture; undone as the match's view goes. A match without
// a Map (tests) has none.
// THE TEAM LAYER, SPECTATING AND THE ROSTER'S MARKS: OnlineTeamView.cs (this class's other half: ITeamArenaView).
// WATCHED_PLAYER_ID (arena.gd, for the HUD's ADD FRIEND while the 1 vs 1's player spectates): the account id behind the
// opponent watched, through PlayerIdOf; the room never says whose account plays a slot (ROSTER: names and outfits only),
// so PlayerIdOf is the ids the match's talk room heard on the seats (NetarenaHooks: OnlineTalk.IdOf); with none known
// (or PlayerIdOf unset) there is nobody to ask (no ADD FRIEND), as Godot shows none without the opponent's id. The same
// ids (KnownIdOf) are the results' "enemy_id" (_match_result: the 1 vs 1's opponent; a team match's other-team player
// last in the roster whose id is known, by name): HISTORY's "id", RECENT and the results' ADD FRIEND. And each other
// player's row says his ("id": ScoreboardRows), the result the match's room ("match_room": RoomId): REPORT on the results
// is for exactly that player and that match (new in Unity: pmatch lane).
// THE VICTORY (arena.gd / team_arena.gd _conclude): the match won (a forfeit too) sets VictoryCam, a team's only with the
// player up (alive, not knocked): OnlineFighters plays the player's model's victory pose (play_victory), and the scene's
// camera holds its turn (player.gd victory_cam: the view stays as it was).
// Not here: the camera's shake on a blast (arena.gd shake_camera), which is the view's own: OnlineCamera.TellBoom.
// Allocates nothing per frame: the fighters, the walls and the texts change only when the room's word does.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using Weapons = WolfArena.Core.Rules.Combat.Weapons;

namespace WolfArena.Game.Online
{
    /// The online match for the HUD, the pause menu and the effects (see the file's head).
    [DefaultExecutionOrder(10)]
    public sealed partial class OnlineArenaView : MonoBehaviour, IArenaView, ILastRound
    {
        /// team_arena.gd ENEMY_TEAM_NAME: the other side in a team match's results.
        public const string ENEMY_TEAM_NAME = "ORANGE TEAM";
        /// team_arena.gd _start_prep's line under PREPARE.
        public const string TEAM_PICK_NOTE = "EVERY FIGHTER PICKS A GUN";
        /// A shot NOISE's sound where each fighter has a gun of his own: the room does not say which (see the file's head).
        public const string NOISE_SHOT_SOUND = "ar_shot";
        /// How far a hidden attacker is put along a HURT's direction, metres (a frag's blast: FRAG_FROM_M).
        public const float HIDDEN_FROM_M = 10f;
        public const float FRAG_FROM_M = 3f;
        /// arena.gd's shot reveal and footstep reveal, seconds (on_gunshot, on_footstep).
        public const float SHOT_REVEAL_S = 2.5f;
        public const float STEP_REVEAL_S = 1.0f;

        /// How far under a head's middle its hit zone reaches (fighter.gd's sphere and the neck), metres (MarkIsHead).
        const float HEAD_MARK_M = 0.2f;
        /// A fighter's body round its axis for the pellets only this phone draws (OtherPellets), metres, looked at in
        /// BODY_STEPS places from the feet to the head.
        const float BODY_M = 0.3f, ASIDE_M = 0.25f;
        const int BODY_STEPS = 6;
        readonly Pcg32 pelletRng = new Pcg32();
        /// combat.js: how fast a kick settles once the gun is quiet (1 - exp(-9 dt)); what a refused shot's left in the aim
        /// goes the same way.
        const double KICK_BACK = 9.0;

        // Your own shots as they were shown ahead of the room's word (TellPredicted), by MatchOwnShot.Id
        struct OwnShown
        {
            public MatchOwnShot Shot;       // (Id 0: none)
            public bool Waits;              // for this frame's Step to draw it
            public double Kept;             // of its kick, in the aim (radians)
            public bool Scoped;             // fired through a scope (which is down by the time it is drawn)
            // what it was drawn with, so that each pellet's mark comes where its tracer went
            public double Spread;           // its cone, degrees
            public Vector3 Muzzle, Eye, Aim;
            public ulong Pellets;           // pelletRng's place before them
            public bool Dusted;             // the wall answered it at once (WallAnswers): the room's word adds the holes alone
        }

        const int Ids = 256;
        const int UnseenCount = 8;
        /// UI.BAD (ui.gd): INTEGRITY CHECK FAILED's and CONNECTION LOST's words.
        public static readonly Color BAD = new Color(0.95f, 0.30f, 0.24f);
        static readonly string[] Pickable = OnlineGuns.Pickable();
        static readonly Dictionary<string, int> NoCooldowns = new Dictionary<string, int>(StringComparer.Ordinal);
        static readonly string[] Footsteps = { "footstep_1", "footstep_2", "footstep_3", "footstep_4" };

        /// The match drawn (its Client: the room's word).
        public MatchSession Session;
        /// The player's controls (the HUD's IPlayerControls): told the hits and the damage, deaf while the pause is open.
        public MatchControls Controls;
        /// The match's HUD (null: none; the app's NetarenaHooks.NewHud, else the arena's HUD). BindHud binds it.
        public IHud Hud;
        /// The screens over the match (the pause menu: the app's OnlineScreens).
        public IMatchScreens Screens;
        /// The map built (the flood, the walls' movement boxes, the minimap's rect).
        public IMapBuilder Map;
        /// The room's tick now, with its fraction (null: the client's clock; the tests' own).
        public Func<double> TickClock;
        /// team_match's mode_id when the lobby gave one ("solo" | "duo" | "squad" | "training"; "" the room's mode).
        public string ModeId = "";
        /// cloud.gd note_match: the match's note (MatchResume.NoteOf) at each fight's start and each round's end, kept
        /// with the seat on disk for a rejoin after the app was closed (NetarenaHooks: OnlineMatch.NoteSeat); null: none.
        public Action<GDict> NoteMatch;
        /// cloud.gd match_recorded (arena.gd record_left, _record_decided: "the session file goes with the result recorded
        /// here"): the match's result is in the profile, its seat on disk goes (NetarenaHooks: OnlineMatch.MatchRecorded);
        /// null: none.
        public Action MatchRecorded;

        readonly OnlineFighterView[] bySlot = new OnlineFighterView[Ids];
        readonly List<IFighterView> fighters = new List<IFighterView>();
        readonly OnlineFighterView[] unseen = new OnlineFighterView[UnseenCount];
        int unseenNext;
        OnlineFighterView player, bot;
        readonly ShieldWall[] walls = new ShieldWall[Ids];
        Transform wallsRoot;
        MotionWorld wallWorld;
        bool noWallWorld;
        ZoneWall zoneWall;
        /// The flood round the zone's circle (null: no map yet).
        public ZoneWall Flood => zoneWall;
        ArenaSetup setup;               // the match's set-up (SetUp), the offline match's own
        readonly OnlineFragSounds fragSounds = new OnlineFragSounds();      // grenade.gd's first bounce, heard

        readonly OwnShown[] ownShown = new OwnShown[MatchOwnShots.MostWaiting];
        int ownWaiting;                 // how many of them wait for Step
        double takeBack;                // of refused shots' kicks still in the aim, radians
        int takeBackRound;              // MatchClient.RoundResets then

        // the room's view the handlers are on, and its client
        MatchView bound;
        MatchClient boundClient;
        MatchHandler<MatchOwnShot> onPredicted;
        MatchHandler<MatchOwnShot> onRefusedShot;
        MatchHandler<MatchShot> onShot;
        MatchHandler<MatchHit> onHit;
        MatchHandler<MatchHurt> onHurt;
        MatchHandler<MatchDown> onDown;
        MatchHandler<MatchRevived> onRevived;
        MatchHandler<MatchFragThrown> onFrag;
        MatchHandler<MatchBoom> onBoom;
        MatchHandler<MatchWall> onWallUp;
        MatchHandler<MatchWallHp> onWallHp;
        MatchHandler<MatchWallGone> onWallGone;
        MatchHandler<MatchNoise> onNoise;
        MatchHandler<MatchWelcomed> onWelcomed;
        MatchHandler<MatchRoundInfo> onRound;
        MatchHandler<MatchRefused> onRefused;
        MatchHandler<MatchEnded> onEnded;
        Action onRoster;
        Action<string> onPicked;
        Action onPause;

        // the round as last told
        bool hasPhase;
        MatchPhase phase;
        int round;
        int lastCount;
        byte lastGun = MatchProtocol.None;
        string zoneState = "stationary";
        string zoneWarning = "";
        double zoneX, zoneZ, zoneR;
        bool fought;                    // a fight was seen: the flood shows from then on

        // the pick
        int sentRound = -1;             // the round of the last PICK sent
        int sentGun = -1;               // its weapon index (-1: none, or the room refused it)
        bool pickOwed;                  // it did not go out (the line was down)
        readonly KeptPick keptPick = new KeptPick();    // the player's own pick, until its file has it
        bool pickPanel;                 // the pick panel (or the watching one) is open this PREP
        bool covered;                   // the match is under its cover (Covered)
        bool pickWaits;                 // this PREP's pick waits for the cover to go
        string pickNote = "";
        readonly Dictionary<long, string> pickHistory = new Dictionary<long, string>();
        readonly Dictionary<int, string> picks = new Dictionary<int, string>();
        readonly Dictionary<string, int> cooldowns = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly List<bool> strip = new List<bool>();

        // the 1 vs 1's banner at the round's end: the opponent's out as told, and the round's end as told
        bool oppOut, oppOutByMe, oppOutHeadshot, roundEnded, roundWon, bannerShown;
        string oppOutCause = "";

        // the match so far, as this phone was told it
        bool counted, resultShown;
        MatchResumeSeat resumed;        // Resume: the saved seat of a match rejoined after the app was closed
        bool invalid, endTold, resultsOpen, forfeit;
        GDict result;
        bool wasOver;
        double matchTimeDone;
        int shots, shotHits, headshots;
        long headTick = -1, bodyTick = -1;      // the ticks of your last HITs on a head and on a body (MarkIsHead)
        int hitSlot;                            // whose
        readonly int[] knocksOf = new int[Ids];
        readonly int[] revivesOf = new int[Ids];
        double taken;
        readonly double[] takenFrom = new double[Ids];
        GDict eliminatedBy = new GDict();
        string modeName = "";
        int modeNameKey = -1;
        string modeNameMode;

        // ------------------------------------------------------------------ the view the room's word is in

        /// The match as the phone knows it (null before the session's first Begin).
        public MatchView View => Session != null && Session.Client != null ? Session.Client.View : null;

        MatchClient Client => Session != null ? Session.Client : null;

        /// The room's tick now (TickClock; else MatchClock.TickNow at the session's clock, YOUR STATE's before it).
        public double RoomTick()
        {
            if (TickClock != null)
                return TickClock();
            MatchClient c = Client;
            if (c == null)
                return 0;
            double now = Session.Clock != null ? Session.Clock() : Time.realtimeSinceStartupAsDouble * 1000.0;
            double t = c.Clock.TickNow(now);
            if (!double.IsNaN(t))
                return t;
            return c.View.HasMe ? c.View.Me.Tick : 0;
        }

        bool HasRound => View != null && View.HasRound;

        bool TeamMode => View != null && View.TeamMode;

        MatchMode RoomMode => View != null && View.HasWelcome ? View.Mode : MatchMode.Squad;

        // ------------------------------------------------------------------ the frame

        void Update() => Step(Time.deltaTime);

        /// One frame of this frame's length (Step(delta)).
        public void Step() => Step(Time.deltaTime);

        /// One frame of `delta` seconds (Update's; the tests may call it): the handlers on the session's view, the
        /// fighters' newest, the team's revives and spectating (OnlineTeamView), the PREP's countdown beeps, the zone, the
        /// pause menu's online rule. Allocates nothing.
        public void Step(float delta)
        {
            Bind();
            sounds.Tick(delta);
            for (int i = 0; i < fighters.Count; i++)
                ((OnlineFighterView)fighters[i]).Refresh();
            DrawOwnShots();
            TakeKicksBack(delta);
            StepTeam(delta);
            MatchView v = View;
            if (v != null)
            {
                fragSounds.Step(v.Others);
                fragSounds.Turn(v.Others, Session, delta);
            }
            if (v != null && v.HasRound)
            {
                double tick = RoomTick();
                if (v.Phase == MatchPhase.Prep)
                    PrepBeeps(v.PhaseLeftS(tick));
                UpdateZone(v, tick);
            }
            PauseRule();
        }

        // arena.gd _ready's set-up, once, as soon as the match has its map: before the room's first word (the search over,
        // the seat not yet taken), as Godot's scene sets itself up as it opens; a match that connects again keeps it. The
        // outfits' glow and the outlines are OnlineFighters', on the same settings.
        void SetUp()
        {
            if (setup != null || Map == null)
                return;
            setup = new ArenaSetup(this, Map, () => Hud?.ReloadLayout(), null, () => Hud);
            setup.Begin();
            if (!ownWater)
                zoneWall ??= ZoneWall.Build(transform, Map, this);  // _build_zone(): the flood, made with the map and not in the first fight
        }

        /// The handlers on the session's view (a new client: moved over), its fighters and its round as they stand.
        public void Bind()
        {
            SetUp();
            MatchView v = View;
            if (ReferenceEquals(v, bound))
                return;
            if (bound != null)
                Unsubscribe(bound);
            bound = v;
            boundClient = v != null ? Client : null;
            ownWaiting = 0;
            takeBack = 0;
            Array.Clear(ownShown, 0, ownShown.Length);
            if (v == null)
                return;
            onPredicted ??= TellPredicted;
            onRefusedShot ??= TellRefusedShot;
            boundClient.ShotPredicted += onPredicted;
            boundClient.ShotRefused += onRefusedShot;
            onShot ??= TellShot;
            onHit ??= TellHit;
            onHurt ??= TellHurt;
            onDown ??= TellDown;
            onRevived ??= TellRevived;
            onFrag ??= TellFrag;
            onBoom ??= TellBoom;
            onWallUp ??= TellWallUp;
            onWallHp ??= TellWallHp;
            onWallGone ??= TellWallGone;
            onNoise ??= TellNoise;
            onWelcomed ??= TellWelcomed;
            onRound ??= TellRound;
            onRefused ??= TellRefused;
            onEnded ??= TellEnded;
            onRoster ??= RebuildFighters;
            v.Shot += onShot;
            v.Hit += onHit;
            v.Hurt += onHurt;
            v.Down += onDown;
            v.Revived += onRevived;
            v.FragThrown += onFrag;
            v.Boom += onBoom;
            v.WallUp += onWallUp;
            v.WallHp += onWallHp;
            v.WallGone += onWallGone;
            v.Noise += onNoise;
            v.Welcomed += onWelcomed;
            v.RoundChanged += onRound;
            v.Refused += onRefused;
            v.ShopTold += onShop ??= TellShop;
            v.Ended += onEnded;
            v.RosterChanged += onRoster;
            RebuildFighters();
            TellShop();
            if (v.HasRound)
                TellRound(in v.Round);
            if (v.HasEnded)
                TellEnded(in v.End);
        }

        void Unsubscribe(MatchView v)
        {
            boundClient.ShotPredicted -= onPredicted;
            boundClient.ShotRefused -= onRefusedShot;
            v.Shot -= onShot;
            v.Hit -= onHit;
            v.Hurt -= onHurt;
            v.Down -= onDown;
            v.Revived -= onRevived;
            v.FragThrown -= onFrag;
            v.Boom -= onBoom;
            v.WallUp -= onWallUp;
            v.WallHp -= onWallHp;
            v.WallGone -= onWallGone;
            v.Noise -= onNoise;
            v.Welcomed -= onWelcomed;
            v.RoundChanged -= onRound;
            v.Refused -= onRefused;
            v.ShopTold -= onShop;
            v.Ended -= onEnded;
            v.RosterChanged -= onRoster;
        }

        /// arena.gd _ready's HUD: bound to the player's controls and this view, its pause button opening the pause menu.
        public void BindHud(IHud hud)
        {
            if (Hud != null && onPause != null)
                Hud.PausePressed -= onPause;
            Hud = hud;
            if (hud == null)
                return;
            onPause ??= OpenPause;
            hud.PausePressed += onPause;
            hud.Bind(Controls, this);
        }

        /// The player leaves for good: what still waits of the match's sounds is not heard while the lobby loads.
        public void Hush() => sounds.Drop();

        void OnDestroy()
        {
            keptPick.Write();               // (the match left before its round was over)
            if (Hud != null && onPause != null)
                Hud.PausePressed -= onPause;
            if (bound != null)
                Unsubscribe(bound);
            bound = null;
            boundClient = null;
            setup?.Leave();
            setup = null;
            zoneWall?.Dispose();
            zoneWall = null;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && Application.isPlaying)
                AppPaused();
        }

        // ------------------------------------------------------------------ the fighters

        /// The fighter of roster slot `slot` (made the first time it is asked for; null for no slot).
        public OnlineFighterView FighterAt(int slot)
        {
            if ((uint)slot >= Ids || slot == MatchProtocol.None)
                return null;
            return bySlot[slot] ??= new OnlineFighterView(Session, slot);
        }

        /// Made again from the roster this many times (a ROSTER, a WELCOME, a new view): OnlineNetView's roster follows it.
        public int RosterVersion { get; private set; }

        /// The fighters again from the roster: the player first, then everyone else in the roster's order; the team lists
        /// and the roster's marks (OnlineTeamView).
        public void RebuildFighters()
        {
            RosterVersion++;
            fighters.Clear();
            player = null;
            bot = null;
            MatchView v = View;
            if (v == null || !v.HasWelcome)
                return;
            int me = v.Slot;
            player = FighterAt(me);
            if (player != null)
                fighters.Add(player);
            for (int i = 0; i < v.RosterCount; i++)
            {
                int s = v.Player(i).Slot;
                if (s == me)
                    continue;
                OnlineFighterView f = FighterAt(s);
                if (f == null)
                    continue;
                fighters.Add(f);
                if (bot == null && !v.IsMate(s))
                    bot = f;
            }
            for (int i = 0; i < fighters.Count; i++)
                ((OnlineFighterView)fighters[i]).Refresh();
            RosterTeams();
        }

        void TellWelcomed(in MatchWelcomed w) => RebuildFighters();

        // a fighter nobody can name, put where a sound or a hit came from (a few of them in turn: the HUD's marks fade)
        OnlineFighterView Unseen(double x, double y, double z)
        {
            OnlineFighterView f = unseen[unseenNext] ??= new OnlineFighterView(Session, MatchProtocol.None);
            unseenNext = (unseenNext + 1) % UnseenCount;
            f.Place(x, y, z);
            return f;
        }

        // the gun in a fighter's hand (fighter.gd weapon(): the kill feed's and the revive line's)
        OnlineGun WeaponOf(OnlineFighterView f)
        {
            if (f == null)
                return null;
            if (f.IsPlayer)
                return Controls != null ? Controls.Gun : (View != null && View.HasMe ? OnlineGuns.Of(View.Me.Gun) : null);
            MatchClient c = Client;
            return c != null && c.Others.TryGet(f.Slot, out MatchShownFighter s) ? OnlineGuns.Of(s.Weapon) : null;
        }

        // ------------------------------------------------------------------ the round's flow

        /// ROUND (as it arrives): a new PREP, the FIGHT, the BREAK and the END as arena.gd and team_arena.gd show them;
        /// the 1 vs 1's picks kept for the cooldowns.
        public void TellRound(in MatchRoundInfo r)
        {
            bool had = hasPhase;
            MatchPhase was = phase;
            int wasRound = round;
            hasPhase = true;
            phase = r.Phase;
            round = r.Round;
            if (!TeamMode && r.Round > 0 && r.Gun < MatchProtocol.PickableCount)
                NotePick(RoundRules.PickRoundOf(r.Round), OnlineGuns.Of(r.Gun).Id);
            bool newRound = !had || r.Round != wasRound || r.NewRound;
            if (had && was == MatchPhase.Fight && r.Phase != MatchPhase.Fight)
            {
                double e = View != null ? View.FightElapsedS(RoomTick()) : double.NaN;
                if (!double.IsNaN(e) && e > 0)
                    matchTimeDone += e;
            }
            switch (r.Phase)
            {
                case MatchPhase.Prep:
                    if (newRound || was != MatchPhase.Prep)
                        StartPrep(in r, had && r.Round > 1);
                    else
                    {
                        PickChanged(in r);
                        // (back in the same PREP: the pick made while the line was down goes now)
                        if (pickOwed && sentGun >= 0 && sentRound == round)
                            SendPick(OnlineGuns.Of(sentGun).Id);
                    }
                    break;
                case MatchPhase.Fight:
                    if (had && r.Round != wasRound)
                        ResetRound(in r);           // (its PREP went by while the line was down)
                    if (newRound || was != MatchPhase.Fight)
                        StartFight(in r, had);
                    break;
                case MatchPhase.Break:
                    if (had && (was != MatchPhase.Break || newRound))
                        EndRound(in r, false);
                    break;
                case MatchPhase.End:
                case MatchPhase.Void:
                    if (had && was != MatchPhase.End && was != MatchPhase.Void)
                        EndRound(in r, true);
                    break;
            }
        }

        void NotePick(long pickRound, string id)
        {
            pickHistory[pickRound] = id;
            picks[(int)pickRound] = id;
        }

        // a new round's marks as its PREP sets them: everyone in again, nothing of the round before, the HUD's match_over off
        void ResetRound(in MatchRoundInfo r)
        {
            lastCount = 0;
            sentGun = -1;
            pickOwed = false;
            lastGun = r.Gun;
            Array.Clear(takenFrom, 0, Ids);
            Array.Clear(fallCounted, 0, Ids);
            fallDown = null;
            eliminatedBy = new GDict();
            oppOut = oppOutByMe = oppOutHeadshot = roundEnded = roundWon = bannerShown = false;
            oppOutCause = "";
            for (int i = 0; i < fighters.Count; i++)
                ((OnlineFighterView)fighters[i]).MarkUp();
            ResetSpectate();
            if (Hud != null)
                Hud.MatchOver = false;
        }

        // _next_round's mark and _start_prep: the round's marks, the pick, the first match's tips.
        void StartPrep(in MatchRoundInfo r, bool next)
        {
            pickPanel = false;
            ResetRound(in r);
            if (next)
                Mark(GStr.Format("round %d", (long)r.Round));
            pickNote = "";
            pickWaits = covered;
            if (!pickWaits)
                StartPick(in r, false);
            if (Hud != null && HudTips.Due(r.Round, ProfileMatches()))
                Hud.TipsTime = HudTips.SECONDS;
            Mark("prep started");
        }

        // the PREP's gun: the gun page (the other side's pick: the page to watch), or the line that says which it is. `waited`: only
        // now, because the match was under its cover (Covered)
        void StartPick(in MatchRoundInfo r, bool waited)
        {
            MatchView v = View;
            if (HasCounter)
                return;                             // (the guns are bought: OnlineArenaView.Shop.cs)
            float seconds = v != null ? (float)v.PhaseLeftS(RoomTick()) - 1f : 0f;
            OnlineGun forced = ForcedGun(in r);
            if (TeamMode)
            {
                pickNote = TEAM_PICK_NOTE;
                if (forced != null)
                    pickNote = "WEAPON: " + forced.Name;
                else if (Hud != null && seconds > 0f)
                {
                    pickPanel = true;
                    Hud.OpenWeaponPick(Pickable, RawLastPick(), seconds, onPicked ??= Picked);
                }
            }
            else if (forced != null)
                pickNote = "WEAPON: " + forced.Name;
            else if (r.Picker != MatchProtocol.None && v != null && v.HasWelcome)
            {
                if (waited && r.Gun < MatchProtocol.PickableCount)
                {
                    pickNote = PickedNote(in r, v);     // (picked meanwhile)
                    return;
                }
                RefreshCooldowns(in r);
                bool mine = r.Picker == v.Slot;
                bool firstPair = (r.Round - 1) / RoundRules.PICK_ROUNDS % 2 == 0;
                strip.Clear();
                strip.AddRange(RoundRules.PickerRows(LastRound(), firstPair == mine));
                if (mine)
                {
                    if (Hud != null && seconds > 0f)
                    {
                        pickPanel = true;
                        Hud.OpenWeaponPick(Pickable, PreselectedPick(), seconds, onPicked ??= Picked, cooldowns, strip);
                    }
                }
                else
                {
                    string name = v.NameOf(r.Picker);
                    pickNote = GStr.Format("%s IS PICKING THE WEAPON", name);
                    if (Hud != null && seconds > 0f)
                    {
                        pickPanel = true;
                        Hud.WatchWeaponPick(Pickable, seconds, name, cooldowns, strip);
                    }
                }
            }
            else
            {
                OnlineGun g = OnlineGuns.Of(r.Gun) ?? (v != null && v.HasMe ? OnlineGuns.Of(v.Me.Gun) : null);
                if (g != null && !g.Melee)
                    pickNote = "WEAPON: " + g.Name;
            }
        }

        /// The match is still under its cover (OnlineCurtain, told by the app): a round's gun page waits until the cover goes and
        /// opens then, with the time that is left, so that no finger on the dark cover picks a gun behind it.
        public bool Covered
        {
            get => covered;
            set
            {
                covered = value;
                if (value || !pickWaits)
                    return;
                pickWaits = false;
                MatchView v = View;
                if (v != null && v.HasRound && phase == MatchPhase.Prep)
                    StartPick(in v.Round, true);
            }
        }

        // The 1 vs 1's gun picked in this PREP (_apply_pick, as ROUND brings it): "<NAME> PICKED: <GUN>" when the other
        // side picked, nothing when the player did.
        void PickChanged(in MatchRoundInfo r)
        {
            MatchView v = View;
            if (TeamMode || v == null || !v.HasWelcome || r.Gun == lastGun)
                return;
            lastGun = r.Gun;
            RefreshCooldowns(in r);
            OnlineGun g = r.Gun < MatchProtocol.PickableCount ? OnlineGuns.Of(r.Gun) : null;
            if (g == null || r.Picker == MatchProtocol.None)
                return;
            pickNote = PickedNote(in r, v);
            Mark("weapon picked: " + g.Id);
        }

        // _apply_pick's line for a round's gun picked: the other side's pick; the player's own needs none
        static string PickedNote(in MatchRoundInfo r, MatchView v) =>
            r.Picker == v.Slot ? "" : GStr.Format("%s PICKED: %s", v.NameOf(r.Picker), OnlineGuns.Of(r.Gun).Name);

        // A room's fixed or drawn gun (WELCOME's GunMode): every fighter gets it, no panel.
        OnlineGun ForcedGun(in MatchRoundInfo r)
        {
            MatchView v = View;
            if (v == null || !v.HasWelcome || v.Welcome.GunMode == (byte)GunMode.Pick)
                return null;
            return OnlineGuns.Of(r.Gun != MatchProtocol.None ? r.Gun : v.Welcome.Gun);
        }

        // _start_fight: the first one this phone is in counts the match (round 1's, or a later one it came back into), a
        // pick panel still open closes, round 1's band, the go sound. A phone that first hears of the match in a fight (it
        // joined late) shows none of it.
        void StartFight(in MatchRoundInfo r, bool seenBefore)
        {
            pickOwed = false;
            if (!counted)
            {
                counted = true;
                if (Services.TryGet(out GameState game))
                    game.CountMatch(Mode);
            }
            Note(r.Round);                  // (arena.gd _start_fight: the session file's note)
            if (Hud != null && (pickPanel || !string.IsNullOrEmpty(Hud.WeaponPicking())))
                Hud.CloseWeaponPick();
            pickPanel = pickWaits = false;
            pickNote = "";
            fought = true;
            Mark("match started");
            if (!seenBefore)
                return;
            if (r.Round == 1)
                Hud?.ShowRoundBanner(1, MapName, RoundSub(1));
            Play("countdown_go", 0.0);
        }

        readonly RoundSounds sounds = new RoundSounds();

        // _end_round / _end_team_round: the pause closes, the HUD lets go and stops, the break's show and sounds (the
        // match's end: its band and stings come with the RESULT, right after: TellEnded), the 1 vs 1's banner.
        void EndRound(in MatchRoundInfo r, bool decided)
        {
            ClosePause();
            if (Hud != null)
            {
                Hud.MatchOver = true;
                Hud.ReleaseAll();
                if (pickPanel)
                    Hud.CloseWeaponPick();
            }
            pickPanel = pickWaits = false;
            int mine = ScorePlayer, theirs = ScoreBot;
            Note(r.Round + 1);              // (arena.gd _end_round: the score so far, the round to play on)
            MatchView v = View;
            int myTeam = v != null ? v.Team : -1;
            bool draw = r.LastWinner == MatchProtocol.Draw || r.LastWinner == MatchProtocol.None;
            bool won = !draw && r.LastWinner == myTeam;
            if (!decided)
            {
                Mark("round over");
                Hud?.ShowBreak(draw ? "DRAW" : (won ? "ROUND WON" : "ROUND LOST"), mine, theirs, draw ? 0 : (won ? 1 : -1), r.Round + 1,
                    MapName, RoundSub(r.Round + 1));
            }
            roundEnded = true;
            roundWon = won;
            SoloBanner();
            keptPick.Write();               // (nobody moves now)
            if (!decided)
                sounds.RoundOver(draw ? 0 : won ? 1 : -1, false, RoundSub(r.Round + 1) != "");
        }

        // arena.gd _end_round's banner (the 1 vs 1): the player's kill of the opponent, or the line of an opponent gone by
        // itself, once the round is the player's and its last DOWN is told
        void SoloBanner()
        {
            if (TeamMode || bannerShown || !roundEnded || !roundWon || !oppOut || Hud == null || bot == null)
                return;
            bannerShown = true;
            if (oppOutByMe)
                Hud.KillBanner(bot.DisplayName, oppOutHeadshot);
            else if (oppOutCause == "zone" || oppOutCause == "fall" || oppOutCause == "self")
                Hud.OutBanner(bot.DisplayName, oppOutCause);
        }

        /// player.gd victory_cam: the match is won and the player's model plays its victory pose (arena.gd and
        /// team_arena.gd _conclude: a team's only with the player alive and not knocked); the camera holds its turn.
        public bool VictoryCam { get; private set; }

        // _conclude's last lines: the winner's pose and camera
        void Conclude(bool won)
        {
            if (won && (!TeamMode || (player != null && player.Alive && !player.Knocked)))
                VictoryCam = true;
        }

        /// RESULT (MatchView.Ended; once): the deciding round's show as arena.gd _end_round and team_arena.gd
        /// _end_team_round give a decided match, or the other side's leaving (see the file's head: THE END). The room's
        /// numbers are the tables' from here on.
        public void TellEnded(in MatchEnded e)
        {
            if (endTold)
                return;
            endTold = true;
            ClosePause();
            if (Hud != null)
            {
                Hud.MatchOver = true;
                Hud.ReleaseAll();
                if (pickPanel)
                    Hud.CloseWeaponPick();
            }
            pickPanel = pickWaits = false;
            if (e.Void)
            {
                Mark("match over: void");
                return;                     // (nobody wins: OnlineEnd's words, MATCH CALLED OFF)
            }
            bool draw = e.Draw;
            bool won = e.Won && !draw;
            Mark("match over: " + (draw ? "draw" : (won ? "won" : "lost")));
            if (e.Reason != ResultReason.OtherSideLeft)
                Conclude(won);
            string line = GStr.Format("%d  -  %d", (long)ScorePlayer, (long)ScoreBot);
            if (e.Reason == ResultReason.OtherSideLeft)
            {
                if (!won || !counted)
                    return;                 // (this side left: nothing to show it; before the first fight: OnlineEnd's
                                            // OPPONENT LEFT, THE MATCH DID NOT START)
                // _on_net_ended's forfeit: the match is ours (the 1 vs 1's remote dies of it: _end_round's VICTORY!)
                forfeit = true;
                Conclude(true);
                if (!TeamMode)
                {
                    Hud?.ShowResult("VICTORY!", line);
                    sounds.RoundOver(1, true, false);
                }
                Hud?.ShowCenter("OPPONENT LEFT", 2.5f, Color.white, 80, "YOU WIN");
                return;
            }
            // the rounds decided it: the deciding round's winner is ROUND's last winner
            MatchView v = View;
            byte roundWinner = v != null && v.HasRound ? v.Round.LastWinner : MatchProtocol.None;
            bool roundDraw = roundWinner == MatchProtocol.Draw || roundWinner == MatchProtocol.None;
            bool roundMine = !roundDraw && v != null && v.HasWelcome && roundWinner == v.Team;
            if (TimedOut())
            {
                string who = roundMine ? (player != null ? player.DisplayName : "") : (bot != null ? bot.DisplayName : "");
                string sub = TeamMode ? (roundDraw ? "DRAW" : (roundMine ? "YOUR TEAM HAS MORE HP" : "THE OTHER TEAM HAS MORE HP"))
                    : (roundDraw ? "DRAW" : "HIGHER HP WINS: " + who);
                Hud?.ShowResult("TIME UP", sub + "    " + line, 0f);
            }
            else if (!TeamMode && !roundDraw && !roundMine && player != null && !player.Alive)
                Hud?.ShowResult("DEFEAT", "ELIMINATED " + HowDown() + "    " + line);
            else if (draw)
                Hud?.ShowResult("DRAW", line);
            else if (won)
                Hud?.ShowResult("VICTORY!", line);
            else
                Hud?.ShowResult("DEFEAT", line);
            sounds.RoundOver(draw ? 0 : won ? 1 : -1, true, false, !TimedOut());
        }

        // the deciding round ended on the fight's clock (_timeout): its time ran out and two sides or more still had
        // someone up (an elimination leaves one side at most, whenever its settling ended). A side is a team in the
        // team modes and a fighter's own slot in the 1 vs 1, whose fighters have no team (-1 each).
        bool TimedOut()
        {
            if (!HasRound || Elapsed < RoundRules.FightTime(Stage2()) - 0.1)
                return false;
            bool seen = false;
            int first = 0;
            for (int i = 0; i < fighters.Count; i++)
            {
                var f = (OnlineFighterView)fighters[i];
                if (!f.Alive || f.Knocked)
                    continue;
                int side = TeamMode ? f.Team : f.Slot;
                if (!seen)
                {
                    seen = true;
                    first = side;
                }
                else if (side != first)
                    return true;
            }
            return false;
        }

        // _how_down(player, killer): how the player went down, for the ELIMINATED line (ELIMINATED BY's cause and name;
        // without them, by the opponent)
        string HowDown()
        {
            switch (GV.Str(eliminatedBy.Get("cause", "gun")))
            {
                case "fall":
                    return "in a fall";
                case "self":
                    return "by your own frag";
                case "zone":
                case "bleed":
                    return "in the flood";
            }
            string name = GV.Str(eliminatedBy.Get("name", ""));
            return "by " + (name.Length > 0 ? name : (bot != null ? bot.DisplayName : ""));
        }

        // the countdown's beeps in the PREP's last 3 s, once a whole second (the HUD draws the count)
        void PrepBeeps(double prepLeft)
        {
            long n = GMath.Ceili(prepLeft);
            if (prepLeft <= 3.0 && n > 0 && n != lastCount)
            {
                lastCount = (int)n;
                Play("countdown_beep", -2.0);
            }
        }

        // _update_zone's state, warning and line (the team modes'), the flood round its circle once fought
        void UpdateZone(MatchView v, double tick)
        {
            if (!v.ZoneAt(tick, out zoneX, out zoneZ, out zoneR))
                return;
            double e = v.FightElapsedS(tick);
            bool closes = v.Round.ZoneCloses && !double.IsNaN(e);
            string state = "stationary";
            if (closes && e >= RoundRules.STAGE1_S)
                state = RoundRules.ZoneT(e, Stage2()) >= 1.0 ? "closed" : "shrinking";
            bool quiet = QuietStageChange();
            bool fight = v.Phase == MatchPhase.Fight;
            zoneWarning = fight && closes ? ArenaRules.ZoneWarning(e, quiet) : "";
            sounds.Flood(zoneWarning.Length != 0, RoundRules.STAGE1_S - e);
            if (fight && closes && zoneState == "stationary" && state != "stationary" && e < RoundRules.STAGE1_S + 2.0)
                Play(WaterSounds.HORN, WaterSounds.HORN_DB);        // (not for who comes back into a round whose flood came long ago)
            zoneState = state;
            if (fought && zoneWall != null)
            {
                zoneWall.Visible = true;
                zoneWall.Place(GodotSpace.ToUnity(new GVec3((float)zoneX, 0f, (float)zoneZ)), (float)zoneR);
            }
        }

        double Stage2()
        {
            MatchView v = View;
            if (v != null && v.HasRound && v.Round.Stage2S > 0)
                return v.Round.Stage2S;
            return RoomMode == MatchMode.Squad ? RoundRules.SQUAD_STAGE2_S : RoundRules.STAGE2_S;
        }

        /// arena.gd last_round(): the round the match ends with at the latest.
        public int LastRound() => (int)ArenaRules.LastRound(RoundsToWin);

        // arena.gd round_sub(r): FINAL ROUND, MATCH POINT! or ""
        string RoundSub(int r) => RoundRules.RoundSub(r, LastRound(), ScorePlayer, ScoreBot, RoundsToWin);

        // ------------------------------------------------------------------ the pick

        // the player's pick (or the panel's time out): last_pick kept (KeptPick), PICK to the room (team_arena.gd and arena.gd
        // _on_weapon_picked)
        void Picked(string id)
        {
            pickPanel = false;
            if (TeamMode)
                id = Array.IndexOf(Pickable, id) >= 0 ? id : OnlineGuns.DEFAULT_PICK;
            else
                id = LegalPick(OnlineGuns.Of(id) != null ? id : OnlineGuns.DEFAULT_PICK);
            keptPick.Set(id);
            SendPick(id);
        }

        /// PICK `id` to the room (its weapon index); false when nothing went (no socket, not a pickable gun).
        public bool SendPick(string id)
        {
            int gun = OnlineGuns.IndexOf(id);
            MatchClient c = Client;
            if (gun < 0 || gun >= MatchProtocol.PickableCount || c == null)
                return false;
            sentRound = round;
            sentGun = gun;
            bool sent = c.Socket.SendPick((byte)gun);
            pickOwed = !sent;
            return sent;
        }

        /// ERROR (as it arrives): about a PICK, BAD_PICK opens the panel again on the first gun the room allows, for the
        /// PREP left; NOT_NOW closes it.
        public void TellRefused(in MatchRefused e)
        {
            if (e.About != ClientMsg.Pick)
                return;
            int wasSent = sentGun;
            sentGun = -1;
            pickOwed = false;
            if (ShopRefused() || Hud == null)
                return;
            MatchView v = View;
            if (e.Code == MatchErrorCode.NotNow)
            {
                if (pickPanel)
                    Hud.CloseWeaponPick();
                pickPanel = false;
                return;
            }
            if (e.Code != MatchErrorCode.BadPick || v == null || !v.HasRound || v.Phase != MatchPhase.Prep)
                return;
            float seconds = (float)v.PhaseLeftS(RoomTick()) - 1f;
            if (seconds <= 0.5f)
                return;
            string again = LegalPick(wasSent >= 0 ? OnlineGuns.Of(wasSent).Id : LastPick());
            pickPanel = true;
            if (TeamMode)
                Hud.OpenWeaponPick(Pickable, again, seconds, onPicked ??= Picked);
            else
            {
                RefreshCooldowns(in v.Round);
                Hud.OpenWeaponPick(Pickable, again, seconds, onPicked ??= Picked, cooldowns, strip);
            }
        }

        // Game.settings.last_pick as saved (team_arena.gd opens the panel on it as it is)
        static string RawLastPick() =>
            Services.TryGet(out GameState game) ? GV.Str(game.Settings.Get("last_pick", OnlineGuns.DEFAULT_PICK)) : OnlineGuns.DEFAULT_PICK;

        // last_pick when it is a pickable gun, else DEFAULT_PICK
        static string LastPick()
        {
            string id = RawLastPick();
            return Array.IndexOf(Pickable, id) >= 0 ? id : OnlineGuns.DEFAULT_PICK;
        }

        // the guns on cooldown at this round's pick (the 1 vs 1): the picks seen, and the room's mask for what it does not
        // allow that this phone did not see picked (a phone that came back: one round left, the least it can be)
        void RefreshCooldowns(in MatchRoundInfo r)
        {
            cooldowns.Clear();
            if (TeamMode)
                return;
            foreach (KeyValuePair<string, long> kv in RoundRules.Cooldowns(Pickable, r.Round, pickHistory))
                cooldowns[kv.Key] = (int)kv.Value;
            if (r.PickMask == 0)
                return;
            for (int i = 0; i < Pickable.Length; i++)
            {
                if (!r.MayPick(i) && !cooldowns.ContainsKey(Pickable[i]))
                    cooldowns[Pickable[i]] = 1;
            }
        }

        // ------------------------------------------------------------------ the events

        /// SHOT: another's as remote_fighter.gd remote_shot draws it, yours as fighter.gd perform_shot does (see the file's
        /// head).
        public void TellShot(in MatchShot e)
        {
            OnlineGun d = OnlineGuns.Of(e.Weapon);
            if (d == null)
                return;
            Vector3 end = U(e.X, e.Y, e.Z);
            if (e.Mine)
            {
                OwnShot(in e, d, end);
                return;
            }
            OnlineFighterView f = FighterAt(e.Shooter);
            if (f == null)
                return;
            f.Refresh();
            if (!f.Alive)
                return;
            Vector3 muzzle = f.MuzzlePosition;
            f.Shots++;                      // (OnlineFighters: his drawn body comes to his aim)
            f.Model?.OnFire();              // (remote_shot: the model's kick, OnlineFighters' puppet)
            if (d.Melee)
                return;                      // (remote_shot: the fists show nothing more)
            Effects.Tracer(this, muzzle, end, View == null || !View.IsMate(e.Shooter));
            if (e.What == ShotWhat.Map || e.What == ShotWhat.Wall)
            {
                Vector3 normal = SurfaceAt(muzzle, end, out Collider col);
                Effects.Impact(this, end, normal, muzzle, d.Pellets > 1);
                if (d.Pellets > 1)
                    Effects.BlastCloud(this, end, normal, end);
                Effects.ImpactSound(this, end, col);
            }
            NearMiss(f, end, e.What == ShotWhat.Fighter);
            Effects.MuzzleFlash(this, muzzle, f.AimForward, Effects.FlashOf(d.Class), f.Model, true);
            PlayAt(d.Sound, muzzle, 2.0, d.Pitch * UnityEngine.Random.Range(0.95f, 1.05f), 120.0);
            Gunshot(f);
        }

        /// Your own shot on the input tick it goes out on (MatchClient.ShotPredicted; the tests may call it): its kick at once,
        /// so that the next tick's aim has what it keeps of it (the room counts it there: combat.js applyRecoil); the rest is
        /// drawn by this frame's Step, once the fighter is where the frame has it.
        public void TellPredicted(in MatchOwnShot s)
        {
            if (OnlineGuns.Of(s.Weapon) == null)
                return;
            ref OwnShown o = ref ownShown[s.Id % ownShown.Length];
            if (!o.Waits)
                ownWaiting++;
            o.Shot = s;
            o.Waits = true;
            o.Kept = 0;
            o.Spread = Controls != null ? Controls.CurrentSpread() : 0.0;   // (before this shot's own bloom)
            o.Scoped = Controls != null && Controls.LooksThrough;
            if (Controls == null)
                return;
            double pitch = Session.Wish.Pitch;
            Controls.OwnShot(s.Weapon, AppSeconds());
            o.Kept = Session.Wish.Pitch - pitch;
            Client.Input.Pitch += o.Kept;
        }

        /// One of those the room never made (MatchClient.ShotRefused; the tests may call it): nothing of it is left but what its
        /// kick put into the aim, and that goes again as a kick settles. (The kick on the view is the prediction's: gone with it.)
        public void TellRefusedShot(in MatchOwnShot s)
        {
            ref readonly OwnShown o = ref ownShown[s.Id % ownShown.Length];
            if (o.Shot.Id != s.Id)
                return;
            takeBack += o.Kept;
            takeBackRound = Client.RoundResets;
        }

        void TakeKicksBack(float delta)
        {
            if (takeBack == 0)
                return;
            if (takeBackRound != Client.RoundResets)
            {
                takeBack = 0;                // (a new round's aim is its own)
                return;
            }
            double part = takeBack < 1e-4 ? takeBack : takeBack * (1.0 - Math.Exp(-KICK_BACK * delta));
            takeBack -= part;
            Session.Wish.Pitch = GMath.Clampf(Session.Wish.Pitch - part, GMath.DegToRad(PlayerCamera.PITCH_MIN),
                GMath.DegToRad(PlayerCamera.PITCH_MAX));
        }

        void DrawOwnShots()
        {
            for (int i = 0; ownWaiting > 0 && i < ownShown.Length; i++)
            {
                if (ownShown[i].Waits)
                    DrawOwnShot(ref ownShown[i]);
            }
        }

        // perform_shot's and _melee's drawing of your own shot as far as it is the shooter's alone: whom it met is the room's to
        // say. Its bullet goes down the middle of its cone here (the room draws the spread: no nearer guess of the true end), a
        // shotgun's other pellets where their marks will be (OtherPellets). A wall with nobody before it answers in the same picture
        // (WallAnswers): its dust and its sound do not wait for the room.
        void DrawOwnShot(ref OwnShown o)
        {
            o.Waits = false;
            ownWaiting--;
            OnlineGun d = OnlineGuns.Of(o.Shot.Weapon);
            OnlineFighterView me = Me;
            if (me == null)
                return;
            if (d.Melee)
            {
                Swing(me);
                return;
            }
            o.Muzzle = me.MuzzleNow;
            o.Aim = me.AimForward;
            o.Eye = ShotLine(true, in o.Shot.Line, me, ref o.Aim);
            o.Pellets = pelletRng.State;
            o.Dusted = false;
            float reach = Reach(d);
            GVec3 cone = GodotSpace.ToGodot(o.Aim);
            for (int i = 0; i < d.Pellets; i++)
            {
                Vector3 dir = i == 0 ? o.Aim : GodotSpace.ToUnity(Weapons.SpreadDir(cone, o.Spread, pelletRng));
                if (i % 3 != 0)
                    continue;
                bool met = Pellet(o.Eye, dir, o.Muzzle, reach, out RaycastHit at, out Vector3 end);
                Effects.Tracer(this, o.Muzzle, end);
                if (i == 0)
                    o.Dusted = met && WallAnswers(d, o.Eye, o.Muzzle, end, o.Spread, in at);
                else if (o.Dusted && met && at.collider.GetComponentInParent<ShieldWall>() == null)
                    Effects.ImpactDust(this, end, at.normal, o.Muzzle, true);
            }
            Fire(me, d, o.Muzzle, o.Scoped);
        }

        // The middle of your shot's cone met the map at `at`, and nobody alive who is seen stands in the cone before it: what it throws
        // up there and its sound now, in the picture of the flash. False: that waits for the room's word (a shield wall; somebody in the
        // way, whom only the room can say it hit or missed).
        bool WallAnswers(OnlineGun d, Vector3 eye, Vector3 muzzle, Vector3 end, double spread, in RaycastHit at)
        {
            if (at.collider.GetComponentInParent<ShieldWall>() != null)
                return false;
            float opens = Mathf.Tan((float)spread * Mathf.Deg2Rad);
            for (int i = 0; i < fighters.Count; i++)
                if (fighters[i] is OnlineFighterView f && f != player && f.Shown && f.Alive && (InTheCone(f, eye, end, opens) || InTheCone(f, muzzle, end, opens)))
                    return false;
            bool many = d.Pellets > 1;
            Effects.ImpactDust(this, end, at.normal, muzzle, many);
            if (many)
                Effects.BlastCloud(this, end, at.normal, end);
            Effects.ImpactSound(this, end, at.collider);
            return true;
        }

        // Whether fighter `f` as he is drawn stands in the cone from `from` to `end` that opens by `opens` a metre, or so near it
        // (ASIDE_M) that the room may have him in it.
        static bool InTheCone(OnlineFighterView f, Vector3 from, Vector3 end, float opens)
        {
            Vector3 line = end - from, top = f.HeadPosition, foot = f.FeetMiddle;
            float len = line.magnitude;
            if (len < 0.01f)
                return false;
            line /= len;
            for (int k = 0; k <= BODY_STEPS; k++)
            {
                Vector3 p = Vector3.LerpUnclamped(foot, top, (float)k / BODY_STEPS) - from;
                float along = Vector3.Dot(p, line);
                if (along > 0f && along < len + BODY_M && (p - line * along).magnitude < BODY_M + ASIDE_M + opens * along)
                    return true;
            }
            return false;
        }

        OnlineFighterView Me => player ?? FighterAt(View != null ? View.Slot : -1);

        static float Reach(OnlineGun d) => (float)(Weapons.Def(d.Id).Range * 1.6);

        // the shooter's own half of perform_shot: the model's kick, the flash, the sound
        void Fire(OnlineFighterView me, OnlineGun d, Vector3 muzzle, bool scoped)
        {
            me.Model?.OnFire();
            if (!scoped)                                       // (as FighterBase.PerformShot: none through a scope)
                Effects.MuzzleFlash(this, muzzle, me.AimForward, Effects.FlashOf(d.Class), me.Model);
            Play(d.Sound, -1.0, d.Pitch * UnityEngine.Random.Range(0.96f, 1.04f));
        }

        // and of _melee: the jab and its swish
        void Swing(OnlineFighterView me)
        {
            me.Model?.OnPunch();
            PlayAt("punch_swish", me.Position, -8.0, UnityEngine.Random.Range(0.95f, 1.08f));
        }

        // Your own shot as the room made it (the SHOT, Mine): what it met, and where. Everything else of it was shown on its own
        // tick (DrawOwnShot), or is drawn now if it was not: once, whichever it is.
        void OwnShot(in MatchShot e, OnlineGun d, Vector3 end)
        {
            shots++;
            if (headTick == e.Tick || bodyTick == e.Tick)   // (_after_shot: one that took HP, whichever pellet; the HITs come first)
                shotHits++;
            OnlineFighterView me = Me;
            me?.Refresh();
            uint seq = 0;
            MatchOwnShot ahead = default;
            bool shown = Client != null && Client.TakeShown(in e, out seq, out ahead);
            int k = shown ? ahead.Id % ownShown.Length : 0;
            shown = shown && ownShown[k].Shot.Id == ahead.Id;       // (told to a view before this one: nobody drew it)
            if (shown && ownShown[k].Waits)
                DrawOwnShot(ref ownShown[k]);
            Vector3 aim = me != null ? me.AimForward : Vector3.forward;     // (before this shot's own kick)
            double spread = Controls != null ? Controls.CurrentSpread() : 0.0;
            bool scoped = Controls != null && Controls.LooksThrough;
            if (!shown)
                Controls?.OwnShot(e.Weapon, AppSeconds());
            if (me == null)
                return;
            me.Refresh();
            bool head = e.What == ShotWhat.Fighter && MarkIsHead(e.Tick, end);
            if (d.Melee)
            {
                if (e.What == ShotWhat.Fighter)
                    Effects.HitSpark(this, end, (me.HeadPosition - end).normalized, head, true);
                if (!shown)
                    Swing(me);
                if (e.What == ShotWhat.Fighter)
                    PlayAt("punch_hit", end, -4.0, UnityEngine.Random.Range(0.95f, 1.05f));
                return;
            }
            // (from where it left the gun: by now the player has walked on)
            Vector3 muzzle = shown ? ownShown[k].Muzzle : me.MuzzlePosition;
            if (!shown)
                Effects.Tracer(this, muzzle, end);
            Vector3 back = (muzzle - end).normalized;
            bool dusted = shown && ownShown[k].Dusted;
            var blast = new Effects.Blast();
            switch (e.What)
            {
                case ShotWhat.Fighter:
                    Effects.HitSpark(this, end, back, head, true);
                    break;
                case ShotWhat.Wall:
                    Effects.ShieldHit(this, end, back);
                    break;
                case ShotWhat.Map:
                    Vector3 normal = SurfaceAt(muzzle, end, out Collider col);
                    if (dusted)
                    {
                        Effects.ImpactHole(this, end, normal);
                        break;
                    }
                    Effects.Impact(this, end, normal, muzzle, d.Pellets > 1);
                    blast.Add(end, normal);
                    Effects.ImpactSound(this, end, col);
                    break;
            }
            if (shown)
            {
                ref readonly OwnShown o = ref ownShown[k];
                ulong next = pelletRng.State;
                pelletRng.State = o.Pellets;
                OtherPellets(in e, d, o.Eye, muzzle, o.Aim, o.Spread, false, dusted, ref blast);
                pelletRng.State = next;
                return;
            }
            MatchShotLine line = default;
            bool known = Client?.Own.Prediction?.ShotAt(seq, out line) ?? false;
            Vector3 eye = ShotLine(known, in line, me, ref aim);
            OtherPellets(in e, d, eye, muzzle, aim, spread, true, false, ref blast);
            Fire(me, d, muzzle, scoped);
        }

        // perform_shot's other pellets: a SHOT tells the first one's end alone, so your shotgun's others are drawn where
        // this phone's own cone round the shot's line lands them (every third's tracer unless it was shown already, each one's
        // mark). A picture only: whom they hit and for how much is the room's (HIT). A fighter this shot's HITs name stops those
        // that pass through it. `dusted`: the wall answered already, only their holes are left to come; else its one cloud comes now,
        // with `blast` the first pellet's part of it.
        void OtherPellets(in MatchShot e, OnlineGun d, Vector3 eye, Vector3 muzzle, Vector3 aim, double spread, bool tracers, bool dusted,
            ref Effects.Blast blast)
        {
            OnlineFighterView f = headTick == e.Tick || bodyTick == e.Tick ? FighterAt(hitSlot) : null;
            GVec3 cone = GodotSpace.ToGodot(aim);
            float reach = Reach(d);
            for (int i = 1; i < d.Pellets; i++)
            {
                Vector3 dir = GodotSpace.ToUnity(Weapons.SpreadDir(cone, spread, pelletRng));
                bool met = Pellet(eye, dir, muzzle, reach, out RaycastHit at, out Vector3 end);
                bool head = false;
                bool body = f != null && OnBody(f, muzzle, ref end, out head);
                if (tracers && i % 3 == 0)
                    Effects.Tracer(this, muzzle, end);
                if (body)
                    Effects.HitSpark(this, end, -dir, head && headTick == e.Tick, true);
                else if (met && at.collider.GetComponentInParent<ShieldWall>() != null)
                    Effects.ShieldHit(this, end, at.normal);
                else if (met && dusted)
                    Effects.ImpactHole(this, end, at.normal);
                else if (met)
                {
                    Effects.Impact(this, end, at.normal, muzzle, true);
                    blast.Add(end, at.normal);
                }
            }
            if (d.Pellets > 1 && !dusted)
                blast.Cloud(this);
        }

        // where a pellet that starts at `eye` along `dir` ends on the map or a wall (`at`), or at its reach (false); cover
        // between the gun and that point stops it
        static bool Pellet(Vector3 eye, Vector3 dir, Vector3 muzzle, float reach, out RaycastHit at, out Vector3 end)
        {
            bool met = Physics.Raycast(eye, dir, out at, reach, Layers.CamMask, QueryTriggerInteraction.Ignore);
            end = met ? at.point : eye + dir * reach;
            Vector3 toEnd = end - muzzle;
            float md = toEnd.magnitude;
            if (met && md > 0.3f && Physics.Raycast(muzzle, toEnd / md, out RaycastHit cover, md - 0.12f, Layers.CamMask,
                QueryTriggerInteraction.Ignore) && cover.collider != at.collider)
            {
                at = cover;
                end = cover.point;
            }
            return met;
        }

        // The line your shot goes along in the room (combat.js aimRig): its start, on the view's line level with the eye
        // (what stands between the camera and the player stops nothing), and its direction, `aim`. It is the line of the
        // shot's own input tick, `s` (MatchPrediction.ShotAt): the room's word of the shot comes a round trip later, and since
        // then you turned, walked on and the recoil is another. Without that tick (`known`): along the aim and the view of now.
        Vector3 ShotLine(bool known, in MatchShotLine s, OnlineFighterView me, ref Vector3 aim)
        {
            Vector3 at = me.Position, cam = default;
            bool seen = false;
            OnlineCamera view = Controls != null ? Controls.Eye : null;
            if (known && view != null && view.ShotLine(in s, out cam, out Vector3 along))
            {
                seen = true;
                aim = along;
                at = GodotSpace.ToUnity(s.At);
            }
            else if (Controls != null && Controls.ViewCamera != null)
            {
                seen = true;
                cam = Controls.ViewCamera.transform.position;
            }
            at += Vector3.up * me.EyeHeight;
            return seen ? cam + aim * Mathf.Max(Vector3.Dot(at - cam, aim), 0f) : at;
        }

        // Whether the line from `from` to `end` meets fighter `f` as it is drawn (BODY_M round its axis, feet to head; the
        // head HEAD_MARK_M round its middle): then `end` is where, and `head` whether at the head.
        static bool OnBody(OnlineFighterView f, Vector3 from, ref Vector3 end, out bool head)
        {
            head = false;
            Vector3 line = end - from;
            float len = line.magnitude;
            if (len < 0.01f)
                return false;
            line /= len;
            Vector3 top = f.HeadPosition, foot = f.FeetMiddle;
            float best = float.PositiveInfinity;
            Vector3 at = end;
            for (int k = BODY_STEPS; k >= 0; k--)
            {
                Vector3 p = Vector3.LerpUnclamped(foot, top, (float)k / BODY_STEPS);
                float along = Vector3.Dot(p - from, line);
                if (along <= 0f || along > len)
                    continue;                // (behind the gun, or behind what the pellet met)
                float off = Vector3.Distance(from + line * along, p);
                if (off >= best || off > (k == BODY_STEPS ? HEAD_MARK_M : BODY_M))
                    continue;
                best = off;
                at = from + line * Mathf.Max(along - HEAD_MARK_M, 0f);
                head = k == BODY_STEPS;
            }
            if (float.IsPositiveInfinity(best))
                return false;
            end = at;
            return true;
        }

        // hit_spark's zone == "head" for the point your shot met a fighter at: the SHOT says only that it met one, its HITs
        // are told just before it, on the same tick, the head's part and the body's apart (a hit that took nothing has
        // none: a body's mark). A shell with both: by the height its first pellet, the one the SHOT tells, came in at.
        bool MarkIsHead(uint tick, Vector3 end)
        {
            if (headTick != tick)
                return false;
            if (bodyTick != tick)
                return true;
            OnlineFighterView f = FighterAt(hitSlot);
            return f != null && end.y >= f.HeadPosition.y - HEAD_MARK_M;
        }

        // fighter.gd _near_miss / whiz_point: a shot whose line passes the player's head 0.25 .. 1.5 m away, 2 m or more
        // from where it was fired, whizzes there (not the shot that met the player)
        void NearMiss(OnlineFighterView shooter, Vector3 end, bool metFighter)
        {
            OnlineFighterView me = player;
            if (me == null || !me.Alive)
                return;
            if (metFighter && Vector3.Distance(end, me.ChestPosition) < 1.0f)
                return;                      // (the shot met the player: a HURT, no whiz)
            Vector3 from = shooter.HeadPosition;
            Vector3 dir = end - from;
            float len = dir.magnitude;
            if (len < 0.01f)
                return;
            dir /= len;
            Vector3 head = me.HeadPosition;
            float along = Vector3.Dot(head - from, dir);
            if (along < 2f)
                return;
            Vector3 closest = from + dir * along;
            float dist = Vector3.Distance(closest, head);
            if (dist <= 1.5f && dist > 0.25f)
                PlayAt("bullet_whiz", closest, -6.0, UnityEngine.Random.Range(0.92f, 1.1f), 30.0);
        }

        // on_gunshot: another's shot shows it (reveal) and marks it (the minimap): arena.gd's for anyone but the player,
        // team_arena.gd's for the other team
        void Gunshot(OnlineFighterView f)
        {
            if (Hud == null || f == null || (TeamMode ? IsAlly(f) : f.IsPlayer))
                return;
            Hud.Reveal(f, SHOT_REVEAL_S);
            Hud.ShotHeard(f);
        }

        /// on_footstep for a fighter the room shows (OnlineFighters: its run's step): it shows for a moment (reveal) and its
        /// footprints mark the minimap, arena.gd's for anyone but the player, team_arena.gd's for the other team only.
        public void Footstep(OnlineFighterView f)
        {
            if (Hud == null || f == null || (TeamMode ? IsAlly(f) : f.IsPlayer))
                return;
            Hud.Reveal(f, STEP_REVEAL_S);
            Hud.Footstep(f);
        }

        // Where a shot's line meets the map or a wall at its end: the surface's normal and collider (straight back along
        // the shot when no collider is there).
        static Vector3 SurfaceAt(Vector3 from, Vector3 end, out Collider col)
        {
            Vector3 d = end - from;
            float len = d.magnitude;
            col = null;
            if (len < 0.01f)
                return Vector3.up;
            d /= len;
            if (Physics.Raycast(from, d, out RaycastHit hit, len + 0.3f, Layers.CamMask, QueryTriggerInteraction.Ignore)
                && Vector3.Distance(hit.point, end) < 0.6f)
            {
                col = hit.collider;
                return hit.normal;
            }
            return -d;
        }

        /// HIT (yours, as it arrives): hit_landed for the HUD, once a part (the head's, the body's), the kill with the last.
        public void TellHit(in MatchHit e)
        {
            if (e.Wall)
                return;                      // (a wall's: the shield's own flash, from its WALL_HP)
            if (e.Headshot)
            {
                headshots++;
                headTick = e.Tick;
            }
            else
                bodyTick = e.Tick;
            hitSlot = e.Victim;
            OnlineFighterView f = FighterAt(e.Victim);
            if (f == null)
                return;
            f.Refresh();
            if (e.Damage > 0.0)
                f.Model?.PlayHit();          // (remote_fighter.gd take_damage: the flinch)
            Vector3 pos = e.Headshot ? f.HeadPosition : f.ChestPosition;
            Controls?.TellHit(f, (float)e.Damage, e.Headshot, pos, e.Killed);
        }

        /// HURT (yours, as it arrives): damaged for the HUD, from the attacker (or where the room says it came from).
        public void TellHurt(in MatchHurt e)
        {
            taken += e.Damage;
            OnlineFighterView me = player;
            Vector3 at = me != null ? me.Position : Vector3.zero;
            if (!e.HasSource)
            {
                Controls?.TellDamaged((float)e.Damage, at, false, null);
                return;
            }
            if (e.From != MatchProtocol.None)
                takenFrom[e.From] += e.Damage;
            // fighter.gd take_damage's flinch: still up after it (YOUR STATE came with it; a knocked one's has none)
            MatchView v = View;
            if (e.Damage > 0.0 && v != null && v.HasMe && v.Me.Alive && !v.Me.Knocked)
                me?.Model?.PlayHit();
            OnlineFighterView by = FighterAt(e.From);
            Vector3 from;
            if (by != null && by.Shown && e.Cause != HurtCause.Frag)
                from = by.Position;
            else
            {
                float far = e.Cause == HurtCause.Frag ? FRAG_FROM_M : HIDDEN_FROM_M;
                GVec3 g = GodotSpace.ToGodot(at);
                double x = g.x - Math.Sin(e.Dir) * far, z = g.z - Math.Cos(e.Dir) * far;
                from = U(x, g.y, z);
                by ??= Unseen(x, g.y, z);
            }
            Controls?.TellDamaged((float)e.Damage, from, e.Zone == WolfArena.Net.Protocol.Match.HitZone.Head, by);   // (not Game's HitZone component)
        }

        /// DOWN: the kill feed, the banners, the fighter's mark and its elimination's burst (see the file's head).
        public void TellDown(in MatchDown e)
        {
            OnlineFighterView victim = FighterAt(e.Victim);
            if (victim == null)
                return;
            victim.Refresh();
            string cause = Cause(in e);
            // who did it as the Godot game names it: its own frag is the victim's; nobody is null
            OnlineFighterView by = e.ByNobody ? (cause == "self" ? victim : null) : FighterAt(e.By);
            bool enemy = by != null && by != victim && (!TeamMode || by.Team != victim.Team);
            if (e.Knocked && !e.Out)
            {
                // team_arena.gd _apply_knock
                victim.MarkKnocked(true);
                if (victim.IsPlayer)
                {
                    fallDown = FallRow(cause, by == victim ? null : by, e.Weapon);
                    Array.Copy(takenFrom, fallCounted, Ids);
                }
                if (victim.IsPlayer || (player != null && victim.Team == player.Team))
                    sounds.Down(victim.IsPlayer);
                if (enemy)
                {
                    knocksOf[by.Slot]++;
                    if (by.IsPlayer)
                    {
                        Hud?.KnockBanner(victim.DisplayName);
                        sounds.Knock();
                    }
                }
                TeamFeed(by, victim, cause, e.Headshot, "KNOCKED", e.Weapon);
                Mark(GStr.Format("knocked: slot %d", (long)e.Victim));
                return;
            }
            victim.MarkOut();
            if (victim.IsPlayer)
                PlayerOut(by);
            Effects.Eliminated(this, victim.Position);
            if (TeamMode)
            {
                // team_arena.gd _apply_out (its own frag: nobody's)
                if (by == victim)
                    by = null;
                if (victim.IsPlayer)
                {
                    eliminatedBy = FallRow(cause, by, e.Weapon);
                    if (fallDown != null)
                        eliminatedBy["knock"] = fallDown;
                }
                if (enemy && by.IsPlayer)
                {
                    Hud?.KillBanner(victim.DisplayName, e.Headshot);
                    sounds.Kill(RoundIndex);
                }
                TeamFeed(by, victim, cause, e.Headshot, "", e.Weapon);
                Mark(GStr.Format("out: slot %d", (long)e.Victim));
                return;
            }
            // the 1 vs 1: arena.gd _on_fighter_died
            Mark(victim.IsPlayer ? "player eliminated" : "bot eliminated");
            if (victim.IsPlayer)
                NoteEliminatedBy(cause, by, e.Weapon);
            else
            {
                oppOut = true;
                oppOutByMe = by != null && by.IsPlayer;
                oppOutHeadshot = e.Headshot;
                oppOutCause = cause;
                SoloBanner();
            }
            if (Hud == null)
                return;
            if (cause == "zone" || cause == "fall")
                Hud.AddKillFeed(victim.DisplayName, "", "", "", false, false, "ELIMINATED");
            else if (cause == "self" || by == null)
                Hud.AddKillFeed(victim.DisplayName, victim.DisplayName, "FRAG", "item_grenade", false, false);
            else
            {
                bool frag = cause == "frag";
                OnlineGun g = KillGun(e.Weapon, by);
                Hud.AddKillFeed(by.DisplayName, victim.DisplayName, frag ? "FRAG" : (g != null ? g.Name : ""),
                    frag ? "item_grenade" : (g != null ? g.Icon : ""), e.Headshot, by.IsPlayer);
            }
        }

        /// arena.gd death_cause as the room's DOWN says it: "gun" (the fists too), "frag", "self" (its own frag), "zone",
        /// "fall", "bleed" (team_arena.gd's bled out).
        public static string Cause(in MatchDown e)
        {
            switch (e.Weapon)
            {
                case MatchProtocol.DownByZone: return "zone";
                case MatchProtocol.DownByFall: return "fall";
                case MatchProtocol.DownByBleeding: return "bleed";
                case MatchProtocol.DownByFrag: return e.ByNobody || e.By == e.Victim ? "self" : "frag";
            }
            return e.ByNobody ? "zone" : "gun";
        }

        // the gun a kill names: the DOWN's weapon, else the one in the killer's hand (fighter.gd weapon())
        OnlineGun KillGun(byte weapon, OnlineFighterView by) =>
            weapon < OnlineGuns.Count ? OnlineGuns.Of(weapon) : WeaponOf(by);

        // team_arena.gd _feed: the team kill feed's line
        void TeamFeed(OnlineFighterView by, OnlineFighterView victim, string cause, bool headshot, string verb, byte weapon)
        {
            if (Hud == null || victim == null)
                return;
            bool victimAlly = IsAlly(victim);
            if (cause == "left")
                Hud.AddTeamFeed(victim.DisplayName, victimAlly, "", false, "", "", false, false, "LEFT");
            else if (by == null && cause == "bleed")
                Hud.AddTeamFeed(victim.DisplayName, victimAlly, "", false, "", "", false, false, "BLED OUT");
            else if (by == null)
                Hud.AddTeamFeed(GStr.ToUpper(cause), false, victim.DisplayName, victimAlly, "", "", false, false, verb);
            else if (cause == "self" || by == victim)
                Hud.AddTeamFeed(victim.DisplayName, victimAlly, victim.DisplayName, victimAlly, "FRAG", "item_grenade", false, false, verb);
            else
            {
                bool frag = cause == "frag";
                OnlineGun g = KillGun(weapon, by);
                Hud.AddTeamFeed(by.DisplayName, IsAlly(by), victim.DisplayName, victimAlly, frag ? "FRAG" : (g != null ? g.Name : ""),
                    frag ? "item_grenade" : (g != null ? g.Icon : ""), headshot, by.IsPlayer, verb);
            }
            bool alone = cause == "left" || (by == null && cause == "bleed");      // (his own name stands first then)
            Hud.FeedFighters(alone ? victim : by, alone ? null : victim);
        }

        // team_arena.gd ally(f): on the player's team
        bool IsAlly(IFighterView f)
        {
            MatchView v = View;
            return f != null && v != null && v.HasWelcome && (f.IsPlayer || f.Team == v.Team);
        }

        // arena.gd _note_eliminated_by: who took the player out, with what, and the damage the player took from them
        void NoteEliminatedBy(string cause, OnlineFighterView killer, byte weapon)
        {
            OnlineFighterView by = killer != null && !killer.IsPlayer ? killer : bot;
            OnlineGun g = by == null ? null : (cause == "gun" ? KillGun(weapon, by) : WeaponOf(by));
            eliminatedBy = new GDict
            {
                { "cause", cause }, { "name", by != null ? by.DisplayName : "" },
                { "gun", cause == "frag" ? "FRAG" : (g != null ? g.Name : "") },
                { "gun_id", cause == "gun" && g != null ? g.Id : "" },
                { "damage", by != null ? GMath.Roundi(takenFrom[by.Slot]) : 0L },
            };
        }

        // The player's card of a team's round (eliminatedBy; "knock" is its first row): who took him down and who finished him,
        // with what, and the damage each did since the row before. Unity's own: the Godot game showed it in the 1 vs 1 alone.
        GDict fallDown;
        readonly double[] fallCounted = new double[Ids];

        GDict FallRow(string cause, OnlineFighterView by, byte weapon)
        {
            OnlineGun g = by != null && cause == "gun" ? KillGun(weapon, by) : null;
            return new GDict
            {
                { "cause", cause }, { "name", by != null ? by.DisplayName : "" },
                { "gun", cause == "frag" ? "FRAG" : (g != null ? g.Name : "") }, { "gun_id", g != null ? g.Id : "" },
                { "damage", by != null ? GMath.Roundi(takenFrom[by.Slot] - fallCounted[by.Slot]) : 0L },
            };
        }

        /// REVIVED: team_arena.gd _apply_revive's feed line.
        public void TellRevived(in MatchRevived e)
        {
            OnlineFighterView f = FighterAt(e.Slot);
            if (f == null)
                return;
            f.MarkKnocked(false);
            if (f.IsPlayer)
            {
                fallDown = null;
                Array.Copy(takenFrom, fallCounted, Ids);
            }
            OnlineFighterView by = FighterAt(e.By);
            if (by != null)
                revivesOf[by.Slot]++;
            if (f.IsPlayer || (by != null && by.IsPlayer))
                sounds.Revived();
            if (Hud != null)
            {
                if (by == null)
                    Hud.AddTeamFeed("", false, f.DisplayName, IsAlly(f), "", "", false, false, "REVIVED");
                else
                {
                    OnlineGun g = WeaponOf(by);
                    Hud.AddTeamFeed(by.DisplayName, IsAlly(by), f.DisplayName, IsAlly(f), g != null ? g.Name : "",
                        g != null ? g.Icon : "", false, by.IsPlayer, "REVIVED");
                }
            }
            Mark(GStr.Format("revived: slot %d", (long)e.Slot));
        }

        /// FRAG: fighter.gd's throw sound where it left the hand.
        public void TellFrag(in MatchFragThrown e) => PlayAt("grenade_throw", U(e.X, e.Y, e.Z), -4.0);

        /// BOOM: grenade.gd _explode's burst and sound, 0.25 m above the frag.
        public void TellBoom(in MatchBoom e)
        {
            Vector3 pos = U(e.X, e.Y + 0.25, e.Z);
            Effects.Explosion(this, pos);
            PlayAt("explosion", pos, 4.0, 1.0, 140.0);
            // (arena.gd shake_camera(pos, 1.0): OnlineCamera hears the BOOM itself)
        }

        /// WALL: shield_wall.gd's wall where the room put it, facing its yaw. After a reconnect the room tells every wall that
        /// stands again (the design's RECONNECT): one drawn there already stands on, worn to the room's HP (put up anew it
        /// would rise again with its foam and its sound, and live 45 s from now).
        public void TellWallUp(in MatchWall e)
        {
            MotionWorld world = WallWorld();
            if (world == null)
                return;
            Vector3 at = U(e.X, e.Y, e.Z);
            var forward = GodotSpace.ToUnity(new GVec3((float)-Math.Sin(e.Yaw), 0f, (float)-Math.Cos(e.Yaw)));
            ShieldWall had = walls[e.Id];
            if (had != null && !had.Queued)
            {
                Transform t = had.transform;
                if (e.Hp <= had.Hp && t.localPosition == at && Vector3.Dot(t.localRotation * Vector3.forward, forward) > 0.9999f)
                {
                    Wear(had, e.Hp);
                    return;
                }
                had.QueueFree();
            }
            if (wallsRoot == null)
            {
                wallsRoot = new GameObject("Shield walls").transform;
                wallsRoot.SetParent(transform, false);
            }
            ShieldWall w = ShieldWall.Place(wallsRoot, world, at, forward);     // its foam: its own _announce
            walls[e.Id] = w;
            Wear(w, e.Hp);
            if (Controls != null)
                Controls.WallGhost.Came(w.transform.position);      // (mine: its ghost stood there since the tap)
        }

        // the map's movement world for the walls' boxes (made once; none for a map Arena.WorldFor does not know)
        MotionWorld WallWorld()
        {
            if (wallWorld != null || noWallWorld || Map == null)
                return wallWorld;
            try
            {
                wallWorld = Arena.WorldFor(Map);
            }
            catch (ArgumentException)
            {
                noWallWorld = true;
            }
            return wallWorld;
        }

        /// WALL_HP: the wall worn to the room's HP (its flash; at 0 it breaks).
        public void TellWallHp(in MatchWallHp e)
        {
            ShieldWall w = walls[e.Id];
            if (w != null && !w.Queued)
                Wear(w, e.Hp);
        }

        void Wear(ShieldWall w, int hp)
        {
            double down = w.Hp - hp;
            if (down <= 0.0)
                return;
            w.TakeBullet(down);              // at 0 its own _break: the shards and the sound
        }

        /// WALL_GONE: the room's (its HP or its 45 s ran out), a new round's or an expired one: the wall goes.
        public void TellWallGone(in MatchWallGone e)
        {
            ShieldWall w = walls[e.Id];
            walls[e.Id] = null;
            if (w != null && !w.Queued)
                w.QueueFree();
        }

        /// NOISE: someone the room does not show, rounded to 2 m: on_gunshot's or on_footstep's marks there, and the sound.
        public void TellNoise(in MatchNoise e)
        {
            OnlineFighterView f = Unseen(e.X, e.Y, e.Z);
            Vector3 at = f.Position;
            if (e.What == NoiseWhat.Footsteps)
            {
                PlayAt(Footsteps[UnityEngine.Random.Range(0, Footsteps.Length)], at, 1.0, UnityEngine.Random.Range(0.9f, 1.1f), 48.0);
                if (Hud != null)
                {
                    Hud.Reveal(f, STEP_REVEAL_S);
                    Hud.Footstep(f);
                }
                return;
            }
            MatchView v = View;
            OnlineGun all = v != null && v.HasRound && v.Round.Gun < MatchProtocol.PickableCount ? OnlineGuns.Of(v.Round.Gun) : null;
            PlayAt(all != null ? all.Sound : NOISE_SHOT_SOUND, at, 2.0, UnityEngine.Random.Range(0.95f, 1.05f), 120.0);
            Gunshot(f);
        }

        // ------------------------------------------------------------------ the pause

        /// open_pause() (the HUD's pause_pressed): the pause menu once, never at the match's end; the HUD and the controls
        /// let go first, and the match goes on under it.
        public void OpenPause()
        {
            if (Phase == 2 || Screens == null || Screens.PauseOpen)
                return;
            Hud?.ReleaseAll();
            if (Controls != null)
            {
                Controls.MoveDir = Vector2.zero;
                Controls.SetSprint(false);
                Controls.CancelInput();
                Controls.LookEnd();
                Controls.EndFreeLook();
                Controls.Deaf = true;
            }
            wasOver = Phase == 3;
            Mark("pause opened");
            Screens.OpenPause(null, PauseClosed);
        }

        void PauseClosed()
        {
            if (Controls != null)
                Controls.Deaf = false;
            Mark("pause closed");
            Hud?.ReloadLayout();
        }

        /// close_pause(): an open pause menu closes (the end of a round or of the match).
        public void ClosePause()
        {
            if (Screens != null && Screens.PauseOpen)
                Screens.ClosePause();
        }

        /// The pause menu is open.
        public bool PauseOpen => Screens != null && Screens.PauseOpen;

        // pause_menu.gd _process online: the end of a round or of the match closes the menu (never drawn under it)
        void PauseRule()
        {
            if (Screens == null || !Screens.PauseOpen)
                return;
            int ph = Phase;
            bool over = ph == 2 || ph == 3;
            if ((over && !wasOver) || ph == 2)
            {
                Screens.ClosePause();
                return;
            }
            wasOver = over;
        }

        /// NOTIFICATION_WM_GO_BACK_REQUEST: back opens the pause menu (an open one takes it itself), not at the match's end.
        public void GoBack()
        {
            if (Screens != null && Screens.PauseOpen)
                Screens.Back();
            else if (Phase != 2)
                OpenPause();
        }

        /// NOTIFICATION_APPLICATION_PAUSED: an open pause menu saves its settings; in a fight the HUD lets go (online the
        /// match runs on: a returning player sees it, not a menu); at a decided match's END its record goes in now
        /// (_notification: the app may never come back to open the results).
        public void AppPaused()
        {
            keptPick.Write();
            Screens?.AppPaused();
            if (Phase == 1)
                Hud?.ReleaseAll();
            MatchView v = View;
            if (v != null && v.HasEnded && !v.End.Void && !CalledOff)
                RecordDecided();
        }

        /// The match was counted (its first fight began on this phone): the pause menu's QUIT MATCH question.
        public bool Counted => counted;

        /// The match does not count (Invalidate: _invalid).
        public bool Invalid => invalid;

        /// The match ended with no result to show (_called_off: OnlineEnd's MATCH CALLED OFF, CONNECTION LOST and the
        /// others): its END records nothing more.
        public bool CalledOff { get; set; }

        /// The result of the match as recorded or shown (null before RecordDecided, RecordEnded or RecordLeft).
        public GDict Result => result;

        /// The results are open (ShowResults).
        public bool ResultsOpen => resultsOpen;

        /// The match went into the profile, or will not (_result_shown).
        public bool ResultShown => resultShown;

        /// record_left() (QUIT MATCH, the line lost for good): a counted match before its result goes into the profile now
        /// as LEFT, a defeat, with what was played so far (no XP); one whose RESULT is in keeps its own (RecordDecided). Not
        /// a voided one, nor one recorded already.
        public void RecordLeft()
        {
            if (Books != null)
            {
                Books.Left();
                return;
            }
            if (!counted || resultShown || invalid)
                return;
            MatchRecorded?.Invoke();            // (arena.gd record_left: the session file goes with the result recorded here)
            MatchView v = View;
            if (resumed != null && (v == null || !v.HasWelcome))
            {
                // cloud.gd _record_resume_left: a rejoin lost before the room spoke: the saved note's LEFT
                resultShown = true;
                result = MatchResume.LeftResult(resumed);
                MatchResume.RecordLeft(Services.TryGet(out GameState g) ? g : null, resumed);
                Mark("match left");
                return;
            }
            if (v != null && v.HasEnded)
            {
                if (!v.End.Void)
                    RecordDecided();
                return;
            }
            if (v != null && v.HasRound && v.Phase == MatchPhase.Void)
                return;
            resultShown = true;
            GDict r = MatchResult(false, 0L, GMath.Roundi(player != null ? player.Hp : 0f));
            r["left"] = true;
            result = r;
            if (Services.TryGet(out GameState game))
                game.RecordMatch(r);
            Mark("match left");
        }

        /// _end_as_ended's record: a counted match called off, or over while this phone was away, goes into the profile as
        /// ENDED (no win, no loss), once.
        public void RecordEnded()
        {
            if (Books != null)
            {
                Books.Ended();
                return;
            }
            if (!counted || resultShown || invalid)
                return;
            MatchRecorded?.Invoke();            // (as RecordLeft: the session file goes with it)
            resultShown = true;
            MatchView v = View;
            // (a rejoin lost before the room spoke: the saved note's score and opponent)
            GDict r = resumed != null && (v == null || !v.HasWelcome) ? MatchResume.LeftResult(resumed) : null;
            r ??= MatchResult(false, 0L, ShownHp());
            r["left"] = false;
            r["ended"] = true;
            result = r;
            if (Services.TryGet(out GameState game))
                game.RecordMatch(r);
        }

        /// _record_decided: the decided match into the profile once (GameState.RecordMatch: a counted match that stands),
        /// when the results open or sooner (AppPaused at the END); its result stays for the results (Result).
        public void RecordDecided()
        {
            if (Books != null)
            {
                Books.Decided();
                return;
            }
            if (resultShown)
                return;
            result = FinalResult();
            if (!invalid && counted && Services.TryGet(out GameState game))
                game.RecordMatch(result);
            MatchRecorded?.Invoke();            // (_record_decided: online the session file goes with it)
        }

        /// _show_results: the pause closes, the record (RecordDecided), then the results over the match (Screens: the app's
        /// OnlineScreens opens flow's ResultsScreen with no Arena behind it). Once.
        public void ShowResults()
        {
            if (Books != null)
            {
                Books.Show();
                return;
            }
            if (resultsOpen)
                return;
            ClosePause();
            resultsOpen = true;
            if (Controls != null)
                Controls.EndEmote();            // (a dance he won with goes on until here)
            RecordDecided();
            result ??= FinalResult();
            Screens?.ShowResults(result, null);
            Mark("results shown");
        }

        /// results_delay(): seconds from the match's end to its results (a match that does not count: RESULTS_DELAY_VOID_S;
        /// else RoundRules.results_at of the HUD's band).
        public double ResultsDelay() =>
            invalid ? Arena.RESULTS_DELAY_VOID_S : RoundRules.ResultsAt(Hud != null && Hud.ResultWon());

        /// _on_tampered: the match does not count (the room banned this phone's socket: OnlineEnd), INTEGRITY CHECK FAILED
        /// with `reason`, unless its end was told already. Nothing once its result is in.
        public void Invalidate(string reason)
        {
            if (resultShown)
                return;
            invalid = true;
            if (endTold)
                return;
            ClosePause();
            if (Hud != null)
            {
                Hud.MatchOver = true;
                Hud.ReleaseAll();
            }
            Hud?.ShowCenter("INTEGRITY CHECK FAILED", 3.0f, BAD, 60, GStr.Format("this match will not count (%s)", reason));
        }

        /// _final_result (team_arena.gd's for a team): the decided match from the room's RESULT (won: its team; a draw; a
        /// forfeit win: opponent_left), the player's numbers the room's (FinOk), the XP (XpFor) of a counted match that
        /// stands; from here on it counts as shown.
        public GDict FinalResult()
        {
            long hpLeft = ShownHp();
            resultShown = true;
            MatchView v = View;
            bool ended = v != null && v.HasEnded;
            bool draw = ended && v.End.Draw;
            bool won = ended && v.End.Won && !draw && !v.End.Void && !invalid;
            int me = v != null ? v.Slot : -1;
            bool room = RoomRow(me, out MatchResultPlayer rp);
            long kills = room ? rp.Kills : (v != null ? v.Kills(me) : 0);
            long damage = room ? rp.Damage : GMath.Roundi(v != null ? v.MyDamage : 0.0);
            long hs = room ? rp.Headshots : headshots;
            long xp = 0;
            if (!invalid && counted)
                xp = XpFor(TeamMode, won, kills, RoundIndex, me >= 0 ? knocksOf[me] : 0, me >= 0 ? revivesOf[me] : 0, damage, hs);
            GDict r = MatchResult(won, xp, hpLeft);
            r["draw"] = draw;
            r["invalid"] = invalid;
            r["opponent_left"] = forfeit && won;
            return r;
        }

        /// A match's XP: arena.gd _final_result's for the 1 vs 1 (40, 120 for a win, 30 a kill (at most one a round of the
        /// longest match), damage / 4 (at most 250), 8 a headshot (at most 25)); team_arena.gd's for a team (30 a kill at
        /// most 4 a round played, 15 a knock, 20 a revive besides).
        public static long XpFor(bool team, bool won, long kills, long roundIndex, long knocks, long revives, long damage, long headshots)
        {
            long xp = 40 + (won ? 120 : 0) + Math.Min(damage / 4, 250L) + Math.Min(headshots, 25L) * 8;
            if (team)
                return xp + Math.Min(kills, 4L * roundIndex) * 30 + knocks * 15 + revives * 20;
            return xp + Math.Min(kills, 2L * GameState.ROUNDS_TO_WIN - 1) * 30;
        }

        /// team_arena_net.gd fin_from's checks on one fighter's numbers: whole numbers from 0 to 100000, kills, knocks and
        /// revives at most 8 a round of the longest match (MAX_ROUNDS), deaths at most MAX_ROUNDS, hits within shots. Here
        /// the kills, deaths, damage and headshots are the room's (RESULT), the knocks, revives, shots and hits what this
        /// phone was told (the shots only the player's own; the room's headshots against the phone's hits: two counts, not
        /// checked).
        public static bool FinOk(long kills, long knocks, long revives, long damage, long headshots, long shots, long hits, long deaths)
        {
            const long most = 100000;
            if (kills < 0 || knocks < 0 || revives < 0 || damage < 0 || headshots < 0 || shots < 0 || hits < 0 || deaths < 0
                || kills > most || knocks > most || revives > most || damage > most || headshots > most || shots > most
                || hits > most || deaths > most)
                return false;
            const long perRounds = 8 * Arena.MAX_ROUNDS;
            return kills <= perRounds && knocks <= perRounds && revives <= perRounds && hits <= shots && deaths <= Arena.MAX_ROUNDS;
        }

        // RESULT's row for `slot` once the room's RESULT is in, when its numbers pass FinOk (else the phone's own count)
        bool RoomRow(int slot, out MatchResultPlayer row)
        {
            row = default;
            MatchView v = View;
            if (v == null || !v.HasEnded || (uint)slot >= Ids)
                return false;
            bool mine = v.HasWelcome && slot == v.Slot;
            for (int i = 0; i < v.End.Count; i++)
            {
                ref readonly MatchResultPlayer p = ref v.ResultPlayer(i);
                if (p.Slot != slot)
                    continue;
                if (!FinOk(p.Kills, knocksOf[slot], revivesOf[slot], p.Damage, p.Headshots, mine ? shots : 0, mine ? shotHits : 0, p.Deaths))
                    return false;
                row = p;
                return true;
            }
            return false;
        }

        // _shown_hp(player): the player's HP as the results show it, 0 once down
        long ShownHp() => player != null && player.Alive ? GMath.Roundi(player.Hp) : 0L;

        /// arena.gd _match_result with team_arena.gd's keys: the match as this phone was told it, the player's kills,
        /// damage, headshots and deaths the room's once its RESULT is in (RoomRow).
        public GDict MatchResult(bool won, long xp, long hpLeft)
        {
            MatchView v = View;
            int me = v != null ? v.Slot : -1;
            bool room = RoomRow(me, out MatchResultPlayer rp);
            OnlineGun g = v != null && v.HasMe ? OnlineGuns.Of(v.Me.Gun) : null;
            var r = new GDict
            {
                { "won", won }, { "draw", false }, { "invalid", invalid },
                { "kills", room ? (long)rp.Kills : (long)(v != null ? v.Kills(me) : 0) },
                { "damage", room ? (long)rp.Damage : GMath.Roundi(v != null ? v.MyDamage : 0.0) },
                { "headshots", room ? (long)rp.Headshots : (long)headshots },
                { "accuracy", shots == 0 ? 0.0 : (double)shotHits / shots * 100.0 }, { "time", (double)MatchTime }, { "xp", xp },
                { "enemy", EnemyOf(out string enemyId) }, { "mode", ModeName }, { "mode_id", Mode }, { "map", MapName },
                { "weapon", g != null ? g.Name : "" }, { "score_player", (long)ScorePlayer }, { "score_bot", (long)ScoreBot },
                { "hp_left", hpLeft }, { "difficulty", "ONLINE" }, { "taken", (long)taken }, { "shots", (long)shots },
                { "hits", (long)shotHits }, { "deaths", room ? (long)rp.Deaths : (long)(v != null ? v.Deaths(me) : 0) },
                { "enemy_id", enemyId }, { "local", false }, { "opponent_left", false }, { "match_room", RoomId?.Invoke() ?? "" },
            };
            if (TeamMode)
            {
                r["team"] = true;
                r["team_size"] = RoomMode == MatchMode.Squad ? 4L : 2L;
                r["rows"] = new List<object>(ScoreboardRows());
                r["knocks"] = (long)(me >= 0 ? knocksOf[me] : 0);
                r["revives"] = (long)(me >= 0 ? revivesOf[me] : 0);
                r["bots"] = 0L;
            }
            return r;
        }

        // _match_result's enemy and enemy_id: the 1 vs 1's opponent ("" before the roster); a team match's vs (team_arena.gd:
        // a match against other players, not a co-op one, names the other team's last player whose id is known, with that
        // id; else ENEMY_TEAM_NAME and no id: the room's fighters are all players)
        string EnemyOf(out string id)
        {
            id = "";
            if (!TeamMode)
            {
                if (bot == null)
                    return "";
                id = KnownIdOf(bot.Slot);
                return bot.DisplayName;
            }
            OnlineFighterView foe = null;
            MatchView v = View;
            if (!Coop())
            {
                for (int i = 0; i < fighters.Count; i++)
                {
                    var f = (OnlineFighterView)fighters[i];
                    if (f == player || v == null || v.IsMate(f.Slot))
                        continue;
                    string known = KnownIdOf(f.Slot);
                    if (known.Length == 0)
                        continue;
                    foe = f;
                    id = known;
                }
            }
            return foe != null ? foe.DisplayName : ENEMY_TEAM_NAME;
        }

        /// The match was rejoined after the app was closed (OnlineMatch.Resumed's saved seat; NetarenaHooks): arena.gd
        /// _net_setup's resumed match: counted as it was when its first fight began (the note), the score the room's ROUND
        /// (the note's before it comes), and a LEFT recorded before the room spoke is the note's (RecordLeft).
        public void Resume(MatchResumeSeat seat)
        {
            if (seat == null)
                return;
            resumed = seat;
            counted = seat.Counted;
            Mark("online match rejoined after a restart");
        }

        /// The saved seat of a rejoined match (null: a new one).
        public MatchResumeSeat Resumed => resumed;

        // cloud.gd note_match (arena.gd _start_fight and _end_round, team_arena_net.gd _note): counted, the score, the mode,
        // the round to play on, the opponent, to NoteMatch (the seat on disk). Only as a fight starts and a round ends.
        void Note(int roundOn)
        {
            if (NoteMatch == null || invalid)
                return;
            string enemy = EnemyOf(out string enemyId);
            NoteMatch(MatchResume.NoteOf(counted, ScorePlayer, ScoreBot, ModeName, Mode, roundOn, enemy, enemyId));
        }

        // game.gd team_match's "coop": this phone's team against bots (never a match on the match server, whose fighters
        // are all players; read as team_arena.gd reads it)
        static bool Coop() => Services.TryGet(out GameState game) && GV.Truthy(game.TeamMatch.Get("coop", false));

        // ------------------------------------------------------------------ IArenaView

        public int Phase
        {
            get
            {
                if (!HasRound)
                    return 0;
                switch (View.Phase)
                {
                    case MatchPhase.Fight: return 1;
                    case MatchPhase.Break: return 3;
                    case MatchPhase.End:
                    case MatchPhase.Void: return 2;
                    default: return 0;
                }
            }
        }

        public float PrepLeft => HasRound && Phase == 0 ? (float)View.PhaseLeftS(RoomTick()) : 0f;

        public float TimeLeft => (float)Math.Max(RoundRules.FightTime(Stage2()) - Elapsed, 0.0);

        public float Elapsed
        {
            get
            {
                if (!HasRound)
                    return 0f;
                double e = View.FightElapsedS(RoomTick());
                return double.IsNaN(e) ? 0f : (float)Math.Max(e, 0.0);
            }
        }

        public float MatchTime => (float)matchTimeDone + (Phase == 1 ? Elapsed : 0f);

        public int RoundIndex => HasRound ? Math.Max(View.Round.Round, 1) : 1;

        public int RoundsToWin => View != null && View.HasWelcome && View.Welcome.Rounds > 0 ? View.Welcome.Rounds : GameState.ROUNDS_TO_WIN;

        public int ScorePlayer => View != null && View.HasWelcome && View.HasRound ? View.Score(View.Team) : NoteScore(MatchResume.NOTE_MINE);

        public int ScoreBot
        {
            get
            {
                MatchView v = View;
                if (v == null || !v.HasWelcome || !v.HasRound)
                    return NoteScore(MatchResume.NOTE_THEIRS);
                int best = 0;
                for (int t = 0; t < v.Round.Teams; t++)
                {
                    if (t != v.Team && v.Score(t) > best)
                        best = v.Score(t);
                }
                return best;
            }
        }

        // a rejoined match's saved score before the room's ROUND (0 for a new match)
        int NoteScore(string key) => resumed != null ? (int)Math.Max(GV.Int(resumed.Note.Get(key, 0L)), 0L) : 0;

        /// picked_weapon: the 1 vs 1's round gun (ROUND's); a team match's the player's pick this PREP, then the kit's gun.
        public string PickedWeapon
        {
            get
            {
                MatchView v = View;
                if (v == null || !v.HasRound)
                    return "";
                if (TeamMode)
                {
                    if (v.Phase == MatchPhase.Prep || v.Phase == MatchPhase.Lobby)
                        return sentRound == round && sentGun >= 0 ? OnlineGuns.Of(sentGun).Id : "";
                    if (!v.HasMe || v.Me.AwaitingPick || v.Me.Gun >= MatchProtocol.PickableCount)
                        return "";
                    return OnlineGuns.Of(v.Me.Gun).Id;
                }
                return v.Round.Gun < MatchProtocol.PickableCount ? OnlineGuns.Of(v.Round.Gun).Id : "";
            }
        }

        /// pick_note; and, not in Godot (Tools/ported_from/pmatch.txt), while the room waits for its players before the first round
        /// (LOBBY) whom it waits for (WaitNote).
        public string PickNote => hasPhase && phase == MatchPhase.Lobby ? WaitNote() : pickNote;

        string waitName, waitNote = "";
        bool waitGone;

        // "WAITING FOR <NAME>..." while somebody is missing; "<NAME> LEFT" once the 1 vs 1's other player has left for good (the room
        // calls such a match off, within a minute). Made once a name: the HUD asks every frame.
        string WaitNote()
        {
            MatchView v = View;
            if (v == null)
                return "";
            bool gone = !TeamMode && bot != null && v.TryGetPlayer(bot.Slot, out MatchRosterPlayer p) && (p.Flags & RosterFlags.Left) != 0;
            string name = gone || OthersMissing(v) ? WaitName() : "";
            if (gone != waitGone || !string.Equals(name, waitName, StringComparison.Ordinal))
            {
                waitGone = gone;
                waitName = name;
                waitNote = name.Length == 0 ? "" : GStr.Format(gone ? "%s LEFT" : "WAITING FOR %s...", name);
            }
            return waitNote;
        }

        // The 1 vs 1's other player: the room's name for him (it has none before he is in), else the one this phone was matched with
        // (team_match's "vs", what the loading page showed), else YOUR OPPONENT. A team match: the others.
        string WaitName()
        {
            if (TeamMode)
                return "THE OTHER PLAYERS";
            string name = bot != null ? bot.DisplayName : "";
            if (string.IsNullOrEmpty(name) && Services.TryGet(out GameState game))
                name = game.TeamMatch.Get("vs") as string;
            return string.IsNullOrEmpty(name) ? "YOUR OPPONENT" : name;
        }

        // Whether the room waits for anybody but this phone: a player who is not in, or in and not ready yet (his scene still loads).
        // Not for one who left for good; and who comes last finds the others in and ready: the round begins with his own word, so no
        // WAITING FOR flashes by before it.
        static bool OthersMissing(MatchView v)
        {
            const int ready = RosterFlags.Connected | RosterFlags.Ready;
            bool listed = false;
            for (int i = 0; i < v.RosterCount; i++)
            {
                ref readonly MatchRosterPlayer p = ref v.Player(i);
                if (p.Slot == v.Slot)
                    continue;
                listed = true;
                if ((p.Flags & RosterFlags.Left) == 0 && (p.Flags & ready) != ready)
                    return true;
            }
            return !listed;                     // (the room's list is not there yet)
        }

        /// team_match's mode_id; else the room's mode ("duo", "squad"; the 1 vs 1 "lonewolf"). A SOLO room (or team_match's
        /// "solo") is the 1 vs 1's "lonewolf", the mode GameState counts and records it under.
        public string Mode
        {
            get
            {
                if (RoomMode == MatchMode.Solo || string.Equals(ModeId, "solo", StringComparison.Ordinal))
                    return "lonewolf";
                if (!string.IsNullOrEmpty(ModeId))
                    return ModeId;
                switch (RoomMode)
                {
                    case MatchMode.Solo: return "lonewolf";
                    case MatchMode.Duo: return "duo";
                    default: return "squad";
                }
            }
        }

        /// team_arena.gd's mode_name: TRAINING GROUND or LONE WOLF, then · DUO or · SQUAD; the 1 vs 1's LONE WOLF.
        public string ModeName
        {
            get
            {
                string m = Mode;
                int key;
                if (HasCounter)
                    key = 5;                                                            // (OnlineArenaView.Shop.cs)
                else if (string.Equals(m, "lonewolf", StringComparison.Ordinal))
                    key = 0;
                else if (View != null && View.HasWelcome)
                    key = View.Mode == MatchMode.Squad ? 4 : 2;
                else
                    key = string.Equals(m, "duo", StringComparison.Ordinal) ? 2 : 4;     // (team_match's before the WELCOME)
                if (key != modeNameKey || !ReferenceEquals(m, modeNameMode))
                {
                    modeNameKey = key;
                    modeNameMode = m;
                    modeName = key == 5 ? Arena.COUNTER_NAME : key == 0 ? GameState.MODE_NAMES["lonewolf"]
                        : (string.Equals(m, "training", StringComparison.Ordinal) ? "TRAINING GROUND" : "LONE WOLF")
                          + " · " + (key == 4 ? "SQUAD" : "DUO");
                }
                return modeName;
            }
        }

        public bool Practice => false;
        public bool Online => true;

        public int Stage() => HasRound ? View.Stage(RoomTick()) : 1;

        public float StageLeft() => HasRound ? (float)View.StageLeftS(RoomTick()) : 0f;

        public string ZoneState => zoneState;
        public float ZoneRadius => (float)zoneR;
        public Vector3 ZoneCenter => GodotSpace.ToUnity(new GVec3((float)zoneX, 0f, (float)zoneZ));
        public string ZoneWarning => zoneWarning;

        /// Where the room's flood ends this round (ROUND says it as the round begins).
        public Vector3? ZoneGoal => HasRound ? U(View.Round.ZoneToX, 0.0, View.Round.ZoneToZ) : (Vector3?)null;

        public float ZoneNext()
        {
            if (zoneState == "closed" || !HasRound)
                return 0f;
            double e = View.FightElapsedS(RoomTick());
            return double.IsNaN(e) ? 0f : (float)RoundRules.ZoneNext(e, Stage2());
        }

        public bool InZone(Vector3 pos)
        {
            if (!HasRound)
                return true;
            GVec3 g = GodotSpace.ToGodot(pos);
            return View.InZone(g.x, g.z, RoomTick());
        }

        /// quiet_stage_change(): the 1 vs 1 says nothing when stage 2 begins; the team modes do (team_arena.gd).
        public bool QuietStageChange() => !TeamMode;

        public IReadOnlyDictionary<int, string> Picks => picks;

        public IReadOnlyDictionary<string, int> PickCooldowns() => TeamMode ? NoCooldowns : cooldowns;

        /// preselected_pick(): the player's last pick when the room allows it, else the first gun it does.
        public string PreselectedPick() => LegalPick(LastPick());

        /// legal_pick(id): `id` when it may be picked now (the room's pick mask; before the room says, RoundRules' cooldowns
        /// over the picks seen), else the first gun that may; any pickable gun in a team match.
        public string LegalPick(string id)
        {
            int i = Array.IndexOf(Pickable, id);
            MatchView v = View;
            if (TeamMode || v == null || !v.HasRound)
                return i >= 0 ? id : OnlineGuns.DEFAULT_PICK;
            if (v.Round.PickMask == 0)
                return RoundRules.LegalPick(id, Pickable, Math.Max(v.Round.Round, 1), pickHistory);
            if (i >= 0 && v.Round.MayPick(i))
                return id;
            for (int k = 0; k < Pickable.Length; k++)
            {
                if (v.Round.MayPick(k))
                    return Pickable[k];
            }
            return OnlineGuns.DEFAULT_PICK;
        }

        public GDict EliminatedBy => eliminatedBy;

        /// The account id behind a roster slot ("" when not known): none from the room (the file's head); NetarenaHooks sets
        /// the match's talk's (OnlineTalk.IdOf: the ids its relay room heard on the seats). The match server's ROSTER
        /// saying them is an owner question.
        public Func<int, string> PlayerIdOf;

        /// The match's room on the match server, its seat's (NetarenaHooks; "" or unset: not known): the results' "match_room",
        /// the match a REPORT names.
        public Func<string> RoomId;

        /// watched_player_id(f): the account id behind the opponent watched (arena.gd: the 1 vs 1's bot, online, a player
        /// id the game knows as one), "" for anyone else or when it is not known.
        public string WatchedPlayerId(IFighterView f)
        {
            var o = f as OnlineFighterView;
            return o == null || o != bot ? "" : KnownIdOf(o.Slot);
        }

        /// The account id behind roster slot `slot` when it is known (PlayerIdOf) and the game takes it for a player id
        /// (game.gd is_player_id), "" otherwise: watched_player_id's, and the results' "enemy_id" (_match_result).
        public string KnownIdOf(int slot)
        {
            if (PlayerIdOf == null)
                return "";
            string id = PlayerIdOf(slot) ?? "";
            return id.Length > 0 && Services.TryGet(out GameState game) && game.IsPlayerId(id) ? id : "";
        }

        public IReadOnlyList<IFighterView> Fighters => fighters;
        public IFighterView Player => player;
        public IFighterView Bot => bot;

        /// The other side by name, as team_arena_net.gd's _on_net_ended names who left before the match began: the 1 vs
        /// 1's opponent ("PLAYER" when none), a team match's ENEMY_TEAM_NAME (the whole other team left).
        public string OtherSideName => TeamMode ? ENEMY_TEAM_NAME : (bot != null ? bot.DisplayName : "PLAYER");

        public string MapName => Map != null ? Map.MapName : "";
        public Rect MapRect => Map != null ? Map.MapRect : default;

        /// minimap_texture: the floor plan's picture (ArenaSetup); null until it is drawn (and without graphics).
        public Texture MinimapTexture => setup?.Minimap;

        public IReadOnlyList<Rect> Obstacles => Map != null ? Map.Obstacles : (IReadOnlyList<Rect>)Array.Empty<Rect>();

        /// [{name, me, alive, hp, kills, damage, headshots, accuracy, rounds, weapon, deaths}] and team_arena.gd's keys: the
        /// player first, then the player's team, then the others: what this phone was told (damage and headshots its own
        /// only) until the room's RESULT is in, then the room's kills, deaths, damage, headshots and leavers for every
        /// fighter (RoomRow: team_arena_net.gd's tables from the "fin" numbers, the same on every phone); accuracy only in its own
        /// row (nobody tells it anyone else's shots: the results say "-").
        /// And "id": the account behind another player's row where it is known (KnownIdOf, "" else and on the own).
        public IReadOnlyList<GDict> ScoreboardRows()
        {
            var rows = new List<GDict>(fighters.Count);
            MatchView v = View;
            if (v == null || !v.HasWelcome)
                return rows;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 0; i < fighters.Count; i++)
                {
                    var f = (OnlineFighterView)fighters[i];
                    bool me = f.IsPlayer;
                    bool ally = IsAlly(f);
                    if ((pass == 0) != me || (pass == 1 && !ally) || (pass == 2 && ally))
                        continue;
                    int team = v.TeamOf(f.Slot);
                    OnlineGun g = me && v.HasMe ? OnlineGuns.Of(v.Me.Gun) : WeaponOf(f);
                    bool room = RoomRow(f.Slot, out MatchResultPlayer rp);
                    bool left = (v.TryGetPlayer(f.Slot, out MatchRosterPlayer p) && (p.Flags & RosterFlags.Left) != 0)
                        || (room && (rp.Flags & ResultFlags.Left) != 0);
                    var row = new GDict
                    {
                        { "name", f.DisplayName }, { "me", me }, { "alive", f.Alive }, { "hp", f.Alive ? GMath.Roundi(f.Hp) : 0L },
                        { "hp_max", (double)f.HpMax }, { "kills", room ? (long)rp.Kills : (long)v.Kills(f.Slot) },
                        { "damage", room ? (long)rp.Damage : (me ? GMath.Roundi(v.MyDamage) : 0L) },
                        { "headshots", room ? (long)rp.Headshots : (me ? (long)headshots : 0L) },
                        { "rounds", (long)(team >= 0 ? v.Score(team) : 0) }, { "weapon", g != null ? g.Name : "" },
                        { "deaths", room ? (long)rp.Deaths : (long)v.Deaths(f.Slot) }, { "team", (long)team }, { "ally", ally },
                        { "slot", (long)f.Slot }, { "id", me ? "" : KnownIdOf(f.Slot) },
                        { "status", left ? "left" : (!f.Alive ? "out" : (f.Knocked ? "knocked" : "up")) },
                        { "knocks", (long)knocksOf[f.Slot] }, { "revives", (long)revivesOf[f.Slot] }, { "bot", false },
                        { "bundle", p.Outfit ?? "" },           // (what he wears: he stands on the results' page)
                    };
                    if (me)
                        row["accuracy"] = shots > 0 ? GMath.Roundi((double)shotHits / shots * 100.0) : 0L;
                    rows.Add(row);
                }
            }
            return rows;
        }

        /// repick() (TRAINING GROUND's CHANGE GUN): never online.
        public void Repick() { }

        // ------------------------------------------------------------------ helpers

        static Vector3 U(double x, double y, double z) => GodotSpace.ToUnity(new GVec3((float)x, (float)y, (float)z));

        // the HUD's clock in seconds (IHudPlayerView.last_shot_time: Services' IClock, else the real time)
        static double AppSeconds() =>
            Services.TryGet(out IClock clock) ? clock.TicksMs / 1000.0 : Time.realtimeSinceStartupAsDouble;

        static long ProfileMatches() =>
            Services.TryGet(out GameState game) ? GV.Int(game.Profile.Get("matches", 0L)) : 0L;

        static void Mark(string what)
        {
            if (Services.TryGet(out GameState game))
                game.Mark(what);
        }

        static void Play(string sound, double db, double pitch = 1.0)
        {
            if (Services.TryGet(out IAudio audio))
                audio.Play(sound, db, pitch);
        }

        static void PlayAt(string sound, Vector3 at, double db, double pitch = 1.0, double reach = 90.0)
        {
            if (Services.TryGet(out IAudio audio))
                audio.PlayAt(sound, GodotSpace.ToGodot(at), db, pitch, reach);
        }
    }
}
