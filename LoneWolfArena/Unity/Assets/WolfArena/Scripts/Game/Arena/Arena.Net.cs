// duelnet lane (STEP 2): scripts/arena.gd's session code on main (50e2852; the file's last commit there 3935ea0, which
// changed only apply_outlines since this branch's base): the 1 vs 1 against another phone over Game.session
// (ISession), which in Unity is PLAY WITHOUT INTERNET's (the LAN; the online 1 vs 1 plays on the match server: the
// unet and netarena lanes). leave_session, _net_setup, _net_begin, _on_net_state, _on_net_event, _on_peer_away,
// _send_sync, _on_sync, _follow_round (with the rejoin after a restart that _on_sync and "back" lead to:
// _resume_into, _rejoined_quietly, _resume_from_note), _on_net_ended; the bounds of the other phone's reports
// (_max_remote_hit, _remote_arms, _remote_hit_allowed, _remote_shot_allowed, _remote_spawn_allowed, spawn_cap,
// _net_rate_ok, _net_vec, _in_hall: their sums are Core.Rules/Net/DuelNet.cs); the room's rules on the fighters
// (_rules_to_fighters, _apply_room_rules); what goes out (net_hit, net_shot, net_grenade, net_wall); the host's word on
// each round and on the match (_net_decide, _one_way, _follow_host_clock, _conclude_from_host, _send_final,
// _awaits_final; final_from is ArenaRules'); the results' calls (ask_rematch, hosted, session_up: IMatchRematch);
// _on_tampered and _physics_process's online part. The round's flow (Arena.cs, Arena.Round.cs) calls into this file
// with one line where arena.gd has its online lines.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// <summary>
    /// arena.gd's match against another phone: both phones load the arena at their own pace and say "ready"; the host
    /// starts the prep on both ("begin") and decides every round ("rend": the deaths it learned of, two within
    /// DuelNet.DEATH_SETTLE_S a draw, else the first one down loses; at the time-out the higher HP), the next round
    /// ("round") and, with its "fin", the match; the guest starts at the other end, follows the host's clock and shows
    /// its word. Each phone runs its own player and sends its state 20 times a second (the other phone's fighter is a
    /// RemoteFighter), its shots, walls and frags; hits on the other phone's fighter go to that phone, which applies them
    /// and reports its death ("died"). A player AWAY stands frozen and the phone still there decides its HP; back, it
    /// asks ("back") and takes that phone's word ("sync"). A session that ends early is a forfeit once the first fight
    /// began ("left"), else nothing counts; a phone that lost its link ("connection lost") records the match as LEFT.
    /// Every number the other phone sends is checked first (sizes, types, the round, the phase, rates, the hall, the
    /// weapons' caps). Places in messages are the arena's own Godot space.
    /// </summary>
    public sealed partial class Arena : IMatchRematch
    {
        // UI.BAD (the Game assembly does not reference the UI's palette)
        static readonly Color NetBad = new Color(0.95f, 0.30f, 0.24f);
        static readonly List<object> NoData = new List<object>();      // (never written: an event without data)
        internal static readonly string[] TamperReasons = { "signature", "speed", "memory" };     // (OnlineEnd's too)

        ISession session;
        bool sessionRead;
        double netT;                    // _net_t: since the last state went out
        bool netBegun;                  // _net_begun: the first prep began (on both phones together)
        bool netTheirReady;             // _net_their_ready
        double netTimeupT = -1.0;       // _net_timeup_t: the guest's wait for the host's word at the time-out
        bool forfeit;                   // _forfeit: the other phone left: the match is ours
        string enemyId = "";            // _enemy_id
        int quietRound;                 // _quiet_round: a rejoin landed in this round: its band never shows
        bool calledOff;                 // _called_off: the session ended with no result to show
        bool leftScene;                 // _left_scene
        bool loadEnded;                 // the session ended while this phone loaded: back to the lobby, no match here
        readonly NetRates netRates = new NetRates();                   // _net_buckets
        long wallsThem, fragsThem;      // _net_spawns: the other phone's player's walls and frags this round
        long wallsMine, fragsMine;      // _my_spawns: this phone's player's
        // _round_deaths on the host: its own player's death ("player") and the guest's ("bot"): the killer, the
        // headshot and when (s, the guest's one-way trip taken off its report)
        bool deathMe, deathThem;
        IFighterView deathMeKiller, deathThemKiller;
        bool deathMeHs, deathThemHs;
        double deathMeAt, deathThemAt;
        double settleT = -1.0;          // _settle_t
        FinalNumbers theirFinal;        // _their_final (null: {})
        bool finalSent;                 // _final_sent
        bool netHost;                   // _net_host: Game.session.is_host as the match started
        bool netLeft;                   // _net_left: this arena is done with its session
        bool netSynced;                 // _end_round's `synced`: the host's word ends this round here
        bool rematchSent;               // _rematch_sent
        double backT;                   // _back_t
        bool resuming;                  // _resuming: back after a restart, waiting for the other phone's word
        int resumeRound = 1;            // _resume_round
        List<object> lastRend = NoData; // _last_rend: the host's last "rend"
        readonly float[] stateOut = new float[RemoteFighter.STATE_SIZE];
        readonly List<WeaponDef> remoteArms = new List<WeaponDef>(3);
        readonly List<GRect2> netObstacles = new List<GRect2>();
        readonly MatchStats theirStats = new MatchStats();
        // net_wall and net_grenade: fighter.gd calls them from deploy_shield and _release_grenade, which in Unity have no
        // net call (FighterBase is the combat lane's: TODO(combat), a ShieldPut and a GrenadeReleased event there would
        // replace this). The arena watches its player instead: fewer walls than it left it with at its last tick is a
        // wall put down (found among the arena's children: it stands where it went and faces its way, so a tick later
        // sends the same); a throw that ended in a tick is a frag released, sent from ArenaNetWatch's tick after the
        // fighters' and before the physics step moves it: where it left the hand and how fast, as _release_grenade does.
        readonly List<ShieldWall> knownWalls = new List<ShieldWall>();  // the other phone's and those sent
        readonly List<Grenade> sentGrenades = new List<Grenade>();
        // what goes out with net_hit, net_shot, net_wall and net_grenade: one list a kind, filled again for each event
        // (SendEvent reads its data before it returns: ISession)
        readonly List<object> hitOut = new List<object>(5);
        readonly List<object> shotOut = new List<object>(6);
        readonly List<object> wallOut = new List<object>(4);
        readonly List<object> fragOut = new List<object>(6);
        int netShieldsSeen;
        bool netWasThrowing;
        ArenaNetWatch netWatch;
        Guard guard;
        bool tamperCheckDue;

        /// <summary>
        /// game.gd Game.session: the session the next arena plays its 1 vs 1 over (with GameState.Online); null: none.
        /// PLAY WITHOUT INTERNET's lobby sets it (lobby_lan.gd: Game.session = lan: App's LanHooks.SetSession, a
        /// LanArenaSession) before the Arena scene loads; the tests' loopback session does too.
        /// </summary>
        public static ISession GameSession { get; set; }

        /// <summary>
        /// game.gd Game.match_notice: what the lobby says as it opens after a match that ended before its result ([title,
        /// line]; [] for none), the app's one (the server match's ends say theirs here too: OnlineEnd.MatchNotice). The
        /// lobby shows it once and empties it as it opens (GameScenes.TakePendingNotice: lobby_friends.gd on_lobby_ready).
        /// </summary>
        public static List<object> MatchNotice { get; set; } = new List<object>();

        /// <summary>
        /// Game.session as this arena took it as it started (arena.gd _ready: online = Game.online and Game.session != null
        /// and Game.session.in_session): the session of a 1 vs 1 against another phone, null in every other match. It
        /// stays this arena's once the session is over (`online` keeps its value).
        /// </summary>
        public ISession Session
        {
            get
            {
                if (!sessionRead)
                {
                    sessionRead = true;
                    ISession s = GameSession;
                    session = Services.TryGet<GameState>(out var game) && game.Online && s != null && s.InSession ? s : null;
                }
                return session;
            }
        }

        /// <summary>rematch_wanted: the other player asked for a rematch ("rm", after the match).</summary>
        public bool RematchWanted { get; private set; }

        /// <summary>rematch_they_take: ... and their phone takes this one's challenges (their "rm" says).</summary>
        public bool RematchTheyTake { get; private set; } = true;

        /// <summary>signal rematch_asked: the other player tapped REMATCH (the results screen offers to accept).</summary>
        public event Action RematchAsked;

        /// <summary>_forfeit: the other phone left during the match: it is this phone's.</summary>
        public bool Forfeit => forfeit;

        /// <summary>_net_begun: the first prep began (online it starts on both phones together).</summary>
        public bool NetBegun => netBegun;

        /// <summary>_net_their_ready: the other phone's arena said "ready" (it has loaded).</summary>
        public bool TheirReady => netTheirReady;

        /// <summary>_called_off: the session ended before the match's result (back to the lobby).</summary>
        public bool CalledOff => calledOff;

        /// <summary>_their_final: the other phone's own numbers at the match's end ("fin"), null until they came.</summary>
        public FinalNumbers TheirFinal => theirFinal;

        /// <summary>_enemy_id: the opponent's player id ("" offline).</summary>
        public string EnemyId => enemyId;

        /// <summary>The watch that sends the player's frags at their launch (null offline): the tests tick it.</summary>
        public ArenaNetWatch NetWatch => netWatch;

        // `online and not Game.session.is_host`: the invited phone (it starts at the other end, picks the other pairs).
        bool NetGuest => Online && !Session.IsHost;

        // Time.get_ticks_msec(): the fighters' clock (FighterBase.Clock, which tests hold) in whole ms.
        static long NowMs() => (long)(FighterBase.Clock() * 1000.0);

        // ---------------------------------------------------------------- the arena's start (_ready) and end (_exit_tree)

        // _ready's first online part, right after the room's rules: " · LOCAL" on the mode's name online (PLAY WITHOUT
        // INTERNET). True when the session ended while this phone was loading: back to the lobby, which says why (never a
        // match against the bot instead), and _ready returns there: the arena stays its map alone (no zone wall, no
        // fighters, no HUD bound, no navigation, no ambience, no minimap, no prep) until the lobby's scene replaces it.
        bool NetLoading()
        {
            if (Online && Session.Local)
                ModeName += " · LOCAL";
            Services.TryGet<GameState>(out var game);
            if (game == null || !game.Online || Online)
                return false;
            game.Online = false;
            ISession s = GameSession;
            bool lost = s != null && s.LastEndReason != "left";
            MatchNotice = new List<object>
            {
                lost ? "CONNECTION LOST" : "OPPONENT LEFT",
                (lost ? "The connection was lost" : "The other player left") + " before the match began. Nothing was counted.",
            };
            if (s != null && s.RejoinNotice != null && s.RejoinNotice.Count == 2)
                MatchNotice = new List<object>(s.RejoinNotice);         // (what ended the rejoin, and what it counted)
            loadEnded = true;
            GotoLobby();                        // (goto_lobby.call_deferred: the scene flow loads it after this frame)
            return true;
        }

        // _ready's online part, before the first prep: true when the arena starts no prep of its own. Online: the
        // results' rematch calls, the session's handlers (_net_setup). Every match: Guard.tampered.connect(_on_tampered),
        // and a detection from before this match voids it too (Guard reports each reason only once a session: checked at
        // the next tick, call_deferred).
        bool NetReady()
        {
            if (Services.TryGet(out guard))
            {
                guard.Tampered += OnTampered;
                tamperCheckDue = true;
            }
            if (!Online)
                return false;
            Rematch = this;
            NetSetup();
            return true;
        }

        // _exit_tree's session part (OnDestroy): an app closed in the background keeps its match to be rejoined (never
        // on the LAN: resume_allowed() is false there); else leave_session. Godot frees a node's connections with it:
        // here the handlers go in every case.
        void NetExit()
        {
            if (guard != null)
                guard.Tampered -= OnTampered;
            guard = null;
            if (!Online)
                return;
            UnhookSession();
            if (Session.AppPaused() && Session.ResumeAllowed())
            {
                netLeft = true;
                return;
            }
            LeaveSession();
        }

        /// <summary>
        /// leave_session(): this match's session is over for this arena: its handlers go and the other phone hears "bye"
        /// (Game.online off: the next arena reads it from the next challenge). The results' REMATCH calls it before a
        /// fresh challenge (or before accepting one).
        /// </summary>
        public void LeaveSession()
        {
            if (!Online || netLeft)
                return;
            netLeft = true;
            if (Services.TryGet<GameState>(out var game))
                game.Online = false;
            UnhookSession();
            Session.EndSession("left");
        }

        void UnhookSession()
        {
            ISession s = Session;
            s.EventReceived -= OnNetEvent;
            s.StateReceived -= OnNetState;
            s.SessionEnded -= OnNetEnded;
            s.PeerAwayChanged -= OnPeerAway;
        }

        // Game.goto_lobby(): the lobby scene (the app's ISceneFlow; none in the tests).
        static void GotoLobby()
        {
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }

        // ---------------------------------------------------------------- the match against another phone

        // _net_setup: the session's handlers, the events heard before the arena listened, "ready" to the other phone.
        // Back after a restart (never on the LAN), the match began long ago and was counted then (the file's note).
        void NetSetup()
        {
            ISession s = Session;
            netHost = s.IsHost;
            netWatch = ArenaNetWatch.Attach(this);
            s.EventReceived += OnNetEvent;
            s.StateReceived += OnNetState;
            s.SessionEnded += OnNetEnded;
            s.PeerAwayChanged += OnPeerAway;
            var queued = new List<object>(s.Queue);
            s.Queue.Clear();
            if (s.Resumed)
            {
                GDict note = s.ResumeNote ?? new GDict();
                resuming = true;
                netBegun = true;
                Counted = GV.Truthy(note.Get("counted"));
                ScorePlayer = ClampInt(Math.Max(NetInt(note.Get("mine", 0L)), 0L));
                ScoreBot = ClampInt(Math.Max(NetInt(note.Get("theirs", 0L)), 0L));
                object round = note.Get("round", 1L);
                resumeRound = GV.IsNum(round) ? (int)GMath.Clampi(GV.Int(round), 1, MAX_ROUNDS) : 1;
                NetSetPicks(RoundRules.PicksFromText(GV.Str(note.Get("picks", "")), Weapons.PICKABLE));
                Mark("online match rejoined after a restart");
            }
            s.SendEvent("ready");
            foreach (object q in queued)
            {
                if (q is IList pair && pair.Count == 2)
                    OnNetEvent(GV.Str(pair[0]), pair[1] as List<object>);
            }
            Mark("online match: " + (s.IsHost ? "host" : "guest"));
        }

        // _net_begin: the first prep, on both phones together (the host's "begin").
        void NetBegin()
        {
            if (netBegun)
                return;
            netBegun = true;
            if (Session.IsHost)
                Session.SendEvent("begin");
            StartPrep();
        }

        // _on_net_state: the other phone's player's state. Its last value is the sender's round: a packet from before a
        // round's reset is dropped; 20 a second come, far more is a flood (each can switch the gun and the stance).
        void OnNetState(float[] s)
        {
            if (s != null && s.Length == RemoteFighter.STATE_SIZE && RemotePack.Int(s[s.Length - 1]) == RoundIndex
                && Phase != ArenaPhase.Break && netRates.Ok("state", 30.0, 30.0, NowMs()))
                ((RemoteFighter)Bot).ApplyState(s, Session.LastStateSentMs);
        }

        // _on_net_event(kind, data): an event of the other phone's arena, each checked before it counts.
        void OnNetEvent(string kind, List<object> data)
        {
            data ??= NoData;
            if (!(Bot is RemoteFighter remote))
                return;
            switch (kind)
            {
                case "ready":
                    netTheirReady = true;
                    if (Session.IsHost)
                        NetBegin();
                    break;
                case "begin":
                    // (a resumed host sends it again: a guest that never heard the first one starts its prep)
                    if (!Session.IsHost && !netBegun)
                    {
                        NetBegin();
                        FollowHostClock();
                    }
                    break;
                case "pick":
                    // Its pick for this round (late ones still count: both must hold the same gun). A gun on cooldown is
                    // replaced by the first free one, as the picker's phone does.
                    if (data.Count == 2 && IsPickable(GV.Str(data[0])) && NetInt(data[1]) == RoundIndex && !IPick()
                        && (Phase == ArenaPhase.Prep || Phase == ArenaPhase.Fight) && !Rules.GunForced())
                    {
                        ApplyPick(LegalPick(GV.Str(data[0])));
                        PickIsOver(OneWay());           // (its prep goes on since it was sent: both fights start together)
                    }
                    break;
                case "shot":
                    // Its shots: muzzle flash, tracer, impact and sound here, while the round is fought and never faster
                    // than its gun (or fists) fire.
                    if (data.Count == 6 && Phase == ArenaPhase.Fight)
                    {
                        GVec3 origin = DuelNet.NetVec(data, 0);
                        GVec3 dir = DuelNet.NetVec(data, 3);
                        if (InHall(origin) && dir.IsFinite() && RemoteShotAllowed())
                            remote.RemoteShot(origin, dir);
                    }
                    break;
                case "hit":
                    // Only while the round is fought, never faster than this round's gun can fire, and never more than
                    // one bullet (pellet), punch or frag of it can do.
                    if (data.Count == 5 && IsZone(GV.Str(data[1])) && Phase == ArenaPhase.Fight && RemoteHitAllowed())
                    {
                        double amount = NetFloat(data[0]);
                        if (double.IsNaN(amount))
                            break;                      // (float() of it is a script error: nothing happens)
                        string zone = GV.Str(data[1]);
                        GVec3 at = GodotSpace.ToGodot(remote.transform.localPosition);
                        GVec3 hitFrom = DuelNet.NetVec(data, 2);
                        if (!InHall(hitFrom))
                            hitFrom = at;
                        // A hit says where it came from: its shooter for a bullet or a punch, the blast for a frag (which
                        // lands away from the thrower), so the kill feed can name the frag.
                        bool frag = zone == "body" && hitFrom.DistanceTo(at) > 2.5f;
                        Player.TakeDamage(GMath.Clampf(amount, 0.0, MaxRemoteHit(zone)), zone, remote,
                            transform.TransformPoint(GodotSpace.ToUnity(hitFrom)), frag ? "frag" : "");
                    }
                    break;
                case "died":
                    // Its player went down: [headshot, cause, round]. Only a hit of this phone's player ("gun", "frag") is a
                    // kill; the zone, a fall or leaving credit nobody.
                    if (remote.Alive && (data.Count == 1 || (data.Count == 3 && NetInt(data[2]) == RoundIndex))
                        && (Phase == ArenaPhase.Fight || Phase == ArenaPhase.Break))
                    {
                        string cause = data.Count == 3 ? GV.Str(data[1]) : "gun";      // (1.1.0 sent only the headshot)
                        bool byMe = cause == "gun" || cause == "frag";
                        remote.LastHitCause = cause == "frag" || cause == "zone" || cause == "fall" || cause == "left" || cause == "self"
                            ? cause : "";
                        if (byMe)
                            Player.Stats.Kills++;
                        remote.SetHpFromNet(0.0);      // (its last state may still carry the HP before the final blow)
                        remote.Die(byMe ? Player : null, NetBool(data[0]) && byMe);
                        if (byMe)
                            Hud?.ConfirmKill(remote.ChestPosition());      // the kill's sound and buzz, as against the bot
                    }
                    break;
                case "grenade":
                    if (data.Count == 6)
                    {
                        GVec3 at = DuelNet.NetVec(data, 0);
                        GVec3 vel = DuelNet.NetVec(data, 3);
                        if (vel.IsFinite() && RemoteSpawnAllowed("grenade", at))
                        {
                            // the thrower's phone deals its damage: this one is only for show
                            Grenade.Spawn(transform, remote, transform.TransformPoint(GodotSpace.ToUnity(at)),
                                transform.TransformDirection(GodotSpace.ToUnity(vel.LimitLength(30f))), true);
                        }
                    }
                    break;
                case "wall":
                    if (data.Count == 4)
                    {
                        GVec3 pos = DuelNet.NetVec(data, 0);
                        double yaw = GV.IsNum(data[3]) ? GV.Float(data[3]) : double.NaN;
                        if (double.IsFinite(yaw) && RemoteSpawnAllowed("wall", pos))
                        {
                            remote.ShowToss();
                            NetWallAt(pos, yaw);
                        }
                    }
                    break;
                case "rend":
                    // The host's word on this round: [round, winner (1 the host, -1 this phone, 0 a draw), the host's score,
                    // this phone's score, timed out, headshot, killer (1 / -1 / 0)].
                    if (data.Count == 7 && !Session.IsHost && NetInt(data[0]) == RoundIndex
                        && (Phase == ArenaPhase.Fight || Phase == ArenaPhase.Prep) && NetIntOk(data[1]) && NetIntOk(data[2])
                        && NetIntOk(data[3]) && NetIntOk(data[6]) && NetBoolOk(data[4]) && NetBoolOk(data[5]))
                    {
                        long w = NetInt(data[1]);
                        long k = NetInt(data[6]);
                        ScorePlayer = ClampInt(Math.Max(NetInt(data[3]), 0L));
                        ScoreBot = ClampInt(Math.Max(NetInt(data[2]), 0L));
                        IFighterView won = w == 1 ? (IFighterView)Bot : (w == -1 ? Player : null);
                        IFighterView killer = k == 1 ? (IFighterView)Bot : (k == -1 ? Player : null);
                        netSynced = true;
                        try
                        {
                            EndRound(won, NetBool(data[5]), NetBool(data[4]), killer);
                        }
                        finally
                        {
                            netSynced = false;
                        }
                        if (Phase == ArenaPhase.End)
                            SendFinal();
                    }
                    break;
                case "fin":
                    // The match is over on the other phone: its own player's numbers (_send_final). The host's also end
                    // this phone's match with its score if its last round left this one waiting for a next round (the host
                    // decides when the match ends, the round cap too).
                    FinalNumbers f = ArenaRules.FinalFrom(data, !netHost);
                    if (f != null && theirFinal == null && NetInt(data[0]) == RoundIndex
                        && (Phase == ArenaPhase.Fight || Phase == ArenaPhase.Break || Phase == ArenaPhase.End))
                    {
                        theirFinal = f;
                        if (!netHost && Phase != ArenaPhase.End)
                            ConcludeFromHost();
                    }
                    break;
                case "rm":
                    // After the match: the other player tapped REMATCH (the results screen asks this one); [whether their
                    // phone takes this one's challenges] (DUEL CHALLENGES FROM).
                    if (Phase == ArenaPhase.End && !RematchWanted && data.Count <= 1)
                    {
                        RematchWanted = true;
                        RematchTheyTake = !(data.Count == 1 && data[0] is bool takes && !takes);
                        RematchAsked?.Invoke();
                    }
                    break;
                case "round":
                    // The host starts each next round and sends the score as it counts it.
                    if (data.Count == 3 && !Session.IsHost && Phase == ArenaPhase.Break && NetInt(data[0]) == RoundIndex + 1L
                        && NetIntOk(data[1]) && NetIntOk(data[2]))
                    {
                        ScorePlayer = ClampInt(NetInt(data[2]));
                        ScoreBot = ClampInt(NetInt(data[1]));
                        NextRound();
                        FollowHostClock();
                    }
                    break;
                case "back":
                    // The other player is back after being away: this phone's word on its fighter. A host that is itself
                    // back from a restart has no word yet: both apps were closed, so its own note decides
                    // (_resume_from_note); a guest in that state answers nothing.
                    if (data.Count == 0 && netRates.Ok("back", 2.0, 3.0, NowMs()))
                    {
                        if (resuming && netHost)
                            ResumeFromNote();
                        SendSync();
                    }
                    break;
                case "sync":
                    OnSync(data);
                    break;
            }
        }

        // _on_peer_away(id, away): the other phone's player went AWAY (frozen here, its HP and death decided here) or came
        // back (this phone's word on its fighter goes to it at once: "sync").
        void OnPeerAway(string id, bool away)
        {
            if (!Online || netLeft)
                return;
            ((RemoteFighter)Bot).SetAway(away, true);
            if (!away)
                SendSync();
        }

        // _send_sync: this phone's word on the other phone's fighter and on the match, for that phone back from being away:
        // [round, phase, prep left or fight time, this phone's score, the other's score, its HP, alive, x, y, z, the round's
        // gun, what took it out, the match's picks (the weapon cooldown)]. The host's last word on a round that is over here
        // ("rend", and "fin" once the match is) goes again after it: the other phone missed it.
        void SendSync()
        {
            if (!SessionUp() || resuming)
                return;                         // (a fresh arena back from a restart has only blanks to tell)
            var r = (RemoteFighter)Bot;
            GVec3 at = GodotSpace.ToGodot(r.transform.localPosition);
            Session.SendEvent("sync", new List<object>
            {
                (long)RoundIndex, (long)Phase, Phase == ArenaPhase.Prep ? PrepLeft : Elapsed, (long)ScorePlayer, (long)ScoreBot,
                GMath.Snapped(r.HpValue, 0.1), r.Alive, GMath.Snapped(at.x, 0.01), GMath.Snapped(at.y, 0.01),
                GMath.Snapped(at.z, 0.01), PickedWeapon, downCause.TryGetValue(r, out string cause) ? cause : "",
                RoundRules.PicksText(picks),
            });
            if (netHost && lastRend.Count == 7 && NetInt(lastRend[0]) == RoundIndex
                && (Phase == ArenaPhase.Break || Phase == ArenaPhase.End))
            {
                Session.SendEvent("rend", lastRend);
                if (Phase == ArenaPhase.End)
                {
                    finalSent = false;
                    SendFinal();
                }
            }
        }

        // _on_sync(data): the other phone's word ("sync", see SendSync). The guest takes the host's picks (the weapon
        // cooldown) and follows the host's round as it stands (_follow_round); then either takes its own player's HP (never
        // more than it has: no healing back what it lost while away), its place and, gone down meanwhile, its death. The
        // host answers with its own word, so the guest follows its round.
        void OnSync(List<object> data)
        {
            if (!DuelNet.SyncSizeOk(data) || !netRates.Ok("sync", 2.0, 4.0, NowMs()) || !DuelNet.SyncOk(data, MAX_ROUNDS))
                return;
            int r = (int)GV.Int(data[0]);
            int ph = (int)GV.Int(data[1]);
            Session.Rejoined();
            if (resuming)
            {
                resuming = false;
                if (data.Count == 13)
                    NetSetPicks(RoundRules.PicksFromText((string)data[12], Weapons.PICKABLE));     // (the host's own were lost too)
                ResumeInto(r, ph, GV.Float(data[2]), GV.Int(data[3]), GV.Int(data[4]), (string)data[10]);
            }
            else if (!netHost)
            {
                if (data.Count == 13)
                    NetSetPicks(RoundRules.PicksFromText((string)data[12], Weapons.PICKABLE));     // the host's cooldowns
                FollowRound(r, ph, GV.Float(data[2]), GV.Int(data[3]), GV.Int(data[4]), (string)data[10]);
            }
            if (r == RoundIndex && ph == (int)Phase && (Phase == ArenaPhase.Fight || Phase == ArenaPhase.Prep) && Player.Alive)
            {
                var pos = new GVec3((float)GV.Float(data[7]), (float)GV.Float(data[8]), (float)GV.Float(data[9]));
                if (InHall(pos) && GodotSpace.ToGodot(Player.transform.localPosition).DistanceTo(pos) > 1.5f)
                    Player.NetPlace(GodotSpace.ToUnity(pos));          // where the others saw it stand meanwhile
                double hp = GMath.Clampf(GV.Float(data[5]), 0.0, FighterRules.MAX_HP);
                if ((bool)data[6] && hp > 0.0)
                {
                    Player.SetHpFromNet(Math.Min(Player.HpValue, hp));
                }
                else if (Phase == ArenaPhase.Fight)
                {
                    string cause = (string)data[11];
                    Player.LastHitCause = cause == "frag" || cause == "zone" || cause == "fall" || cause == "self" ? cause : "";
                    Player.SetHpFromNet(0.0);
                    Player.Die(cause == "gun" || cause == "frag" ? Bot : null, false);
                }
            }
            if (netHost)
                SendSync();
        }

        // _follow_round: the guest back from being away takes the host's round as it stands (it went on meanwhile, or this
        // phone went on alone): that round in the host's phase, with the host's score and gun.
        void FollowRound(int r, int ph, double clock, long hostScore, long myScore, string gun)
        {
            if (Phase == ArenaPhase.End)
                return;
            ScoreBot = ClampInt(Math.Max(hostScore, 0L));
            ScorePlayer = ClampInt(Math.Max(myScore, 0L));
            if (r != RoundIndex || (ph == (int)ArenaPhase.Fight && Phase != ArenaPhase.Fight)
                || (ph == (int)ArenaPhase.Prep && Phase != ArenaPhase.Prep))
            {
                netBegun = true;
                RoundIndex = r - 1;
                NextRound();                    // both back at their spawns, in that round's prep
                if (ph == (int)ArenaPhase.Fight)
                    StartFight();
            }
            if (IsPickable(gun) && gun != PickedWeapon)
                ApplyPick(gun);
            if (Phase == ArenaPhase.Fight && ph == (int)ArenaPhase.Fight)
            {
                Elapsed = GMath.Clampf(clock, 0.0, RoundTime());
                TimeLeft = RoundTime() - Elapsed;
            }
            else if (Phase == ArenaPhase.Prep && ph == (int)ArenaPhase.Prep)
            {
                PrepLeft = GMath.Clampf(clock, 0.0, PREP_TIME);
            }
        }

        // _resume_into: a fresh arena after a restart enters the match where the other phone's word says it stands: that
        // round in that phase with the score, the gun and the clock (the host says "begin" again: a guest still waiting
        // for the first one, lost with the restart, starts too). In a break the host starts the next round on both (its
        // "round"), the guest waits for it; a match over on the other phone ends here too. Back in a running round
        // (`quiet`), neither its band nor ZONE SHRINKING shows. (A session is never resumed on the LAN.)
        void ResumeInto(int r, int ph, double clock, long theirScore, long myScore, string gun, bool quiet = true)
        {
            ScoreBot = ClampInt(Math.Max(theirScore, 0L));
            ScorePlayer = ClampInt(Math.Max(myScore, 0L));
            Mark(GStr.Format("rejoined: round %d, phase %d", (long)r, (long)ph));
            if (ph == (int)ArenaPhase.Break)
            {
                RoundIndex = r;
                if (netHost)
                {
                    NextRound();
                }
                else
                {
                    FreezeAll();
                    Phase = ArenaPhase.Break;
                    breakT = 0.0;
                }
                return;
            }
            if (ph == (int)ArenaPhase.End && netHost)
            {
                RoundIndex = r;
                FreezeAll();
                Conclude();
                ShowMatchEnd();
                return;
            }
            RoundIndex = r - 1;
            NextRound();                        // that round's prep, both at their spawns
            if (IsPickable(gun))
            {
                ApplyPick(gun);
                ClosePick();
            }
            if (ph == (int)ArenaPhase.Prep)
            {
                PrepLeft = GMath.Clampf(clock, 0.5, PREP_TIME);
            }
            else
            {
                StartFight();
                Elapsed = GMath.Clampf(clock, 0.0, RoundTime());
                TimeLeft = RoundTime() - Elapsed;
            }
            if (quiet)
                RejoinedQuietly();
            if (netHost)
                Session.SendEvent("begin");     // (a guest whose first "begin" was lost with this app's start)
        }

        // _rejoined_quietly: back in a round that is already running, its band is not shown and a zone that already
        // shrinks there does so without the ZONE SHRINKING line; the next round's band shows as usual.
        void RejoinedQuietly()
        {
            quietRound = RoundIndex;            // (round 1's band, due at its fight's start, stays off too)
            Hud?.SkipRoundBanner();
            if (Phase == ArenaPhase.Fight && Elapsed >= RoundRules.STAGE1_S && ZoneState == "stationary")
                ZoneState = "shrinking";
        }

        // _resume_from_note: both apps were closed and opened again: the host takes the round its file's note was on, from
        // its prep, with the note's score and picks; its "sync" then places the guest there.
        void ResumeFromNote()
        {
            resuming = false;
            Session.Rejoined();
            int r = Math.Min(resumeRound, LastRound());
            string gun = picks.TryGetValue(RoundRules.PickRoundOf(r), out string g) ? g : "";
            ResumeInto(r, (int)ArenaPhase.Prep, PREP_TIME, ScoreBot, ScorePlayer, gun, false);     // (the round starts afresh)
        }

        // _on_net_ended(reason): the session ended before the match did. "left" (the other phone said bye, or went silent
        // while this one still has its link): once the first fight began that is a forfeit, the match is ours.
        // "connection lost": THIS phone lost the link, never a win: a counted match goes into the profile as QUIT MATCH
        // puts it (LEFT, a defeat). A match whose first fight had not begun counts nowhere either way. Both end here and
        // go back to the lobby, which says why.
        void OnNetEnded(string reason)
        {
            if (Phase == ArenaPhase.End)
                return;
            if (reason == "left" && Counted)
            {
                forfeit = true;
                var remote = (RemoteFighter)Bot;
                if (remote.Alive && Phase != ArenaPhase.Break)
                {
                    remote.LastHitCause = "left";       // the kill feed says LEFT, nobody's kill
                    remote.Die(null, false);
                }
                else
                {
                    EndRound(null);
                }
                Hud?.ShowCenter("OPPONENT LEFT", 2.5f, Color.white, 80, "YOU WIN");
                return;
            }
            bool lost = reason != "left";
            bool counts = Counted && !invalid;
            ClosePause();
            RecordLeft();
            calledOff = true;
            Phase = ArenaPhase.End;
            endT = 0.0;
            Time.timeScale = 1f;
            FreezeAll();
            string title = lost ? "CONNECTION LOST" : "OPPONENT LEFT";
            string sub = counts ? "THE MATCH COUNTS AS LEFT" : "THE MATCH DID NOT START";
            Hud?.ShowCenter(title, 2.6f, lost ? NetBad : Color.white, 80, sub);
            MatchNotice = new List<object>
            {
                title,
                counts ? "The connection was lost: the match counts as LEFT (a defeat)."
                    : (lost ? "The connection was lost before the match began. Nothing was counted."
                        : Bot.DisplayName + " left before the match began. Nothing was counted."),
            };
        }

        // ---------------------------------------------------------------- the bounds of the other phone's reports

        // _remote_arms: the weapons whose numbers bound the other phone's reports (a hit does not say which weapon made
        // it): this round's gun (the same on both phones, not that fighter's own) and the fists always, and the sidearm
        // while that phone's states have it in hand or had it within RemoteFighter.HELD_GRACE_MS. One list, filled again.
        IReadOnlyList<WeaponDef> RemoteArms()
        {
            remoteArms.Clear();
            remoteArms.Add(Weapons.Def(RoundGun()));
            remoteArms.Add(Weapons.Def("fists"));
            if (Bot is RemoteFighter remote && remote.HeldRecently(Weapons.SIDE))
                remoteArms.Add(Weapons.Def(Weapons.SIDEARM));
            return remoteArms;
        }

        // _max_remote_hit(zone): the most one reported hit can do in this zone (DuelNet.MaxRemoteHit of RemoteArms).
        double MaxRemoteHit(string zone) => DuelNet.MaxRemoteHit(RemoteArms(), zone);

        // _remote_hit_allowed: hit reports no faster than the weapons it may hold fire (all their pellets), with headroom
        // for network bunching (Weapons.hit_rate).
        bool RemoteHitAllowed()
        {
            GVec2 r = DuelNet.HitRate(RemoteArms());
            return netRates.Ok("hit", r.x, r.y, NowMs());
        }

        // _remote_shot_allowed: shot reports (one per trigger pull), the fastest of the weapons it may hold, with headroom.
        bool RemoteShotAllowed()
        {
            DuelNet.ShotRate(RemoteArms(), out double rate, out double burst);
            return netRates.Ok("shot", rate, burst, NowMs());
        }

        // _remote_spawn_allowed(kind, pos): a wall or frag of the other phone's player while the round is fought (or about
        // to be: the guest's prep ends a moment after the host's), at a real spot in the hall, within the items that
        // player has this round (spawn_cap) and no faster than a hand can use them. Anything else is dropped: each one is
        // a body, a mesh, effects and sounds here.
        bool RemoteSpawnAllowed(string kind, GVec3 pos)
        {
            if (!(Phase == ArenaPhase.Fight || (Phase == ArenaPhase.Prep && PrepLeft < 2.0)) || !InHall(pos))
                return false;
            bool wall = kind == "wall";
            long used = wall ? wallsThem : fragsThem;
            if (used >= SpawnCap(kind) || !netRates.Ok(kind, 2.5, 3.0, NowMs()))
                return false;
            if (wall)
                wallsThem++;
            else
                fragsThem++;
            return true;
        }

        // _net_wall_at(pos, yaw): the other phone's wall: where that phone put it down, or as near as stands clear of the
        // fighters run here (ShieldWallBoxes.ClearSpot), else none (still one of its walls: wallsThem took it).
        void NetWallAt(GVec3 pos, double yaw)
        {
            var fwd = new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));
            if (ShieldWallBoxes.ClearSpot(World, pos, fwd, out GVec3 at))
                knownWalls.Add(ShieldWall.Place(transform, World, GodotSpace.ToUnity(at), GodotSpace.ToUnity(fwd)));
        }

        /// <summary>
        /// spawn_cap(kind): the walls ("wall") or frags ("grenade") one player may use in a round: the round's starting
        /// items, or a custom room's unlimited ones up to DuelNet.ROOM_SPAWN_CAP (this phone's player keeps to the same
        /// number, so both phones show the same walls).
        /// </summary>
        public long SpawnCap(string kind) => DuelNet.SpawnCap(Rules, kind);

        // _in_hall(p): a point the other phone may name (DuelNet.InHall on the map's rect, Godot X / Z).
        bool InHall(GVec3 p)
        {
            Rect m = Map.MapRect;
            return DuelNet.InHall(p, new GRect2(m.x, m.y, m.width, m.height));
        }

        // ---------------------------------------------------------------- the room's rules

        // _rules_to_fighters: a custom room's health, speed, jump and aim-assist rules on every fighter (today's values
        // in any other match: RoomRules.Active).
        void RulesToFighters()
        {
            double hpMax = Rules.Hp(), speed = Rules.SpeedMult(), jump = Rules.JumpMult();
            Player.SetRoomRules(hpMax, speed, jump);
            Bot.SetRoomRules(hpMax, speed, jump);
            Player.RoomAssist = Rules.AimAssist();
        }

        // _apply_room_rules: a custom room's unlimited ammo, walls or frags top this phone's player up (each phone runs its
        // own player; both got the same rules with the invite). Nothing in any other match (the LAN's rules are today's).
        void ApplyRoomRules()
        {
            if (!Rules.Custom || Player == null)
                return;
            if (!Rules.Throwables())
            {
                if (Player.Shields > 0)
                    Player.SetShields(0);
                if (Player.Grenades > 0)
                    Player.SetGrenades(0);
            }
            GDict r = Rules.Rules;
            long walls = Math.Min(9L, SpawnCap("wall") - wallsMine);
            if (GV.Truthy(r.Get("walls")) && Player.Shields < walls)
                Player.SetShields((int)walls);
            long frags = Math.Min(9L, SpawnCap("grenade") - fragsMine);
            if (GV.Truthy(r.Get("frags")) && Player.Grenades < frags)
                Player.SetGrenades((int)frags);
            if (GV.Truthy(r.Get("ammo")))
            {
                for (int i = 0; i < Player.WeaponCount; i++)
                {
                    WeaponState w = Player.WeaponAt(i);
                    if (!w.Infinite() && w.Reserve < 300)
                        w.Reserve = 999;
                }
            }
        }

        // ---------------------------------------------------------------- what goes out

        // net_hit(amount, zone, from_pos): RemoteFighter's HitSent, for every hit this phone's player lands on it.
        void NetHitSent(RemoteFighter target, FighterBase attacker, double amount, string zone, Vector3 fromPos)
        {
            GVec3 from = GodotSpace.ToGodot(transform.InverseTransformPoint(fromPos));
            hitOut.Clear();
            hitOut.Add(amount);
            hitOut.Add(zone);
            AddVec(hitOut, from);
            Session.SendEvent("hit", hitOut);
        }

        // net_shot(origin, dir): the player's shot (or punch) as _try_fire sends it, after perform_shot (the player's Fired:
        // its hits went out first): the line Player.NetShotLine works out again.
        void NetFired(WeaponState w)
        {
            if (!Online)
                return;
            Player.NetShotLine(out Vector3 start, out Vector3 fwd);
            GVec3 o = GodotSpace.ToGodot(transform.InverseTransformPoint(start));
            GVec3 d = GodotSpace.ToGodot(transform.InverseTransformDirection(fwd));
            shotOut.Clear();
            AddVec(shotOut, o);
            AddVec(shotOut, d);
            Session.SendEvent("shot", shotOut);
        }

        // net_wall, by the arena's tick (see knownWalls): the walls this phone's player put down since its last tick.
        void NetWatchWalls()
        {
            if (!Online || Player == null)
                return;
            int shields = Player.Shields;
            if (shields < netShieldsSeen)
                NetSendWalls(netShieldsSeen - shields);
        }

        // net_grenade, by ArenaNetWatch's tick (after the fighters', before the physics step): the frag of a throw of this
        // phone's player that ended in this tick.
        internal void NetWatchFrags()
        {
            if (!Online || Player == null)
                return;
            bool throwing = Player.Throwing;
            if (netWasThrowing && !throwing)
                NetSendGrenade();
            netWasThrowing = throwing;
        }

        // net_wall(pos, fwd): [x, y, z, atan2(-fwd.x, -fwd.z)] of each wall new among the arena's children (the newest
        // last), counted against spawn_cap.
        void NetSendWalls(int count)
        {
            for (int i = transform.childCount - 1; i >= 0 && count > 0; i--)
            {
                if (!transform.GetChild(i).TryGetComponent(out ShieldWall wall) || knownWalls.Contains(wall))
                    continue;
                knownWalls.Add(wall);
                count--;
                wallsMine++;
                GVec3 pos = GodotSpace.ToGodot(wall.transform.localPosition);
                GVec3 fwd = GodotSpace.ToGodot(wall.transform.localRotation * Vector3.forward);
                wallOut.Clear();
                AddVec(wallOut, pos);
                wallOut.Add(Math.Atan2(-fwd.x, -fwd.z));
                Session.SendEvent("wall", wallOut);
            }
        }

        // net_grenade(pos, vel): the player's newest frag not sent yet, where it left the hand and how fast (the physics
        // step has not moved it yet).
        void NetSendGrenade()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (!transform.GetChild(i).TryGetComponent(out Grenade g) || g.Thrower != Player || g.Cosmetic || g.Body == null
                    || sentGrenades.Contains(g))
                    continue;
                sentGrenades.Add(g);
                fragsMine++;
                GVec3 at = GodotSpace.ToGodot(transform.InverseTransformPoint(g.Body.position));
                GVec3 vel = GodotSpace.ToGodot(transform.InverseTransformDirection(g.Body.linearVelocity));
                fragOut.Clear();
                AddVec(fragOut, at);
                AddVec(fragOut, vel);
                Session.SendEvent("grenade", fragOut);
                return;
            }
        }

        // ---------------------------------------------------------------- the host's word

        // _net_decide(timed_out), the host: the round as it stands now (the deaths it learned of; at the time-out the
        // higher HP: DuelNet.Decide), decided here and sent to the guest ("rend"), which shows exactly this.
        void NetDecide(bool timedOut = false)
        {
            if (Phase != ArenaPhase.Fight)
                return;
            settleT = -1.0;
            int result = DuelNet.Decide(deathMe, deathMeAt, deathThem, deathThemAt, Player.HpValue, Bot.HpValue,
                ref timedOut, out int lostBy);
            IFighterView won = result > 0 ? (IFighterView)Player : (result < 0 ? Bot : null);
            IFighterView killer = lostBy > 0 ? deathMeKiller : (lostBy < 0 ? deathThemKiller : null);
            bool hs = lostBy > 0 ? deathMeHs : (lostBy < 0 && deathThemHs);
            if (timedOut)
                Mark("time up");
            EndRound(won, hs, timedOut, killer);
            lastRend = new List<object>
            {
                (long)RoundIndex, IsPlayer(won) ? 1L : (won != null ? -1L : 0L), (long)ScorePlayer, (long)ScoreBot, timedOut, hs,
                IsPlayer(killer) ? 1L : (killer != null && ReferenceEquals(killer, Bot) ? -1L : 0L),
            };
            Session.SendEvent("rend", lastRend);
            if (Phase == ArenaPhase.End)
                SendFinal();                    // (after its "rend": the guest ends the match with it, then takes these)
        }

        // _one_way(): the time a message takes from one phone to the other (DuelNet.OneWay of the session's round trips).
        double OneWay() => DuelNet.OneWay(Session.PeerRtt, Session.RelayRtt);

        /// <summary>
        /// ahead_trip(): the trip (s) the other phone's states are taken to take, for where its fighter is now
        /// (RemoteFighter.AheadMotion: the fighters run here hold back from it), which errs long: half the round trip to
        /// that phone once it is measured, as long as it is up to 1 s (not OneWay's 0.5: a trip taken shorter than it is
        /// lets two players pass through each other), before that at least 0.3 s (NetSmoother.AheadTripFor).
        /// </summary>
        public double AheadTrip() => NetSmoother.AheadTripFor(Session.PeerRtt, Session.RelayRtt);

        // _follow_host_clock: the guest's prep starts when the host's "begin" / "round" arrives, the one-way trip late: it
        // is shortened by that, so both fights (and their zones) start about together, on the host's clock.
        void FollowHostClock()
        {
            if (Phase == ArenaPhase.Prep)
                PrepLeft = Math.Max(PrepLeft - OneWay(), 0.5);
        }

        // _conclude_from_host, the guest: the host's "fin" says the match is over while this phone still waits for a next
        // round (or for the last round's word): it ends here too, with the host's score.
        void ConcludeFromHost()
        {
            ScorePlayer = ClampInt(theirFinal.GuestScore);
            ScoreBot = ClampInt(theirFinal.HostScore);
            ClosePause();
            FreezeAll();
            Conclude();
            ShowMatchEnd();
            SendFinal();
        }

        // _send_final: once the match is over, this phone's own player's numbers to the other phone ("fin": [round, match
        // time, host's HP, guest's HP, host's rounds, guest's rounds, kills, damage, headshots, shots, hits]; time, HP and
        // rounds only from the host, -1 from the guest), so both results show the same table.
        void SendFinal()
        {
            if (!Online || finalSent || netLeft || !Session.InSession)
                return;
            finalSent = true;
            MatchStats st = combat.Stats(Player);
            bool h = netHost;
            Session.SendEvent("fin", new List<object>
            {
                (long)RoundIndex, h ? GMath.Snapped(MatchTime, 0.01) : -1.0, h ? ShownHp(Player) : -1L, h ? ShownHp(Bot) : -1L,
                h ? (long)ScorePlayer : -1L, h ? (long)ScoreBot : -1L, (long)st.Kills, GMath.Roundi(st.Damage),
                (long)st.Headshots, (long)st.Shots, (long)st.Hits,
            });
        }

        // _awaits_final(): online the results wait (FINAL_WAIT_S at most) for the other phone's own numbers ("fin"), so both
        // show the same table; not after a forfeit or once the other phone is gone.
        bool AwaitsFinal() => Online && !forfeit && !invalid && theirFinal == null && !netLeft && Session.InSession;

        // ---------------------------------------------------------------- the results' calls (IMatchRematch)

        /// <summary>
        /// ask_rematch(takes): the results' REMATCH tells the other phone ("rm", with whether this phone takes their
        /// challenges) while the match's session is still up; false when it is not (the results then send a fresh
        /// challenge).
        /// </summary>
        public bool AskRematch(bool takes = true)
        {
            if (!SessionUp() || Phase != ArenaPhase.End)
                return false;
            if (!rematchSent)
            {
                rematchSent = true;
                Session.SendEvent("rm", new List<object> { takes });
            }
            return true;
        }

        /// <summary>hosted(): this phone hosted the online match (its results send the fresh challenge of a rematch).</summary>
        public bool Hosted() => Online && netHost;

        /// <summary>session_up(): the online match's session is still up (both phones on their results).</summary>
        public bool SessionUp() => Online && !netLeft && Session.InSession;

        // ---------------------------------------------------------------- the integrity check

        // _on_tampered(reason): a detection voids the match (also when the fight is over but its result not recorded yet):
        // it ends here with the INTEGRITY CHECK FAILED line.
        void OnTampered(string reason)
        {
            if (resultShown)
                return;
            invalid = true;
            if (Phase == ArenaPhase.End)
                return;
            Phase = ArenaPhase.End;
            FreezeAll();
            Hud?.ShowCenter("INTEGRITY CHECK FAILED", 3f, NetBad, 60, "this match will not count (" + reason + ")");
        }

        // ---------------------------------------------------------------- the round's flow's online lines

        // _physics_process's first part: a detection from before the match (once, the tick after the start), the walls
        // this phone's player put down (its frags: ArenaNetWatch), the room's rules (_apply_room_rules), then online (not
        // at the match's end) this phone's player's state every state_interval (3 ticks of 1/60 s add up to a hair under
        // 0.05 s), or while back from being away "back" once a second (the other phone's word first: "sync").
        void NetPhysics(double delta)
        {
            if (tamperCheckDue)
            {
                tamperCheckDue = false;
                foreach (string reason in TamperReasons)
                {
                    if (guard != null && guard.Flags.Contains(reason))
                    {
                        OnTampered(reason);
                        break;
                    }
                }
            }
            NetWatchWalls();
            ApplyRoomRules();
            if (!Online)
                return;
            netShieldsSeen = Player.Shields;
            if (Phase == ArenaPhase.End)
                return;
            netT += delta;
            if (netT >= Session.StateInterval - 0.002)
            {
                backT -= netT;
                netT = 0.0;
                if (!Session.Rejoining())
                {
                    RemoteFighter.Pack(Player, stateOut, RoundIndex);
                    Session.SendState(stateOut);
                }
                else if (backT <= 0.0)
                {
                    backT = 1.0;
                    Session.SendEvent("back");
                }
            }
        }

        // Phase.PREP when online and (not _net_begun or _resuming): the first prep starts on both phones together, never
        // alone; and a session that ended during the load plays nothing here.
        bool NetHoldsPrep() => loadEnded || (Online && (!netBegun || resuming));

        // The fight's online part before the time-out: the host's settling of the round's deaths (_settle_t, then
        // _net_decide); the guest's time-out waits for the host's word ("rend") and decides alone only if it never comes
        // (10 s). True when the time-out is not this tick's.
        bool NetFightTick(double delta)
        {
            if (settleT >= 0.0)
            {
                settleT -= delta;
                if (settleT <= 0.0)
                    NetDecide();
                return true;
            }
            if (TimeLeft <= 0.0 && NetGuest)
            {
                netTimeupT = Math.Max(netTimeupT, 0.0) + delta;
                if (netTimeupT > 10.0)
                    Timeout();
                return true;
            }
            return false;
        }

        // _timeout's online part: the host decides the time-out with the round's deaths (_net_decide(true)), not after a
        // forfeit.
        bool NetTimeout()
        {
            if (!Online || !Session.IsHost || forfeit)
                return false;
            NetDecide(true);
            return true;
        }

        // Phase.END's online part: a match called off goes back to the lobby 2.6 s after its end (no results); the results
        // wait for the other phone's "fin" (_awaits_final) up to RESULTS_DELAY_S + FINAL_WAIT_S. True: no results yet.
        bool NetHoldsResults()
        {
            if (calledOff)
            {
                if (endT > 2.6 && !leftScene)
                {
                    leftScene = true;
                    GotoLobby();
                }
                return true;
            }
            return AwaitsFinal() && endT <= RESULTS_DELAY_S + FINAL_WAIT_S;
        }

        // Phase.BREAK's online part: the host starts the next round; the guest goes on alone 8 s after the break if its
        // "round" never comes.
        bool NetHoldsBreak() => NetGuest && breakT < BREAK_TIME + 8.0;

        // _start_prep's online part: the round's deaths, the settling, the walls and frags used, the room's rules.
        void NetPrep()
        {
            deathMe = deathThem = false;
            deathMeKiller = deathThemKiller = null;
            deathMeHs = deathThemHs = false;
            settleT = -1.0;
            wallsThem = fragsThem = wallsMine = fragsMine = 0;
            knownWalls.Clear();
            sentGrenades.Clear();
            ApplyRoomRules();
            netShieldsSeen = Player.Shields;
            netWasThrowing = Player.Throwing;
        }

        // _spawn_fighters' online part (the fighter is already a RemoteFighter, wearing NetOpponentBundle()): the guest
        // starts at the other end; the opponent's name and id; its hits go out (net_hit), the player's shots too
        // (net_shot). Then _rules_to_fighters (every match).
        void NetSpawned()
        {
            RulesToFighters();
            if (!Online)
                return;
            NetSpawnSwap();
            GDict opponent = Session.Opponent ?? new GDict();
            Bot.DisplayName = GV.Str(opponent.Get("name", "PLAYER"));
            enemyId = GV.Str(opponent.Get("id", ""));
            var remote = (RemoteFighter)Bot;
            remote.HitSent += NetHitSent;
            remote.AheadTrip = AheadTrip;
            Player.Fired += NetFired;
        }

        // _spawn_fighters' bot_bundle online: the other phone's fighter wears its player's (Game.session.opponent.bundle).
        string NetOpponentBundle() => GV.Str((Session.Opponent ?? new GDict()).Get("bundle", "default"));

        // The guest's ends (_spawn_fighters, _next_round): the player at spawn B facing spawn B's yaw, the other phone's
        // fighter at spawn A.
        void NetSpawnSwap()
        {
            if (!NetGuest)
                return;
            Player.ResetForRound(Map.SpawnB, Map.SpawnBYaw);
            Bot.ResetForRound(Map.SpawnA, Map.SpawnAYaw);
        }

        // _next_round's online part: the host starts each next round on both phones, with the score as it counts it.
        void NetRound()
        {
            if (Online && Session.IsHost)
                Session.SendEvent("round", new List<object> { (long)RoundIndex, (long)ScorePlayer, (long)ScoreBot });
        }

        // _start_fight's online part: the guest's time-out wait anew; the session file's note (never written on the LAN).
        void NetFightStarts()
        {
            netTimeupT = -1.0;
            if (Online && SessionUp())
                Session.NoteMatch(Counted, ScorePlayer, ScoreBot, ModeName, RoundIndex, RoundRules.PicksText(picks));
        }

        // _on_weapon_picked's online part: the pick to the other phone.
        void NetPicked(string id)
        {
            if (Online)
                Session.SendEvent("pick", new List<object> { id, (long)RoundIndex });
        }

        // _on_fighter_died's report: this phone's player went down ([headshot by a gun, cause, round]).
        void NetDied(IFighterView victim, string cause, bool headshot)
        {
            if (Online && IsPlayer(victim))
                Session.SendEvent("died", new List<object> { headshot && cause == "gun", cause, (long)RoundIndex });
        }

        // _on_fighter_died's online part: the host decides the round (a moment later: a second death that close makes it
        // a draw); the guest waits for its word. True: the round is not decided here now.
        bool NetDeath(IFighterView victim, IFighterView killer, bool headshot)
        {
            if (!Online || forfeit)
                return false;
            if (Session.IsHost)
            {
                double trip = OneWay();
                bool mine = IsPlayer(victim);
                double late = mine ? 0.0 : trip;
                double at = NowMs() / 1000.0 - late;
                if (mine)
                {
                    deathMe = true;
                    deathMeKiller = killer;
                    deathMeHs = headshot;
                    deathMeAt = at;
                }
                else
                {
                    deathThem = true;
                    deathThemKiller = killer;
                    deathThemHs = headshot;
                    deathThemAt = at;
                }
                if (settleT < 0.0)
                    settleT = DuelNet.DEATH_SETTLE_S + trip - late;
            }
            return true;
        }

        // _end_round's online part: the settling over; the session file's note (never written on the LAN).
        void NetRoundEnded(int mine, int theirs)
        {
            settleT = -1.0;
            if (Online && SessionUp())
                Session.NoteMatch(Counted, mine, theirs, ModeName, RoundIndex + 1, RoundRules.PicksText(picks));
        }

        // _conclude's forfeit: the other phone left: the match is this phone's, never a draw.
        void NetForfeitWin()
        {
            if (!forfeit)
                return;
            draw = false;
            winner = Player;
        }

        // scoreboard_rows' online part: once the match is over, the opponent's row has the numbers its own phone sent.
        MatchStats NetTheirStats(MatchStats seen)
        {
            if (theirFinal == null)
                return seen;
            theirStats.Kills = (int)theirFinal.Kills;
            theirStats.Damage = theirFinal.Damage;
            theirStats.Headshots = (int)theirFinal.Headshots;
            theirStats.Shots = (int)theirFinal.Shots;
            theirStats.Hits = (int)theirFinal.Hits;
            theirStats.Taken = seen.Taken;
            return theirStats;
        }

        // _shown_hp's online part: the guest shows the host's numbers (those it decided the rounds with).
        bool NetShownHp(IFighterView f, out long hp)
        {
            hp = 0L;
            if (!Online || netHost || theirFinal == null || theirFinal.HostHp < 0)
                return false;
            hp = IsPlayer(f) ? theirFinal.GuestHp : theirFinal.HostHp;
            return true;
        }

        // _match_result's online part: the guest's time is the host's ("fin"); ONLINE (LOCAL: PLAY WITHOUT INTERNET) for
        // the difficulty, the opponent's id, "local", and "opponent_left" after a forfeit.
        GDict NetResult(GDict r)
        {
            if (!Online)
                return r;
            if (!netHost && theirFinal != null && theirFinal.Time >= 0.0)
                r["time"] = theirFinal.Time;
            r["difficulty"] = Session.Local ? "LOCAL" : "ONLINE";
            r["enemy_id"] = enemyId;
            r["local"] = Session.Local;
            r["opponent_left"] = forfeit;
            return r;
        }

        // _record_decided's and record_left's online part: the session file goes with the result (nothing left to rejoin).
        void NetRecorded()
        {
            if (Online)
                Session.MatchRecorded();
        }

        // _notification's guard on recording the decided match as the app goes (to the background, or closed): not a
        // match called off (the session ended with no result to show: record_left did what counts) nor once the arena is
        // on its way to the lobby, and only with its player (a session that ended during the load has none).
        bool NetRecordsAsAppGoes() => !calledOff && !leftScene && Player != null;

        // open_pause's online part: an online match keeps running on the other phone: the menu is an overlay (the tree is
        // not paused, the clock runs on). True: opened here (or nothing to open: the session ended during the load, the
        // lobby is on its way; arena.gd has no pause layer then).
        bool NetPauseOpen()
        {
            if (loadEnded)
                return true;
            if (!Online)
                return false;
            Mark("pause opened");
            Screens.OpenPause(this, OnPauseClosed);
            return true;
        }

        // NOTIFICATION_APPLICATION_PAUSED in a fight: online the match runs on (a returning player sees it, not a menu).
        void NetFightPaused()
        {
            if (Online)
                Hud?.ReleaseAll();
            else
                OpenPause();
        }

        // zone_final_for(r) online: every phone of the match the same spot (Cloud.match_seed of "zone" and the round: a
        // 64-bit seed, ArenaRules.ZoneFinalFor's draw).
        GVec3 NetZoneFinalFor(int r)
        {
            IReadOnlyList<Rect> obstacles = Map.Obstacles;
            netObstacles.Clear();
            for (int i = 0; i < obstacles.Count; i++)
                netObstacles.Add(new GRect2(obstacles[i].x, obstacles[i].y, obstacles[i].width, obstacles[i].height));
            return ArenaRules.ZoneFinalFor(Session.MatchSeed(ArenaRules.ZoneSeedKey(r)), MapBuilder.HX, MapBuilder.HZ,
                netObstacles, GodotSpace.ToGodot(Map.ZoneCenter));
        }

        // forced_pick()'s draw online: Cloud.match_seed of "gun" and this pick round, alike on both phones (a custom room's
        // RANDOM gun; the LAN's rules are always today's, so it never draws there).
        long NetGunDraw() => Session.MatchSeed(GStr.Format("gun%d", RoundRules.PickRoundOf(RoundIndex)));

        // ---------------------------------------------------------------- small helpers

        // A point or a direction in an event's data: its three numbers (doubles, as the other phone's JSON gives them).
        static void AddVec(List<object> data, GVec3 v)
        {
            data.Add((double)v.x);
            data.Add((double)v.y);
            data.Add((double)v.z);
        }

        // picks = the other phone's (or the note's) picks: the weapon cooldown, as IArenaView reads it too.
        void NetSetPicks(Dictionary<long, string> from)
        {
            picks.Clear();
            picksShown.Clear();
            foreach (KeyValuePair<long, string> kv in from)
            {
                picks[kv.Key] = kv.Value;
                picksShown[(int)kv.Key] = kv.Value;
            }
            picksChanged++;
        }

        static bool IsPickable(string id)
        {
            for (int i = 0; i < Weapons.PICKABLE.Count; i++)
            {
                if (string.Equals(Weapons.PICKABLE[i], id, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static bool IsZone(string zone) => zone == "head" || zone == "body" || zone == "limb";

        // GDScript's int(v) of a value from the other phone (a number truncated, a bool, a text read as a number);
        // long.MinValue where int() is a script error (nothing, a list, a dictionary): no check passes with it. A handler
        // that keeps such a value checks NetIntOk first: Godot's script error ends the handler there, with nothing done.
        static long NetInt(object v) => NetIntOk(v) ? GV.Int(v) : long.MinValue;

        static bool NetIntOk(object v) => v is bool || v is string || GV.IsNum(v);

        // float(v) of such a value (NaN where float() is a script error).
        static double NetFloat(object v) => NetIntOk(v) ? GV.Float(v) : double.NaN;

        // bool(v): a bool, or a number not 0 (NetBoolOk: what bool() takes).
        static bool NetBool(object v) => v is bool b ? b : GV.IsNum(v) && GV.Float(v) != 0.0;

        static bool NetBoolOk(object v) => v is bool || GV.IsNum(v);

        // A GDScript int as the arena's int fields keep it.
        static int ClampInt(long v) => (int)Math.Max(Math.Min(v, int.MaxValue), int.MinValue);
    }
}
