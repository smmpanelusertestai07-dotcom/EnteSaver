using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using Vector2 = UnityEngine.Vector2;

namespace WolfArena.UI
{
    /// <summary>
    /// The lobby's rules without a screen (scripts/lobby.gd, lobby_dialogs.gd, lobby_coins.gd, lobby_search.gd and
    /// team_arena.gd offline_match on main): what START plays (start_route), why a dimmed START cannot (start_gate), the
    /// mode card's second line (mode_line), the TEAM box's types and tiles, the wallet bar's notice line (notice_now,
    /// tab_shift, notice_w), the search tab's words and the offline team match START sets up. Static and engine-free, so
    /// EditMode tests check them word for word.
    /// </summary>
    public static class LobbyRules
    {
        // ---------------------------------------------------------------- START (lobby.gd)

        /// <summary>lobby.gd GATE_REASONS: "The routes START cannot play now, with the reason the dimmed START shows
        /// (start_gate)."</summary>
        public static readonly ReadOnlyDictionary<string, string> GATE_REASONS = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "duel_invite", "INVITE A FRIEND TO DUEL" },
                { "duel_group", "DUEL IS FOR TWO" },
                { "solo_group", "LEAVE TEAM FOR SOLO" },
            });

        /// <summary>lobby_coins.gd ONLINE_ROUTES: "The lobby's START routes that play online (an old version: UPDATE
        /// NEEDED instead; Lobby._start)."</summary>
        public static readonly ReadOnlyCollection<string> ONLINE_ROUTES = Array.AsReadOnly(new[] { "quick", "duel", "duel_invite", "team_search" });

        /// <summary>lobby.gd MODE_CARD_DIM: the mode card's opacity while this phone is in a CUSTOM ROOM.</summary>
        public const float MODE_CARD_DIM = 0.45f;

        /// <summary>... and while a match is looked for: it says what is searched, and is not to be pressed now (new: not in the Godot game).</summary>
        public const float MODE_CARD_WAITS = 0.55f;

        /// <summary>
        /// lobby.gd start_route: "What START does for a mode, a team size and LONE WOLF's DUEL (`group_n`: the group's
        /// players, 0 or 1 for a solo): TRAINING GROUND "training" (the 1 vs 1 against the bot) or "training_team" (DUO /
        /// SQUAD against bots on this phone); LONE WOLF SOLO "quick" (QUICK MATCH) alone, in a group "solo_group"
        /// (dimmed: SOLO is played without a group, the QUICK MATCH search is one player's); DUEL "duel" in a group of
        /// exactly two (start_duel), "duel_invite" with no friend in the group (dimmed: INVITE A FRIEND TO DUEL),
        /// "duel_group" in a group of 3 or 4 (dimmed); DUO / SQUAD "team_search" (the group's DUO / SQUAD:
        /// Cloud.group_start) or "team_later" (online teams off)."
        /// </summary>
        public static string StartRoute(string m, int size, bool teamsOnline = GameState.TEAMS_ONLINE, int groupN = 0, bool duel = false)
        {
            if (string.Equals(m, "lonewolf", StringComparison.Ordinal))
            {
                if (size <= 1 && duel)
                {
                    if (groupN == 2)
                        return "duel";
                    return groupN < 2 ? "duel_invite" : "duel_group";
                }
                if (size <= 1)
                    return groupN < 2 ? "quick" : "solo_group";
                return teamsOnline ? "team_search" : "team_later";
            }
            return size > 1 ? "training_team" : "training";
        }

        /// <summary>lobby.gd start_gate: "Why START cannot play the mode card's choice now ("" when it can):
        /// GATE_REASONS of its route."</summary>
        public static string StartGate(string m, int size, int groupN, bool duel)
        {
            return GATE_REASONS.TryGetValue(StartRoute(m, size, GameState.TEAMS_ONLINE, groupN, duel), out string why) ? why : "";
        }

        /// <summary>lobby_team.gd start_gate_text: what a member's phone shows in START's place (GroupWaitLeader):
        /// "WAITING FOR &lt;LEADER&gt; TO START" ("THE LEADER" without a name); "" for a solo or the leader.</summary>
        public static string StartGateText(bool grouped, bool leader, string leaderName)
        {
            if (!grouped || leader)
                return "";
            return GStr.Format("WAITING FOR %s TO START", string.IsNullOrEmpty(leaderName) ? "THE LEADER" : leaderName);
        }

        /// <summary>Whether a START route plays online (ONLINE_ROUTES: UPDATE NEEDED first on an old version).</summary>
        public static bool IsOnlineRoute(string route) => route != null && ONLINE_ROUTES.Contains(route);

        /// <summary>Whether a new player's first PLAY on this route is the led first round (Lobby.PressStart): on every route that would
        /// begin a match or a search for him alone; the others only open a page or say something.</summary>
        public static bool IsLessonRoute(string route) => route == "quick" || route == "team_search" || route == "training" || route == "training_team";

        /// <summary>Whether PLAY on this route looks for a player nobody named (the led round's PLAY A REAL PLAYER).</summary>
        public static bool FindsAPlayer(string route) => route == "quick" || route == "team_search";

        /// <summary>
        /// lobby.gd fill_needed: "Whether START in DUO / SQUAD (`size` a team) with a group of `group_n` players needs
        /// players from outside the group IN ITS OWN TEAM: when the group is smaller than one team (a solo, a SQUAD group
        /// of 2 or 3). A whole team (a DUO pair, a SQUAD of 4) only searches for opponents, a DUO group of 4 plays 2 VS 2
        /// among itself [...]"
        /// </summary>
        public static bool FillNeeded(int size, int groupN)
        {
            return !(size == 2 && groupN == 4) && groupN < NetGroup.PerTeam(size);
        }

        /// <summary>start_group's notice when FILL EMPTY PLACES is off and START needs places filled: [title, text].</summary>
        public static (string title, string text) FillOffNotice(int size)
        {
            string word = TypeName(GameState.SIZE_TYPES.TryGetValue(size, out string t) ? t : "duo");
            return (GStr.Format("LONE WOLF %s", word),
                GStr.Format("Only a whole team starts: %d players in %s. Invite more, or turn on FILL EMPTY PLACES.",
                    NetGroup.PerTeam(size), word));
        }

        /// <summary>_start's notice for the "duel_group" route (`groupN`: the group's players).</summary>
        public static string DuelGroupText(int groupN) => GStr.Format(
            "A DUEL is for two, and your team has %d. Pick DUO or SQUAD, or keep one friend.",
            (long)groupN);

        /// <summary>_start's notice for the "solo_group" route.</summary>
        public const string SOLO_GROUP_TEXT = "SOLO is played alone. Pick DUEL, DUO or SQUAD to play together, or LEAVE TEAM.";

        /// <summary>_start's notice for the "team_later" route (online teams off).</summary>
        public const string TEAM_LATER_TITLE = "ONLINE DUO / SQUAD";
        public const string TEAM_LATER_TEXT = "Online DUO and SQUAD come later. Play them now against bots in TRAINING GROUND.";

        /// <summary>start_practice's notices (the mode page's TRAINING): a search running, a duel's answer awaited, a
        /// group member.</summary>
        public const string PRACTICE_TITLE = "TRAINING";

        /// <summary>The led first round's name on its button and its notices, and what a group's member reads who asks for it.</summary>
        public const string LESSON_TITLE = "PLAY THE LESSON";
        public const string LESSON_MEMBER_TEXT = "LEAVE TEAM to play the lesson: your team's leader picks what it plays.";
        public const string CANCEL_SEARCH_FIRST = "CANCEL THE SEARCH FIRST";
        public const string WAIT_DUEL_FIRST = "WAIT FOR THE DUEL'S ANSWER FIRST";
        public const string PRACTICE_MEMBER_TEXT = "LEAVE TEAM to practise on the target dummy: your team's leader picks what it plays.";

        /// <summary>The same for a group member at MONSOON BAY, and for its leader: nobody is taken along there.</summary>
        public const string BAY_MEMBER_TEXT = "LEAVE TEAM to play MONSOON BAY: your team's leader picks what it plays.";
        public const string BAY_TEAM_TEXT = "MONSOON BAY is played alone. LEAVE TEAM first.";

        /// <summary>confirm_quit's text.</summary>
        public const string QUIT_TEXT = "Your name, outfits, settings and progress stay saved on this phone.";

        // ---------------------------------------------------------------- the mode card (lobby.gd, lobby_dialogs.gd)

        /// <summary>The word on the button that plays, in the lobby's foot and on the mode page.</summary>
        public const string PLAY = "PLAY";

        /// <summary>The word on it for a DUEL while no friend is in the group: the same button opens the page to invite one.</summary>
        public const string INVITE = "INVITE A FRIEND";

        /// <summary>Whether a start's reason (StartGate) is only that a friend is missing for the DUEL: PLAY then is bright and says
        /// INVITE.</summary>
        public static bool IsInvite(string why) => string.Equals(why, GATE_REASONS["duel_invite"], StringComparison.Ordinal);

        /// <summary>The lobby's foot (the game's own arrangement: Tools/ported_from/look.txt): one joined bar at the lower
        /// right, from FOOT_LEFT to FOOT_RIGHT of the width, FOOT_H tall and FOOT_GAP over the lower edge (84 to 96 % of a
        /// 720 px canvas); its left FOOT_MODE is the chosen mode, the rest PLAY.</summary>
        public const float FOOT_LEFT = 0.62f, FOOT_RIGHT = 0.98f, FOOT_H = 86f, FOOT_GAP = 29f, FOOT_MODE = 0.565f;

        /// <summary>Whether the mode page shows FREE and PAID side by side (its tiles Entry_free and Entry_paid stand ready between
        /// the team's tiles and PLAY): off while every match from there is free. A static readonly, as LAN_SHOWN.</summary>
        public static readonly bool ENTRY_SHOWN = false;

        /// <summary>The mode page's small line under a mode's big word: who plays there.</summary>
        public static string ModeHint(string m, bool real = false)
        {
            switch (m)
            {
                case "lonewolf": return "Real players online";
                case BAY: return real ? "Up to 20 real players, 9 minutes" : "20 players, 9 minutes, bots";
                case COUNTER: return "4 vs 4, buy guns each round, bots";
                default: return "Bots, works without internet";
            }
        }

        /// <summary>The line on the mode page's picture: the sides, who plays, the rounds a side needs
        /// ("2 VS 2  ·  ONLINE  ·  FIRST TO 4"); MONSOON BAY's has its players and its minutes.</summary>
        public static string ModeFacts(string m, string type, int rounds, bool real = false)
        {
            if (string.Equals(m, BAY, StringComparison.Ordinal))
                return real ? "UP TO 20 PLAYERS  ·  ONLINE  ·  9 MINUTES" : "20 PLAYERS  ·  BOTS  ·  9 MINUTES";
            if (string.Equals(m, COUNTER, StringComparison.Ordinal))
                rounds = Core.Rules.Shop.ShopRules.ROUNDS;
            bool duo = string.Equals(type, "duo", StringComparison.Ordinal), squad = string.Equals(type, "squad", StringComparison.Ordinal);
            string sides = squad ? "4 VS 4" : duo ? "2 VS 2" : "1 VS 1";
            string who = !string.Equals(m, "lonewolf", StringComparison.Ordinal) ? "BOTS"
                : string.Equals(type, "duel", StringComparison.Ordinal) ? "A FRIEND" : "ONLINE";
            return GStr.Format("%s  ·  %s  ·  FIRST TO %d", sides, who, (long)rounds);
        }

        /// <summary>lobby_dialogs.gd ARENA: the one arena both modes are played in, as the mode page's picture and the lobby's
        /// foot name it.</summary>
        public const string ARENA = "Cargo Cage";

        /// <summary>lobby_dialogs.gd MODE_ORDER: the modes, LONE WOLF first.</summary>
        public static readonly ReadOnlyCollection<string> MODE_ORDER = Array.AsReadOnly(new[] { "lonewolf", "training" });

        /// <summary>What the mode page lets a player choose, in its order: the modes, and between them MONSOON BAY and GUN COUNTER,
        /// which the setting `mode` does not know (GameState.Way).</summary>
        public const string BAY = "bay", COUNTER = "counter";
        public static readonly ReadOnlyCollection<string> PAGE_MODES = Array.AsReadOnly(new[] { "lonewolf", BAY, COUNTER, "training" });

        /// <summary>Whether a row of the mode page is none of the modes (GameState.WAYS).</summary>
        public static bool IsWay(string m) => m != null && GameState.WAYS.Contains(m);

        /// <summary>What PLAY plays, as the lobby's foot and the mode page show it: a way, else the mode.</summary>
        public static string Picked(GameState game)
        {
            if (game == null)
                return GameState.DEFAULT_MODE;
            string way = game.Way;
            return way.Length != 0 ? way : game.Mode;
        }

        /// <summary>Its big word, in the list and on the lobby's foot.</summary>
        public static string PickName(string m) => string.Equals(m, BAY, StringComparison.Ordinal) ? BAY_WAY.text
            : string.Equals(m, COUNTER, StringComparison.Ordinal) ? COUNTER_WAY.text
            : m != null && GameState.MODE_NAMES.TryGetValue(m, out string name) ? name : GameState.MODE_NAMES[GameState.DEFAULT_MODE];

        /// <summary>Its team type: MONSOON BAY is each for himself, GUN COUNTER four a side, a mode has what the player picked.</summary>
        public static string PickType(GameState game, string m) => string.Equals(m, BAY, StringComparison.Ordinal) ? "solo"
            : string.Equals(m, COUNTER, StringComparison.Ordinal) ? "squad" : game != null ? game.TeamType(m) : "solo";

        /// <summary>Whether it is played against bots of a level the player picks (BOT LEVEL's tiles).</summary>
        public static bool HasLevel(string m, bool real = false) => string.Equals(m, BAY, StringComparison.Ordinal) ? !real
            : IsWay(m) || string.Equals(m, "training", StringComparison.Ordinal);

        /// <summary>Whether it is played in the hall picked on the mode page (GameMaps.OfPractice).</summary>
        public static bool HasHalls(string m) => string.Equals(m, COUNTER, StringComparison.Ordinal) || string.Equals(m, "training", StringComparison.Ordinal);

        /// <summary>
        /// PLAY WITHOUT INTERNET stays hidden until the LAN lane's U3 turns it on (owner, 15 Dec). Not as Godot on purpose
        /// (OWNER CHANGE 15 Dec): while it is false the mode page has no PLAY WITHOUT INTERNET (MODE_WAYS) and
        /// Lobby.OpenFriends("local") opens nothing. A static readonly, not a const: a const would make the code it
        /// guards unreachable (warning CS0162, and the compile gate allows none). Declared above MODE_WAYS, which reads
        /// it: static fields are set in the order of the text.
        /// </summary>
        public static readonly bool LAN_SHOWN = false;

        /// <summary>The big map's match, against real players while it is open (LobbyHooks.BayOpen: `real` below), else against bots: its
        /// word, and the icon its row has where its picture is not in.</summary>
        public static readonly (string kind, string text, string icon) BAY_WAY = (BAY, "MONSOON BAY", "v_zone");

        /// <summary>GUN COUNTER: four against four with a counter before every round (Core.Rules/Shop), against bots on this
        /// phone; with friends it is a custom room's.</summary>
        public static readonly (string kind, string text, string icon) COUNTER_WAY = (COUNTER, "GUN COUNTER", "v_mag");
        public const string COUNTER_MEMBER_TEXT = "You are in a team. LEAVE TEAM first, or play GUN COUNTER in a CUSTOM ROOM.";

        /// <summary>lobby_dialogs.gd MODE_WAYS: the mode page's other ways to play [kind, caption, icon], under its modes. Not as
        /// Godot (OWNER CHANGE 15 Dec): PLAY WITHOUT INTERNET ("local") only while LAN_SHOWN, so they are CUSTOM ROOM, TRAINING
        /// and HOW TO PLAY.</summary>
        public static readonly ReadOnlyCollection<(string kind, string text, string icon)> MODE_WAYS = ModeWays(LAN_SHOWN);

        /// <summary>lobby_dialogs.gd MODE_WAYS in Godot's order, without its "local" way (PLAY WITHOUT INTERNET) unless
        /// `lanShown`. (The list is made here, not read from another static field: MODE_WAYS calls this while the
        /// class's static fields are still being set.)</summary>
        public static ReadOnlyCollection<(string kind, string text, string icon)> ModeWays(bool lanShown)
        {
            var godot = new[]
            {
                ("rooms", "CUSTOM ROOM", "v_friends"), ("local", "PLAY WITHOUT INTERNET", "v_online"),
                ("training", "TRAINING", "v_crosshair"), ("help", "HOW TO PLAY", "v_info"),
            };
            var ways = new List<(string kind, string text, string icon)>(godot.Length);
            foreach (var w in godot)
            {
                if (lanShown || !string.Equals(w.Item1, "local", StringComparison.Ordinal))
                    ways.Add(w);
            }
            return ways.AsReadOnly();
        }

        /// <summary>
        /// lobby.gd mode_line: the second line of the lobby's mode, the arena's name: "Cargo Cage"; TRAINING GROUND with the
        /// bot's level, "Cargo Cage  ·  Bot: Normal" (`hall`: the one picked for it, HallWord), GUN COUNTER the same, MONSOON BAY with
        /// its players in the hall's place. `difficulty`: the setting difficulty (clamped to DIFFICULTY_NAMES).
        /// </summary>
        public static string ModeLine(string m, long difficulty, string hall = ARENA, bool real = false)
        {
            if (real && string.Equals(m, BAY, StringComparison.Ordinal))
                return "Up to 20 players  ·  Online";
            if (HasLevel(m))
            {
                if (string.Equals(m, BAY, StringComparison.Ordinal))
                    hall = "20 players";
                string level = GameState.DIFFICULTY_NAMES[(int)Math.Clamp(difficulty, 0L, GameState.DIFFICULTY_NAMES.Count - 1L)];
                return GStr.Format("%s  ·  Bot: %s", hall, Capitalize(level));
            }
            return ARENA;
        }

        /// <summary>A hall's name as the lobby's card writes it, "Cargo Cage".</summary>
        public static string HallWord(string name)
        {
            string[] words = name.Split(' ');
            for (int i = 0; i < words.Length; i++)
                words[i] = Capitalize(words[i]);
            return string.Join(" ", words);
        }

        /// <summary>Godot's String.capitalize for the one-word names it is used on here ("NORMAL" -> "Normal"): the
        /// first letter upper case, the rest lower case (GStr's Godot case tables).</summary>
        public static string Capitalize(string word)
        {
            if (string.IsNullOrEmpty(word))
                return "";
            return GStr.ToUpper(word.Substring(0, 1)) + GStr.ToLower(word.Substring(1));
        }

        /// <summary>The bots' level as the lobby shows it (int(Game.settings.difficulty), clamped to the bot's levels; EASY
        /// while a new player is on his first steps: GameState.BotLevel).</summary>
        public static int Difficulty(GameState game)
        {
            long d = game != null ? game.BotLevel() : 1L;
            return (int)Math.Clamp(d, 0L, GameState.DIFFICULTY_NAMES.Count - 1L);
        }

        // ---------------------------------------------------------------- the TEAM box (lobby_dialogs.gd)

        /// <summary>lobby_dialogs.gd TILE_H, LEVEL_TILE_H: the TEAM box's tiles' heights.</summary>
        public const float TILE_H = 88f;
        public const float LEVEL_TILE_H = 58f;

        /// <summary>size_box_allowed: "Whether the TEAM box may open now: not while searching (a member sees it
        /// read-only)."</summary>
        public static bool SizeBoxAllowed(bool member, bool searching) => !searching;

        /// <summary>member_duel: "Whether a member's card shows DUEL: the leader's flag in the group's roster ("dl":
        /// 1.12, Cloud.set_group_mode); a leader up to 1.11.0 sends none, and LONE WOLF with size 1 in a group of two
        /// is its DUEL (what its START plays there). A room has no DUEL (its page says the room's mode)."</summary>
        public static bool MemberDuel(GDict g, bool inRoom, int players)
        {
            if (inRoom)
                return false;
            if (g.Has("duel"))
                return GV.Truthy(g.Get("duel"));
            return string.Equals(GV.Str(g.Get("mode", "")), "lonewolf", StringComparison.Ordinal) && GV.Int(g.Get("size", 0L)) == 1
                && players == 2;
        }

        /// <summary>box_types: "The team types a mode's TEAM box offers, in its order (DUEL is LONE WOLF's only)."</summary>
        public static IReadOnlyList<string> BoxTypes(string m)
        {
            return string.Equals(m, "lonewolf", StringComparison.Ordinal) ? LoneWolfTypes
                : string.Equals(m, BAY, StringComparison.Ordinal) ? BayTypes
                : string.Equals(m, COUNTER, StringComparison.Ordinal) ? CounterTypes : TrainingTypes;
        }

        static readonly ReadOnlyCollection<string> BayTypes = Array.AsReadOnly(new[] { "solo" });         // (one tile, and no other to pick)
        static readonly ReadOnlyCollection<string> CounterTypes = Array.AsReadOnly(new[] { "squad" });
        static readonly ReadOnlyCollection<string> LoneWolfTypes = Array.AsReadOnly(new[] { "solo", "duo", "squad", "duel" });
        static readonly ReadOnlyCollection<string> TrainingTypes = Array.AsReadOnly(new[] { "solo", "duo", "squad" });

        /// <summary>type_name: "A team type's word on its tile and in notices: SOLO, DUO, SQUAD, DUEL."</summary>
        public static string TypeName(string t)
        {
            return t != null && GameState.TEAM_TYPE_NAMES.TryGetValue(t, out string word) ? word : "SOLO";
        }

        /// <summary>The small line under a team type's word on its tile: how many play, or who (`m`: on MONSOON BAY one is against
        /// all others).</summary>
        public static string TypeSides(string t, string m = "", bool real = false)
        {
            if (string.Equals(m, BAY, StringComparison.Ordinal))
                return real ? "1 VS ALL" : "1 VS 19";
            switch (t)
            {
                case "duo": return "2 VS 2";
                case "squad": return "4 VS 4";
                case "duel": return "WITH A FRIEND";
                default: return "1 VS 1";
            }
        }

        /// <summary>tile_node: "A tile's node name: SizeTile_&lt;1|2|4&gt; for the sizes, SizeTile_duel."</summary>
        public static string TileNode(string t)
        {
            foreach (KeyValuePair<long, string> e in GameState.SIZE_TYPES)
            {
                if (string.Equals(e.Value, t, StringComparison.Ordinal))
                    return GStr.Format("SizeTile_%d", e.Key);
            }
            return "SizeTile_" + t;
        }

        /// <summary>team_rows_shown: "Whether the TEAM box shows the group's rows (code, JOIN BY CODE, FILL EMPTY
        /// PLACES): where the group lives (LONE WOLF with online teams, or already in a group), never in a custom room"
        /// (LobbyTeam.bar_shown and not in a room).</summary>
        public static bool TeamRowsShown(string m, bool grouped, bool inRoom, bool teamsOnline = GameState.TEAMS_ONLINE)
        {
            return teamsOnline && (string.Equals(m, "lonewolf", StringComparison.Ordinal) || grouped) && !inRoom;
        }

        /// <summary>select_mode's notice for a group member: "&lt;leader&gt; picks the mode while you are in their group:
        /// &lt;MODE&gt; &lt;TYPE&gt;. EXIT GROUP to pick your own."</summary>
        public static string MemberModeText(string leader, string modeName, string teamType)
        {
            return GStr.Format("%s picks the mode: %s %s. LEAVE TEAM to pick your own.",
                string.IsNullOrEmpty(leader) ? "The leader" : leader, modeName, TypeName(teamType));
        }

        // ---------------------------------------------------------------- the wallet bar's notice line (lobby_coins.gd)

        public const float PILL_W = 140f;
        public const float PILL_GAP = 6f;
        public const float BAR_X = 312f;                      // where the lobby puts the wallet bar (right of the player card)
        public const float BAR_W = PILL_W * 2f + PILL_GAP;
        public const float NOTICE_W = 560f;                   // the notice line's width at most (narrower while a top tab is shown)
        public const float NOTICE_STRIP_Y = 2f;               // the notice line's dark strip in its 56 px button
        public const float NOTICE_STRIP_H = 30f;

        /// <summary>notice_now's line while an update is needed ("%s: TAP TO SEE" % Server.UPDATE_TITLE), made once: the
        /// lobby asks 4 times a second.</summary>
        public const string UPDATE_LINE = ServerApi.UPDATE_TITLE + ": TAP TO SEE";

        /// <summary>
        /// lobby_coins.gd notice_now: "What the lobby's line says now: [kind ("update", "maintenance", "notice"; ""
        /// none), text]": UPDATE NEEDED first, then the maintenance's text, then the owner's notice.
        /// </summary>
        public static (string kind, string text) NoticeNow(bool updateNeeded, string maintenance, string notice)
        {
            if (updateNeeded)
                return ("update", UPDATE_LINE);
            if (!string.IsNullOrEmpty(maintenance))
                return ("maintenance", maintenance);
            if (!string.IsNullOrEmpty(notice))
                return ("notice", notice);
            return ("", "");
        }

        /// <summary>tab_shift: "How far right a top-centre tab `w` wide moves on a screen `screen_w` wide to clear the
        /// wallet bar."</summary>
        public static float TabShift(float screenW, float w) => Math.Max(0f, BAR_X + BAR_W + 8f - (screenW - w) * 0.5f);

        /// <summary>The search tab begins this far right of the player's man, as the plate that hangs under it (WarmUpOffer.BESIDE, of 720
        /// units): his face stays in sight. Godot's stands in the middle, over his head.</summary>
        public const float SEARCH_BESIDE = WarmUpOffer.BESIDE * 720f;

        /// <summary>The left edge of the search tab `w` wide on a screen `screenW` wide, the man at `heroX` of it (LineupRules.HeroX): beside
        /// his head, but clear of the wallets at its left and of the letters' button at its right.</summary>
        public static float SearchLeft(float screenW, float w, float heroX)
            => Math.Max(BAR_X + BAR_W + 8f, Math.Min(screenW * heroX + SEARCH_BESIDE, screenW + InboxButton.LEFT - 8f - w));

        /// <summary>notice_w: "The notice line's width: NOTICE_W, or up to 8 px short of the left edge of a top tab
        /// shown (`tab_lefts`), never narrower than the wallets."</summary>
        public static float NoticeW(IReadOnlyList<float> tabLefts)
        {
            float right = BAR_X + NOTICE_W;
            if (tabLefts != null)
                for (int i = 0; i < tabLefts.Count; i++)
                    right = Math.Min(right, tabLefts[i] - 8f);
            return Math.Max(BAR_W, right - BAR_X);
        }

        // ---------------------------------------------------------------- the search tab (lobby_search.gd)

        /// <summary>The search tab's own line. It promises no time: nobody has told this phone one (the Godot game wrote "ESTIMATED 0:10" for
        /// every mode alike, and "STILL SEARCHING..." when that was over).</summary>
        public const string SEARCHING = "SEARCHING FOR PLAYERS";

        /// <summary>... and from the moment somebody is found: for the 1 vs 1, for a DUO or a SQUAD.</summary>
        public const string OPPONENT_FOUND = "OPPONENT FOUND", MATCH_FOUND = "MATCH FOUND";

        /// <summary>PLAY's word while a match is looked for.</summary>
        public const string MATCHING = "MATCHING";

        /// <summary>SearchTab timer_text: "m:ss".</summary>
        public static string TimerText(double s)
        {
            long t = (long)Math.Max(s, 0.0);
            return GStr.Format("%d:%02d", t / 60, t % 60);
        }

        /// <summary>SearchTab players_text: "PLAYERS n/N" (n clamped to N) while a group search counts, else "". Of more than two
        /// teams can be, everybody is on his own (MONSOON BAY): "n OF N PLAYERS".</summary>
        public static string PlayersText(int found, int needed)
        {
            if (needed <= 0)
                return "";
            return GStr.Format(needed > 8 ? "%d OF %d PLAYERS" : "PLAYERS %d/%d", (long)Math.Clamp(found, 0, needed), (long)needed);
        }

        // ---------------------------------------------------------------- the offline team match (team_arena.gd)

        /// <summary>lobby.gd _input's drag: "a full turn in about one screen width of drag, any way round (360
        /// degrees)": the hero's yaw (Godot radians) after a drag of `dx` pixels on a screen `screenW` wide, wrapped to
        /// -PI .. PI (wrapf).</summary>
        public static float TurnYaw(float yaw, float dx, float screenW)
        {
            return (float)GMath.Wrapf(yaw + dx / Math.Max(screenW, 1.0) * 6.0, -Math.PI, Math.PI);
        }

        // ---------------------------------------------------------------- READY (not in Godot; Cloud.Ready.cs)

        public const string NOT_READY_TITLE = "NOT EVERYBODY IS READY";

        /// <summary>A member's own plate in PLAY's place, and the small line on it.</summary>
        public static string ReadyWord(bool on) => on ? "READY" : "NOT READY";
        public static string ReadyLine(bool on, string leaderName) => on ? StartGateText(true, false, leaderName) : "TAP WHEN YOU ARE READY";

        /// <summary>This member (Cloud.GroupMembers) is ready: he does not say no, and is not in another app.</summary>
        public static bool IsReady(GDict m) => !(m.Get("ready") is bool on && !on) && !GV.Truthy(m.Get("away", false));

        /// <summary>Whom the team waits for (`into`: ids): those who are not ready and can hear a bell; when everybody is ready, a
        /// member waits for the leader. Never this player himself.</summary>
        public static void WaitedFor(IReadOnlyList<object> members, List<string> into)
        {
            into.Clear();
            string leader = "";
            bool leads = false, all = true;
            for (int i = 0; members != null && i < members.Count; i++)
            {
                if (!(members[i] is GDict m))
                    continue;
                bool me = GV.Truthy(m.Get("me", false)), away = GV.Truthy(m.Get("away", false));
                if (GV.Truthy(m.Get("leader", false)))
                {
                    leads = me;
                    leader = away ? "" : GV.Str(m.Get("id", ""));
                    continue;
                }
                if (IsReady(m))
                    continue;
                all = false;
                if (!me && !away)
                    into.Add(GV.Str(m.Get("id", "")));
            }
            if (all && !leads && leader.Length != 0)
                into.Add(leader);
        }

        /// <summary>What PLAY asks its leader ("" when all are ready), and who is not (`ids`).</summary>
        public static string NotReadyText(IReadOnlyList<object> members, List<string> ids)
        {
            ids.Clear();
            string names = "", last = "";
            for (int i = 0; members != null && i < members.Count; i++)
            {
                if (!(members[i] is GDict m) || GV.Truthy(m.Get("me", false)) || GV.Truthy(m.Get("leader", false)) || IsReady(m))
                    continue;
                ids.Add(GV.Str(m.Get("id", "")));
                if (last.Length != 0)
                    names += (names.Length != 0 ? ", " : "") + last;
                last = GV.Str(m.Get("name", "PLAYER"));
            }
            return ids.Count == 0 ? "" : names.Length == 0 ? GStr.Format("%s is not ready yet.", last)
                : GStr.Format("%s and %s are not ready yet.", names, last);
        }

        /// <summary>What lies under a tap (`at`, null: nothing of `page`) keeps it for itself: a button, or a player's plate. Else it
        /// goes to the man behind it.</summary>
        public static bool TakesTaps(UnityEngine.UIElements.VisualElement at, UnityEngine.UIElements.VisualElement page)
        {
            for (; at != null && at != page; at = at.parent)
                if (at is UiButton || at is LobbyPlate)
                    return true;
            return false;
        }

        /// <summary>How far (rad) TurnYaw turns him for `dx` pixels.</summary>
        public static float TurnOf(float dx, float screenW) => (float)(dx / Math.Max(screenW, 1.0) * 6.0);

        /// <summary>`yaw` turned on by `by` (rad).</summary>
        public static float Turned(float yaw, float by) => (float)GMath.Wrapf(yaw + by, -Math.PI, Math.PI);

        /// <summary>
        /// team_arena.gd offline_match: a DUO / SQUAD match on this phone as Game.team_match: `playersATeam` a team, the
        /// player in slot 0 on team 0 (their name and outfit), every other slot a bot of level `diff` (0..2); {"size",
        /// "online": false, "coop": false, "mode_id", "my_slot": 0, "host": true, "roster"}. (Ported here until the
        /// team arena is: its START is the lobby's.)
        /// </summary>
        public static GDict OfflineMatch(int playersATeam, string modeId, int diff, string myName, string myBundle)
        {
            var roster = new List<object>();
            for (int i = 0; i < playersATeam * 2; i++)
            {
                bool me = i == 0;
                var e = new GDict
                {
                    ["slot"] = (long)i,
                    ["id"] = "",
                    ["name"] = me ? myName ?? "" : "",
                    ["bundle"] = me ? myBundle ?? "" : "",
                    ["team"] = i < playersATeam ? 0L : 1L,
                    ["bot"] = !me,
                    ["diff"] = (long)Math.Clamp(diff, 0, 2),
                };
                roster.Add(e);
            }
            return new GDict
            {
                ["size"] = (long)playersATeam,
                ["online"] = false,
                ["coop"] = false,
                ["mode_id"] = modeId,
                ["my_slot"] = 0L,
                ["host"] = true,
                ["roster"] = roster,
            };
        }
    }

    /// <summary>
    /// A tap on the hero (not in Godot): the finger that would turn him (HeroDrag.Pointer) comes and goes within TAP_S and moves
    /// less than TAP_PX meanwhile. Longer, or further, it is a drag and turns him. Fed once a frame; allocates nothing.
    /// </summary>
    public sealed class LobbyTap
    {
        public const float TAP_S = 0.25f;

        /// <summary>In pixels of the canvas (720 high): about a millimetre on a phone.</summary>
        public const float TAP_PX = 12f;

        int finger = HeroDrag.NONE;
        float held;
        bool still;

        /// <summary>Where the last finger went down (screen pixels, Unity's: y up).</summary>
        public Vector2 At { get; private set; }

        /// <summary>One frame: the finger on the hero now (HeroDrag.NONE: none) and where it is, how many screen pixels a canvas
        /// pixel is, the frame's time. True in the frame in which a tap ended.</summary>
        public bool Step(int pointer, Vector2 at, float perCanvasPx, float delta)
        {
            bool tapped = false;
            if (finger != HeroDrag.NONE)
            {
                held += delta;
                if (pointer != finger)
                    tapped = still && held <= TAP_S;
                else if ((at - At).magnitude >= TAP_PX * perCanvasPx)
                    still = false;
            }
            if (pointer != finger && pointer != HeroDrag.NONE)
            {
                At = at;
                held = 0f;
                still = true;
            }
            finger = pointer;
            return tapped;
        }
    }

    /// <summary>Not in Godot, where he stands still the moment the finger lifts: the hero goes on turning as fast as the finger turned him
    /// over its last MEAN_S, and slower and slower (a share exp(-FADE t) of it), until he stands. A new touch on him, a tap and a page that
    /// opens stop him. The same turn at 30 and at 60 pictures a second. Allocates nothing.</summary>
    public sealed class HeroSpin
    {
        public const float MEAN_S = 0.08f, FADE = 10f, MAX_SPEED = 4f, STOP_SPEED = 0.05f;

        const int ROOM = 16;            // (more frames than MEAN_S has, up to 180 a second)
        readonly float[] turned = new float[ROOM], took = new float[ROOM];
        int next, kept;
        bool held;

        /// <summary>How fast he turns by himself now (rad/s, 0: he does not).</summary>
        public float Speed { get; private set; }

        /// <summary>He stands still, and what the finger did is forgotten.</summary>
        public void Stop()
        {
            Speed = 0f;
            kept = 0;
        }

        /// <summary>One frame of `delta` s: whether a finger is on him, and how far it turned him in this frame (rad). Returns how far he
        /// turns by himself in it (rad).</summary>
        public float Step(bool finger, float by, float delta)
        {
            if (!(delta > 0f))
                return 0f;
            if (finger)
            {
                if (!held)
                    Stop();
                held = true;
                turned[next] = by;
                took[next] = delta;
                next = (next + 1) % ROOM;
                kept = Math.Min(kept + 1, ROOM);
                return 0f;
            }
            if (held)
            {
                held = false;
                Speed = Mean();
                kept = 0;
            }
            if (Speed == 0f)
                return 0f;
            float left = (float)Math.Exp(-FADE * delta), way = Speed * (1f - left) / FADE;
            Speed *= left;
            if (Math.Abs(Speed) < STOP_SPEED)
                Speed = 0f;
            return way;
        }

        // the finger's speed over its last MEAN_S
        float Mean()
        {
            float way = 0f, time = 0f;
            for (int i = 0; i < kept && time < MEAN_S; i++)
            {
                int k = (next - 1 - i + ROOM) % ROOM;
                float share = Math.Min(1f, (MEAN_S - time) / took[k]);
                way += turned[k] * share;
                time += took[k] * share;
            }
            float speed = time > 0f ? way / MEAN_S : 0f;
            return Math.Abs(speed) < STOP_SPEED ? 0f : Math.Min(Math.Max(speed, -MAX_SPEED), MAX_SPEED);
        }
    }
}
