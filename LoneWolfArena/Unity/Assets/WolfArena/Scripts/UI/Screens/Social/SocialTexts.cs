// Social lane: the words, limits and colours of the lobby's social screens (scripts/lobby_friends.gd,
// lobby_social.gd, lobby_profile.gd, lobby_net.gd and the outfits of character_model.gd / lobby_wardrobe.gd on main)
// and their rules that need no screen: the CAREER numbers, HISTORY's lines, the search by name or ID, the names a
// player is known by, the questions BLOCK and ADD FRIEND ask. The screens (SocialFriends, SocialProfile, SocialPanel)
// read them from here; SocialTextsTests holds them to Godot's unit checks.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The social screens' texts and rules (Godot's static functions of the four lobby scripts).</summary>
    public static class SocialTexts
    {
        // ---------------------------------------------------------------- the FRIENDS window (lobby_friends.gd)

        /// <summary>PAGE_TABS: the FRIENDS window's side tabs, [kind, caption].</summary>
        public static readonly ReadOnlyCollection<string[]> PAGE_TABS = Array.AsReadOnly(new[] {
            new[] { "friends", "FRIENDS" }, new[] { "requests", "REQUESTS" }, new[] { "online", "PLAYERS" } });

        /// <summary>OWN_PAGES: the kinds that are pages of their own (the rooms lane's and PLAY WITHOUT INTERNET).</summary>
        public static readonly ReadOnlyDictionary<string, string> OWN_PAGES = Texts(
            "rooms", "CUSTOM ROOM", "room", "CUSTOM ROOM", "local", "PLAY WITHOUT INTERNET");

        /// <summary>PAGE_HEADS: each tab's heading (the yellow-barred section title).</summary>
        public static readonly ReadOnlyDictionary<string, string> PAGE_HEADS = Texts(
            "friends", "MY FRIENDS", "requests", "FRIEND REQUESTS", "online", "PLAYERS", "room", "CREATE A ROOM",
            "rooms", "PUBLIC ROOMS", "local", "PLAY WITHOUT INTERNET");

        /// <summary>PAGE_HELP: the guide behind each tab's "?" (the FRIENDS window's three).</summary>
        public static readonly ReadOnlyDictionary<string, string> PAGE_HELP = Texts(
            "online", "Players online now can be challenged: DUEL 1 VS 1. ADD FRIEND works for every player, online or not (an offline player gets the request when they come back).",
            "friends", "Search a player by ID or name. The whole ID (their COPY button gives it) finds a friend this phone does not see. Friend requests reach players who are offline too. Friends who are online can be challenged to a 1 vs 1 duel.",
            "requests", "Players who asked to be your friend. ACCEPT adds them to your friends on both phones.");

        /// <summary>The list rows' fixed columns (_player_row) and the most offline players ALL PLAYERS lists.</summary>
        public const float ADD_W = 150f;
        public const float DUEL_W = 170f;
        public const float CHAT_W = 130f;
        public const int MAX_ALL_PLAYERS = 60;

        /// <summary>The ONLINE tab's list tags.</summary>
        public const string ONLINE_TAG = "  ·  ONLINE";
        public const string OFFLINE_TAG = "  ·  OFFLINE";
        public const string MATCH_TAG = "  ·  IN A MATCH";
        public const string TAG_SEP = "  ·  ";

        /// <summary>[Unity only] An answer of the relay's group code in the words of the pages: a group of friends is a TEAM here. Whole words
        /// only, for a player's name may stand in it.</summary>
        public static string InTeamWords(string said)
        {
            string s = (said ?? "").Replace("EXIT YOUR GROUP", "LEAVE YOUR TEAM", StringComparison.Ordinal)
                .Replace("Your group's leader", "Your team's leader", StringComparison.Ordinal)
                .Replace("you left the group.", "you left the team.", StringComparison.Ordinal);
            const string OLD = "GROUP";
            for (int i = s.IndexOf(OLD, StringComparison.Ordinal); i >= 0; i = s.IndexOf(OLD, i + 1, StringComparison.Ordinal))
                if ((i == 0 || !char.IsLetterOrDigit(s[i - 1])) && (i + OLD.Length == s.Length || !char.IsLetterOrDigit(s[i + OLD.Length])))
                    s = s.Substring(0, i) + "TEAM" + s.Substring(i + OLD.Length);
            return s;
        }

        public const string LOOKING = "LOOKING FOR PLAYERS ONLINE...";
        public const string PLAYERS_ONLINE = "PLAYERS ONLINE";
        public const string NOT_SENT = "The request was not sent. Try again.";
        public const string ID_COPIED = "ID COPIED";

        /// <summary>requests_caption: the REQUESTS side tab's caption ("REQUESTS  n" while n requests wait).</summary>
        public static string RequestsCaption(int n) => n > 0 ? GStr.Format("REQUESTS  %d", n) : "REQUESTS";

        /// <summary>_ago: "LAST SEEN 5 MIN AGO" from a card's unix time (`now`: Time.get_unix_time_from_system()).</summary>
        public static string Ago(long ts, long now)
        {
            long s = Math.Max(now - ts, 0);
            if (s < 120)
                return "SEEN JUST NOW";
            if (s < 3600)
                return GStr.Format("LAST SEEN %d MIN AGO", s / 60);
            if (s < 86400)
                return GStr.Format("LAST SEEN %d H AGO", s / 3600);
            return GStr.Format("LAST SEEN %d DAY%s AGO", s / 86400, s / 86400 == 1 ? "" : "S");
        }

        /// <summary>presence_tag: "  ·  ONLINE" reads "  ·  IN A MATCH" while the player plays.</summary>
        public static string PresenceTag(string onlineTag, bool playing) =>
            playing && onlineTag == ONLINE_TAG ? MATCH_TAG : onlineTag;

        /// <summary>status_label's words and colour: ONLINE / IN A MATCH (STATUS_ON) or the last-seen line (TEXT_DIM).</summary>
        public static string StatusText(string tag) =>
            tag != null && tag.StartsWith(TAG_SEP, StringComparison.Ordinal) ? tag.Substring(TAG_SEP.Length) : tag ?? "";

        public static bool StatusOn(string text) => text == "ONLINE" || text == "IN A MATCH";

        /// <summary>_id_matches: a search matches an ID by its start (the code, or the whole ID COPY gives).</summary>
        public static bool IdMatches(string id, string query) =>
            GStr.ToUpper(id ?? "").StartsWith(query ?? "", StringComparison.Ordinal);

        /// <summary>part2_text: the FRIENDS tab's line under YOUR ID.</summary>
        public static string Part2Text(string myId) =>
            GStr.Format("2ND PART:  %s", !string.IsNullOrEmpty(myId) ? IdPart2(myId) : "--------");

        /// <summary>The FRIENDS tab's YOUR ID line ("--------" before the key exists).</summary>
        public static string MyIdText(string myId) =>
            GStr.Format("YOUR ID:  %s", !string.IsNullOrEmpty(myId) ? FriendCode(myId) : "--------");

        /// <summary>Cloud.friend_code: the first 8 characters of an id, upper-case.</summary>
        public static string FriendCode(string id) => GStr.ToUpper(GStr.Left(id ?? "", 8));

        /// <summary>group_invite_text: what GROUP INVITE says.</summary>
        public static string GroupInviteText(string who) => GStr.Format("%s invites you to their team", who);

        public const string GROUP_INVITE_SUB = "Up to 4 players. The leader picks the mode and starts: real players only, no bots.";

        /// <summary>challenge_text: the challenge popup's [title, text]; a TEAM INVITE names the team and who plays whom.</summary>
        public static string[] ChallengeText(string who, GDict team)
        {
            if (team == null || team.IsEmpty())
                return new[] { "DUEL CHALLENGE", GStr.Format("%s challenges you to a 1 vs 1 duel", who) };
            long size = Num(team.Get("size", 2L), 2);
            string word = size <= 2 ? "DUO team" : "SQUAD";
            if (!GV.Truthy(team.Get("coop", true)))
                return new[] { "TEAM INVITE", GStr.Format("%s wants a %s match: each of you with bot teammates", who, size <= 2 ? "DUO" : "SQUAD") };
            return new[] { "TEAM INVITE", GStr.Format("%s wants you in their %s: YOU TWO %sVS BOTS", who, word,
                size <= 2 ? "" : GStr.Format("AND %d BOTS ", size - 2)) };
        }

        /// <summary>requests link on MY FRIENDS: "%d FRIEND REQUEST%s WAITING".</summary>
        public static string RequestsWaiting(int n) => GStr.Format("%d FRIEND REQUEST%s WAITING", n, n == 1 ? "" : "S");

        /// <summary>The ONLINE window's status line (_refresh_friends) before the list: the service's state, a challenge
        /// waiting, the window's note, nothing on FRIENDS / REQUESTS, else whether players are listed. Not in Godot, where the match
        /// was there with the answer: `accepted`, the player has said yes and the match is being made.</summary>
        public static string NetStatus(string status, string offlineLine, string waiting, string note, string kind, int listed, bool accepted = false)
        {
            if (status != "online")
                return offlineLine ?? "";
            if (!string.IsNullOrEmpty(waiting))
                return GStr.Format(accepted ? "%s ACCEPTED. STARTING THE MATCH..." : "WAITING FOR %s TO ACCEPT...", waiting);
            if (!string.IsNullOrEmpty(note))
                return note;
            if (kind == "friends" || kind == "requests")
                return "";
            return listed == 0 ? LOOKING : PLAYERS_ONLINE;
        }

        // ---------------------------------------------------------------- the social panel (lobby_social.gd)

        /// <summary>STATUS: the social panel's status choice, [caption] and its colour (team_status 0 / 1 / 2).</summary>
        public static readonly ReadOnlyCollection<string> STATUS_NAMES = Array.AsReadOnly(new[] { "JOIN ME ANYTIME", "ONLINE", "BUSY" });
        public static readonly ReadOnlyCollection<Color> STATUS_COLORS = Array.AsReadOnly(new[] {
            new Color(0.38f, 0.86f, 0.44f), new Color(0.98f, 0.78f, 0.2f), new Color(0.92f, 0.3f, 0.3f) });
        public const float PANEL_X = 0.70f;          // the panel's left edge (share of the width)
        public const float PANEL_BOTTOM = 0.75f;     // its bottom (the mode card and START stay clear below)
        public const int ONLINE_MAX = 5;             // PLAYERS ONLINE rows under the friends

        /// <summary>status: the status the player picked (0 JOIN ME ANYTIME, 1 ONLINE, 2 BUSY).</summary>
        public static int Status(GameState game) =>
            (int)GMath.Clampi(Num(game?.Settings.Get("team_status", 1L), 1), 0, 2);

        /// <summary>invite_answer: what a GROUP INVITE meets here: "accept" (JOIN ME ANYTIME), "decline" (BUSY) or "ask".</summary>
        public static string InviteAnswer(int st) => st == 0 ? "accept" : (st == 2 ? "decline" : "ask");

        /// <summary>The panel's empty line.</summary>
        public static string PanelEmpty(bool searching, string tab) =>
            searching ? "NO PLAYERS MATCH" : (tab == "recent" ? "You have not played with others yet." : "NO FRIENDS YET");

        /// <summary>A question that stands, and a "no" (the friends' panel).</summary>
        public static readonly Color ASKED_MARIGOLD = UiKit.GOLD;

        /// <summary>_row's "where": IN YOUR TEAM, IN A MATCH, ONLINE or OFFLINE.</summary>
        public static string Where(bool mate, bool playing, bool on) =>
            mate ? "IN YOUR TEAM" : (playing ? "IN A MATCH" : (on ? "ONLINE" : "OFFLINE"));

        /// <summary>[Unity only] The search pressed with nothing to search for.</summary>
        public const string TYPE_FIRST = "TYPE A NAME OR ID";

        /// <summary>
        /// friend_query: the FRIENDS tab's search text as the search uses it: a player ID (0-9 A-F, 8 to 32 of them)
        /// is kept whole, anything else is a name (Game.clean_name). The code and its 2ND PART typed with a space
        /// between are one ID (16 characters or more without the spaces).
        /// </summary>
        public static string FriendQuery(string text, GameState game)
        {
            string q = GStr.ToUpper(GStr.StripEdges(text ?? ""));
            if (q.StartsWith("#", StringComparison.Ordinal))
                q = q.Substring(1);
            string joined = q.Replace(" ", "");
            if (joined.Length >= 16 && IsIdQuery(joined))
                return joined;
            if (IsIdQuery(q))
                return q;
            return game != null ? game.CleanName(text ?? "") : GStr.ToUpper(GStr.StripEdges(text ?? ""));
        }

        /// <summary>is_id_query: a search text that reads as a player ID or its start.</summary>
        public static bool IsIdQuery(string q)
        {
            if (q == null || q.Length < 8 || q.Length > 32)
                return false;
            foreach (char ch in q)
            {
                if (!((ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'F')))
                    return false;
            }
            return true;
        }

        /// <summary>ID_SURE: how many characters of an ID name one player for sure (the code and its 2ND PART).</summary>
        public const int ID_SURE = 16;

        public const string SEVERAL_IDS = "More than one player found. Ask your friend for the full ID.";
        public const string START_ONLY = "Found by the start of the ID only. To be sure, paste the full ID.";

        /// <summary>id_search_hint: the line under a search by ID ("" when there is nothing to say).</summary>
        public static string IdSearchHint(string query, int foundById)
        {
            if (!IsIdQuery(query) || foundById <= 0 || (query.Length >= ID_SURE && foundById == 1))
                return "";
            return foundById > 1 ? SEVERAL_IDS : START_ONLY;
        }

        /// <summary>[Unity only] The player a search names by the whole ID, as ids are written ("" when it is no whole ID).</summary>
        public static string WholeId(string query) => query != null && query.Length == 32 && IsIdQuery(query) ? GStr.ToLower(query) : "";

        public const string LOOKING_FOR_ID = "LOOKING FOR THIS PLAYER...";
        public const string OWN_ID = "This is your own ID. Your friend types it on their phone.";
        public const string BLOCKED_ID = "You blocked this player. Tap BLOCKED, then UNBLOCK.";
        public const string ID_OFFLINE = "You are offline. The search goes on when you are online again.";
        public const string PASTE_ID = "Not found. Ask your friend to tap COPY in Profile.";

        /// <summary>What a search that lists nobody says. [Unity only: Godot's knows only NO PLAYER MATCHES. A whole ID is asked for
        /// at the relay, which keeps a player's card for Cloud.RELAY_KEEP_DAYS after they were last online.]</summary>
        public static string NobodyText(string query, ISocialLink link, GameState game)
        {
            string id = WholeId(query);
            if (id == "")
                return GStr.Format("NO PLAYER MATCHES \"%s\"", query);
            if (id == link.MyId)
                return OWN_ID;
            if (game != null && game.IsBlocked(id))
                return BLOCKED_ID;
            if (link.Status != "online")
                return ID_OFFLINE;
            return link.CardAsked(id) == "asking" ? LOOKING_FOR_ID
                : GStr.Format("Not seen for %d days. Check the ID, or ask them to open the game.",
                    Cloud.RELAY_KEEP_DAYS);
        }

        /// <summary>[Unity only] The line under it: the start of an ID finds only who this phone sees ("" for a name or a whole ID).</summary>
        public static string NobodyHint(string query) => IsIdQuery(query) && WholeId(query) == "" ? PASTE_ID : "";

        /// <summary>id_part2: the 2ND PART of a player's ID, its characters 9 to 16.</summary>
        public static string IdPart2(string id) => GStr.ToUpper(GStr.Substr(id ?? "", 8, 8));

        /// <summary>id_needs_check: ADD FRIEND asks first for a player the search found by an ID start shorter than
        /// the code and its 2ND PART.</summary>
        public static bool IdNeedsCheck(string query, string id) =>
            IsIdQuery(query) && query.Length < ID_SURE && GStr.ToUpper(id ?? "").StartsWith(query, StringComparison.Ordinal);

        /// <summary>id_check_text: IS IT YOUR FRIEND?'s question, with the 2ND PART of the ID found.</summary>
        public static string IdCheckText(string who, string id) =>
            GStr.Format("%s was found by the start of the ID only, and somebody else can make an ID that starts the same, with the same "
                + "name and picture. Ask your friend for the 2ND PART of their ID (under YOUR ID on their FRIENDS tab). It must be:  %s",
                who, IdPart2(id));

        // ---------------------------------------------------------------- PROFILE (lobby_profile.gd)

        /// <summary>TABS: PROFILE's tabs, [key, caption].</summary>
        public static readonly ReadOnlyCollection<string[]> PROFILE_TABS = Array.AsReadOnly(new[] {
            new[] { "career", "CAREER" }, new[] { "history", "HISTORY" }, new[] { "namecard", "NAME CARD" }, new[] { "blocked", "BLOCKED" } });

        /// <summary>BANNER_NAMES: each name card's name (Game.BANNERS).</summary>
        public static readonly ReadOnlyDictionary<string, string> BANNER_NAMES = Texts(
            "default", "EMBER RIDGE", "gold_rush", "GOLD RUSH", "hive", "HIVE", "contour", "CONTOUR", "shards", "SHARDS",
            "scope", "SCOPE", "night_alpha", "NIGHT ALPHA", "blood_moon", "BLOOD MOON", "thunderhead", "THUNDERHEAD",
            "aurora", "AURORA", "overdrive", "OVERDRIVE", "champion", "CHAMPION");

        public static readonly Vector2 BANNER_CHOICE = new Vector2(186f, 62f);

        /// <summary>RESULT_WORDS: HISTORY's result words.</summary>
        public static readonly ReadOnlyDictionary<string, string> RESULT_WORDS = Texts(
            "won", "VICTORY", "lost", "DEFEAT", "draw", "DRAW", "left", "LEFT", "ended", "ENDED");

        public static readonly ReadOnlyCollection<string> MONTHS = Array.AsReadOnly(new[] {
            "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" });

        public const float MARGIN = 26f;
        public const float TOP = 88f;              // the tabs, the open tab and the name card start here
        public const float TAB_W = 204f;

        /// <summary>CAREER, this game's own: the words on the left, the name card on the right, this player's figure between them. The
        /// words take WORDS_SHARE of the room between the tabs and the card (px).</summary>
        public const float WORDS_LEFT = MARGIN + TAB_W + 24f;
        public const float WORDS_SHARE = 0.585f, WORDS_MIN = 356f, WORDS_MAX = 520f;

        public static float WordsWidth(float cardLeft) => Mathf.Clamp(Mathf.Round((cardLeft - WORDS_LEFT) * WORDS_SHARE), WORDS_MIN, WORDS_MAX);
        public const float POPUP_W = 760f;
        public static readonly Color ONLINE_GREEN = new Color(0.38f, 0.86f, 0.44f);

        /// <summary>The outfits (CharacterModel.BUNDLE_INFO on main, in its order: the table Looks): id and name.</summary>
        public static readonly ReadOnlyDictionary<string, string> OUTFIT_NAMES = NamesOfLooks();

        static ReadOnlyDictionary<string, string> NamesOfLooks()
        {
            var names = new List<string>();
            foreach (LookInfo l in Looks.All)
            {
                names.Add(l.Id);
                names.Add(l.Name);
            }
            return Texts(names.ToArray());
        }

        /// <summary>CharacterModel.bundle_info(id).id: the outfit's id (the first outfit's for an unknown one).</summary>
        public static string OutfitId(string id) => Looks.Of(id).Id;

        /// <summary>CharacterModel.bundle_info(id).name.</summary>
        public static string OutfitName(string id) => Looks.Of(id).Name;

        /// <summary>LobbyWardrobe.outfit_color: an outfit's accent (TEXT for an unknown id).</summary>
        public static Color OutfitColor(string id) => WardrobeRules.OutfitColor(id);

        /// <summary>banner_name: a name card's name (EMBER RIDGE's for an unknown id).</summary>
        public static string BannerName(string id) =>
            id != null && BANNER_NAMES.TryGetValue(id, out string n) ? n : BANNER_NAMES["default"];

        /// <summary>avatar_name: a profile picture's name in the picker: EMBLEM, a drawn one's or the outfit's name.</summary>
        public static string AvatarName(string avatar)
        {
            if (avatar == GV.Str(GameState.DEFAULT_PROFILE["avatar"]))
                return "EMBLEM";
            if (avatar != null && SaveTables.AVATAR_NAMES.TryGetValue(avatar, out string n))
                return n;
            return OutfitName(avatar);
        }

        /// <summary>thousands: a whole number with thousands separators ("61,234").</summary>
        public static string Thousands(long n)
        {
            string digits = GStr.Format("%d", Math.Abs(n));
            string outText = "";
            while (digits.Length > 3)
            {
                outText = "," + GStr.Right(digits, 3) + outText;
                digits = GStr.Left(digits, digits.Length - 3);
            }
            return (n < 0 ? "-" : "") + digits + outText;
        }

        /// <summary>percent: part of whole with one decimal ("37.3%"); "-" when whole is 0.</summary>
        public static string Percent(long part, long whole)
        {
            if (whole <= 0)
                return "-";
            return GStr.Format("%.1f%%", GMath.Clampf(100.0 * part / whole, 0.0, 100.0));
        }

        /// <summary>kd_text: kills per death ("1.56"); before the first death the kills themselves, "-" with neither.</summary>
        public static string KdText(long kills, long deaths)
        {
            if (kills <= 0 && deaths <= 0)
                return "-";
            return GStr.Format("%.2f", (double)Math.Max(kills, 0) / Math.Max(deaths, 1));
        }

        /// <summary>play_time: seconds as hours and minutes ("8H 24M"; "12M" under an hour).</summary>
        public static string PlayTime(long seconds)
        {
            long m = Math.Max(seconds, 0) / 60;
            return m >= 60 ? GStr.Format("%dH %02dM", m / 60, m % 60) : GStr.Format("%dM", m);
        }

        /// <summary>time_ago: how long ago a unix time was ("5 MIN AGO", "2 DAYS AGO"; "" for none).</summary>
        public static string TimeAgo(long t, long now)
        {
            if (t <= 0)
                return "";
            long s = Math.Max(now - t, 0);
            if (s < 60)
                return "JUST NOW";
            if (s < 3600)
                return GStr.Format("%d MIN AGO", s / 60);
            if (s < 86400)
                return GStr.Format("%d H AGO", s / 3600);
            long days = s / 86400;
            return GStr.Format("%d DAY%s AGO", days, days == 1 ? "" : "S");
        }

        /// <summary>since_text: "PLAYING SINCE 4 NOV 2026" (`biasS`: the phone's time zone, seconds east of UTC); a
        /// profile never saved yet starts today.</summary>
        public static string SinceText(long created, long now, long biasS)
        {
            return "PLAYING SINCE " + DayText(created > 0 ? created : now, biasS);
        }

        /// <summary>A day in the phone's own time: "4 NOV 2026".</summary>
        public static string DayText(long unix, long biasS)
        {
            long t = Math.Min(Math.Max(unix + biasS, 0L), 253402300799L);       // (DateTimeOffset's range; profiles end at UNIX_MAX)
            DateTime d = DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime;
            return GStr.Format("%d %s %d", d.Day, MONTHS[Mathf.Clamp(d.Month - 1, 0, 11)], d.Year);
        }

        /// <summary>The phone's time zone now (Time.get_time_zone_from_system().bias, in seconds).</summary>
        public static long LocalBiasS() => (long)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalSeconds;

        /// <summary>_num: a counter of a profile dictionary (0 for anything but a number, never negative).</summary>
        public static long Counter(GDict p, string k)
        {
            object v = p?.Get(k, 0L);
            return GV.IsNum(v) ? Math.Max(GV.Int(v), 0) : 0;
        }

        /// <summary>
        /// career_stats: CAREER's lifetime numbers from a profile, in the order shown: [key, caption, value text]. A
        /// rate or an average with nothing to divide by shows "-".
        /// </summary>
        public static List<string[]> CareerStats(GDict p)
        {
            long matches = Counter(p, "matches");
            long wins = Counter(p, "wins");
            long kills = Counter(p, "kills");
            long deaths = Counter(p, "deaths");
            long headshots = Counter(p, "headshots");
            long hits = Counter(p, "hits");
            long damage = Counter(p, "damage");
            return new List<string[]> {
                new[] { "matches", "MATCHES", Thousands(matches) },
                new[] { "wins", "WINS", Thousands(wins) },
                new[] { "win_rate", "WIN RATE", Percent(wins, matches) },
                new[] { "time_played", "TIME PLAYED", PlayTime(Counter(p, "time_played")) },
                new[] { "kills", "KILLS", Thousands(kills) },
                new[] { "deaths", "DEATHS", Thousands(deaths) },
                new[] { "kd", "K/D", KdText(kills, deaths) },
                new[] { "accuracy", "ACCURACY", Percent(hits, Counter(p, "shots")) },
                new[] { "headshots", "HEADSHOTS", Thousands(headshots) },
                new[] { "headshot_rate", "HEADSHOT RATE", Percent(headshots, hits) },
                new[] { "damage", "DAMAGE", Thousands(damage) },
                new[] { "avg_damage", "DAMAGE / MATCH", matches == 0 ? "-" : Thousands(GMath.Roundi((double)damage / matches)) },
                new[] { "rounds_won", "ROUNDS WON", Thousands(Counter(p, "rounds_won")) },
                new[] { "rounds_lost", "ROUNDS LOST", Thousands(Counter(p, "rounds_lost")) },
            };
        }

        /// <summary>The three of them that CAREER opens with, in large numbers; the others are rows under them.</summary>
        public static readonly ReadOnlyCollection<string> CAREER_BIG = Array.AsReadOnly(new[] { "matches", "wins", "kd" });

        /// <summary>mode_stats: a mode's numbers in a profile ({"matches", "wins", "kills"}, 0 when missing).</summary>
        public static GDict ModeStats(GDict p, string m)
        {
            var src = p?.Get("modes") is GDict modes ? modes.Get(m) as GDict : null;
            var outStats = new GDict();
            foreach (string k in GameState.MODE_COUNTERS)
                outStats[k] = src != null ? Counter(src, k) : 0L;
            return outStats;
        }

        /// <summary>known_name: a player's name when this phone knows it (friends and requests, the lobby, the player
        /// cards, the name kept with a block or a mute, recent opponents, HISTORY), else "". `listed`: their entry in BLOCKED
        /// or MUTED when it is at hand (a long list asks for every one of its players).</summary>
        public static string KnownName(string id, GameState game, ISocialLink link, GDict listed = null)
        {
            GDict p = game?.Profile;
            if (p == null || id == null)
                return "";
            foreach (string k in new[] { "friends", "friend_in", "friend_out" })
            {
                if (p.Get(k) is GDict m && m.Get(id) is GDict e && GV.Str(e.Get("name", "")) != "")
                    return GV.Str(e.Get("name", ""));
            }
            if (link != null && link.Peers.Get(id) is GDict peer)
                return GV.Str(peer.Get("name", ""));
            if (link != null && link.Directory.Get(id) is GDict card)
                return GV.Str(card.Get("name", ""));
            if (listed != null && GV.Str(listed.Get("name", "")) != "")
                return GV.Str(listed.Get("name", ""));
            foreach (string k in new[] { "blocked", "muted", "recent" })
            {
                foreach (object o in Items(p, k))
                {
                    if (o is GDict e && GV.Str(e.Get("id", "")) == id && GV.Str(e.Get("name", "")) != "")
                        return GV.Str(e.Get("name", ""));
                }
            }
            foreach (object o in Items(p, "history"))
            {
                if (o is GDict e && GV.Str(e.Get("id", "")) == id)
                    return GV.Str(e.Get("enemy", ""));
            }
            return "";
        }

        /// <summary>LobbyFriends._known_name: a player's name as the lists know it: online now, else their card, else PLAYER.</summary>
        public static string ListedName(string id, ISocialLink link)
        {
            if (link != null && link.Peers.Get(id) is GDict peer)
                return GV.Str(peer.Get("name", "PLAYER"));
            if (link != null && link.Directory.Get(id) is GDict card)
                return GV.Str(card.Get("name", "PLAYER"));
            return "PLAYER";
        }

        /// <summary>who_label: a player as BLOCKED names them: "NAME  #CODE", or "#CODE" while their name is unknown
        /// (`listed`: KnownName's).</summary>
        public static string WhoLabel(string id, GameState game, ISocialLink link, GDict listed = null)
        {
            string who = KnownName(id, game, link, listed);
            string code = FriendCode(id);
            return who != "" ? GStr.Format("%s  #%s", who, code) : "#" + code;
        }

        /// <summary>block_question: the BLOCK question; with BLOCKED full it names the block that a new one lifts.</summary>
        public static string BlockQuestion(string who, GameState game, ISocialLink link)
        {
            string t = GStr.Format("Block %s? Their challenges and friend requests will be ignored, they stop being your friend and they are " +
                "left out of your lists. You can unblock them in PROFILE (tap your player card, top left), under BLOCKED.", who);
            GDict lifted = game != null ? game.BlockLifts() : new GDict();
            if (!lifted.IsEmpty())
                t += GStr.Format(" BLOCKED is full (%d): this lifts your oldest block, %s.", GameState.MAX_BLOCKED,
                    WhoLabel(GV.Str(lifted.Get("id", "")), game, link));
            return t;
        }

        public const string BLOCKED_NOTE = "Their challenges, friend requests and room requests are ignored, and they are left out of your lists. Tap a player to see their card.";
        public const string NO_BLOCKED = "NO BLOCKED PLAYERS";
        public const string NO_BLOCKED_TEXT = "To block a player, tap their name in the ONLINE window and choose BLOCK on their card.";

        /// <summary>[Unity only] MUTED, the second part of BLOCKED.</summary>
        public const string MUTED_NOTE = "You do not hear their voice or see their chat lines, stickers and marks. They can still invite you: BLOCK stops that too.";
        public const string NO_MUTED = "NO MUTED PLAYERS";
        public const string NO_MUTED_TEXT = "To mute a player, tap the MIC button in a match, a team or a room, then MUTE beside their name.";

        /// <summary>The UNBLOCK question.</summary>
        public static string UnblockQuestion(string who) =>
            GStr.Format("Unblock %s? They can challenge you and send you friend requests again.", who);

        /// <summary>The REMOVE FRIEND question.</summary>
        public static string RemoveQuestion(string who) =>
            GStr.Format("Remove %s from your friends? You can send a new friend request later.", who);

        /// <summary>
        /// history_texts: a HISTORY entry's two lines: [who it was against, the mode]. 1 vs 1: "VS  NAME" and the
        /// mode; DUO / SQUAD: "DUO · VS BOTS", "SQUAD · WITH NAME", "DUO · VS NAME", and the mode START played.
        /// </summary>
        public static string[] HistoryTexts(GDict e, GameState game)
        {
            string m = GV.Str(e.Get("mode", ""));
            if (m == GameState.BAY_MODE)
                return new[] { BayText(e), ModeName(game, m) };
            long size = Num(e.Get("size", 1L), 1);
            if (size != 2 && size != 4)
                return new[] { "VS  " + GV.Str(e.Get("enemy", "PLAYER")), ModeName(game, m) };
            string word = size == 2 ? "DUO" : "SQUAD";
            string mate = GV.Str(e.Get("with", ""));
            string who = "VS BOTS";
            if (mate != "")
                who = "WITH " + mate;
            else if (game != null && game.IsPlayerId(e.Get("id", "")))
                who = "VS " + GV.Str(e.Get("enemy", "PLAYER"));
            return new[] { GStr.Format("%s · %s", word, who), ModeName(game, m == "training" ? "training" : "lonewolf") };
        }

        static string ModeName(GameState game, string m) =>
            game != null ? game.ModeName(m) : GameState.RecordModeName(m);

        /// <summary>[Unity only] A match on MONSOON BAY in HISTORY: where he ended, in place of the rounds.</summary>
        public static string PlaceText(GDict e) => GStr.Format("#%d OF %d", Num(e.Get("place", 1L), 1), Num(e.Get("men", 1L), 1));

        /// <summary>[Unity only] And how: who or what put him out.</summary>
        static string BayText(GDict e)
        {
            string r = GV.Str(e.Get("result", "lost"));
            return r == "won" ? "LAST ONE DRY" : r == "left" ? "LEFT BEFORE THE END" : "OUT BY  " + GV.Str(e.Get("enemy", "PLAYER"));
        }

        /// <summary>_result_color: VICTORY gold, DRAW white, the rest grey.</summary>
        public static Color ResultColor(string r)
        {
            if (r == "won")
                return UiKit.GOLD;
            if (r == "draw")
                return UiKit.TEXT;
            return new Color(0.66f, 0.67f, 0.7f);
        }

        // ---------------------------------------------------------------- another player's CAREER (lobby_net.gd)

        public static readonly ReadOnlyCollection<string> CAREER_CAPTIONS = Array.AsReadOnly(new[] {
            "MATCHES", "WINS", "KILLS", "K/D", "HEADSHOTS", "LEVEL" });

        public const string CAREER_HIDDEN = "This player does not show the career.";

        /// <summary>career_values: the six values the CAREER block shows ("-" for a rate with nothing to divide by).</summary>
        public static string[] CareerValues(GDict career, long level)
        {
            long kd = Num(career?.Get("kd", -1L), -1);
            long hs = Num(career?.Get("hs", -1L), -1);
            return new[] {
                Thousands(Num(career?.Get("matches", 0L), 0)), Thousands(Num(career?.Get("wins", 0L), 0)),
                Thousands(Num(career?.Get("kills", 0L), 0)), kd < 0 ? "-" : GStr.Format("%.2f", kd / 100.0),
                hs < 0 ? "-" : GStr.Format("%d%%", hs), GStr.Format("%d", Math.Max(level, 1)) };
        }

        // ---------------------------------------------------------------- the lists' players

        /// <summary>_offline_players: players with a card who are not online now (search: an ID start or part of the
        /// name), most recently seen first (by ID for an ID search); blocked players are left out; MAX_ALL_PLAYERS at most.</summary>
        public static List<string> OfflinePlayers(ISocialLink link, GameState game, string query)
        {
            var outIds = new List<string>();
            GDict blocked = game != null ? game.BlockedIds() : new GDict();
            GDict dir = link.Directory;
            foreach (string id in dir.Keys())
            {
                if (link.Peers.Has(id) || blocked.Has(id))
                    continue;
                if (query != "" && !(IdMatches(id, query) || CardName(dir, id).Contains(query)))
                    continue;
                outIds.Add(id);
            }
            if (IsIdQuery(query))
                GV.Sort(outIds);              // (found by ID: no order a card's own time could choose)
            else
                GV.SortCustom(outIds, (a, b) => CardTs(dir, a) > CardTs(dir, b));
            return outIds.Count > MAX_ALL_PLAYERS ? outIds.GetRange(0, MAX_ALL_PLAYERS) : outIds;
        }

        /// <summary>The ONLINE tab's players online now, blocked ones left out (in the peers' order).</summary>
        public static List<string> ListedPeers(ISocialLink link, GameState game)
        {
            var outIds = new List<string>();
            GDict blocked = game != null ? game.BlockedIds() : new GDict();
            foreach (string id in link.Peers.Keys())
            {
                if (!blocked.Has(id))
                    outIds.Add(id);
            }
            return outIds;
        }

        /// <summary>LobbySocial.online_players: PLAYERS ONLINE, up to ONLINE_MAX players online now who are not friends,
        /// not blocked and not this player, by name.</summary>
        public static List<string> OnlinePlayers(ISocialLink link, GameState game)
        {
            var outIds = new List<string>();
            foreach (string id in link.Peers.Keys())
            {
                if (id == link.MyId || id == "" || (game != null && (game.IsFriend(id) || game.IsBlocked(id))))
                    continue;
                outIds.Add(id);
            }
            GV.SortCustom(outIds, (a, b) => string.CompareOrdinal(PeerName(link, a), PeerName(link, b)) < 0);
            return outIds.Count > ONLINE_MAX ? outIds.GetRange(0, ONLINE_MAX) : outIds;
        }

        static string PeerName(ISocialLink link, string id) =>
            link.Peers.Get(id) is GDict p ? GV.Str(p.Get("name", "")) : "";

        static string CardName(GDict dir, string id) => dir.Get(id) is GDict c ? GV.Str(c.Get("name", "")) : "";

        static long CardTs(GDict dir, string id) => dir.Get(id) is GDict c ? Num(c.Get("ts", 0L), 0) : 0;

        // ---------------------------------------------------------------- small helpers

        /// <summary>int(v) for a number, else `def` (never throws on a junk value).</summary>
        public static long Num(object v, long def) => GV.IsNum(v) ? GV.Int(v) : def;

        /// <summary>A profile array (blocked, recent, history), empty when missing.</summary>
        public static IList Items(GDict p, string k) => p?.Get(k) as IList ?? Array.Empty<object>();

        static ReadOnlyDictionary<string, string> Texts(params string[] kv)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < kv.Length; i += 2)
                d[kv[i]] = kv[i + 1];
            return new ReadOnlyDictionary<string, string>(d);
        }
    }
}
