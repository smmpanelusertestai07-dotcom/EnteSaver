// Squad lane (unity/squad STEP 2): scripts/team_arena.gd on main (46a80e5; the file's last commit f706aaf) as a mode of
// the partial Arena: DUO (2 vs 2) and SQUAD (4 vs 4) on CARGO CAGE, set up from Game.team_match (Arena.CreateTeam; the
// scene's entry is App/Scenes/TeamArenaEntry.cs). This file: _ready's team_size and all_human, the read API (team_of,
// ally, members, team_leader, status_of, slot_fighter, slot_stats, team_rounds_to_win, spawn_spot, stage2_time), the
// match on this phone (_spawn_fighters, _on_nav_baked, _entry, _spawn_for, _yaw_for and the offline seams is_referee,
// _referee_waits, runs_here and _fighter_for), the prep in which every fighter picks its own gun (_start_prep,
// _on_weapon_picked, _set_pick, _bot_pick), _start_fight, _physics_process, _update_shadow_cut (SHADOW_CUT_M), zone_hurts
// and quiet_stage_change, and the views the HUD (ITeamArenaView) and the bots (IBotTeam) read. The methods of Arena.cs that
// team_arena.gd overrides (SpawnFighters, StartPrep, StartFight, OnNavBaked, Tick, ZoneHurts, Stage2Time,
// QuietStageChange) start with a one-line guard into here; the 1 vs 1 never enters it. The revives and the spectating
// are Arena.TeamRevive.cs's; the referee's decisions, the rounds and the results are Arena.TeamRounds.cs's (STEP 3: the
// partial methods at the end of this file); the online seams _net_tick and _announce stay offline nothing.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;

namespace WolfArena.Game
{
    public sealed partial class Arena : ITeamArenaView, IBotTeam
    {
        // _start_prep's line under PREPARE while every fighter picks its own gun
        const string TeamPickNote = "EVERY FIGHTER PICKS A GUN";

        static readonly ReadOnlyCollection<FighterBase> NoFighters = Array.AsReadOnly(new FighterBase[0]);
        static readonly ReadOnlyCollection<IFighterView> NoViews = Array.AsReadOnly(new IFighterView[0]);

        [ThreadStatic] static GDict pendingTeamMatch;      // CreateTeam's match, until Create's SpawnFighters takes it

        readonly List<object> roster = new List<object>();
        readonly List<FighterBase> teamSlots = new List<FighterBase>();         // slots: every fighter by its slot (null: none)
        readonly List<FighterBase> teamFighters = new List<FighterBase>();      // fighters: in the roster's order
        readonly List<FighterBase>[] teamMembers = { new List<FighterBase>(4), new List<FighterBase>(4) };
        readonly List<IFighterView>[] teamViews = { new List<IFighterView>(4), new List<IFighterView>(4) };
        ReadOnlyCollection<FighterBase>[] membersRead;          // members(t), made once the slots are filled
        ReadOnlyCollection<IFighterView>[] viewsRead;
        readonly Dictionary<int, string> teamPicked = new Dictionary<int, string>();    // _picked: slot -> its gun this round
        readonly List<int> pickOrder = new List<int>();         // _pick_at's slots in the order they were set
        double[] pickAt = new double[0];                        // _pick_at: bot slot -> s until it picks (prep)
        bool[] pickWaits = new bool[0];                         // (the slot is in _pick_at)
        ShadowCut shadowCut = new ShadowCut(0);                 // _shadow_cut: the far fighters' shadows (the online match's too)
        double teamSettleT = -1.0;                              // _settle_t: a team is down; the round is decided at 0

        /// <summary>The arena is a TeamArena (Arena.CreateTeam: DUO / SQUAD), not the 1 vs 1.</summary>
        public bool IsTeamArena { get; private set; }

        /// <summary>team_size: players a team (2 DUO, 4 SQUAD; the HUD: more than 1 means a team match); 0 in the 1 vs 1.</summary>
        public int TeamSize { get; private set; }

        /// <summary>my_team: the player's team (0 / 1).</summary>
        public int MyTeam { get; private set; }

        /// <summary>my_slot: the player's roster slot (Game.team_match.my_slot).</summary>
        public int MySlot { get; private set; }

        /// <summary>all_human: an all-human match (Game.team_match "multi"): no bots.</summary>
        public bool AllHuman { get; private set; }

        /// <summary>Game.team_match as this arena was set up from it ({} in the 1 vs 1).</summary>
        public GDict TeamMatch { get; private set; } = new GDict();

        /// <summary>roster: Game.team_match.roster ({"slot", "id", "name", "bundle", "team", "bot", "diff"} each).</summary>
        public IReadOnlyList<object> Roster => roster;

