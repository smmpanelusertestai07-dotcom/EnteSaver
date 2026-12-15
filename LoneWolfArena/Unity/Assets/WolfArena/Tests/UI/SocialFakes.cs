using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The online service as the social screens see it (ISocialLink), under the test's control: the peers, cards,
    /// requests, the challenge and the group are plain fields; what the screens ask of it is counted (Requested,
    /// Answers, Invites...). Friend requests and answers follow cloud.gd's rules where the screens depend on them: a
    /// request needs the relay ("online"), never to a friend or this player; ACCEPT makes the friend.
    /// </summary>
    sealed class FakeSocialLink : ISocialLink
    {
        readonly GameState game;

        public FakeSocialLink(GameState game)
        {
            this.game = game;
        }

        public string MyId { get; set; } = SocialTestKit.Id("me");
        public string Status { get; set; } = "online";
        public string RelayRefused { get; set; } = "";
        public GDict Peers { get; } = new GDict();
        public GDict Directory { get; } = new GDict();
        public GDict FriendRequests => (GDict)game.Profile["friend_in"];
        public GDict Opponent { get; set; } = new GDict();
        public string Offline = "CONNECTING...";
        public bool Kept = true;
        public bool Allowed = true;
        public string Waiting = "";
        public GDict Incoming = new GDict();
        public readonly List<string> Mates = new List<string>();
        public bool Leader = true;
        public bool Room;
        public readonly Dictionary<string, long> UnreadBy = new Dictionary<string, long>(StringComparer.Ordinal);
        public readonly Dictionary<string, List<object>> Chats = new Dictionary<string, List<object>>(StringComparer.Ordinal);

        public readonly List<string> Requested = new List<string>();
        public readonly List<(string id, bool yes)> Answers = new List<(string, bool)>();
        public readonly List<string> Invites = new List<string>();
        public readonly List<bool> ChallengeAnswers = new List<bool>();
        public readonly List<string> Dropped = new List<string>();
        public readonly List<string> DirectoryCalls = new List<string>();
        public int Lobbies, Cancels;

        public string OfflineLine() => Offline;
        public void StartLobby() => Lobbies++;
        public void StartDirectory(string by) => DirectoryCalls.Add("start " + by);
        public void StopDirectory(string by) => DirectoryCalls.Add("stop " + by);
        public bool PeerInMatch(string id) => Peers.Get(id) is GDict p && GV.Truthy(p.Get("im", false));
        public bool FriendAsked(string id) => game.Profile["friend_out"] is GDict o && o.Has(id);

        public bool RequestFriend(string id)
        {
            Requested.Add(id);
            if (Status != "online" || !Kept || id == MyId || game.IsFriend(id) || !(Peers.Has(id) || Directory.Has(id)))
                return false;
            ((GDict)game.Profile["friend_out"])[id] = new GDict { ["name"] = SocialTexts.ListedName(id, this), ["t"] = 1L };
            FriendsChanged?.Invoke();
            return true;
        }

        public void AnswerFriend(string id, bool accept)
        {
            Answers.Add((id, accept));
            if (Status != "online")
                return;
            var fin = (GDict)game.Profile["friend_in"];
            string who = fin.Get(id) is GDict d ? GV.Str(d.Get("name", "")) : "";
            fin.Erase(id);
            if (accept)
                game.AddFriend(id, who);
            FriendsChanged?.Invoke();
        }

        /// <summary>Cloud.requests_allowed: SETTINGS > ONLINE > FRIEND REQUESTS (Allowed: the test's own switch on top).</summary>
        public bool RequestsAllowed() => Allowed && GV.Truthy(game.Settings.Get("friend_requests", true));
        public bool FriendChangesKept() => Kept;
        public string WaitingFor() => Waiting;

        public bool Invite(string id)
        {
            Invites.Add(id);
            if (Status != "online" || !Peers.Has(id))
                return false;
            Waiting = SocialTexts.ListedName(id, this);
            Opponent = new GDict { ["id"] = id, ["name"] = Waiting };
            return true;
        }

        public void CancelInvite()
        {
            Cancels++;
            Waiting = "";
            Opponent = new GDict();
        }

        public bool HasInvite() => !Incoming.IsEmpty();
        public GDict InviteFrom() => Incoming;

        public void Answer(bool accept)
        {
            ChallengeAnswers.Add(accept);
            if (!accept)
                Incoming = new GDict();
        }

        public void DropPlayer(string id)
        {
            Dropped.Add(id);
            if (GV.Str(Incoming.Get("id", "")) == id)
                Incoming = new GDict();
        }

        public bool InRoom() => Room;
        public bool InGroup() => Mates.Count > 1;
        public bool IsGroupLeader() => Leader;
        public List<string> GroupMemberIds() => new List<string>(Mates);
        public int GroupMax => 4;
        public long Unread(string id) => UnreadBy.TryGetValue(id, out long n) ? n : 0;

        public long UnreadTotal()
        {
            long n = 0;
            foreach (var kv in UnreadBy)
                n += kv.Value;
            return n;
        }

        public string UnreadKey()
        {
            var sb = new StringBuilder();
            foreach (var kv in UnreadBy)
                sb.Append(kv.Key).Append(':').Append(kv.Value).Append(',');
            return sb.ToString();
        }

        public List<object> Messages(string id) => Chats.TryGetValue(id, out var m) ? m : new List<object>();

        public event Action PeersChanged;
        public event Action FriendsChanged;
        public event Action DirectoryChanged;
        public event Action GroupChanged;
        public event Action InviteCancelled;
        public event Action<string> Invited;
        public event Action<string> InviteFailed;
        public event Action<bool, string> InviteAnswered;
        public event Action<string> FriendChatChanged;
        public event Action<string> GroupInvited;
        public event Action GroupChatChanged;

        public void FirePeers() => PeersChanged?.Invoke();
        public void FireFriends() => FriendsChanged?.Invoke();
        public void FireDirectory() => DirectoryChanged?.Invoke();
        public void FireGroup() => GroupChanged?.Invoke();
        public void FireInviteCancelled() => InviteCancelled?.Invoke();
        public void FireInvited(string who) => Invited?.Invoke(who);
        public void FireInviteFailed(string who) => InviteFailed?.Invoke(who);
        public void FireAnswered(bool yes, string who) => InviteAnswered?.Invoke(yes, who);
        public void FireChat(string id) => FriendChatChanged?.Invoke(id);
        public void FireGroupInvited(string who) => GroupInvited?.Invoke(who);
        public void FireGroupChat() => GroupChatChanged?.Invoke();

        /// <summary>A player online now.</summary>
        public void Online(string id, string name, bool inMatch = false)
        {
            var p = new GDict { ["name"] = name, ["bundle"] = "default", ["pk"] = "", ["seen"] = 0L };
            if (inMatch)
                p["im"] = true;
            Peers[id] = p;
        }

        /// <summary>A player card (ALL PLAYERS), seen at unix time ts.</summary>
        public void Card(string id, string name, long ts, long level = 3, GDict career = null, long v = 3)
        {
            Directory[id] = new GDict { ["name"] = name, ["bundle"] = "neon", ["avatar"] = "howler", ["banner"] = "hive",
                ["level"] = level, ["signature"] = "SEE YOU", ["career"] = career ?? new GDict(), ["ts"] = ts, ["v"] = v };
        }

        /// <summary>A friend request waiting here.</summary>
        public void Asks(string id, string name) =>
            ((GDict)game.Profile["friend_in"])[id] = new GDict { ["name"] = name, ["t"] = 1L };
    }

    /// <summary>The lobby's side of the social screens, recorded.</summary>
    sealed class SocialTestEnv
    {
        public long Now = 1790000000;
        public bool Loading;
        public bool Update;
        public bool Wardrobe;
        public string Clip = "";
        public readonly List<string> Calls = new List<string>();
        public readonly SocialEnv Env;

        public SocialTestEnv()
        {
            Env = new SocialEnv
            {
                UnixNow = () => Now,
                TzBiasS = () => 0,
                ClipboardSet = t => Clip = t,
                MatchLoading = () => Loading,
                UpdateNeeded = () => Update,
                ShowUpdatePanel = () => Calls.Add("update"),
                EditName = () => Calls.Add("edit name"),
                OpenChat = (id, who, back) => Calls.Add("chat " + who + " " + back),
                OpenOther = k => Calls.Add("open " + k),
                AskFriendToGroup = (id, who) => Calls.Add("ask " + who),
                OpenGroupCode = () => Calls.Add("group code"),
                InviteAnswered = (yes, who) => Calls.Add((yes ? "accepted " : "declined ") + who),
                PlayerCardChanged = () => Calls.Add("card"),
                ViewportWidth = () => 1280f,
                ShowLobby = on => Calls.Add(on ? "lobby shown" : "lobby hidden"),
                WardrobeOpen = () => Wardrobe,
                GroupInviteWaiting = () => Calls.Add("group invite"),
            };
        }
    }

    /// <summary>The services a social screen needs (fonts, sound, clock, platform, a fresh GameState) and ids.</summary>
    sealed class SocialTestKit : IDisposable
    {
        public readonly UiFonts Fonts = new UiFonts();
        public readonly FakeAudio Audio = new FakeAudio();
        public readonly FakeLog Log = new FakeLog();
        public readonly FakeClock Clock = new FakeClock { Ms = 1000 };
        public readonly FakeFiles Files = new FakeFiles();
        public readonly FakePlatform Platform = new FakePlatform { Mobile = true };
        public readonly GameState Game;
        public readonly FakeSocialLink Link;
        public readonly SocialTestEnv Env = new SocialTestEnv();

        public SocialTestKit()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Game = new GameState(Files, Clock, new Guard("0123456789abcdef", "", new List<string>(), Clock, Log), Log);
            Game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS)
                Game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            Game.Profile = profile;
            Link = new FakeSocialLink(Game);
            Services.Register<IUiFonts>(Fonts);
            Services.Register<IAudio>(Audio);
            Services.Register<ILog>(Log);
            Services.Register<IClock>(Clock);
            Services.Register<GameState>(Game);
            Services.Register<IPlatform>(Platform);
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
        }

        public void Dispose()
        {
            CarryOver.ResetForTests();
            Services.Reset();
            Fonts.Dispose();
        }

        /// <summary>"seed".sha256_text().left(32): a player id.</summary>
        public static string Id(string seed)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(seed));
                var sb = new StringBuilder();
                foreach (byte b in h)
                    sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return sb.ToString(0, 32);
            }
        }
    }
}
