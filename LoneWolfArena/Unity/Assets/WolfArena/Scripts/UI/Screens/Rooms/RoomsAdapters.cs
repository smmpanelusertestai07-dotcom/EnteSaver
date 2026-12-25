// The room screens' two adapters: IRoomsServer over the game's server (ServerApi: Godot's autoload "Server") and IRoomsLink over the
// relay's Cloud (its room list, hub and group). The relay's room PROTOCOL (open, join, start, close, take, kick, reserve a code:
// cloud.gd's custom rooms) is the social lane's (Net.Protocol/Cloud/Cloud.Rooms.cs): those operations come from RoomOps, which the
// social lane fills in with its Cloud calls (UI/Screens/Social/SocialRooms.cs: SocialRooms.Ops, SocialRooms.Link); without them
// Online is false and START says why not.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The relay operations of the custom rooms (cloud.gd's open_room, join_room, ...), filled by the social lane's Cloud.</summary>
    public sealed class RoomOps
    {
        public Action RefreshRooms;
        public Func<string> ReserveRoomCode;
        public Action<string, GDict, string, long, bool> OpenRoom;
        public Action<string, string, GDict> JoinRoom;
        public Action LeaveJoin;
        public Action CloseRoom;
        public Func<long, long, bool> RoomTake;
        public Action<string> KickFromGroup;
        /// <summary>Cloud.room_start: "" when the match starts. The online lane's ticket client begins the match from here (RoomsHooks.StartMatch).</summary>
        public Func<string> RoomStart;
        /// <summary>RoomStart's refusals before anything is done ("" when START may go on): SocialRooms.StartWhy.</summary>
        public Func<string> RoomStartWhy;
        public Func<long> RoomListed = () => -1;
        public Func<bool> RoomLocked = () => false;
    }

    public sealed class ServerRoomsAdapter : IRoomsServer
    {
        readonly ServerApi api;

        public ServerRoomsAdapter(ServerApi api)
        {
            this.api = api;
        }

        public List<object> Fees() => api.Fees();
        public List<object> CreateFees(bool paidTab) => api.CreateFees(paidTab);
        public long PickFee(long fee) => api.PickFee(fee);
        public string ClosedWhy(string what) => api.ClosedWhy(what);
        public bool PaidShown() => RoomsHooks.PaidShown(api);
        public bool AsksAdult() => api.AsksAdult();
        public bool UpdateNeeded() => api.UpdateNeeded();
        public bool Reachable() => api.Reachable();
        public bool Full => api.NoAccount;
        public string FullText() => api.NoAccountText();
        public List<object> OpenList => api.OpenList;
        public long OpenMs => api.OpenMs;
        public long ServerOffset => api.ServerOffset;
        public void FetchOpen(bool force) => api.FetchOpen(force);
        public void FetchCode(string code, Action<bool, List<object>> done) => api.FetchCode(code, done);
        public void FetchChallenge(string tid, Action<bool, GDict> done) => api.FetchChallenge(tid, done);
        public GDict CardFor(string code, string hostId) => api.CardFor(code, hostId);
        public void CreateChallenge(GDict info, Action<ServerReply> done) => api.CreateChallenge(info, done);
        public void JoinChallenge(GDict card, Action<ServerReply> done) => api.JoinChallenge(card, done);
        public void StartChallenge(List<object> roster, Action<ServerReply> done) => api.StartChallenge(roster, done);
        public void InviteAll(Action<ServerReply> done) => api.InviteAll(done);
        public void KickPaid(string id) => api.KickPaid(id);
        public void FetchRoll(Action<bool, List<GDict>> done) => api.FetchRoll(done);
        public event Action<string, string> PutOut { add => api.PutOut += value; remove => api.PutOut -= value; }
        public GDict Paid => api.Paid;
        public GDict RoomPaid() => api.RoomPaid(api.Cloud);
        public GDict RoomPaidAgain() => api.RoomPaidAgain(api.Cloud);
        // (.. or its host closed the room for the match its START began, and this phone's seat did not come: Cloud.RoomClosedForMatch)
        public bool PaidStartKnown() => api.StartKnown()
            || (api.Cloud is Cloud c && !c.RoomClosedForMatch(GV.Str(api.Paid.Get("code", ""))).IsEmpty());
        public long Coins => api.Coins;
        public long TotalCoins() => api.TotalCoins();
        public long DepositCoins => api.DepositCoins;
        public string DepositText() => api.WalletText(api.DepositCoins);
        public string WinText() => api.WalletText(api.WinCoins);
        public string RefusedWhy(string err, string what) => api.RefusedWhy(err, what);
        public string ErrWhy(string err, string what, GDict data) => api.ErrWhy(err, what, data);
        public List<object> PaidSizes() => api.PaidSizes();
        public long PickSize(long size) => api.PickSize(size);
        public event Action ConfigChanged { add => api.ConfigChanged += value; remove => api.ConfigChanged -= value; }
        public event Action OpenChanged { add => api.OpenChanged += value; remove => api.OpenChanged -= value; }
        public event Action CoinsChanged
        {
            add { coinsHandlers += value; api.CoinsChanged += OnCoins; }
            remove { coinsHandlers -= value; api.CoinsChanged -= OnCoins; }
        }

        Action coinsHandlers;

        void OnCoins(long _) => coinsHandlers?.Invoke();
    }

    public sealed class CloudRoomsLink : IRoomsLink
    {
        readonly Cloud cloud;
        readonly RoomOps ops;

        /// <summary>`ticks`: not needed any more (the Cloud's own clock says when its room cards were asked for); SocialRooms.Link hands it
        /// over still.</summary>
        public CloudRoomsLink(Cloud cloud, RoomOps ops, Func<long> ticks = null)
        {
            this.cloud = cloud;
            this.ops = ops;
        }

        NetRooms Hub => NetRooms.Hub();

        /// <summary>The relay is up and its room operations are there.</summary>
        public bool Online => cloud.Status == "online" && ops != null && ops.OpenRoom != null;
        public string OfflineLine => cloud.OfflineLine();
        public string WaitingFor() => cloud.WaitingFor();
        public bool ChallengeAccepted() => cloud.ChallengeAccepted();
        public string MyId => cloud.MyId;
        public long RoomsListenMs => cloud.RoomsAskedAt();
        public void StartLobby() => cloud.StartLobby();
        public void RefreshRooms() => ops?.RefreshRooms?.Invoke();

        public List<GDict> Rooms(long t, long size, bool openOnly) => Hub.List(t, size, openOnly);
        public long HiddenForTime(long t) => Hub.HiddenForTime(t);
        public GDict CardOf(string hostId) => Hub.CardOf(hostId);
        public GDict ByCode(string code) => Hub.ByCode(code);
        public long WithCode(string code) => Hub.WithCode(code);
        public long MovedMs { get => Hub.MovedMs; set => Hub.MovedMs = value; }
        public GDict QuickPick(long t, long size) => Hub.QuickPick(t, size);
        public bool ClockSkewed => Hub.Skew != 0;

        public string RoomCode => cloud.RoomCode;
        public string RoomPin => cloud.RoomPin;
        public bool RoomPublic => cloud.RoomPublic;
        public string RoomTid { get => cloud.RoomTid; set => cloud.RoomTid = value; }
        public GDict RoomRules => cloud.RoomRules;
        public GDict JoinedRules => cloud.JoinedRules;
        public string JoinState => cloud.JoinState;
        public string JoiningCode() => cloud.JoiningCode();
        public GDict JoinCard() => cloud.JoinCard();
        public bool RoomWaitingHost() => cloud.RoomWaitingHost();
        public bool RoomHeld() => cloud.RoomHeld();
        public bool RoomWasPaid() => cloud.RoomWasPaid();
        public void RoomWasPaidSaid() => cloud.RoomWasPaidSaid();
        public bool JoinQuiet() => cloud.JoinQuiet();
        public string RoomNotice { get => cloud.RoomNotice; set => cloud.RoomNotice = value; }
        public bool ClosedForMatch() => cloud.HeldRoomNotice().Length != 0;

        public bool InGroup() => cloud.InGroup();
        public bool InRoom() => cloud.InRoom();
        public bool IsGroupLeader() => cloud.IsGroupLeader();
        /// <summary>group.get("size", 1), read with no boxed default: the lobby's room tab asks it every frame (RoomTab.Follow).</summary>
        public long GroupSize()
        {
            object v = cloud.Group.Get("size");
            return v != null ? GV.Int(v) : 1;
        }
        public string GroupLeader() => GV.Str(cloud.Group.Get("leader", ""));
        public string GroupRoom() => GV.Str(cloud.Group.Get("room", ""));

        /// <summary>cloud.gd group_members (the host first, then in join order), not the group's own list: only it says who the
        /// host is ("leader") and which row is this phone's ("me"), and gives the own row its picture, banner and level.</summary>
        public List<GDict> Members()
        {
            var list = new List<GDict>();
            foreach (object o in cloud.GroupMembers())
                if (o is GDict d)
                    list.Add(d);
            return list;
        }

        public long MemberCount()
        {
            long n = 0;
            if (cloud.Group.Get("members") is List<object> m)
                foreach (object o in m)
                    if (o is GDict)
                        n++;
            return n;
        }

        /// <summary>room_page.gd status's STARTING...: a session, a challenge out or the group "in_match" (Cloud.RoomStarting).</summary>
        public bool Starting() => cloud.RoomStarting();
        public bool GuestThere() => !cloud.RoomGuest.IsEmpty();
        public string Plan()
        {
            var list = new List<object>();
            foreach (GDict m in Members())
                list.Add(m);
            return NetGroup.Plan(list, GroupSize());
        }

        public long RoomListed() => ops?.RoomListed() ?? -1;
        public bool RoomLocked() => ops?.RoomLocked() ?? false;

        public string ReserveRoomCode() => ops?.ReserveRoomCode?.Invoke() ?? "";
        public void OpenRoom(string pin, GDict rules, string code, long size, bool isPublic) => ops?.OpenRoom?.Invoke(pin, rules, code, size, isPublic);
        public void JoinRoom(string code, string pin, GDict card) => ops?.JoinRoom?.Invoke(code, pin, card);
        public void LeaveJoin() => ops?.LeaveJoin?.Invoke();
        public void CloseRoom() => ops?.CloseRoom?.Invoke();
        public bool RoomTake(long team, long slot) => ops?.RoomTake?.Invoke(team, slot) ?? false;
        public void KickFromGroup(string id) => ops?.KickFromGroup?.Invoke(id);

        /// <summary>THE HOOK: the host's START (a paid room: RoomsHooks.StartMatch has the result settled by the match server).</summary>
        public string RoomStart() => ops?.RoomStart?.Invoke() ?? "THE ROOMS ARE NOT READY IN THIS BUILD";

        /// <summary>What the host's START refuses before anything is done: asked before a PAID room's fees move.</summary>
        public string RoomStartWhy() => ops?.RoomStartWhy?.Invoke() ?? "THE ROOMS ARE NOT READY IN THIS BUILD";

        public event Action RoomChanged
        {
            add => cloud.RoomChanged += value;
            remove => cloud.RoomChanged -= value;
        }

        public event Action RoomsChanged
        {
            add => cloud.RoomsChanged += value;
            remove => cloud.RoomsChanged -= value;
        }
    }
}