        /// <summary>referee: who is up, knocked or out this round, and which team won it (TeamReferee).</summary>
        public TeamReferee Referee { get; } = new TeamReferee();

        /// <summary>
        /// final_stats: slot -> the numbers the other phone sent for a fighter it runs ("fin", online): the results and the
        /// scoreboard show those (SlotStats).
        /// </summary>
        public Dictionary<int, GDict> FinalStats { get; } = new Dictionary<int, GDict>();

        /// <summary>_picked: slot -> the gun it holds this round (each prep's picks).</summary>
        public IReadOnlyDictionary<int, string> PickedBySlot => teamPicked;

        /// <summary>_spectate_killer: who took the player out, followed when no teammate is UP (the referee's "el" sets it).</summary>
        public FighterBase SpectateKiller { get; set; }

        /// <summary>
        /// A DUO / SQUAD arena (scenes/team_arena.tscn: TeamArena) under `parent` on `map`, set up from `teamMatch`
        /// (Game.team_match: {"size", "online", "coop", "mode_id", "my_slot", "host", "roster"}, TeamRules.OfflineMatch's
        /// shape): Create's arena (arena.gd _ready: the map, the zone's wall, the HUD bound when there is one, the
        /// navigation, the graphics, the minimap), with team_arena.gd's fighters (the player in my_slot seen through
        /// `camera`), prep, fight and tick.
        /// </summary>
        public static Arena CreateTeam(Transform parent, IMapBuilder map, Camera camera, GDict teamMatch, IHud hud = null) =>
            CreateTeam(parent, map, WorldFor(map), camera, teamMatch, hud);

        /// <summary>CreateTeam on the boxes `world` (the world lane's map moves through its MapWorld: Arena.WorldFor).</summary>
        public static Arena CreateTeam(Transform parent, IMapBuilder map, MotionWorld world, Camera camera, GDict teamMatch,
            IHud hud = null)
        {
            if (teamMatch == null)
                throw new ArgumentNullException(nameof(teamMatch));
            pendingTeamMatch = teamMatch;
            try
            {
                return Create(parent, map, world, camera, hud, false);
            }
            finally
            {
                pendingTeamMatch = null;
            }
        }

        // ---------------------------------------------------------------- read API (HUD, results)

        /// <summary>team_of(f): f's team (-1 for null).</summary>
        public int TeamOf(FighterBase f) => f != null ? f.Team : -1;

        /// <summary>ally(f): on the player's team (the player too).</summary>
        public bool Ally(FighterBase f) => f != null && Player != null && f.Team == Player.Team;

        /// <summary>members(t): team `t`'s fighters in slot order (the player too); none for any other `t`.</summary>
        public IReadOnlyList<FighterBase> Members(int t) =>
            membersRead != null && (t == 0 || t == 1) ? membersRead[t] : (IReadOnlyList<FighterBase>)NoFighters;

