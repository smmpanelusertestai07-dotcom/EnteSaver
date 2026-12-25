// Social lane: ISocialLink over the game's Cloud (Net.Protocol/Cloud: cloud.gd's friends, player cards, challenges
// and group) and NetChat (net_chat.gd's unread counts). The lobby gives this to SocialLobby; the screens never see
// the Cloud itself.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    /// <summary>The social screens' link to the game's Cloud.</summary>
    public sealed class CloudSocialLink : ISocialLink
    {
        readonly Cloud cloud;

        public CloudSocialLink(Cloud cloud)
        {
            this.cloud = cloud ?? throw new ArgumentNullException(nameof(cloud));
        }

        public Cloud Cloud => cloud;

        public string MyId => cloud.MyId ?? "";
        public string Status => cloud.Status ?? "";
        public string RelayRefused => cloud.RelayRefused ?? "";
        public GDict Peers => cloud.Peers;
        public GDict Directory => cloud.Directory;
        public GDict FriendRequests => cloud.FriendRequests;
        public GDict Opponent => cloud.Opponent;

        public string OfflineLine() => cloud.OfflineLine();
        public void StartLobby() => cloud.StartLobby();
        public void StartDirectory(string by) => cloud.StartDirectory(by);
        public void StopDirectory(string by) => cloud.StopDirectory(by);
        public void AskCard(string id) => cloud.AskCard(id);
        public string CardAsked(string id) => cloud.CardAsked(id);
        public void CallOffAccepted() => cloud.RefuseChallengeCode();
        public bool PeerInMatch(string id) => cloud.PeerInMatch(id);
        public bool FriendAsked(string id) => cloud.FriendAsked(id);
        public bool RequestFriend(string id) => cloud.RequestFriend(id);
        public void AnswerFriend(string id, bool accept) => cloud.AnswerFriend(id, accept);
        public bool RequestsAllowed() => cloud.RequestsAllowed();
        public bool FriendChangesKept() => cloud.FriendChangesKept();
        public string WaitingFor() => cloud.WaitingFor();
        public bool ChallengeAccepted() => cloud.ChallengeAccepted();
        public bool Invite(string id) => cloud.Invite(id);
        public void CancelInvite() => cloud.CancelInvite();
        public bool HasInvite() => cloud.HasInvite();
        public GDict InviteFrom() => cloud.InviteFrom();
        public void Answer(bool accept) => cloud.Answer(accept);
        public void DropPlayer(string id) => cloud.DropPlayer(id);
        public bool InRoom() => cloud.InRoom();
        public bool InGroup() => cloud.InGroup();
        public bool IsGroupLeader() => cloud.IsGroupLeader();
        public int GroupMax => (int)Cloud.GROUP_MAX;

        public List<string> GroupMemberIds()
        {
            var ids = new List<string>();
            foreach (object m in cloud.GroupMembers())
            {
                if (m is GDict d)
                    ids.Add(GV.Str(d.Get("id", "")));
            }
            return ids;
        }

        public long Unread(string id) => NetChat.Unread(id);
        public long UnreadTotal() => NetChat.UnreadTotal();
        public string UnreadKey() => NetChat.UnreadKey();
        public List<object> Messages(string id) => NetChat.Messages(id);

        public GDict Group => cloud.Group;
        public GDict RoomRulesNow => cloud.RoomRulesNow();
        public List<object> GroupMembers() => cloud.GroupMembers();
        public long SearchFound => cloud.SearchFound;
        public long SearchNeeded => cloud.SearchNeeded;
        public string GroupCode() => cloud.GroupCode();
        public bool CodeOpen() => cloud.CodeOpen();
        public void SetCodeJoin(bool on) => cloud.SetCodeJoin(on);
        public string CodeState => cloud.CodeState ?? "";
        public string JoinGroupCode(string code) => cloud.JoinGroupCode(code);
        public bool CodeQuiet() => cloud.CodeQuiet();
        public void CancelGroupCode() => cloud.CancelGroupCode();
        public GDict AnswerCodeAsk(string id, bool accept) => cloud.AnswerCodeAsk(id, accept);
        public void KickFromGroup(string id) => cloud.KickFromGroup(id);
        public void LeaveGroup() => cloud.LeaveGroup();
        public bool GroupInvite(string id) => cloud.GroupInvite(id);
        public GDict GroupInviteFrom() => cloud.GroupInviteFrom();
        public void AnswerGroupInvite(bool accept) => cloud.AnswerGroupInvite(accept);
        public bool SetGroupTeam(string id, long team, long slot) => cloud.SetGroupTeam(id, team, slot);
        public string FriendKey(string id) => cloud.FriendKey(id);
        public string SendFriendChat(string id, string text) => cloud.SendFriendChat(id, text);
        public string SendGroupChat(string text) => cloud.SendGroupChat(text);
        public string SendGroupEmote(long emote) => cloud.SendGroupEmote(emote);
        public bool ReadyWord() => cloud.ReadyWord();
        public void SetReady(bool on) => cloud.SetReady(on);
        public void PauseReady(bool on) => cloud.PauseReady(on);
        public double BellIn() => cloud.BellIn();
        public string RingBell(IReadOnlyList<string> ids) => cloud.RingBell(ids);
        public event Action<string> BellRung { add => cloud.BellRung += value; remove => cloud.BellRung -= value; }
        public void MarkRead(string id) => NetChat.MarkRead(id);
        public List<object> GroupMessages(string gid) => NetChat.GroupMessages(gid);
        public long GroupUnread(string gid) => NetChat.GroupUnread(gid);
        public void GroupMarkRead(string gid) => NetChat.GroupMarkRead(gid);
        public event Action<string, string> CodeAsked { add => cloud.CodeAsked += value; remove => cloud.CodeAsked -= value; }

        public event Action PeersChanged { add => cloud.PeersChanged += value; remove => cloud.PeersChanged -= value; }
        public event Action FriendsChanged { add => cloud.FriendsChanged += value; remove => cloud.FriendsChanged -= value; }
        public event Action DirectoryChanged { add => cloud.DirectoryChanged += value; remove => cloud.DirectoryChanged -= value; }
        public event Action GroupChanged { add => cloud.GroupChanged += value; remove => cloud.GroupChanged -= value; }
        public event Action InviteCancelled { add => cloud.InviteCancelled += value; remove => cloud.InviteCancelled -= value; }
        public event Action<string> Invited { add => cloud.Invited += value; remove => cloud.Invited -= value; }
        public event Action<string> InviteFailed { add => cloud.InviteFailed += value; remove => cloud.InviteFailed -= value; }
        public event Action<bool, string> InviteAnswered { add => cloud.InviteAnswered += value; remove => cloud.InviteAnswered -= value; }
        public event Action<string> FriendChatChanged { add => cloud.FriendChatChanged += value; remove => cloud.FriendChatChanged -= value; }
        public event Action<string> GroupInvited { add => cloud.GroupInvited += value; remove => cloud.GroupInvited -= value; }
        public event Action GroupChatChanged { add => cloud.GroupChatChanged += value; remove => cloud.GroupChatChanged -= value; }
        public event Action<int, string> GroupEmoteFrom { add => cloud.GroupEmoteFrom += value; remove => cloud.GroupEmoteFrom -= value; }
    }
}
