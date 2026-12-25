// Social lane: the FRIENDS window (scripts/lobby_friends.gd on main, its friends part): the page FRIENDS with the
// side tabs FRIENDS (your ID and its 2ND PART with COPY, the search by ID or name, the requests link, the friends
// with CHAT), REQUESTS (ACCEPT / DECLINE) and PLAYERS (players online now with DUEL 1 VS 1 and ADD FRIEND, then ALL
// PLAYERS: every player card, last seen), BLOCKED at the foot (PROFILE's BLOCKED). [Unity only: a search for a whole ID
// asks for that one player's card, so it finds a friend this phone does not see.] A tap on a player's name opens their
// card (SocialProfile.OpenPlayer). The online service's signals while the lobby is up: a friend request's popup (or a
// notice over another popup; none with FRIEND REQUESTS off), a duel challenge's popup (DECLINE, ACCEPT, BLOCK), a
// challenge that was declined, cancelled or could not get going, a friend's chat message as a notice (none with
// FRIENDS CHAT off) and the unread badge on the lobby's FRIENDS button. The CUSTOM ROOM pages and PLAY WITHOUT
// INTERNET are other lanes' (SocialEnv.OpenOther); the session that starts a match is the online lane's.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The FRIENDS window and the lobby's online signals (LobbyFriends' friends part).</summary>
    public sealed class SocialFriends
    {
        readonly SocialLobby s;
        string netKind = "online";
        UiBox netList;
        UiScroll netScroll;
        Label netStatus;
        string netSig = "";
        string netNote = "";
        double netRefreshT;
        string friendQuery = "";
        bool askedNothing;              // the search was pressed with nothing in its field
        bool dirOn;
        string placeKind = "";
        float placeScroll;
        float scrollBack = -1f;
        int scrollWait;
        long badgeN = -1;
        double badgeT;
        bool modalClosedDue;
        readonly HashSet<string> seenRequests = new HashSet<string>(StringComparer.Ordinal);
        readonly StringBuilder sig = new StringBuilder();

        public SocialFriends(SocialLobby owner)
        {
            s = owner;
        }

        /// <summary>The tab open now ("friends", "requests", "online").</summary>
        public string Kind => netKind;

        /// <summary>The FRIENDS tab's search as it is used (an ID or a name; "" none).</summary>
        public string Query => friendQuery;

        /// <summary>The window's list while it is open (null: closed).</summary>
        public UiBox List => Alive(netList) ? netList : null;

        /// <summary>The window's status line.</summary>
        public Label StatusLine => netStatus;

        ISocialLink Link => s.Link;
        GameState Game => s.Game;
        ISocialDialogs Dialogs => s.Dialogs;

        bool Alive(VisualElement e)
        {
            var m = Dialogs.Modal;
            return e != null && m != null && (m == e || m.Contains(e));
        }

        // ---------------------------------------------------------------- the window

        /// <summary>
        /// open(kind, back): the ONLINE window on a tab ("friends", "requests", "online"); "rooms", "room" and
        /// "local" are other lanes' pages (SocialEnv.OpenOther). back: it opens again under a player's card that
        /// closed: the list scrolls back to where that card was opened from.
        /// </summary>
        public void Open(string kind = "online", bool back = false)
        {
            if (SocialTexts.OWN_PAGES.ContainsKey(kind ?? ""))
            {
                s.Env.OpenOther?.Invoke(kind);
                return;
            }
            if (kind != "friends" && kind != "requests")
                kind = "online";
            netKind = kind;
            askedNothing = false;
            scrollBack = back && placeKind == kind ? placeScroll : -1f;
            scrollWait = 2;
            Link.StartLobby();
            Link.StartDirectory("window");         // every registered player, online or not
            dirOn = true;
            SocialPage page = Dialogs.OpenPage("FRIENDS", true);
            foreach (string[] t in SocialTexts.PAGE_TABS)
            {
                string tk = t[0];
                string cap = tk == "requests" ? SocialTexts.RequestsCaption(Link.FriendRequests.Count) : t[1];
                var b = UiKit.SideTab(cap, tk == kind, 19, new Vector2(0f, 64f));
                b.name = "Tab_" + tk;
                b.Pressed += () =>
                {
                    if (tk != netKind)
                        Open(tk);
                };
                page.tabs.AddChild(b);
            }
            // BLOCKED (bottom left, as the reference's list of blocked players): PROFILE's BLOCKED tab.
            var blk = UiKit.Button("BLOCKED", 17, "light", new Vector2(0f, 56f));
            blk.name = "FriendsBlocked";
            blk.Icon = UiKit.IconTexture("v_guest");
            blk.AddThemeConstantOverride("icon_max_width", 24);
            blk.Pressed += () => s.Profile.Open("blocked");
            page.foot.AddChild(blk);
            UiBox v = page.body;
            if (kind == "friends")
            {
                BuildFriendsTab(v);
                AskWholeId();
            }
            else
            {
                var head = UiKit.Section(SocialTexts.PAGE_HEADS[kind], 21);
                head.AddChild(UiKit.HelpButton(SocialTexts.PAGE_HELP[kind]));
                UiLayout.SetMouseFilter(head, UiLayout.MOUSE_FILTER_PASS);
                v.AddChild(head);
            }
            netStatus = UiKit.Label("", 20, UiKit.ACCENT, "bold");
            netStatus.name = "NetStatus";
            netStatus.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(netStatus);
            netScroll = SocialKit.Scroll("NetScroll");
            v.AddChild(netScroll);
            netList = SocialKit.VBox(6);
            netList.name = "NetList";
            UiLayout.SetSizeFlagsHorizontal(netList, UiLayout.SIZE_EXPAND_FILL);
            netScroll.Add(netList);
            netSig = "-";
            netNote = "";
            Refresh();
        }

        /// <summary>_build_friends_tab: MY FRIENDS and its "?", this phone's ID with its 2ND PART and COPY, the search
        /// box (an ID or a name) with its magnifier button.</summary>
        void BuildFriendsTab(UiBox v)
        {
            var me = SocialKit.HBox(10);
            var fh = UiKit.Section(SocialTexts.PAGE_HEADS["friends"], 21);
            fh.AddChild(UiKit.HelpButton(SocialTexts.PAGE_HELP["friends"]));
            UiLayout.SetMouseFilter(fh, UiLayout.MOUSE_FILTER_PASS);
            me.AddChild(fh);
            var ids = SocialKit.VBox(-2);
            ids.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetSizeFlagsVertical(ids, UiLayout.SIZE_FILL);
            var myId = UiKit.Label(SocialTexts.MyIdText(Link.MyId), 20, UiKit.TEXT, "heavy");
            myId.name = "MyId";
            ids.AddChild(myId);
            var part2 = UiKit.Label(SocialTexts.Part2Text(Link.MyId), 14, UiKit.TEXT_DIM, "bold");
            part2.name = "MyIdPart2";
            ids.AddChild(part2);
            me.AddChild(UiKit.Spacer(0f));
            me.AddChild(ids);
            var copy = UiKit.Button("COPY", 16, "light", new Vector2(96f, 56f));
            copy.name = "CopyId";
            copy.Pressed += () =>
            {
                // (the whole ID: the search box takes it, and only the whole ID names exactly one player)
                s.Env.ClipboardSet?.Invoke(GStr.ToUpper(Link.MyId));
                netNote = SocialTexts.ID_COPIED;
                netSig = "-";
            };
            me.AddChild(copy);
            me.AddChild(SocialKit.Gap());
            var le = SocialKit.TextField("FRIEND'S ID OR NAME", 32);
            le.name = "FriendSearch";
            le.Text = friendQuery;
            UiLayout.SetSizeFlagsHorizontal(le, UiLayout.SIZE_FILL);
            UiLayout.SetCustomMinimumSize(le, new Vector2(250f, 56f));
            me.AddChild(le);
            var go = SocialKit.SearchButton(56f);
            go.name = "FriendSearchGo";
            go.tooltip = "SEARCH";
            Action search = () =>
            {
                friendQuery = SocialTexts.FriendQuery(le.Text, Game);
                askedNothing = friendQuery == "";
                AskWholeId();
                netSig = "-";
                Refresh();
            };
            go.Pressed += search;
            le.TextSubmitted += _ => search();
            me.AddChild(go);
            v.AddChild(me);
        }

        /// <summary>[Unity only] A search for a whole ID asks for that one player's card: this phone sees only who is online and
        /// keeps the newest Cloud.MAX_DIRECTORY cards of the others.</summary>
        void AskWholeId()
        {
            string id = SocialTexts.WholeId(friendQuery);
            Link.AskCard(id != "" && !Game.IsBlocked(id) ? id : "");
        }

        /// <summary>The window is gone: the player cards are let go.</summary>
        void LetCardsGo()
        {
            if (!dirOn)
                return;
            dirOn = false;
            Link.StopDirectory("window");
            Link.AskCard("");
        }

        /// <summary>_refresh_friends: the open list follows the service (players, requests, invites, cards); rebuilt only
        /// when what it shows changed.</summary>
        public void Refresh()
        {
            if (!Alive(netList))
                return;
            if (Dialogs.Modal.Q<UiButton>("Tab_requests") is UiButton reqTab)
                reqTab.text = SocialTexts.RequestsCaption(Link.FriendRequests.Count);
            string waiting = Link.WaitingFor();
            GDict peers = Link.Peers;
            GDict blocked = Game.BlockedIds();
            List<string> listed = SocialTexts.ListedPeers(Link, Game);      // blocked players are left out
            netStatus.text = SocialTexts.NetStatus(Link.Status, Link.OfflineLine(), waiting, netNote, netKind, listed.Count, Link.ChallengeAccepted());
            // ONLINE: the players-online heading is the list's first row, so it scrolls away with its section
            bool heading = netKind == "online" && (netStatus.text == SocialTexts.PLAYERS_ONLINE || netStatus.text == SocialTexts.LOOKING);
            UiLayout.SetVisible(netStatus, !heading && netStatus.text != "");
            if (netKind == "friends" && Link.MyId != "")
            {
                if (Dialogs.Modal.Q<Label>("MyId") is Label my)
                    my.text = SocialTexts.MyIdText(Link.MyId);        // the key may be made after the tab opened
                if (Dialogs.Modal.Q<Label>("MyIdPart2") is Label my2)
                    my2.text = SocialTexts.Part2Text(Link.MyId);
            }
            sig.Clear();
            sig.Append(waiting).Append('|').Append(netKind).Append('|').Append(friendQuery).Append('|').Append(Link.Status).Append('|').Append(Link.RelayRefused);
            foreach (string id in peers.Keys())
            {
                sig.Append('|').Append(id).Append(':').Append(PeerName(id));
                if (Link.PeerInMatch(id))
                    sig.Append(":m");
            }
            sig.Append("|f").Append(FriendsMap().Count).Append("|r");
            foreach (string id in Link.FriendRequests.Keys())
                sig.Append(id).Append(',');
            sig.Append("|o").Append(Game.Profile.Get("friend_out") is GDict fo ? fo.Count : 0).Append("|d").Append(Link.Directory.Count).Append("|b");
            foreach (string id in blocked.Keys())
                sig.Append(id).Append(',');
            foreach (string id in peers.Keys())
            {
                if (Link.FriendAsked(id))
                    sig.Append(",a");
            }
            sig.Append("|u").Append(Link.UnreadKey());
            sig.Append("|h").Append(heading ? netStatus.text : "");
            string now = sig.ToString();
            if (now == netSig)
                return;
            netSig = now;
            netList.Clear();
            if (netKind == "friends")
                FillFriends(waiting);
            else if (netKind == "requests")
                FillRequests();
            else
            {
                if (heading)
                {
                    var onlineHead = UiKit.Label(netStatus.text, 20, UiKit.ACCENT, "bold");
                    onlineHead.name = "OnlineHead";
                    netList.AddChild(onlineHead);
                }
                foreach (string id in listed)
                    netList.AddChild(PlayerRow(id, PeerName(id), waiting, SocialTexts.ONLINE_TAG));
                List<string> offline = SocialTexts.OfflinePlayers(Link, Game, "");
                if (offline.Count > 0)
                {
                    var head = UiKit.Label(GStr.Format("ALL PLAYERS  ·  %d", offline.Count), 19, UiKit.TEXT_DIM, "bold");
                    head.name = "AllPlayersHead";
                    netList.AddChild(head);
                }
                foreach (string id in offline)
                    netList.AddChild(PlayerRow(id, CardName(id), waiting, SocialTexts.TAG_SEP + SocialTexts.Ago(CardTs(id), s.Env.Now())));
            }
            UiKit.DragScroll(netScroll, netList);          // a finger drag on a row scrolls the list
        }

        GDict FriendsMap() => Game.Profile.Get("friends") as GDict ?? new GDict();

        string PeerName(string id) => Link.Peers.Get(id) is GDict p ? GV.Str(p.Get("name", "")) : "";

        string CardName(string id) => Link.Directory.Get(id) is GDict c ? GV.Str(c.Get("name", "")) : "";

        long CardTs(string id) => Link.Directory.Get(id) is GDict c ? SocialTexts.Num(c.Get("ts", 0L), 0) : 0;

        /// <summary>
        /// _player_row: one player in a list: the name and code (a tap opens the player card), the status column,
        /// ADD FRIEND (not a friend yet) and DUEL 1 VS 1 (online now) in fixed columns. Only the row of the player the
        /// challenge waits for reads CANCEL; a player in a match reads IN A MATCH, their DUEL 1 VS 1 greyed.
        /// </summary>
        UiBox PlayerRow(string id, string who, string waiting, string onlineTag, bool friendsTab = false)
        {
            UiBox row = SocialKit.PlainRow(id, Link, Game);
            bool playing = Link.PeerInMatch(id);
            string code = SocialTexts.FriendCode(id);
            row.AddChild(WhoButton(id, GStr.Format("%s  #%s", who, code)));
            row.AddChild(SocialKit.StatusLabel(SocialTexts.PresenceTag(onlineTag, playing)));
            VisualElement add = null;
            if (!Game.IsFriend(id) && (Link.Peers.Has(id) || Link.Directory.Has(id)))
            {
                bool asked = Link.FriendAsked(id);
                var ab = UiKit.Button(asked ? "ASKED" : "ADD FRIEND", 16, asked ? "dark" : "light", new Vector2(SocialTexts.ADD_W, 56f));
                ab.name = "Add_" + code;
                ab.Disabled = asked;
                ab.Pressed += () => AddFriend(id);
                add = ab;
            }
            VisualElement duel = null;
            if (Link.Peers.Has(id))
            {
                // (while a challenge waits, the room it set up names its player: Cloud.opponent)
                bool theirs = waiting != "" && GV.Str(Link.Opponent.Get("id", "")) == id;
                var b = UiKit.Button(theirs ? "CANCEL" : "DUEL 1 VS 1", 17, theirs ? "light" : "primary", new Vector2(SocialTexts.DUEL_W, 56f));
                b.name = theirs ? "Cancel_" + code : "Duel_" + code;
                b.Disabled = playing && !theirs;
                b.Pressed += () =>
                {
                    if (Link.WaitingFor() != "" && GV.Str(Link.Opponent.Get("id", "")) != id)
                        Link.CancelInvite();           // one challenge at a time: this one replaces the one waiting
                    Challenge(id);
                };
                duel = b;
            }
            if (friendsTab)
            {
                row.AddChild(SocialKit.Column(duel, SocialTexts.DUEL_W));
                if (!Game.IsFriend(id))
                    row.AddChild(SocialKit.Column(add, SocialTexts.CHAT_W));
            }
            else
            {
                row.AddChild(SocialKit.Column(add, SocialTexts.ADD_W));
                row.AddChild(SocialKit.Column(duel, SocialTexts.DUEL_W));
            }
            return row;
        }

        /// <summary>_search_row: a player the search on MY FRIENDS found: the friends' columns (a friend's CHAT).</summary>
        UiBox SearchRow(string id, string who, string waiting, string tag)
        {
            UiBox row = PlayerRow(id, who, waiting, tag, true);
            if (Game.IsFriend(id))
                row.AddChild(SocialKit.ChatButton(Link, s.Env, id, who, "friends", SocialTexts.CHAT_W));
            return row;
        }

        /// <summary>_who_button: a row's name on the player's banner; a tap opens their card, which comes back to this tab.</summary>
        UiButton WhoButton(string id, string text)
        {
            var b = SocialKit.PlayerButton(id, text);
            SocialKit.BannerCell(b, Link.Directory.Get(id) as GDict);
            b.Pressed += () =>
            {
                placeKind = netKind;
                placeScroll = Alive(netScroll) ? netScroll.ScrollVertical : 0f;
                s.Profile.OpenPlayer(id, netKind);
            };
            return b;
        }

        /// <summary>challenge: DUEL 1 VS 1 (a list row or a player card): challenges the player, or cancels the challenge
        /// that is waiting; a version the server no longer takes challenges nobody (UPDATE NEEDED).</summary>
        public void Challenge(string id)
        {
            netNote = "";
            if (Link.WaitingFor() != "")
                Link.CancelInvite();
            else if (s.Env.NeedsUpdate())
            {
                s.Env.ShowUpdatePanel?.Invoke();
                return;
            }
            else if (!Link.Invite(id))
                netNote = SocialTexts.NOT_SENT;
            netSig = "-";
            Refresh();
        }

        /// <summary>note: a line in the window's status (after a BLOCK on a card: who was blocked).</summary>
        public void Note(string text)
        {
            netNote = text ?? "";
            netSig = "-";
            Refresh();
        }

        /// <summary>
        /// add_friend: ADD FRIEND (a list row or a player card) sends the request, online or not. A player the search
        /// found by the start of an ID only is asked about first (IS IT YOUR FRIEND? with the 2ND PART of their ID);
        /// either answer opens `back` (this window again when none). False when it asked.
        /// </summary>
        public bool AddFriend(string id, Action back = null)
        {
            if (SocialTexts.IdNeedsCheck(friendQuery, id))
            {
                string kind = netKind;
                Action reopen = back ?? (() => Open(kind, true));
                Dialogs.Confirm("IS IT YOUR FRIEND?", SocialTexts.IdCheckText(SocialTexts.ListedName(id, Link), id), "ADD FRIEND", () =>
                {
                    bool sent = Link.RequestFriend(id);
                    reopen();
                    if (!sent)
                        Note(SocialTexts.NOT_SENT);
                }, reopen);
                return false;
            }
            if (!Link.RequestFriend(id))
                netNote = SocialTexts.NOT_SENT;
            netSig = "-";
            Refresh();
            return true;
        }

        /// <summary>_fill_requests: the requests to answer (ACCEPT / DECLINE go through the relay: greyed offline).</summary>
        void FillRequests()
        {
            GDict requests = Link.FriendRequests;
            if (requests.IsEmpty())
                netList.AddChild(SocialKit.EmptyState("NO FRIEND REQUESTS RIGHT NOW"));
            foreach (string id in requests.Keys())
            {
                UiBox row = SocialKit.PlainRow(id, Link, Game);
                string who = requests.Get(id) is GDict r ? GV.Str(r.Get("name", "")) : "";
                var t = UiKit.Ellipsis(UiKit.Label(GStr.Format("%s  #%s", who, SocialTexts.FriendCode(id)), 22, UiKit.TEXT, "heavy"));
                t.style.unityTextAlign = TextAnchor.MiddleLeft;
                UiLayout.SetSizeFlagsHorizontal(t, UiLayout.SIZE_EXPAND_FILL);
                UiLayout.SetSizeFlagsVertical(t, UiLayout.SIZE_FILL);
                row.AddChild(t);
                var ask = UiKit.Label("WANTS TO BE FRIENDS", 16, UiKit.STATUS_ON, "bold");
                ask.style.unityTextAlign = TextAnchor.MiddleLeft;
                UiLayout.SetSizeFlagsVertical(ask, UiLayout.SIZE_FILL);
                row.AddChild(ask);
                foreach (var (word, yes, style) in new[] { ("DECLINE", false, "light"), ("ACCEPT", true, "primary") })
                {
                    var b = UiKit.Button(word, 17, style, new Vector2(140f, 56f));
                    b.name = yes ? "FriendAccept" : "FriendDecline";
                    b.Disabled = Link.Status != "online";     // an answer goes through the relay (offline it would come back)
                    b.Pressed += () =>
                    {
                        Link.AnswerFriend(id, yes);
                        netSig = "-";
                        Refresh();
                    };
                    row.AddChild(b);
                }
                netList.AddChild(row);
            }
        }

        /// <summary>_fill_friends: the requests link, the search's matches (online, then by card), the friends (never a
        /// blocked one) with CHAT.</summary>
        void FillFriends(string waiting)
        {
            GDict requests = Link.FriendRequests;
            if (!requests.IsEmpty())
            {
                var link = SocialKit.LinkButton(SocialTexts.RequestsWaiting(requests.Count), 19);
                link.name = "RequestsLink";
                UiLayout.SetSizeFlagsHorizontal(link, UiLayout.SIZE_SHRINK_BEGIN);
                link.Pressed += () => Open("requests");
                netList.AddChild(link);
            }
            if (friendQuery != "")
            {
                int found = 0;
                int byId = 0;                    // (players the search names by their ID's start)
                foreach (string id in Link.Peers.Keys())
                {
                    string who = PeerName(id);
                    if (!Game.IsBlocked(id) && (SocialTexts.IdMatches(id, friendQuery) || who.Contains(friendQuery)))
                    {
                        netList.AddChild(SearchRow(id, who, waiting, SocialTexts.ONLINE_TAG));
                        found++;
                        byId += SocialTexts.IdMatches(id, friendQuery) ? 1 : 0;
                    }
                }
                foreach (string id in SocialTexts.OfflinePlayers(Link, Game, friendQuery))
                {
                    netList.AddChild(SearchRow(id, CardName(id), waiting, SocialTexts.TAG_SEP + SocialTexts.Ago(CardTs(id), s.Env.Now())));
                    found++;
                    byId += SocialTexts.IdMatches(id, friendQuery) ? 1 : 0;
                }
                if (found == 0)
                {
                    var nobody = SocialKit.Wrapped(SocialTexts.NobodyText(friendQuery, Link, Game), 18, UiKit.TEXT_DIM, "semi");
                    nobody.name = "SearchNobody";
                    UiLayout.SetSizeFlagsHorizontal(nobody, UiLayout.SIZE_EXPAND_FILL);
                    netList.AddChild(nobody);
                }
                string hint = found == 0 ? SocialTexts.NobodyHint(friendQuery) : SocialTexts.IdSearchHint(friendQuery, byId);
                if (hint != "")
                {
                    var hl = SocialKit.Wrapped(hint, 16, UiKit.TEXT_DIM, "semi");
                    hl.name = "IdSearchHint";
                    UiLayout.SetSizeFlagsHorizontal(hl, UiLayout.SIZE_EXPAND_FILL);
                    netList.AddChild(hl);
                }
            }
            else if (askedNothing)
            {
                var type = SocialKit.Wrapped(SocialTexts.TYPE_FIRST, 18, UiKit.TEXT, "semi");
                type.name = "SearchEmpty";
                UiLayout.SetSizeFlagsHorizontal(type, UiLayout.SIZE_EXPAND_FILL);
                netList.AddChild(type);
            }
            GDict friends = FriendsMap();
            if (friends.IsEmpty())
            {
                var empty = SocialKit.EmptyState("YOU HAVE NO FRIENDS YET", "FIND PLAYERS");
                ((UiButton)UiLayout.GetMeta(empty, "link")).Pressed += () => Open("online");
                netList.AddChild(empty);
            }
            foreach (string id in friends.Keys())
            {
                if (Game.IsBlocked(id))
                    continue;
                bool on = Link.Peers.Has(id);
                string fname = friends.Get(id) is GDict f ? GV.Str(f.Get("name", "")) : "";
                string who = fname != "" ? fname : "PLAYER";
                string seen = Link.Directory.Has(id) ? SocialTexts.TAG_SEP + SocialTexts.Ago(CardTs(id), s.Env.Now()) : SocialTexts.OFFLINE_TAG;
                UiBox row = PlayerRow(id, on ? PeerName(id) : who, waiting, on ? SocialTexts.ONLINE_TAG : seen, true);
                row.AddChild(SocialKit.ChatButton(Link, s.Env, id, who, "friends", SocialTexts.CHAT_W));
                // (no REMOVE here: the player card has REMOVE FRIEND, asked first)
                netList.AddChild(row);
            }
        }

        // ---------------------------------------------------------------- the lobby's online signals

        /// <summary>on_lobby_ready's part: listen to the online service.</summary>
        public void Connect()
        {
            Link.FriendsChanged += OnFriendsChanged;
            Link.DirectoryChanged += OnDirectoryChanged;
            Link.Invited += OnInvited;
            Link.InviteCancelled += OnInviteCancelled;
            Link.InviteFailed += OnInviteFailed;
            Link.InviteAnswered += OnAnswered;
            Link.FriendChatChanged += OnFriendMessage;
            Dialogs.ModalClosed += OnModalClosed;
        }

        /// <summary>on_lobby_exit's part: the service outlives the lobby; the player cards are not wanted any more and a
        /// challenge waiting is called off.</summary>
        public void Disconnect()
        {
            Link.FriendsChanged -= OnFriendsChanged;
            Link.DirectoryChanged -= OnDirectoryChanged;
            Link.Invited -= OnInvited;
            Link.InviteCancelled -= OnInviteCancelled;
            Link.InviteFailed -= OnInviteFailed;
            Link.InviteAnswered -= OnAnswered;
            Link.FriendChatChanged -= OnFriendMessage;
            Dialogs.ModalClosed -= OnModalClosed;
            LetCardsGo();
            Link.CancelInvite();
        }

        /// <summary>process: the open list follows the service every 0.4 s, the unread badge every 0.5 s; the player cards
        /// are let go when no window is open; a closed popup lets a challenge that waited behind it show.</summary>
        public void Process(double delta)
        {
            if (modalClosedDue)
            {
                modalClosedDue = false;
                AfterModalClosed();
            }
            badgeT -= delta;
            if (badgeT <= 0.0)
            {
                badgeT = 0.5;
                UpdateBadge();
            }
            if (scrollBack >= 0f && Alive(netScroll))
            {
                scrollWait--;
                if (scrollWait <= 0)               // two frames: the new list and the window are laid out
                {
                    netScroll.ScrollVertical = scrollBack;
                    scrollBack = -1f;
                }
            }
            if (Dialogs.Modal == null)
                LetCardsGo();
            if (Alive(netList))
            {
                netRefreshT -= delta;
                if (netRefreshT <= 0.0)
                {
                    netRefreshT = 0.4;
                    Refresh();
                }
            }
        }

        /// <summary>_on_net_invited: a challenge came in: the popup at once. Not as Godot (Tools/ported_from/pages.txt): an open
        /// window is not taken away; a notice says who challenges, and the popup shows when that window closes.</summary>
        void OnInvited(string who)
        {
            if (!InviteTeam().IsEmpty() && !GameState.TEAMS_ONLINE)
            {
                Link.Answer(false);              // online teams are off in this build
                return;
            }
            s.Play("ui_select", 0.0);
            if (GV.Truthy(Game.Settings.Get("vibration", true)))
                s.Vibrate(250);
            if (Dialogs.Modal == null)
                ShowChallenge(who);
            else
                s.Toast(SocialTexts.ChallengeText(who, InviteTeam())[1], "TAP TO ANSWER", FromTheNotice, "v_friend_add");
        }

        /// <summary>The notice over an open window, tapped: the window makes room for the challenge (not a busy one: the challenge
        /// waits for it).</summary>
        void FromTheNotice()
        {
            if (Link.HasInvite() && !PopupBusy())
                ShowChallenge(GV.Str(Link.InviteFrom().Get("name", "PLAYER")));
        }

        /// <summary>_popup_busy: the open popup must not be replaced (a confirmation, a text field in use; a coins page: an order may be
        /// on it).</summary>
        public bool PopupBusy()
        {
            var m = Dialogs.Modal;
            if (m == null)
                return false;
            if (m.Q<UiButton>("ConfirmOk") != null || PopupFrames.IsCoins(m))
                return true;
            bool busy = false;
            m.Query<UiLineEdit>().ForEach(le =>
            {
                if (le.HasFocus || le.name == "NameEdit" || le.name == "SignatureEdit")
                    busy = true;
            });
            return busy;
        }

        void OnModalClosed() => modalClosedDue = true;        // (Godot: CONNECT_DEFERRED)

        /// <summary>_on_modal_closed: a challenge (or a GROUP INVITE: the group's screens, SocialEnv) that waited behind
        /// the popup shows now.</summary>
        void AfterModalClosed()
        {
            bool free = !s.Env.Loading() && Dialogs.Modal == null;
            if (Link.HasInvite() && free)
            {
                ShowChallenge(GV.Str(Link.InviteFrom().Get("name", "PLAYER")));
                return;
            }
            if (free)
                s.Env.GroupInviteWaiting?.Invoke();
        }

        /// <summary>invite_team: the team of the challenge waiting here ({"size", "coop"}: a TEAM INVITE), {} for a duel.</summary>
        GDict InviteTeam() => Link.InviteFrom().Get("team") as GDict ?? new GDict();

        /// <summary>_show_challenge: DUEL CHALLENGE (or TEAM INVITE): BLOCK (asked first), DECLINE (also X and back) and
        /// ACCEPT (CONNECTING...); a version the server no longer takes declines and shows UPDATE NEEDED.</summary>
        public void ShowChallenge(string who)
        {
            netList = null;
            string[] words = SocialTexts.ChallengeText(who, InviteTeam());
            UiBox v = Dialogs.OpenModal(words[0], 680f);
            bool accepted = false;
            Action decline = () =>
            {
                if (accepted)
                    Link.CallOffAccepted();      // (CONNECTING: the duel is still on its way)
                else
                    Link.Answer(false);
                Dialogs.CloseModal();
            };
            Dialogs.OnBack = decline;
            var t = SocialKit.Wrapped(words[1], 26, UiKit.TEXT, "heavy");
            t.name = "ChallengeText";
            v.AddChild(t);
            var row = SocialKit.HBox(12);
            row.Alignment = UiBox.AlignmentMode.End;
            var block = UiKit.Button("BLOCK", 18, "dark", new Vector2(140f, 56f));
            block.name = "ChallengeBlock";
            block.Pressed += () => AskBlockChallenger(who);
            var no = UiKit.Button("DECLINE", 20, "light", new Vector2(190f, 56f));
            no.name = "DeclineButton";
            no.Pressed += decline;
            var yes = UiKit.Button("ACCEPT", 22, "primary", new Vector2(190f, 56f));
            yes.name = "AcceptButton";
            yes.Pressed += () =>
            {
                if (s.Env.NeedsUpdate())
                {
                    Link.Answer(false);
                    s.Env.ShowUpdatePanel?.Invoke();
                    return;
                }
                accepted = true;
                yes.Disabled = true;
                block.Disabled = true;           // (the challenge is answered: DECLINE or X ends it now)
                UiKit.SetCaption(yes, "CONNECTING");
                Link.Answer(true);
            };
            row.AddChild(block);
            row.AddChild(no);
            row.AddChild(yes);
            v.AddChild(row);
        }

        /// <summary>_ask_block_challenger: BLOCK on a challenge, asked first: dropped unanswered and the player blocked;
        /// CANCEL goes back to the challenge while it still waits.</summary>
        void AskBlockChallenger(string who)
        {
            string id = GV.Str(Link.InviteFrom().Get("id", ""));
            if (id == "")
            {
                Dialogs.CloseModal();
                return;
            }
            Action back = () =>
            {
                if (Link.HasInvite())
                    ShowChallenge(who);
                else
                    Dialogs.CloseModal();
            };
            Dialogs.Confirm("BLOCK PLAYER", SocialTexts.BlockQuestion(who, Game, Link), "BLOCK", () =>
            {
                Link.DropPlayer(id);
                Game.Block(id, who);
            }, back, true);
        }

        void OnDirectoryChanged() => netSig = "-";

        /// <summary>_update_badge: the unread count on the lobby's FRIENDS button, redrawn when it changes. Not as Godot
        /// (Tools/ported_from/gap_social.txt): the friend requests that wait for an answer count too, while the player takes any.</summary>
        void UpdateBadge()
        {
            long n = Link.UnreadTotal() + (Link.RequestsAllowed() ? Link.FriendRequests.Count : 0);
            if (n == badgeN)
                return;
            var row = Dialogs.Root.Q<VisualElement>("FriendsButton");
            if (row != null)
            {
                badgeN = n;
                SocialKit.SetBadge(row, n);
            }
        }

        /// <summary>_on_friend_message: a friend's chat message came in: a notice with a soft sound ("NAME: first
        /// words", TAP TO OPEN), unless the chat panel is open, a match loads, FRIENDS CHAT is off or the friend is
        /// blocked. An invitation to a custom room is a card instead (not in Godot: SocialGroup.ShowRoomInvite), and nothing while
        /// QUIET FOR 5 MINUTES holds: its ticket waits in the chat.</summary>
        void OnFriendMessage(string from)
        {
            badgeT = 0.0;
            if (s.Env.Loading() || !Game.IsFriend(from) || Game.IsBlocked(from) || !GV.Truthy(Game.Settings.Get("friend_chat", true)))
                return;
            var m = Dialogs.Modal;
            var chat = m?.Q<VisualElement>("ChatWindow");
            if (chat != null)
            {
                if (GV.Str(UiLayout.GetMeta(chat, "id", "")) != from)
                    s.Play("ui_select", -12.0, 1.3);     // (its friends column counts it; no notice over the panel's X)
                return;
            }
            List<object> msgs = Link.Messages(from);
            if (msgs.Count == 0 || !(msgs[msgs.Count - 1] is List<object> last) || last.Count < 3 || GV.Truthy(last[1]))
                return;
            string who = FriendsMap().Get(from) is GDict f ? GV.Str(f.Get("name", "PLAYER")) : "PLAYER";
            string text = GV.Str(last[2]);
            if (s.Chat.Hushed(from))
                return;
            s.Play("ui_select", -12.0, 1.3);
            if (SocialChat.ReadInvite(text, out string code, out string pin) && s.Group.ShowRoomInvite(from, who, code, pin))
                return;
            s.Toast(GStr.Format("%s: %s", who, NetChat.FirstWords(SocialChat.InOneLine(text))), "TAP TO OPEN", () => s.Env.OpenChat?.Invoke(from, who, ""));
        }

        /// <summary>
        /// _on_friends_changed: a new friend request shows at once: a popup with ACCEPT / DECLINE when no window is
        /// open, a notice at the top over another popup (its tap opens REQUESTS); with the FRIENDS tab open it simply
        /// appears in its list. With FRIEND REQUESTS off nothing pops up.
        /// </summary>
        void OnFriendsChanged()
        {
            netSig = "-";
            if (!Link.RequestsAllowed())
                return;
            GDict requests = Link.FriendRequests;
            foreach (string id in requests.Keys())
            {
                if (!seenRequests.Add(id))
                    continue;
                s.Play("ui_select", 0.0);
                if (GV.Truthy(Game.Settings.Get("vibration", true)))
                    s.Vibrate(120);
                string who = requests.Get(id) is GDict r ? GV.Str(r.Get("name", "")) : "";
                if (Dialogs.Modal != null)
                {
                    bool listed = (netKind == "friends" || netKind == "requests") && Alive(netList);
                    if (!s.Env.Loading() && !listed)        // another popup: a notice, its tap opens REQUESTS
                        s.Toast(GStr.Format("FRIEND REQUEST: %s  #%s", who, SocialTexts.FriendCode(id)), "TAP TO SEE", () => Open("requests"), "v_friend_add");
                    return;
                }
                netList = null;
                UiBox v = Dialogs.OpenModal("FRIEND REQUEST", 640f);
                v.AddChild(SocialKit.Wrapped(GStr.Format("%s  #%s wants to be your friend", who, SocialTexts.FriendCode(id)), 26, UiKit.TEXT, "heavy"));
                var row = SocialKit.HBox(12);
                row.Alignment = UiBox.AlignmentMode.End;
                var no = UiKit.Button("DECLINE", 20, "light", new Vector2(190f, 56f));
                no.Pressed += () =>
                {
                    Link.AnswerFriend(id, false);
                    Dialogs.CloseModal();
                };
                var yes = UiKit.Button("ACCEPT", 22, "primary", new Vector2(190f, 56f));
                yes.name = "AcceptFriendButton";
                yes.Pressed += () =>
                {
                    Link.AnswerFriend(id, true);
                    Dialogs.CloseModal();
                };
                row.AddChild(no);
                row.AddChild(yes);
                v.AddChild(row);
                return;
            }
        }

        /// <summary>_on_net_invite_cancelled: the challenger called it off: its popup goes.</summary>
        void OnInviteCancelled()
        {
            if (Dialogs.Modal != null && Dialogs.Modal.Q<UiButton>("AcceptButton") != null)
                Dialogs.CloseModal();
        }

        /// <summary>_on_net_invite_failed: a challenge this phone accepted never got going: the popup that said
        /// CONNECTING gives way to why.</summary>
        void OnInviteFailed(string who)
        {
            OnInviteCancelled();
            netNote = GStr.Format("%s COULD NOT BE REACHED", who);
            netSig = "-";
            if (s.Env.Loading())
                return;
            if (Dialogs.Modal == null)
                Dialogs.Notice("DUEL CANCELLED", GStr.Format("%s could not be reached: the duel did not start.", who));
        }

        /// <summary>_on_net_answered: the lobby's group hears it (lobby.team.on_answered); a no is said on the window.</summary>
        void OnAnswered(bool accepted, string who)
        {
            s.Env.InviteAnswered?.Invoke(accepted, who);
            if (!accepted)
            {
                netNote = GStr.Format("%s DECLINED (OR DID NOT ANSWER)", who);
                netSig = "-";
            }
        }
    }
}