        /// <summary>
        /// team_leader(t): the flag in the HUD's team list. Online the group's leader, who hosts, when on team `t` (the
        /// online lanes' TeamArenaNet.host_id); in an all-human match a team without the host has none this phone knows
        /// (null); else the first member of `t` who is not a bot (offline the player's team: the player), else its first
        /// member.
        /// </summary>
        public FighterBase TeamLeader(int t)
        {
            IReadOnlyList<FighterBase> list = Members(t);
            if (AllHuman)
                return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is Bot))
                    return list[i];
            }
            return list.Count > 0 ? list[0] : null;
        }

        /// <summary>status_of(f): "up" | "knocked" | "out" | "left" this round.</summary>
        public string StatusOf(FighterBase f)
        {
            if (f != null && Referee.Left.Contains(f.Slot))
                return "left";
            if (f == null || !f.IsAlive)
                return "out";
            return f.Knocked ? "knocked" : "up";
        }

        /// <summary>slot_fighter(s): the fighter in roster slot `s` (null when there is none).</summary>
        public FighterBase SlotFighter(int s) => s >= 0 && s < teamSlots.Count ? teamSlots[s] : null;

        /// <summary>
        /// slot_stats(s): a fighter's numbers for the results and the scoreboard: its own stats ("shots", "hits",
        /// "headshots", "damage", "kills", "taken", "healed", "knocks", "revives", then "deaths"), or what the other phone
        /// sent for it once the match is over (FinalStats); {} for an empty slot.
        /// </summary>
        public GDict SlotStats(int s)
        {
            if (FinalStats.TryGetValue(s, out GDict sent))
                return sent;
            FighterBase f = SlotFighter(s);
            if (f == null)
                return new GDict();
            FighterStats st = f.Stats;
            var d = new GDict(10);
            d.Add("shots", (long)st.Shots);
            d.Add("hits", (long)st.Hits);
            d.Add("headshots", (long)st.Headshots);
            d.Add("damage", st.Damage);
            d.Add("kills", (long)st.Kills);
            d.Add("taken", st.Taken);
            d.Add("healed", st.Healed);
            d.Add("knocks", (long)f.Knocks);
            d.Add("revives", (long)f.Revives);
            d.Add("deaths", (long)f.Deaths);
            return d;
        }

        /// <summary>
        /// team_rounds_to_win(): first to TEAM_ROUNDS_TO_WIN rounds; a test run (not an exported game: Services' IPlatform
        /// without the "template" feature, as GameState.RoundsToWin reads it) takes LW_ROUNDS_TO_WIN when set (at least 1).
        /// </summary>
        public static int TeamRoundsToWin()
        {
            bool exported = !Services.TryGet<IPlatform>(out var platform) || platform.HasFeature("template");
            return TeamRules.TeamRoundsToWin(exported ? "" : Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN"), exported);
        }

        /// <summary>
        /// spawn_spot(base, yaw, index) in the arena's own space (Unity's): where team member `index` (0..3, by slot) stands
        /// in its alcove, `basePoint` the map's spawn point and `yaw` its facing into the hall (Godot radians): two beside
        /// the middle line, two more deeper in (TeamRules.SpawnSpot).
        /// </summary>
        public static Vector3 SpawnSpot(Vector3 basePoint, double yaw, int index) =>
            GodotSpace.ToUnity(TeamRules.SpawnSpot(GodotSpace.ToGodot(basePoint), yaw, index));

        // stage2_time(): a DUO's stage 2 is the 1 vs 1's, a SQUAD's longer (RoundRules)
        double TeamStage2Time() => TeamSize >= 4 ? RoundRules.SQUAD_STAGE2_S : RoundRules.STAGE2_S;

        // ---------------------------------------------------------------- the match (offline semantics)

        // team_arena.gd _ready (team_size, all_human: Game.team_match's, before arena.gd's _ready) and _spawn_fighters,
        // SpawnFighters' guard when CreateTeam made this arena: never practice; the mode ("training", the profile's count)
        // and its name (TRAINING GROUND / LONE WOLF · DUO / SQUAD); a custom room's own rounds (its CLASSIC first to
        // TEAM_ROUNDS_TO_WIN goes the default way), else team_rounds_to_win(). A fighter for each roster entry with a slot
        // (the player in my_slot, a bot elsewhere), named by the roster or "BOT " and one of BOT_NAMES (shuffled once with
        // the global generator, picked by slot), its outfit drawn when the roster has none, in its team's alcove facing
        // into the hall, with the gun this player last picked, holding fire; then each one's teammates are passed through
        // (ignore_fighters), each bot set up (configure with its roster level and its first foe, its team, its looks and
        // retargets staggered with the arena's draws, frozen) and every fighter's down and death go to the round's flow.
        // The 1 vs 1's player and bot are the player and its first foe (the 1 vs 1's helpers never meet null).
        bool TeamSpawnFighters(Camera camera)
        {
            GDict match = pendingTeamMatch;
            if (match == null)
                return false;
            pendingTeamMatch = null;
            IsTeamArena = true;
            TeamMatch = match;
            TeamSize = (int)GV.Int(match.Get("size", 2L));
            AllHuman = GV.Truthy(match.Get("multi", false));
            Practice = false;
            Mode = GV.Str(match.Get("mode_id", "training"));
            ModeName = (Mode == "training" ? "TRAINING GROUND" : "LONE WOLF") + " · " + (TeamSize >= 4 ? "SQUAD" : "DUO");
            RoundsToWin = Rules.Custom && Rules.GetRounds() != TeamRules.TEAM_ROUNDS_TO_WIN ? (int)Rules.GetRounds() : TeamRoundsToWin();
            roster.Clear();
            if (match.Get("roster") is IList entries)
            {
                foreach (object e in entries)
                    roster.Add(e);
            }
            if (roster.Count > TeamRules.MAX_FIGHTERS)
                throw new ArgumentException("WolfArena: a team match has at most " + GStr.Format("%d", TeamRules.MAX_FIGHTERS)
                    + " fighters", "teamMatch");
            MySlot = (int)GV.Int(match.Get("my_slot", 0L));
            string pick = LastPick();
            if (!Weapons.DEFS.ContainsKey(pick))
                pick = Weapons.DEFAULT_PICK;
            var names = new List<string>(BOT_NAMES);
            Pcg32.Global.Shuffle(names);                // names.shuffle()
            teamSlots.Clear();
            for (int i = 0; i < roster.Count; i++)
                teamSlots.Add(null);
            teamFighters.Clear();
            var teams = new List<KeyValuePair<long, long>>(roster.Count);
            // what each team wears already: a bot is given a look that nobody of his team wears, and if there is one, that
            // nobody of the match wears
            var worn = new[] { new List<string>(), new List<string>() };
            foreach (object o in roster)
                if (o is GDict dressed && GV.Str(dressed.Get("bundle", "")) != "")
                    worn[TeamIn(dressed)].Add(GV.Str(dressed.Get("bundle", "")));
            foreach (object o in roster)
            {
                if (!(o is GDict entry))
                    continue;                           // (Godot's typed loop stops at anything but a Dictionary)
                int s = (int)GV.Int(entry.Get("slot", -1L));
                if (s < 0 || s >= teamSlots.Count)
                    continue;
                // var outfit := the entry's bundle, else BundleBody.pick_bot_bundle(_rng, graphics): drawn before the
                // fighter is made, which wears it from the start (making it draws nothing of the arena's generator)
                string outfit = GV.Str(entry.Get("bundle", ""));
                int side = TeamIn(entry);
                if (outfit == "")
                {
                    outfit = CharacterBundles.PickBotBundle(Rng, (int)Player.Setting("graphics", 1.0), worn[side], worn[1 - side]);
                    worn[side].Add(outfit);
                }
                FighterBase f = FighterFor(entry, camera, outfit, pick);
                f.Team = side;
                f.Slot = s;
                f.gameObject.name = s == MySlot ? "Player" : GStr.Format("Fighter%d", s);
                string nm = GV.Str(entry.Get("name", ""));
                SetDisplayName(f, nm != "" ? nm : "BOT " + names[s % names.Count]);
                // f.arena = self; add_child(f): FighterFor made it under the arena (a fighter finds its parent's Arena)
                PlaceFighter(f, SpawnFor(f), YawFor(f.Team));        // global_position = _spawn_for(f); aim_yaw = _yaw_for
                f.SetLoadout(pick);                     // setup_fighter(outfit, pick): the gun (the outfit: FighterFor)
                f.HoldFire = true;
                teamSlots[s] = f;
                teamFighters.Add(f);
                teams.Add(new KeyValuePair<long, long>(s, f.Team));
            }
            Player = SlotFighter(MySlot) as Player;
            if (Player == null)
                throw new ArgumentException("WolfArena: the team match has no player in its my_slot", "teamMatch");
            MyTeam = Player.Team;
            Bot = null;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (teamFighters[i].Team != MyTeam)
                {
                    Bot = teamFighters[i] as Bot;       // the first enemy: the 1 vs 1's helpers never meet null
                    break;
                }
            }
            for (int t = 0; t < 2; t++)
            {
                teamMembers[t].Clear();
                teamViews[t].Clear();
            }
            for (int s = 0; s < teamSlots.Count; s++)
            {
                FighterBase f = teamSlots[s];
                if (f == null)
                    continue;
                teamMembers[f.Team].Add(f);
                teamViews[f.Team].Add((IFighterView)f);
            }
            membersRead = new[] { teamMembers[0].AsReadOnly(), teamMembers[1].AsReadOnly() };
            viewsRead = new[] { teamViews[0].AsReadOnly(), teamViews[1].AsReadOnly() };
            pickAt = new double[teamSlots.Count];
            pickWaits = new bool[teamSlots.Count];
            shadowCut = new ShadowCut(teamSlots.Count);
            var views = new IFighterView[teamFighters.Count];
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                views[i] = (IFighterView)f;
                f.IgnoreFighters(Members(f.Team));      // its mates (members(f.team) less itself: ignore_fighters skips it)
                if (f is Bot b)
                {
                    IReadOnlyList<FighterBase> foes = Members(1 - f.Team);
                    b.Configure(TeamBotLevel(b), foes.Count > 0 ? foes[0] : null, b.Team != MyTeam && FirstBot());
                    b.JoinTeam(this);                   // b.enemies = foes; b.allies = mates
                    b.PerceiveTimer = Rng.Randf() * 0.1;        // their looks around fall on different frames
                    b.RetargetT = Rng.Randf() * BotRules.RETARGET_S;
                    b.Frozen = true;
                }
                f.Died += TeamDied;
                f.KnockedDown += TeamKnocked;
                f.KnockFinished += TeamKnockFinished;
                f.Gunshot += TeamGunshot;               // perform_shot: arena.on_gunshot(self) (Arena.TeamRounds.cs)
                f.Footstep += TeamFootstep;             // _footsteps: arena.on_footstep(self)
                outside[i] = 0.0;                       // _outside[f] (Fighters' order)
                if (!GV.Truthy(match.Get("coop", false)) && !GV.Truthy(RosterEntry(f.Slot).Get("bot", true)) && f != Player
                    && f.Team != MyTeam)
                    teamEnemyId = GV.Str(RosterEntry(f.Slot).Get("id", ""));     // _enemy_id: the other team's human (online)
            }
            Fighters = Array.AsReadOnly(views);
            Referee.Setup(teams);
            ShopSetup(match);                           // (GUN COUNTER: Arena.Shop.cs)
            return true;
        }

        // A bot's level: its roster entry's "diff" (the setting difficulty), but offline a new player's first steps count
        // (GameState.BotLevel) while that is the level everybody starts with. The other side's are the first bot then
        // (FirstBot), his mates plain EASY: he is the one who wins the round.
        long TeamBotLevel(Bot b)
        {
            long diff = GV.Int(RosterEntry(b.Slot).Get("diff", Setting("difficulty")));
            return !Online && diff == BotLadder.UNTOUCHED && Services.TryGet<GameState>(out var game) && game.OnFirstSteps()
                ? game.BotLevel() : diff;
        }

        // _on_nav_baked: super()'s (the navigation ready, the 1 vs 1's bot), then every bot's nav_ready
        bool TeamNavBaked()
        {
            if (!IsTeamArena)
                return false;
            if (this == null)
                return true;                            // (an arena gone before its navigation baked)
            NavReady = true;
            if (Bot != null)
                Bot.NavReady = true;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                if (teamFighters[i] is Bot b)
                    b.NavReady = true;
            }
            return true;
        }

        // _entry(s): the roster's entry of slot `s` ({} when none)
        GDict RosterEntry(int s)
        {
            foreach (object o in roster)
            {
                if (o is GDict e && GV.Int(e.Get("slot", -1L)) == s)
                    return e;
            }
            return new GDict();
        }

        // _spawn_for(f): f's place in its team's alcove, by its index among its team's slots (the roster's entries of its
        // team with a lower slot)
        Vector3 SpawnFor(FighterBase f)
        {
            int index = 0;
            foreach (object o in roster)
            {
                if (o is GDict e && GV.Int(e.Get("team", 0L)) == f.Team && GV.Int(e.Get("slot", -1L)) < f.Slot)
                    index++;
            }
            return SpawnSpot(f.Team == 0 ? Map.SpawnA : Map.SpawnB, YawFor(f.Team), index);
        }

        // the team a roster entry is on
        static int TeamIn(GDict entry) => (int)GMath.Clampi(GV.Int(entry.Get("team", 0L)), 0, 1);

        // _yaw_for(t): the facing of team t's alcove (into the hall)
        double YawFor(int t) => t == 0 ? Map.SpawnAYaw : Map.SpawnBYaw;

        // _fighter_for(entry) offline: the Player for my_slot (in the profile's outfit, which this phone's roster entry
        // carries), a Bot for the others in `outfit` holding the gun's model, under the arena (add_child); online also a
        // RemoteFighter for a fighter the other phone runs (the online lanes').
        FighterBase FighterFor(GDict entry, Camera camera, string outfit, string pick)
        {
            if (GV.Int(entry.Get("slot", -1L)) == MySlot)
                return Player.Create(transform, camera, World);
            return Bot.Create(transform, World, outfit, CharacterModel.GunModel(pick));
        }

        // f.global_position and f.aim_yaw (Unity space, the arena's own; Godot radians): standing there, still
        static void PlaceFighter(FighterBase f, Vector3 pos, double yaw)
        {
            if (f is Player p)
                p.ResetForRound(pos, yaw);
            else if (f is Bot b)
                b.ResetForRound(pos, yaw);
        }

        static void SetDisplayName(FighterBase f, string name)
        {
            if (f is Player p)
                p.DisplayName = name;
            else if (f is Bot b)
                b.DisplayName = name;
        }

        // f.frozen: the stick held at rest (a bot's brain stands still)
        static void SetFrozen(FighterBase f, bool on)
        {
            if (f is Player p)
                p.Frozen = on;
            else if (f is Bot b)
                b.Frozen = on;
        }

        /// <summary>is_referee(): this phone decides knocks, eliminations, revives and rounds (offline: always; online the host's).</summary>
        public bool IsReferee() => true;

        // _referee_waits(): the referee holds its word on the round for now (offline never; online a host back after a
        // restart until the members said where they stand)
        bool RefereeWaits() => false;

        /// <summary>
        /// runs_here(f): `f` is simulated on this phone (offline every fighter; online the player, and on the host the bots
        /// too): only these take the zone's damage, report going down and run revives here.
        /// </summary>
        public bool RunsHere(FighterBase f) => true;

        // _start_prep: the zone back over the hall, the settle off, the barriers up, the referee's new round (everyone up),
        // the prep of TEAM_PREP_S, nobody's pick yet and the line EVERY FIGHTER PICKS A GUN, everyone holding fire (in the Godot game
        // everyone but the player frozen too; here a bot waits like a person: Bot.Wait.cs), each bot's pick in 1.5 to 3.5 s; a custom room's ONE GUN / RANDOM rule gives
        // every fighter its gun at once (no panel), else the pick panel opens on the gun this player last picked until a
        // second before the prep's end; the profile's first match shows the HUD's tips; the "prep started" mark.
        // (_round_deaths, _net_spawns, _my_spawns and _apply_room_rules are the online lanes'.)
        bool TeamStartPrep()
        {
            if (!IsTeamArena)
                return false;
            ResetZone();
            downCause.Clear();
            ForgetFalls();
            teamSettleT = -1.0;
            Phase = ArenaPhase.Prep;
            PrepLeft = TeamRules.TEAM_PREP_S;
            SetBarriers(true);
            Referee.ResetRound();
            teamPicked.Clear();
            ClearPickTimers();
            PickedWeapon = "";
            PickNote = TeamPickNote;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                f.HoldFire = true;
                SetFrozen(f, f != Player);
                if (f is Bot b && RunsHere(f))
                {
                    double pick = Rng.RandfRange(1.5, 3.5);
                    SetPickTimer(f.Slot, pick);
                    b.WaitForTheDoors(pick, Rng.State + (ulong)f.Slot);     // (dice of its own, from where these stand: no draw of them)
                }
            }
            bool counter = ShopPrep();                           // (GUN COUNTER: its page stands in the pick's place)
            string forced = counter ? "" : ForcedPick();
            if (forced != "" && Weapons.DEFS.ContainsKey(forced))
            {
                ClearPickTimers();
                for (int i = 0; i < teamFighters.Count; i++)
                    SetPick(teamFighters[i], forced);
                PickNote = "WEAPON: " + Weapons.DEFS[forced].Name;
            }
            else if (!counter)
            {
                Hud?.OpenWeaponPick(Weapons.PICKABLE, LastPick(), (float)(PrepLeft - 1.0), OnTeamWeaponPicked);
            }
            if (Hud != null && HudTips.Due(RoundIndex, ProfileMatches()))       // (the profile's first two matches)
                Hud.TipsTime = HudTips.SECONDS;
            Mark("prep started");
            return true;
        }

        /// <summary>
        /// team_arena.gd _on_weapon_picked(id): this phone's player picked (or the pick timer ran out): a gun of PICKABLE
        /// (else DEFAULT_PICK), kept as the setting last_pick (KeptPick: its file is written when the round is over), and the
        /// player's gun for this round.
        /// </summary>
        public void OnTeamWeaponPicked(string id)
        {
            if (!Pickable(id))
                id = Weapons.DEFAULT_PICK;
            keptPick.Set(id);
            SetPick(Player, id);
            PickIsOver();
            Announce("pick", new List<object> { (long)MySlot, id, (long)RoundIndex });
        }

        // _set_pick(f, id): f's gun for this round (a gun of PICKABLE only); the player's is picked_weapon
        void SetPick(FighterBase f, string id)
        {
            if (f == null || !Pickable(id))
                return;
            teamPicked[f.Slot] = id;
            f.SetLoadout(id);
            if (f == Player)
                PickedWeapon = id;
        }

        // _bot_pick(s): the bot in slot s picks one of PICKABLE (the arena's draw)
        void BotPick(int s)
        {
            if (s >= 0 && s < pickWaits.Length)
                pickWaits[s] = false;
            string id = Weapons.PICKABLE[(int)(Rng.Randi() % (uint)Weapons.PICKABLE.Count)];
            SetPick(SlotFighter(s), id);
            Announce("pick", new List<object> { (long)s, id, (long)RoundIndex });
        }

        static bool Pickable(string id)
        {
            if (id == null)
                return false;
            for (int i = 0; i < Weapons.PICKABLE.Count; i++)
            {
                if (string.Equals(Weapons.PICKABLE[i], id, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>_pick_at[slot]: seconds until the bot in `slot` picks its gun this prep, -1 when it is not picking.</summary>
        public double PickTimer(int slot) => slot >= 0 && slot < pickWaits.Length && pickWaits[slot] ? pickAt[slot] : -1.0;

        void SetPickTimer(int slot, double seconds)
        {
            if (slot < 0 || slot >= pickWaits.Length)
                return;
            if (!pickWaits[slot])
                pickOrder.Add(slot);
            pickWaits[slot] = true;
            pickAt[slot] = seconds;
        }

        void ClearPickTimers()
        {
            pickOrder.Clear();
            Array.Clear(pickWaits, 0, pickWaits.Length);
        }

        // _start_fight: round 1's fight counts the match (Game.count_match(mode), once); a player who has not picked gets
        // the panel closed and the gun last picked; every bot still picking picks now; the line under PREPARE off, the
        // barriers down, everyone free to move and fire, the clock at round_time(), the zone's wall shown, the zone over
        // the hall and where it closes drawn (zone_final), the "match started" mark, round 1's band (later rounds show
        // theirs at the end of the break; a rejoin's quiet round is the online lanes'), the go sound.
        bool TeamStartFight()
        {
            if (!IsTeamArena)
                return false;
            ShopClose();
            Phase = ArenaPhase.Fight;
            if (RoundIndex == 1 && !Counted)
            {
                if (Services.TryGet<GameState>(out var game))
                    game.CountMatch(Mode);
                Counted = true;
            }
            if (!teamPicked.ContainsKey(MySlot))
            {
                ClosePick();
                OnTeamWeaponPicked(LastPick());
            }
            for (int i = 0; i < pickOrder.Count; i++)
            {
                int s = pickOrder[i];
                if (pickWaits[s])
                    BotPick(s);
            }
            PickNote = "";
            SetBarriers(false);
            for (int i = 0; i < teamFighters.Count; i++)
            {
                teamFighters[i].HoldFire = false;
                SetFrozen(teamFighters[i], false);
            }
            StartOneByOne();
            TimeLeft = RoundTime();
            ZoneWall.Visible = true;
            ResetZone();
            ZoneFinal = ZoneFinalFor(RoundIndex);
            Mark("match started");
            if (RoundIndex == 1)
                Hud?.ShowRoundBanner(RoundIndex, MapName, RoundSub(RoundIndex));
            Play("countdown_go", 0.0);
            return true;
        }

        /// <summary>Between the first steps of two men of a team (s).</summary>
        public const double START_GAP_S = 0.2;

        // the bots of a team set off one after the other, another one first in each round (the Godot game lets them all go in
        // one tick; nothing is drawn for it, so the arena's generator goes on as there)
        void StartOneByOne()
        {
            for (int t = 0; t < 2; t++)
            {
                int n = 0;
                for (int i = 0; i < teamFighters.Count; i++)
                    if (teamFighters[i] is Bot b && b.Team == t)
                        b.StartsIn = START_GAP_S * ((n++ + RoundIndex) % TeamSize);
            }
        }

        // team_arena.gd _physics_process offline (Tick's guard), after the barriers the last tick switched: the prep (each
        // bot's pick when its time comes, the countdown's beeps at 3, 2 and 1, the fight at 0); the fight (the clocks, the
        // zone, the revives; as referee: once a team is down DEATH_SETTLE_S for the other's last one, then the round is
        // decided, or at the time-out); the match's end (the results after results_delay()); the break (the next round at
        // BREAK_TIME as referee, or 8 s later anyway); then, every tick, the spectating and the shadows' cut. The room's
        // rules (_apply_room_rules), the online first prep (_net_begun) and the other phone's states (_net_tick) are the
        // online lanes'.
        bool TeamTick(double delta)
        {
            if (!IsTeamArena)
                return false;
            if (worldBarriers && MapWorld.BarriersOn(World) != barriersWanted)
                MapWorld.SetBarriers(World, barriersWanted);
            NetTick(delta);
            switch (Phase)
            {
                case ArenaPhase.Prep:
                    for (int i = 0; i < pickOrder.Count; i++)
                    {
                        int s = pickOrder[i];
                        if (!pickWaits[s])
                            continue;
                        pickAt[s] -= delta;
                        if (pickAt[s] <= 0.0)
                            BotPick(s);
                    }
                    ShopTick(delta);
                    PrepLeft -= delta;
                    int n = (int)Math.Ceiling(PrepLeft);
                    if (PrepLeft <= 3.0 && n != lastCount && n > 0)
                    {
                        lastCount = n;
                        Play("countdown_beep", -2.0);
                    }
                    if (PrepLeft <= 0.0)
                        StartFight();
                    break;
                case ArenaPhase.Fight:
                    Elapsed += delta;
                    MatchTime += delta;
                    TimeLeft -= delta;
                    UpdateZone(delta);
                    UpdateRevives(delta);
                    if (IsReferee() && !RefereeWaits())
                    {
                        if (teamSettleT >= 0.0)
                        {
                            teamSettleT -= delta;
                            if (teamSettleT <= 0.0)
                                DecideRound(false);
                        }
                        else if (Referee.Winner() != -1)
                        {
                            teamSettleT = TeamRules.DEATH_SETTLE_S;     // a team is down: a moment for the other's last one
                        }
                        else if (TimeLeft <= 0.0)
                        {
                            DecideRound(true);
                        }
                    }
                    break;
                case ArenaPhase.End:
                    TickEnd(delta);                     // (a called-off match and the final numbers' wait: the online lanes')
                    break;
                case ArenaPhase.Break:
                    breakT += delta / Math.Max(Time.timeScale, 0.01);
                    if (breakT > 1.0 && Time.timeScale < 1f)
                        Time.timeScale = 1f;
                    if ((breakT >= BREAK_TIME && IsReferee()) || breakT >= BREAK_TIME + 8.0)
                        TeamNextRound();
                    break;
            }
            UpdateSpectate();
            UpdateShadowCut(delta);
            return true;
        }

        // _update_shadow_cut (ShadowCut) over this arena's fighters: fighter.gd's model is the drawn body here (Player.Body,
        // Bot.Body: the character model, or the capsule standing in for it)
        void UpdateShadowCut(double delta)
        {
            if (Player == null || !shadowCut.Due(delta))
                return;
            bool wanted = Game.ShadowCut.Wanted;
            Camera eyeCam = Player.Rig != null ? Player.Rig.Camera : null;
            Vector3 eye = eyeCam != null ? eyeCam.transform.position : Player.transform.position;
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                if (f != Player)
                    shadowCut.Look(f.Slot, DrawnBody(f), f.transform.position, eye, wanted);
            }
        }

        /// <summary>Whether the shadow of the fighter in `slot` is cut now (_shadow_cut).</summary>
        public bool ShadowCut(int slot) => shadowCut.IsCut(slot);

        // fighter.gd's model as the shadows' cut sees it: the drawn body
        static Transform DrawnBody(FighterBase f) => f is Player p ? p.Body : (f is Bot b ? b.Body : null);

        // zone_hurts(f): every living fighter that runs here
        bool TeamZoneHurts(IFighterView f) => f.Alive && RunsHere(f as FighterBase);

        // ---------------------------------------------------------------- STEP 3's parts (Arena.TeamRounds.cs implements them)

        // The fighters' downs and deaths as team_arena.gd connects them (died -> _on_team_died, knocked_down ->
        // _on_knocked, knock_finished -> _on_knock_finished).
        void TeamDied(FighterBase victim, FighterBase killer, bool headshot) => OnTeamDied(victim, killer, headshot);
        void TeamKnocked(FighterBase victim, FighterBase killer, bool headshot) => OnKnocked(victim, killer, headshot);
        void TeamKnockFinished(FighterBase victim, FighterBase killer, bool headshot) => OnKnockFinished(victim, killer, headshot);

        // A call to a partial method no file implements is no call (its arguments are not even worked out): offline
        // _net_tick and _announce (the online lanes' would give them a body).
        partial void OnTeamDied(FighterBase victim, FighterBase killer, bool headshot);         // _on_team_died
        partial void OnKnocked(FighterBase victim, FighterBase killer, bool headshot);          // _on_knocked
        partial void OnKnockFinished(FighterBase victim, FighterBase killer, bool headshot);    // _on_knock_finished
        partial void DecideRound(bool timedOut);                                                // _decide_round
        partial void TeamNextRound();                                                           // _next_round
        partial void ReportRevive(FighterBase reviver, FighterBase target);                     // _report_revive
        partial void NetTick(double delta);                     // _net_tick: offline nothing (the online lanes')
        partial void Announce(string kind, List<object> data);  // _announce: offline nothing (the online lanes')

        // ---------------------------------------------------------------- the views (the HUD's, the bots')

        IReadOnlyList<IFighterView> ITeamArenaView.Members(int team) =>
            viewsRead != null && (team == 0 || team == 1) ? viewsRead[team] : (IReadOnlyList<IFighterView>)NoViews;

        IFighterView ITeamArenaView.TeamLeader(int team) => TeamLeader(team) as IFighterView;
        string ITeamArenaView.StatusOf(IFighterView f) => StatusOf(f as FighterBase);
        IFighterView ITeamArenaView.ReviveCandidate(IFighterView f) => ReviveCandidate(f as FighterBase) as IFighterView;
        float ITeamArenaView.ReviveProgress(IFighterView target) => (float)ReviveProgress(target as FighterBase);
        IFighterView ITeamArenaView.Spectated() => Spectated() as IFighterView;
        bool ITeamArenaView.StartRevive(IFighterView f, IFighterView target) => StartRevive(f as FighterBase, target as FighterBase);
        void ITeamArenaView.CancelRevive(IFighterView f) => CancelRevive(f as FighterBase);

        bool IBotTeam.Knocked(FighterBase f) => f != null && f.Knocked;
        FighterBase IBotTeam.RevivedBy(FighterBase f) => f != null ? f.RevivedBy : null;
        int IBotTeam.SlotOf(FighterBase f) => f != null ? f.Slot : -1;
    }
}
