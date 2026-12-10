// Social lane, STEP 2a: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Lobby.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/social.txt): "lobby and invites" (cloud.gd 1623-2019) without unix_ms and
// in_match_now (the relay lane's: Cloud.Identity.cs): hello_msg, _tick_presence, _announce_soon, presence_needed,
// _send_hello, _who_key, say_goodbye, _say_bye, bye_text, hello_text, peer_in_match, _on_lobby, _old_friend_hello,
// _on_bye, _tick_hellos, _take_hello, _peer_rank, _peer_room and _on_inbox; and the inbox's budgets they use (cloud.gd
// 5330-5398 but _arena_listens, the relay lane's: _inbox_take, _inbox_waited, _bucket; no other lane ported them, so
// the relay lane's sections call these).
// Their consts and fields (PRESENCE_S ... INVITE_TIMEOUT_MS, MAX_PEERS, HELLO_*, INBOX_*, BUCKETS_MAX, peers,
// _hi_known, _buckets ...) are Cloud.cs's. Held to the Godot tests by Tests/Net.Protocol/Social/CloudLobbyTests.cs.
// The C# differences:
// - A Cloud made without a GameState (the relay lane's own tests make one: they run the link, not the game) takes no
//   part in the lobby: it never announces (an announce needs the profile), so it says no bye either, and it reads no
//   announce and no inbox message (those read the profile). The game's Cloud always has one (RegisterNet).
// - What the announce says of this phone (its name and outfit) comes from GameState.ProfileToShare(), never Profile:
//   the data lane's carry-over rule 1 (Tools/ported_from/data.txt; a profile that did not verify never leaves the
//   phone: it sends Godot's, its name and the "default" outfit). _who_key, which only tells that the look changed,
//   reads Profile itself (WhoChanged): a profile that did not verify is read-only, so neither changes then.
// - CharacterModel.bundle_info(id).id is SaveTables.BundleInfoId (CATCH-UP hero: CharacterModel's port); Game.*
//   is the GameState; Time.get_ticks_msec() the IClock's TicksMs; randf_range(a, b) is randf() * (b - a) + a on
//   Cloud's randf (Cloud.cs: CATCH-UP foundation, Pcg32.Global).
// - The signals are C# events (Cloud.cs), raised with X?.Invoke(...); invited.get_connections().is_empty() is
//   Invited == null.
// - Where Godot would stop the function with a script error on state the code itself keeps (a peer or a join
//   without one of its keys), this reads it with Get and goes on with the empty value; what comes off the wire is
//   checked as Godot checks it before it is used.
// - RoomRules.parse (the custom room host's whole rules, "rr") is the foundation lane's Core.Rules RoomRules.Parse,
//   and rules_from (an older host's four rules) Cloud.Rooms.cs's RulesFrom (RoomRules.sanitize, since the round-4
//   catch-up). Nothing reaches them before Cloud.Rooms.cs's _room_host_says (STEP 3).
// - What _on_inbox hands to the sections of later steps (the challenge's proof and answer, team, group, GROUP CODE
//   and room invites and answers, the "gmatch" matchmaking the match server replaces: OWNER CHANGE) are the calls
//   not ported yet at the end of this file: each does nothing, or gives the empty value, until the step that ports
//   it deletes its line here. The challenge's proof and answer and the team invites came with STEP 2d
//   (Cloud.QuickMatch.cs, Cloud.Teams.cs).
// PER FRAME (Cloud.Process): TickHellos and TickPresence allocate nothing unless a signature is checked, an announce
// goes out or an owed reply is paid for (WhoChanged compares the look without making its text; BucketCanPay reads
// the reply budget without writing it while it cannot pay).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- lobby and invites (cloud.gd 1623-2019)

        /// The lobby announce ("hi"): the id, name, outfit and public key, and "im": true while this phone
        /// plays a match (in_match_now: the FRIENDS / ONLINE rows read IN A MATCH there). Only that flag:
        /// never the session's room or code. Without "im" a player reads as in the lobby. "nw": true while
        /// this phone lists nobody (just started, or back after its app was killed): a phone that still
        /// lists it answers too (_take_hello), not only one it is new to. It is SIGNED ("sig" over
        /// hello_text, with its time "ts" in unix ms, each one later than the last; "nw" is not signed: it
        /// asks for an answer and says nothing else): nobody announces under an id whose key they do not
        /// hold, and a recorded announce is of no use after HELLO_WINDOW_MS. Builds up to 1.11.0 read the
        /// fields they know and ignore the new ones. [C#: the name and outfit of GameState.ProfileToShare();
        /// needs the GameState.]
        public GDict HelloMsg()
        {
            GDict shared = game.ProfileToShare();
            var d = new GDict
            {
                { "t", "hi" }, { "id", MyId }, { "name", GV.Str(shared["name"]) }, { "bundle", GV.Str(shared["bundle"]) },
                { "pk", PkPem },
            };
            if (InMatchNow())
                d["im"] = true;
            if (Peers.IsEmpty())
                d["nw"] = true;
            if (Key != null)
            {
                HelloTs = Math.Max(UnixMs(), HelloTs + 1);
                d["ts"] = HelloTs;
                d["sig"] = Sign(HelloText(MyId, GV.Str(d["name"]), GV.Str(d["bundle"]), d.Has("im"), HelloTs));
            }
            return d;
        }

        /// (_tick_presence) The lobby announce's clock (see the top): one that is due (this phone came online or
        /// back, what it says changed, a player new to it just announced) goes out whoever is there; else one every
        /// PRESENCE_S while anyone else is in the lobby to hear it (presence_needed). now: the tick clock.
        internal void TickPresence(double delta, long now)
        {
            if (game == null)
                return;                              // [C#: no GameState, no lobby (the top)]
            if (ReplyOwed)
            {
                if (AnnounceDue && AnnounceT <= ANNOUNCE_REPLY_S)
                    ReplyOwed = false;               // (one on its way answers it)
                else if (BucketCanPay("hi-reply", REPLY_RATE, REPLY_BURST) && Bucket("hi-reply", REPLY_RATE, REPLY_BURST))
                {
                    ReplyOwed = false;
                    AnnounceSoon(ANNOUNCE_REPLY_S * (randf() * (1.0 - 0.5) + 0.5));     // randf_range(0.5, 1.0): so it sees this phone soon too
                }
            }
            if (InMatchNow() != AnnouncedIm)
                AnnounceSoon(0.0);                   // (a match began or ended: friends see it at once)
            else if (WhoChanged() && !AnnounceDue)
                AnnounceSoon(CARD_CHANGE_S);         // (a new name or outfit: a run of taps makes one announce)
            AnnounceT -= delta;
            if (AnnounceT > 0.0)
                return;
            AnnounceT = PRESENCE_S;
            if (AnnounceDue || PresenceNeeded(Peers.Count, now - LobbyHeardMs))
            {
                AnnounceDue = false;
                SendHello(now);
            }
        }

        /// (_announce_soon) An announce goes out `after` seconds from now at the latest, whoever is in the lobby.
        internal void AnnounceSoon(double after)
        {
            AnnounceDue = true;
            AnnounceT = Math.Min(AnnounceT, after);
        }

        /// Whether the regular announce is needed: anyone else listed here (listed) or heard in the lobby
        /// within PEER_TIMEOUT_MS (heardAgoMs: a player this phone does not list may still list it).
        public static bool PresenceNeeded(long listed, long heardAgoMs) => listed > 0 || heardAgoMs < PEER_TIMEOUT_MS;

        /// (_send_hello)
        internal void SendHello(long now)
        {
            if (game == null)
                return;                              // [C#: no GameState, no announce (the top)]
            GDict d = HelloMsg();
            AnnouncedIm = d.Has("im");
            AnnouncedWho = WhoKey();
            if (EchoTs == 0 && d.Has("ts"))
            {
                EchoTs = GV.Int(d["ts"]);            // (its echo times the relay's round trip: OnLobby)
                EchoMs = now;
            }
            PublishJson(ROOT + "/lobby", d);
        }

        /// (_who_key) What the announce says of this phone's look (a change is announced): "name|outfit".
        /// [C#: of Profile (the top); made only when an announce goes out: per frame, WhoChanged.]
        internal string WhoKey()
        {
            GDict p = game.Profile;
            return GV.Str(p.Get("name")) + "|" + GV.Str(p.Get("bundle"));
        }

        /// [C#] _who_key() != _announced_who, without making the text (TickPresence runs every frame).
        internal bool WhoChanged()
        {
            GDict p = game.Profile;
            string name = GV.Str(p.Get("name"));
            string bundle = GV.Str(p.Get("bundle"));
            string said = AnnouncedWho;
            return said.Length != name.Length + 1 + bundle.Length
                || string.CompareOrdinal(said, 0, name, 0, name.Length) != 0
                || said[name.Length] != '|'
                || string.CompareOrdinal(said, name.Length + 1, bundle, 0, bundle.Length) != 0;
        }

        /// The app quits (the lobby's QUIT, LobbyDialogs.quit_steps): the signed "bye" goes on the wire now,
        /// so the others take this phone off their lists at once, not PEER_TIMEOUT_MS later.
        public void SayGoodbye()
        {
            if (Connected && WantLobby)
                SayBye();
            if (Ws != null)
                Flush(true);
        }

        /// (_say_bye) This phone leaves the lobby (stop_lobby, the app to the background, QUIT, DELETE MY DATA): a
        /// SIGNED "bye" {"t": "bye", "id", "ts", "sig" over bye_text} takes it off the others' lists at once (they
        /// check it with the key its announce carried: nobody can say it for another player).
        internal void SayBye()
        {
            if (game == null)
                return;                              // [C#: no GameState, no announce: nothing to take back (the top)]
            if (Key == null || MyId == "")
                return;
            HelloTs = Math.Max(UnixMs(), HelloTs + 1);
            PublishJson(ROOT + "/lobby", new GDict
            {
                { "t", "bye" }, { "id", MyId }, { "ts", HelloTs }, { "sig", Sign(ByeText(MyId, HelloTs)) },
            });
        }

        /// (bye_text) "bye|%s|%d".
        public static string ByeText(string id, long ts) => "bye|" + id + "|" + ts.ToString(CultureInfo.InvariantCulture);

        /// (hello_text) What a lobby announce signs: who, the name and outfit as sent, the IN A MATCH flag and the
        /// time: "hi|%s|%s|%s|%d|%d".
        public static string HelloText(string id, string who, string bundle, bool im, long ts) =>
            "hi|" + id + "|" + who + "|" + bundle + "|" + (im ? "1" : "0") + "|" + ts.ToString(CultureInfo.InvariantCulture);

        /// Whether the player `id` in the lobby said it is in a match (its last "hi": "im").
        public bool PeerInMatch(string id) => Peers.Get(id) is GDict p && GV.Truthy(p.Get("im", false));

        /// (_on_lobby) A lobby announce off the relay (any player can publish one): the cheap tests here (the
        /// fields, the time window, the id is the key's hash, newer than the last one of a listed player), then
        /// it waits for its signature check (TickHellos). An announce without a signature (a build up to
        /// 1.11.0, or a made-up one) is not listed.
        internal void OnLobby(GDict d)
        {
            if (game == null)
                return;                              // [C#: no GameState, no lobby (the top)]
            string kind = GV.Str(d.Get("t", ""));
            if (kind == "bye")
            {
                OnBye(d);
                return;
            }
            if (kind != "hi" || !(d.Get("id") is string id))
                return;
            object ts = d.Get("ts");
            if (id == MyId)
            {
                if (EchoTs != 0 && GV.IsNum(ts) && GV.Int(ts) == EchoTs)
                {
                    RttSample(clock.TicksMs - EchoMs);     // (this phone's own announce, back from the relay)
                    EchoTs = 0;
                }
                return;
            }
            if (game.IsPlayerId(id))
                LobbyHeardMs = clock.TicksMs;        // (someone else is in the lobby: presence_needed)
            if (ts == null && d.Get("sig") == null)
            {
                OldFriendHello(d, id);               // (a build up to 1.11.0 signs no announce)
                return;
            }
            if (!GV.IsNum(ts))
                return;
            if (!(d.Get("pk") is string pk) || !(d.Get("sig") is string sig) || !(d.Get("name") is string name)
                || !(d.Get("bundle") is string bundle))
                return;
            if (GStr.Length(pk) > 1200 || GStr.Length(sig) > 700 || GStr.Length(name) > 64 || GStr.Length(bundle) > 64
                || name.Contains("|") || bundle.Contains("|"))
                return;
            if (!(Math.Abs(GV.Float(ts) - UnixMs()) <= HELLO_WINDOW_MS))
                return;                              // recorded long ago (or a clock more than ten minutes off)
            if (!game.IsPlayerId(id) || !KeyTextOk(pk) || id != GStr.Left(GStr.Sha256Text(pk), 32))
                return;
            bool listed = Peers.Has(id);
            if (listed && GV.Int(ts) <= PeerTs(id))
                return;                              // played again, or out of order
            List<object> q = listed || PeerRank(id) >= 2 ? HiKnown : HiNew;
            if (q.Count < HELLO_QUEUE_MAX)
                q.Add(d);
        }

        /// (_old_friend_hello) An announce without a signature: a build up to 1.11.0's. Listed only for a FRIEND
        /// whose own key it carries (its id is the hash of that very key text, in the engine's one spelling) and
        /// whose announces never came signed while this phone ran: a friend who has not updated yet still shows
        /// in the lobby and can be challenged and invited (what it is sent is sealed to its real key). The
        /// name shown is the one saved with the friend, never the announced one; a stranger's unsigned
        /// announce lists nobody. (Anyone can still make such a friend look online, or in a match, by
        /// sending one: no more than that, and not once the friend's announces come signed.)
        internal void OldFriendHello(GDict d, string id)
        {
            if (!game.IsFriend(id) || HelloSigners.Has(id) || !(d.Get("pk") is string pk) || !(d.Get("bundle") is string bundle))
                return;
            if (GStr.Length(pk) > 1200 || GStr.Length(bundle) > 64 || !game.IsPlayerId(id) || !KeyTextOk(pk)
                || id != GStr.Left(GStr.Sha256Text(pk), 32) || !Bucket("hi-old" + id, 1.0, 3.0))
                return;
            bool im = d.Get("im") is bool flag && flag;
            string saved = game.Profile.Get("friends") is GDict friends && friends.Get(id) is GDict f ? GV.Str(f.Get("name", "")) : "";
            string who = game.CleanName(saved);
            string b = SaveTables.BundleInfoId(bundle);
            bool known = Peers.Get(id) is GDict peer && GV.Str(peer.Get("name")) == who && GV.Truthy(peer.Get("im", false)) == im;
            Peers[id] = new GDict
            {
                { "name", who != "" ? who : "PLAYER" }, { "bundle", b }, { "pk", pk }, { "seen", clock.TicksMs }, { "im", im },
                { "ts", 0L },
            };
            if (!known)
                PeersChanged?.Invoke();
        }

        /// (_on_bye) Another phone's "bye" (SayBye): only for a listed player, newer than its last word and inside
        /// HELLO_WINDOW_MS; it waits for its signature check with the announces (TakeHello).
        internal void OnBye(GDict d)
        {
            string id = d.Get("id") is string s ? s : "";
            object ts = d.Get("ts");
            if (!Peers.Has(id) || !GV.IsNum(ts) || !(d.Get("sig") is string sig) || GStr.Length(sig) > 700)
                return;
            if (GV.Int(ts) <= PeerTs(id) || !(Math.Abs(GV.Float(ts) - UnixMs()) <= HELLO_WINDOW_MS))
                return;
            if (HiKnown.Count < HELLO_QUEUE_MAX)
                HiKnown.Add(d);
        }

        /// (_tick_hellos) The signature checks of waiting announces: HELLO_PER_FRAME a frame, one of them always for
        /// a player new to this phone (a flood under listed players' ids cannot keep newcomers out, nor the other
        /// way round).
        internal void TickHellos()
        {
            if (game == null)
                return;                              // [C#: no GameState, no lobby (the top)]
            long left = HELLO_PER_FRAME;
            if (HiNew.Count > 0)
            {
                left -= 1;
                TakeHello(PopFront(HiNew) as GDict);
            }
            while (left > 0 && !(HiKnown.Count == 0 && HiNew.Count == 0))
            {
                left -= 1;
                TakeHello((HiKnown.Count > 0 ? PopFront(HiKnown) : PopFront(HiNew)) as GDict);
            }
        }

        /// Array.pop_front() of a queue that is not empty.
        static object PopFront(List<object> q)
        {
            object first = q[0];
            q.RemoveAt(0);
            return first;
        }

        /// (_take_hello) An announce whose cheap tests passed: listed when its signature is its id's. A "bye": the
        /// player leaves the list when it is signed with the key its announce carried.
        internal void TakeHello(GDict d)
        {
            if (d == null || !(d.Get("id") is string id))
                return;                              // [C#: only OnLobby and OnBye queue, and only such]
            if (GV.Str(d.Get("t", "")) == "bye")
            {
                if (Peers.Get(id) is GDict leaving && GV.Int(d["ts"]) > PeerTs(id)
                    && VerifySigned(GV.Str(leaving.Get("pk", "")), ByeText(id, GV.Int(d["ts"])), GV.Str(d["sig"])))
                {
                    Peers.Erase(id);
                    PeersChanged?.Invoke();
                }
                return;
            }
            long ts = GV.Int(d["ts"]);
            bool im = d.Get("im") is bool flag && flag;
            bool newHere = !Peers.Has(id);
            if (!newHere && ts <= PeerTs(id))
                return;                              // (a later one was checked meanwhile)
            if (!VerifySigned(GV.Str(d["pk"]), HelloText(id, GV.Str(d["name"]), GV.Str(d["bundle"]), im, ts), GV.Str(d["sig"])))
                return;
            if (game.IsFriend(id))
                HelloSigners[id] = true;             // (from now on an unsigned announce of this friend is not its own: OldFriendHello)
            if (newHere && !PeerRoom(id))
                return;
            string who = game.CleanName(GV.Str(d["name"]));
            string b = SaveTables.BundleInfoId(GV.Str(d["bundle"]));
            bool known = !newHere && Peers.Get(id) is GDict peer && GV.Str(peer.Get("name")) == who && GV.Truthy(peer.Get("im", false)) == im;
            Peers[id] = new GDict
            {
                { "name", who != "" ? who : "PLAYER" }, { "bundle", b }, { "pk", GV.Str(d["pk"]) }, { "seen", clock.TicksMs },
                { "im", im }, { "ts", ts },
            };
            // A player new here, or a listed one whose announce says it lists nobody (back after its app was
            // killed: this phone's announce comes only PRESENCE_S later otherwise), is answered (TickPresence).
            if (WantLobby && (newHere || (d.Get("nw") is bool nw && nw && Bucket("nw" + id, 1.0 / NW_REPLY_S, 1.0))))
                ReplyOwed = true;
            if (!known)
                PeersChanged?.Invoke();
        }

        /// int(peers[id].get("ts", 0)): the time of a listed player's last word (0: an unsigned one, or none).
        long PeerTs(string id) => Peers.Get(id) is GDict p ? GV.Int(p.Get("ts", 0L)) : 0;

        /// (_peer_rank) How much the player `id` is to this phone: 2 a friend, a member of its group, a player it
        /// asked to be friends or a recent opponent; 1 one it holds a signed card of, or heard searching for the
        /// same QUICK MATCH; 0 nobody yet.
        internal long PeerRank(string id)
        {
            GDict profile = game.Profile;
            if (game.IsFriend(id) || GroupHas(id) || (profile.Get("friend_out") is GDict asked && asked.Has(id)))
                return 2;
            if (profile.Get("recent") is IList recent)
            {
                for (int i = 0; i < recent.Count; i++)
                {
                    if (recent[i] is GDict r && GV.Str(r.Get("id", "")) == id)
                        return 2;
                }
            }
            return Directory.Has(id) || QuickSeen.Has(id) ? 1 : 0;
        }

        /// (_peer_room) Whether the lobby list has room for the player `id`, new to it. Rank 2 (PeerRank) always.
        /// The rest share MAX_PEERS places: when those are taken, a player this phone knows (rank 1) takes the
        /// place of the unknown one heard longest ago, and an unknown one is not listed.
        internal bool PeerRoom(string id)
        {
            long rank = PeerRank(id);
            if (rank >= 2)
                return true;
            long n = 0;
            string outId = "";
            foreach (KeyValuePair<string, object> e in Peers)
            {
                long r = PeerRank(e.Key);
                if (r >= 2)
                    continue;
                n += 1;
                if (r < rank && (outId == "" || GV.Int(((GDict)e.Value)["seen"]) < GV.Int(((GDict)Peers[outId])["seen"])))
                    outId = e.Key;
            }
            if (n < MAX_PEERS)
                return true;
            if (outId == "")
                return false;
            Peers.Erase(outId);
            return true;
        }

        /// (_on_inbox) A message in this phone's inbox (ROOT/u/<my_id>): anyone can write there, under any id.
        internal void OnInbox(GDict d)
        {
            if (game == null)
                return;                              // [C#: no GameState, no lobby (the top)]
            // (a sender that is not an id is nobody: its answer would go to a topic made of its text, "u/#")
            string from = d.Get("from") is string s ? s : "";
            if (!IsIdText(from) || from == MyId)
                return;
            // Anyone can write to this inbox under any id: a flood of strangers' messages must not be what
            // loses the answer this phone waits for, a friend's message, or a message of another class.
            string kind = GV.Str(d.Get("t", ""));
            if (!InboxTake(kind, from))
                return;
            switch (kind)
            {
                case "inv":
                    OnChallenge(from, d);
                    break;
                case "tinv":
                    OnTeamInvite(from, d);
                    break;
                case "ginv":
                    OnGroupInvite(from, d);
                    break;
                case "gmatch":
                    if (!game.IsBlocked(from))
                        OnGmatch(from, d);
                    break;
                case "gacc":
                    OnGmatchAnswer(from, d, true);
                    break;
                case "gin":
                case "gno":
                case "gwait":
                    OnCodeAnswer(from, d);
                    break;
                case "can":
                    if (GV.Str(Incoming.Get("id", "")) == from && Tagged(d, Incoming, "can", from))
                    {
                        Incoming = new GDict();
                        InviteCancelled?.Invoke();
                    }
                    else if (AcceptMs > 0 && GV.Str(Opponent.Get("id", "")) == from
                             && Tagged(d, new GDict { { "mac", Mac }, { "room", Room } }, "can", from))
                    {
                        string who = GV.Str(Opponent.Get("name", "PLAYER"));     // called off just as it was accepted
                        LeaveRoom();
                        InviteFailed?.Invoke(who);
                    }
                    break;
                case "dec":
                    if (GV.Str(Outgoing.Get("id", "")) == from && Tagged(d, Outgoing, "dec", from))
                    {
                        string whoOut = GV.Str(Outgoing.Get("name", ""));
                        CancelInvite(false);
                        InviteUnanswered = false;
                        InviteAnswered?.Invoke(false, whoOut);
                    }
                    else if (!Grp.IsEmpty() && Grp.Get("invited") is GDict asked && asked.Has(from)
                             && Tagged(d, new GDict { { "mac", Grp.Get("mac") }, { "room", Grp.Get("gid") } }, "dec", from))
                    {
                        asked.Erase(from);           // a group invite declined (or busy there)
                        GroupChanged?.Invoke();
                    }
                    else
                        OnGmatchAnswer(from, d, false);     // a unit did not take the host's match
                    break;
                case "acc":
                    if (GV.Str(Outgoing.Get("id", "")) == from && !game.IsBlocked(from) && Tagged(d, Outgoing, "acc", from))
                    {
                        LastHeard = clock.TicksMs;   // the room handshake follows
                        Outgoing["took"] = true;     // (it answered: the short wait of a quick challenge is over)
                    }
                    break;
                case "frq":
                case "fra":
                    // A friend request or its answer, straight: the same signed message that waits on the
                    // relay (waiting_msg), checked the same way. An unsigned one (builds up to 1.11.0 send
                    // one beside the signed copy on the relay, which this phone takes) is nobody's: anyone
                    // could have turned a request into a friendship, or filled the list under any name.
                    OnWaiting(kind == "frq", from, d, true);
                    break;
                case "rin":
                case "rno":
                case "rwait":
                case "rend":
                    // The custom room's host: the password was right (wait for START) or wrong; a "rin"
                    // while in the room says it is still open. "rwait" / "rend" (kinds builds before 1.12
                    // ignore): the room's match is on, wait for it / the room will not open again.
                    if ((JoinState == "asking" || JoinState == "in") && GV.Str(d.Get("code", "")) == GV.Str(Join.Get("code", "")))
                        OnRoomAnswer(from, d);
                    break;
            }
        }

        /// [C#: _on_inbox's "inv", in a function of its own] A challenge: its sender proven first, then its keys
        /// opened; a QUICK MATCH one, the joined room's host's START or the group leader's DUEL taken at once; any
        /// other shown (Invited) or declined at once.
        void OnChallenge(string from, GDict d)
        {
            if (!(d.Get("sec") is string sec) || game.IsBlocked(from))
                return;                              // a blocked player's challenge is ignored (no answer)
            if (!InviteProven(d, from))
            {
                DecBlind(from);                      // (declined at once, never opened: no RSA decrypt before the sender is proven, S-19)
                return;
            }
            byte[] secret = GCrypto.Decrypt(Key, GStr.FromBase64(sec));
            if (secret.Length != 80)
            {
                DecBlind(from);
                return;
            }
            var inv = new GDict
            {
                { "id", from }, { "room", GStr.HexEncode(Slice(secret, 0, 16)) }, { "aes", Slice(secret, 16, 48) },
                { "mac", Slice(secret, 48, 80) },
            };
            if (BusyForChallenge())
            {
                PublishJson(ROOT + "/u/" + from, new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(inv, "dec", MyId) } });
                return;
            }
            string who = d.Get("name") is string name ? game.CleanName(name) : "";
            inv["name"] = who != "" ? who : "PLAYER";
            inv["bundle"] = SaveTables.BundleInfoId(d.Get("bundle") is string bundle ? bundle : "default");
            inv["t"] = clock.TicksMs;
            Incoming = inv;
            if (d.Get("quick") is bool quick && quick)
            {
                // QUICK MATCH: taken at once from a seeker this search saw (and may play), never
                // shown; any other quick challenge is declined at once, and so is every one while a
                // GROUP INVITE waits for this player's answer (a friend's duel challenge waiting
                // already declines it above).
                inv["quick"] = true;
                Answer(Seeking && SeekTeam == 0 && QuickSeen.Has(from) && Room == "" && Ginv.IsEmpty()
                       && ChallengeAllowed(from, d) && InviteProven(d, from));
                return;
            }
            // The host of the custom room this phone asked to join starts the match: it knows the
            // room's password, so it is accepted at once with the room's rules.
            byte[] joinKey = Join.Get("key") as byte[] ?? Array.Empty<byte>();
            if (JoinState == "in" && d.Get("rc") is string rc
                && GCrypto.ConstantTimeCompare(GStr.Utf8(RoomTag(joinKey, "inv", from)), GStr.Utf8(rc)) && RoomHostSays(from, d))
            {
                // This build's host adds the whole rules as text, tagged with the password's key
                // (RoomRules.text); an older host sends only its four rules.
                GDict got = RulesFrom(d.Get("rules"));
                if (d.Get("rr") is string rr)
                {
                    if (!(d.Get("rrt") is string rrt)
                        || !GCrypto.ConstantTimeCompare(GStr.Utf8(RoomTag(joinKey, "rules" + rr, from)), GStr.Utf8(rrt)))
                        return;
                    got = Core.Rules.RoomRules.Parse(rr);      // (Core.Rules': Cloud's own RoomRules is its room's rules)
                    if (got.IsEmpty())
                        return;
                }
                Join["started"] = true;              // (the room's START: room_keep knows its close from a plain CLOSE ROOM)
                Answer(true, got);
                return;
            }
            // The leader of this phone's group of two starts a DUEL (group_duel): taken at once from
            // the leader, and only with the group's own tag over it.
            if (d.Get("gd") is string gd && InGroup() && !InRoom() && from == GV.Str(Group.Get("leader", ""))
                && GCrypto.ConstantTimeCompare(GStr.Utf8(GroupDuelTag(from)), GStr.Utf8(gd)) && InviteProven(d, from))
            {
                Answer(true);
                return;
            }
            if (Invited == null || !ChallengeAllowed(from, d))
            {
                // In a match (no lobby listening), or DUEL CHALLENGES FROM leaves this player out:
                // a polite no at once (not after 25 s), never shown here.
                Answer(false);
                return;
            }
            Invited?.Invoke(GV.Str(Incoming["name"]));
        }

        // ---------------------------------------------------------------- the inbox's budgets (cloud.gd 5330-5398)

        /// (_inbox_take) The inbox's budgets (S-11): whether a message of `kind` under the id `from` is read now.
        /// Anyone can write to the inbox under any id, so no budget may be one that strangers' messages share with
        /// what matters: the answer this phone waits for (to its challenge, its join by code, its join of a
        /// custom room) has a wide one of its own (InboxWaited); a friend, a member of the group, a player
        /// asked to be friends or a recent opponent (PeerRank 2) one per player (spent, it shares the
        /// rest's); the rest share one budget per class: challenges and invites (each may cost a signature
        /// check and an RSA decrypt), friend requests and answers, and everything else (InboxBudget). A
        /// flood of made-up messages of any kind then drops made-up messages, not a friend's challenge, a
        /// friend request or the word of the room's host a join waits for.
        internal bool InboxTake(string kind, string from)
        {
            if (InboxWaited(kind, from))
                return true;
            if (PeerRank(from) >= 2 && Bucket("ib" + from, INBOX_OWN_RATE, INBOX_OWN_BURST))
                return true;
            string cls = INBOX_CLASS.TryGetValue(kind, out string c) ? c : "";
            if (cls != "")
                return Bucket(cls, INBOX_CLASS_RATE, INBOX_CLASS_BURST[cls]);
            if (InboxBudget < 1.0)
                return false;
            InboxBudget -= 1.0;
            return true;
        }

        /// (_inbox_waited) True for an answer this phone waits for right now from that very player: to its own
        /// challenge ("acc" / "dec") or to its own join by code ("gin" / "gno" / "gwait"). Each carries a tag only
        /// the asked player can make and its handler tests that first (one HMAC, less than the reading
        /// of the message cost), so it is weighed outside the shared budget (within a wide one of its
        /// own: beyond that it shares again).
        internal bool InboxWaited(string kind, string from)
        {
            switch (kind)
            {
                case "acc":
                case "dec":
                    return !Outgoing.IsEmpty() && GV.Str(Outgoing.Get("id", "")) == from && Bucket("in-answer", 20.0, 20.0);
                case "gin":
                case "gno":
                case "gwait":
                    return (CodeState == "asking" || CodeState == "waiting") && !Cjoin.IsEmpty() && Bucket("in-code", 20.0, 20.0);
                case "rin":
                case "rno":
                case "rwait":
                case "rend":
                    // (or to its own join of a custom room, from the host it is tied to, or any host while
                    // none is, a typed ID's: a signed answer is checked within a budget per sender, an
                    // unsigned one only held, _on_room_answer. Without it a flood of made-up messages lost
                    // the word of the host that holds the join, "rwait", and the join gave up.)
                    string host = GV.Str(Join.Get("host", ""));
                    return (JoinState == "asking" || JoinState == "in") && (host == "" || host == from) && Bucket("in-room", 20.0, 20.0);
            }
            return false;
        }

        /// (_bucket) A token bucket per sender and kind (`burst` at once, then `rate` a second): false = drop it.
        /// The table is bounded: at BUCKETS_MAX a new key first forgets the buckets nobody used for a minute
        /// (full again by then, as a new one is), and all of them if it is still full (every sender gets its
        /// burst once more; hundreds of senders within a minute are no table to keep).
        internal bool Bucket(string key, double rate, double burst)
        {
            long now = clock.TicksMs;
            if (Buckets.Count >= BUCKETS_MAX && !Buckets.Has(key))
            {
                foreach (string k in Buckets.Keys())
                {
                    if (now - GV.Int(((List<object>)Buckets[k])[1]) > 60000)
                        Buckets.Erase(k);
                }
                if (Buckets.Count >= BUCKETS_MAX)
                    Buckets.Clear();
            }
            double tokens = burst;
            long then = now;
            if (Buckets.Get(key) is List<object> b)
            {
                tokens = GV.Float(b[0]);
                then = GV.Int(b[1]);
            }
            tokens = Math.Min(burst, tokens + (now - then) / 1000.0 * rate);
            bool ok = tokens >= 1.0;
            Buckets[key] = new List<object> { ok ? tokens - 1.0 : tokens, now };
            return ok;
        }

        /// [C#] Whether Bucket(key, rate, burst) would pay now, without writing the table. TickPresence asks the
        /// reply budget every frame while a reply is owed: a bucket short of a token comes to the same tokens
        /// whether each frame writes it or not (its refill is linear), and it was written less than 1 / rate
        /// seconds ago (never idle to Bucket's table), so only the frame that pays writes it (per frame
        /// allocates nothing).
        internal bool BucketCanPay(string key, double rate, double burst)
        {
            if (!(Buckets.Get(key) is List<object> b))
                return burst >= 1.0;                 // (a new bucket starts full)
            return Math.Min(burst, GV.Float(b[0]) + (clock.TicksMs - GV.Int(b[1])) / 1000.0 * rate) >= 1.0;
        }

        // ---------------------------------------------------------------- the calls not ported yet

        // What the lobby hands to the sections of later steps (the top): each does nothing, or gives the empty value,
        // until the step that ports it deletes its line here. A lane that needs one of them calls this one (no second
        // stub: CS0111).
        // social STEP 3, Cloud.Rooms.cs:
        internal bool RoomHostSays(string from, GDict d) => false;               // _room_host_says
        internal void OnRoomAnswer(string from, GDict d) { }                     // _on_room_answer
        // social STEP 3, Cloud.Groups.cs (the relay lane's group voice calls the first two too):
        public bool InGroup() => false;                                          // in_group
        internal bool GroupHas(string id) => false;                              // _group_has
        internal void OnGroupInvite(string from, GDict d) { }                    // _on_group_invite
        // social STEP 3, Cloud.GroupCode.cs:
        public string GroupDuelTag(string sender) => "";                         // group_duel_tag
        internal void OnCodeAnswer(string from, GDict d) { }                     // _on_code_answer
        // social STEP 3, Cloud.Seek.cs (gmatch: the matchmaking the match server replaces, OWNER CHANGE):
        internal void OnGmatch(string from, GDict d) { }                         // _on_gmatch
        internal bool OnGmatchAnswer(string from, GDict d, bool accepted) => false;     // _on_gmatch_answer
    }
}
