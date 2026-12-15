// Social lane: the app's links of the social classes (NetRooms.ILink, NetGroup.ILink, NetChat.ILink, NetMatch.ILink):
// what Godot's net_rooms.gd, net_group.gd, net_chat.gd and net_match.gd read of the rest of the game through its
// globals (the Game autoload, Game.cloud, Cloud's statics), answered by the game's GameState and Cloud. NetHost
// (Net/NetHost.cs) installs them when it makes the Cloud (CloudService: Godot's Game exists before anything asks for
// the Cloud, and the Cloud's first frame already reads them: a room card, a group's roster); a test sets its own
// (TestSocialLink) and Install does not replace a link that is set. It also gives NetRooms the app's frame count
// (NetRooms.Frames: Godot's Engine.get_process_frames()). Held to that by SocialLinksTests.
using System;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed class SocialLinks : NetRooms.ILink, NetGroup.ILink, NetChat.ILink, NetMatch.ILink
    {
        static SocialLinks installed;
        static Func<long> installedFrames;

        readonly GameState game;
        readonly Func<Cloud> cloud;

        /// game: Godot's Game (never null); cloud: Game.cloud (null until made).
        public SocialLinks(GameState game, Func<Cloud> cloud)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.cloud = cloud ?? (() => null);
        }

        /// The app's links over `game` and `cloud`, each set where none is set yet (a test's own stays), and `frames`
        /// (the app's frame count: NetHost gives Unity's Time.frameCount) as NetRooms.Frames where none is set yet.
        public static SocialLinks Install(GameState game, Func<Cloud> cloud, Func<long> frames = null)
        {
            var links = new SocialLinks(game, cloud);
            installed = links;
            if (frames != null && NetRooms.Frames == null)
            {
                NetRooms.Frames = frames;
                installedFrames = frames;
            }
            NetRooms.Link ??= links;
            NetGroup.Link ??= links;
            NetChat.Link ??= links;
            NetMatch.Link ??= links;
            return links;
        }

        /// Tests only (NetHost.ResetForTests): takes back the links (and the frame count) Install set; a link set since
        /// (a test's) stays.
        public static void Uninstall()
        {
            if (installedFrames != null && ReferenceEquals(NetRooms.Frames, installedFrames))
                NetRooms.Frames = null;
            installedFrames = null;
            if (installed == null)
                return;
            if (ReferenceEquals(NetRooms.Link, installed))
                NetRooms.Link = null;
            if (ReferenceEquals(NetGroup.Link, installed))
                NetGroup.Link = null;
            if (ReferenceEquals(NetChat.Link, installed))
                NetChat.Link = null;
            if (ReferenceEquals(NetMatch.Link, installed))
                NetMatch.Link = null;
            installed = null;
        }

        /// Game.is_friend(id).
        public bool IsFriend(string id) => game.IsFriend(id);

        /// Game.is_blocked(id).
        public bool IsBlocked(string id) => game.IsBlocked(id);

        /// `Game.cloud != null and Game.cloud.peers.has(id)`: a player seen in the lobby now.
        public bool IsPeer(string id) => cloud() is Cloud c && id != null && c.Peers.Has(id);

        /// Game.clean_name(t).
        public string CleanName(string t) => game.CleanName(t);

        /// Game.clean_text(t, max_len).
        public string CleanText(string t, int maxLen) => game.CleanText(t, maxLen);

        /// Cloud.is_room_code(code).
        public bool IsRoomCode(string code) => Cloud.IsRoomCode(code);

        /// Cloud.verify_signed(pk, text, sig).
        public bool VerifySigned(string pk, string text, string sig) => Cloud.VerifySigned(pk, text, sig);

        /// Game.settings.
        public GDict Settings => game.Settings;

        /// Game.autotest: the port has no automated run of Godot's kind (--autotest=): "" (a player's game).
        public string Autotest => "";
    }
}
