// Social lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Rooms.cs, ported from scripts/cloud.gd on main 25416e0
// (its last change 65f9cbc; Tools/ported_from/social.txt): "custom rooms" (cloud.gd 3331-4138), the whole section: the
// live list of public rooms (start_rooms ... publish_room_card), a room opened (open_room, reserve_room_code, the 6-digit
// ID new_room_code), closed (close_room), started (room_start, start_room_match), its places (room_take), its rest
// between matches (room_keep, room_resume, the host away: _on_room_ask_away, _room_away_end), a join (join_room,
// leave_join, _room_enter) with its asks, answers and controls (_on_room_ask, _on_room_answer, _room_answer_late,
// _room_answer, room_answer_text, room_ctl_text, room_yes, the password's key _room_key and tag _room_tag), and the
// gun numbers the room's answers and roster carry ("wv": same_numbers, from "the room" section at 4146, and
// answer_other_numbers). The room's seats, KICK, CLOSE and START messages are its group's (Cloud.Groups.cs). Their
// consts and fields (RoomCode, RoomPin, RoomPublic, RoomRules, JoinedRules, JoinState, Join, ANSWER_WAIT_MS ...) are
// Cloud.cs's. Held to Godot's answers by Tests/Net.Protocol/Social/CloudRoomsGoldenTests.cs, to the Godot tests by
// CloudRoomsTests.cs, and two phones on a relay in memory by CloudRoomFlowTests.cs.
// The C# differences:
// - RoomRules.sanitize / text / classic / is_classic / needs_new are the foundation lane's Core.Rules RoomRules, named
//   with its namespace: inside Cloud, RoomRules is Cloud's own room_rules (Cloud.cs).
// - Weapons.NUMBERS_V (2 on main) is NumbersV(): MatchProtocol.Numbers, the online lane's copy of it (the port has no
//   Weapons class yet: CATCH-UP guns). A room's "wv" is the number the match server's HELLO carries.
// - OS.has_feature("template") (open_room: a chosen ID counts only outside an exported game) is ExportedBuild(): a
//   player build, never the Unity Editor or dotnet.
// - What this phone says of itself (the ask's name and outfit: Cloud.Connection.cs's TickRoom; the card's host name:
//   NetRooms.MyFields) comes from GameState.ProfileToShare(), never Profile: the data lane's carry-over rule 1.
// - room_start is split in two: RoomStartWhy says why the START cannot go now (its checks, nothing done) and
//   RoomStart does what Godot's does. The room screens' START (UI/Screens/Social/SocialRooms.cs) asks RoomStartWhy,
//   then the online lane's ticket client (RoomsHooks.StartMatch), then RoomStart: the room's players hear the START
//   as Godot's do ("gstart" from the host; a SOLO room's too, in place of the room's challenge "rc", start_room_match:
//   Cloud.MatchCodes.cs's head). The match itself is the match server's (OWNER CHANGE 5 Dec 22:40): the relay matches
//   that followed (the 1 vs 1 handshake, _multi_enter) are not ported.
// - _room_key and _room_tag are static (Godot's use its Crypto object, the port's GCrypto is static).
// - Godot's signals are C# events, Time.get_ticks_msec() is the IClock's TicksMs, Time.get_unix_time_from_system()
//   its UnixTime, NetRooms.hub() NetRooms.Hub().
// - Where Godot reads a key with dot syntax that its own code always sets (String(_join.code)), this reads it with Get
//   and its empty value; what comes off the wire is checked exactly as Godot checks it.
// PER FRAME (Cloud.Process): PumpRooms, AwayCode, RoomHeld, RoomWaitingHost and RoomAnswerLate allocate nothing while
// nothing is due (Godot's _join.get("pend", []) makes an empty array every frame; this reads the key without one).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- custom rooms (cloud.gd 3331-4138)

        /// cloud.gd start_rooms: someone wants the LIVE list of public rooms (`by`: the CUSTOM ROOM pages and SELECT
        /// MODE "lobby", a check "check"): the room cards are listened to while anyone does. The list starts from
        /// nothing each time the listening starts (NetRooms.reset): the relay hands over the cards of the rooms open
        /// now, and a room that closed meanwhile cannot linger.
        public void StartRooms(string by = "lobby")
        {
            bool first = RoomsWants.IsEmpty();
            RoomsWants[by] = true;
            if (first)
            {
                NetRooms.Hub().Reset();
                if (Connected)
                    ListenRooms();
            }
        }

        /// cloud.gd stop_rooms.
        public void StopRooms(string by = "lobby")
        {
            if (!RoomsWants.Erase(by) || !RoomsWants.IsEmpty())
                return;
            NetRooms.Hub().Reset();
            if (Connected)
                Unsubscribe(ROOT + "/rm/+");
        }

        /// cloud.gd refresh_rooms: REFRESH on the room list: the list from nothing, the relay's kept cards again.
        public void RefreshRooms()
        {
            if (RoomsWants.IsEmpty() || !Connected)
                return;
            Unsubscribe(ROOT + "/rm/+");
            ListenRooms();
            RoomsChanged?.Invoke();
        }

        /// cloud.gd _listen_rooms.
        internal void ListenRooms()
        {
            NetRooms.Hub().Reset();
            RoomsSubMs = clock.TicksMs;
            Subscribe(ROOT + "/rm/+");
        }

        /// [C#] When the room cards were last asked for (RoomsSubMs): the relay's list comes after it, from nothing (the lobby's first look,
        /// REFRESH, and each time the relay is back).
        public long RoomsAskedAt() => RoomsSubMs;

        /// cloud.gd _on_room_card: a message on a room card topic "/rm/<id>". Another host's: into NetRooms' queue
        /// (nothing is checked here: `_pump_rooms` does a few a frame). This phone's own: anything but the card it sent
        /// (an empty message, other bytes, an older card of its own sent again) clears or covers its card (on the relay
        /// only this account may publish there, mayPublish: an earlier run of the app whose link is still open):
        /// NetRooms says the card again, so the relay keeps the real one.
        internal void OnRoomCard(string id, byte[] payload, bool kept)
        {
            long ticks = clock.TicksMs;
            payload ??= Array.Empty<byte>();
            if (id == MyId)
            {
                if (!SameBytes(payload, RoomCardBody))
                    NetRooms.Hub().Cleared(ticks);
                return;
            }
            if (!RoomsWants.IsEmpty())
                NetRooms.Hub().Offer(id, payload, kept || ticks - RoomsSubMs < NetRooms.KEPT_WINDOW_MS, ticks);
        }

        /// cloud.gd _pump_rooms: every frame while connected: the room cards that wait for their check (NetRooms.pump)
        /// and the rooms whose time is up; rooms_changed when the list changed.
        internal void PumpRooms(long ticks)
        {
            if (!RoomsWants.IsEmpty() && NetRooms.Hub().Pump((long)clock.UnixTime, MyId, ticks))
                RoomsChanged?.Invoke();
        }

        /// cloud.gd _room_card_back: the relay is up (again): a room card a killed app left there goes; the card of a
        /// room open now, or of the room whose match this host plays (PLAYING, away_code), is said again at once (and
        /// its topic listened to again): clearing that one left the room off the list until its next card.
        internal void RoomCardBack()
        {
            RoomCardCode = "";
            if (RoomCode == "" && AwayCode() == "")
                Publish(ROOT + "/rm/" + MyId, Array.Empty<byte>(), true);
            else
                NetRooms.Hub().Again();
        }

        /// cloud.gd publish_room_card: a PUBLIC room's card (NetRooms.card_json, signed with this phone's key) as a
        /// retained message on this phone's own room topic; {} clears it. False when offline. Each card's time is at
        /// least a second after the last one's (two changes in one second are two cards, and the other phones keep
        /// the newer). Taking it back ({}): first a signed CLOSING card (NetRooms.gone_json: only this phone can make
        /// it, the other phones drop the room at once), then the empty retained message that clears the relay's copy
        /// (all a 1.10.x phone knows). again: the last card once more as it was (someone else cleared it). While a
        /// card is out this phone listens to its own topic for that. The times are this phone's own clock (never
        /// corrected from what other phones say: NetRooms, A WRONG CLOCK).
        public bool PublishRoomCard(GDict fields, bool again = false)
        {
            if (!Connected || Key == null || MyId == "")
                return false;
            fields ??= new GDict();
            string topic = ROOT + "/rm/" + MyId;
            long now = (long)clock.UnixTime;
            if (fields.IsEmpty())
            {
                if (RoomCardCode != "")
                {
                    RoomCardTs = Math.Max(now, RoomCardTs + 1);
                    Publish(topic, GStr.Utf8(NetRooms.GoneJson(MyId, PkPem, RoomCardCode, RoomCardTs, Key)));
                    Unsubscribe(topic);
                }
                RoomCardCode = "";
                RoomCardBody = Array.Empty<byte>();
                Publish(topic, Array.Empty<byte>(), true);
                return true;
            }
            if (again && RoomCardBody.Length > 0 && RoomCardCode == GV.Str(fields.Get("code", "")))
            {
                Publish(topic, RoomCardBody, true);
                return true;
            }
            if (RoomCardCode == "")
                Subscribe(topic);
            RoomCardCode = GV.Str(fields.Get("code", ""));
            RoomCardTs = Math.Max(now, RoomCardTs + 1);
            RoomCardBody = GStr.Utf8(NetRooms.CardJson(fields, MyId, PkPem, RoomCardTs, Key));
            Publish(topic, RoomCardBody, true);
            return true;
        }

        /// cloud.gd open_room: opens a custom room: a random 6-digit number plus the host's numeric password. A player
        /// who sends both is listed in the room; the host starts the match with the room's rules.
        /// CUSTOM ROOM WITH SLOTS: the room is a GROUP (its own group room and keys, this phone its leader: the HOST)
        /// whose players joined by the code and password instead of an invite. size: the mode the host picked, SOLO 1
        /// (2 places: 1 VS 1), DUO 2 (4: 2 VS 2), SQUAD 4 (8: 4 VS 4), the places in BLUE / ORANGE (NetGroup.places with
        /// room). A player with the right password ("ask", tagged with the password's key) gets the group's keys
        /// RSA-wrapped for their own key in "rin" (tagged too, so only a phone that knows the password could send it),
        /// then says "gjoin" in the group room and takes the first free place (the team with fewer players). Only the
        /// host's roster ("groster") counts; a player asks for an empty place with "gslot" (room_take); the host's KICK
        /// is the group's "gkick" (that id is never let in again while the room is open). START (room_start, the
        /// host's only): SOLO is the 1 vs 1 with the room's rules, DUO / SQUAD the all-human match of the players in
        /// their places (uneven teams allowed, empty places stay empty: never a bot).
        /// isPublic: the room is listed for every player online (NetRooms: its card while the lobby is up).
        public string OpenRoom(string pin, GDict rules, string code = "", long size = 1, bool isPublic = false)
        {
            code ??= "";
            bool drawn = code != "" && code == ReservedCode;     // (an ID reserve_room_code drew: any build)
            ReservedCode = "";
            return OpenRoomNow(pin, rules, drawn || !ExportedBuild() ? code : "", size, isPublic);   // (a chosen ID: checks only)
        }

        /// cloud.gd reserve_room_code: a new room's ID drawn before the room opens (new_room_code), for a PAID CUSTOM
        /// room: the game's server is told the ID first (ServerApi.create_challenge), then open_room opens the room
        /// with it.
        public string ReserveRoomCode()
        {
            ReservedCode = NewRoomCode();
            return ReservedCode;
        }

        /// cloud.gd _open_room (Cloud.cs: open_room and _open_room cannot both be OpenRoom).
        internal string OpenRoomNow(string pin, GDict rules, string code, long size, bool isPublic)
        {
            rules ??= new GDict();
            CloseRoom();
            RoomPublic = isPublic;
            RoomCode = IsRoomCode(code) ? code : NewRoomCode();
            RoomPin = pin ?? "";
            RoomRules = RulesFrom(!rules.IsEmpty() || size <= 1 ? rules : Core.Rules.RoomRules.Classic(size));   // ({}: today's)
            RoomGuest = new GDict();
            RoomKicked = new GDict();
            if (MyId != "" && !InSession && !SessionMulti)
            {
                if (!Group.IsEmpty())
                    GroupClose(true);            // (a room is its own group: a group this phone was in is left)
                GroupCreate(size == 1 || size == 2 || size == 4 ? size : 1);
                Group["room"] = RoomCode;
                Grp["manual"] = true;
                NetGroup.Arrange(GroupList(), GV.Int(Group["size"]), true, true);
            }
            if (Connected)
                Subscribe(ROOT + "/c/" + RoomCode);
            RoomChanged?.Invoke();
            GroupChanged?.Invoke();
            return RoomCode;
        }

        /// cloud.gd new_room_code: a new room's ID: six random digits that no room on the list says now (NetRooms: two
        /// rooms with one ID make a typed ID ambiguous, RoomList asks to tap the one meant), at most 8 draws. draws:
        /// the IDs to try first (unit checks).
        public string NewRoomCode(List<object> draws = null)
        {
            string code = "";
            for (int i = 0; i < 8; i++)
            {
                code = draws != null && i < draws.Count ? GV.Str(draws[i])
                    : GStr.Format("%06d", (long)(DecodeU32(GCrypto.GenerateRandomBytes(4), 0) % 1000000));
                if (NetRooms.Hub().WithCode(code, clock.TicksMs) == 0)
                    break;
            }
            return code;
        }

        /// cloud.gd close_room: the host closes its room ("gend": every player in the room hears it is closed).
        public void CloseRoom()
        {
            if (RoomCode != "" && Connected && RoomCode != AwayCode())
                Unsubscribe(ROOT + "/c/" + RoomCode);     // (the room of the match starting here: still heard, _on_room_ask_away)
            bool wasRoom = InRoom() && GV.Str(Group.Get("leader", "")) == MyId;
            RoomCode = "";
            RoomPublic = false;
            RoomGuest = new GDict();
            RoomTid = "";                    // (a paid room's challenge is called off by ServerApi.follow_paid)
            away.WasPaid = false;
            if (wasRoom)
            {
                GroupClose(true);                // "gend": every player in the room hears it is closed
                GroupChanged?.Invoke();
            }
        }

        /// cloud.gd in_room: in a CUSTOM ROOM's group: hosting it, or joined to it by its code.
        public bool InRoom() => !Grp.IsEmpty() && GV.Str(Group.Get("room", "")) != "";

        /// [C#: room_start's checks, nothing done] Why the host's START cannot go now ("" when it can), in room_start's
        /// order and words: not the host, a match already starting, offline, SOLO without its player, DUO / SQUAD
        /// without a player on each side. The room screens ask it before the online lane's ticket client starts the
        /// match (the top).
        public string RoomStartWhy()
        {
            if (!InRoom() || GV.Str(Group.Get("leader", "")) != MyId)
                return "ONLY THE HOST CAN START";
            // (the group's "in_match" stands for Godot's session_multi, which _multi_enter sets right after the room's
            // START: not ported, the top)
            if (InSession || SessionMulti || !Outgoing.IsEmpty() || GV.Str(Group.Get("status", "")) == "in_match")
                return "A MATCH IS ALREADY STARTING";
            if (!Connected)
                return "OFFLINE: THE MATCH NEEDS THE INTERNET";
            long size = GV.Int(Group.Get("size", 1L));
            if (size == 1)
                return RoomGuest.IsEmpty() ? "WAITING FOR A PLAYER" : "";
            return NetGroup.Plan(GroupList(), size) != "match" ? "BOTH TEAMS NEED A PLAYER" : "";
        }

        /// [C#: the room screens' START (UI's SocialRooms.Start)] room_start with the match server's ticket between its
        /// checks and what it does: RoomStartWhy first (nothing is done when one fails), then `ticket` (the online
        /// lane's ticket client: "" when the match starts, else why not: nothing is sent then), then RoomStart (the
        /// room's players hear the START). "" when the match starts, else the notice to show.
        public string RoomStartWith(Func<string> ticket)
        {
            string why = RoomStartWhy();
            if (why != "")
                return why;
            why = ticket != null ? ticket() ?? "" : "";
            if (why != "")
                return why;
            return RoomStart();
        }

        /// [C#: room_page.gd status's test, for the room screens (UI's CloudRoomsLink.Starting)] A match of this
        /// phone's is starting or running: a session, a session of more players, a challenge out or the group "in_match"
        /// (the room's START).
        public bool RoomStarting() => InSession || SessionMulti || !Outgoing.IsEmpty() || GV.Str(Group.Get("status", "")) == "in_match";

        /// cloud.gd room_start: the room host's START (only the host's works). SOLO: the 1 vs 1 with the room's rules
        /// ([C#] RoomSoloStart: "gstart" to its player, no challenge). DUO / SQUAD: the all-human match of the players in
        /// their places (_group_launch: "gstart" to every player), uneven teams allowed, empty places staying empty. ""
        /// when it goes, else the notice to show. [C#: its checks are RoomStartWhy's; the match that follows on the relay
        /// is not ported (the top).]
        public string RoomStart()
        {
            string why = RoomStartWhy();
            if (why != "")
                return why;
            long size = GV.Int(Group.Get("size", 1L));
            if (size == 1)
                RoomSoloStart();
            else
                GroupLaunch(size);
            return "";
        }

        /// cloud.gd room_take: a tap on an empty place of the room (team 0 BLUE / 1 ORANGE, place 0..): the host takes
        /// it at once; a player asks the host ("gslot") and its roster then shows the move. False outside a room (or
        /// still joining it), once its START went ([C#] RoomStarted) or when the place is not a free one.
        public bool RoomTake(long team, long place)
        {
            if (!InRoom() || GV.Truthy(Grp.Get("joining")) || place < 0 || RoomStarted())
                return false;
            long size = GV.Int(Group.Get("size", 1L));
            long slot = team * NetGroup.PerTeam(size) + place;
            if (GV.Str(Group.Get("leader", "")) == MyId)
            {
                if (!NetGroup.TakeEmpty(GroupList(), MyId, team, slot, size))
                    return false;
                GroupRoster();
                GroupChanged?.Invoke();
                return true;
            }
            if (!NetGroup.TakeEmpty((List<object>)GV.Deep(GroupList()), MyId, team, slot, size))
                return false;
            GroupSend(new GDict { { "k", "gslot" }, { "t", team }, { "s", slot } });
            return true;
        }

        /// cloud.gd start_room_match: starts the hosted room's match with the player who joined it (the room's
        /// challenge: its tag "rc" and its rules, "rr" tagged "rrt" with the password's key). [C#: a SOLO room's START no
        /// longer goes this way (RoomSoloStart); kept with what reads it, OnChallenge's "rc", as cloud.gd has them.]
        public bool StartRoomMatch()
        {
            if (RoomGuest.IsEmpty())
                return false;
            byte[] key = RoomKey(RoomCode, RoomPin);
            string rr = Core.Rules.RoomRules.Text(RoomRules);
            bool ok = Invite(GV.Str(RoomGuest.Get("id", "")), new GDict
            {
                { "rc", RoomTag(key, "inv", MyId) }, { "rules", RoomRules }, { "rr", rr }, { "rrt", RoomTag(key, "rules" + rr, MyId) },
            });
            if (ok)
                SessionRules = RoomRules;
            return ok;
        }

        /// cloud.gd room_keep: the match of the room this phone is in starts (the lobby, before it closes or leaves
        /// the room, which cannot be joined while its match runs): the room is remembered, so `room_resume` brings its
        /// players together again after the match. The host: its ID, password, rules, size and whether it is listed.
        /// A player: the room's ID and the password's key, only when the host's roster said it opens the room again
        /// ("ra": a host of an older version does not). The host's room, meanwhile, still answers asks to join it
        /// (_on_room_ask_away): its players who left the match early wait for it (room_held) instead of giving up
        /// while the match or its results run on here. Its KICKs stay with it.
        public void RoomKeep()
        {
            GDict was = RoomAgain;
            RoomAgain = new GDict();
            away.KeptPaid = false;
            if (RoomCode != "" && InRoom() && GV.Str(Group.Get("leader", "")) == MyId)
            {
                away.KeptPaid = RoomTid != "";
                var ids = new GDict();           // (the room's players now: the ones its asks are answered for first, _on_room_ask_away)
                foreach (object o in GroupList())
                {
                    string id = GV.Str(((GDict)o).Get("id", ""));
                    if (id != MyId)
                        ids[id] = true;
                }
                if (!RoomGuest.IsEmpty())
                    ids[GV.Str(RoomGuest.Get("id", ""))] = true;
                RoomAgain = new GDict
                {
                    { "host", true }, { "code", RoomCode }, { "pin", RoomPin }, { "rules", RoomRules.Duplicate(true) },
                    { "size", GV.Int(Group.Get("size", 1L)) }, { "public", RoomPublic }, { "kicked", RoomKicked.Duplicate() },
                    { "filled", (long)GroupList().Count }, { "ids", ids }, { "team", RoomTeam() },
                };
                if (GV.Str(was.Get("code", "")) != RoomCode)
                    RoomAwayEnd(was);
                return;
            }
            RoomAwayEnd(was);                    // (another match than the room's: the room it waited for will not open again)
            GDict j = Join;
            long side = RoomTeam();
            bool ok = HostReopens && JoinState == "in";
            GDict leftJ = LeftRoom.Get("j") as GDict;
            if (j.IsEmpty() && leftJ != null && GV.Truthy(leftJ.Get("started")) && clock.TicksMs - GV.Int(LeftRoom.Get("ms", 0L)) < 10000)
            {
                j = leftJ;                       // (the host's "room closed" came after the room's START, before this phone's match start)
                ok = GV.Truthy(LeftRoom.Get("ok"));
                side = GV.Int(LeftRoom.Get("team", -1L));     // [C#: Godot's -1, which this order was rare for]
            }
            if (ok && !j.IsEmpty())
            {
                away.KeptPaid = !GV.Truthy(j.Get("again")) && FeePaid(GV.Str(j.Get("code", "")));    // (joined again after its match: free)
                RoomAgain = new GDict
                {
                    { "host", false }, { "code", GV.Str(j.Get("code", "")) }, { "key", j.Get("key") }, { "hid", GV.Str(j.Get("host", "")) },
                    { "pk", GV.Str(j.Get("pk", "")) }, { "pw", GV.Truthy(j.Get("pw")) }, { "team", side },
                };
            }
        }

        /// cloud.gd _room_team: this phone's team in its room now (0 BLUE, 1 ORANGE; -1 none), kept for after the room's match
        /// (Godot's results named the sides by it, room_sides; these have every online match's names: ported_from/gap_rematch.txt).
        long RoomTeam()
        {
            foreach (object o in GroupList())
            {
                var m = (GDict)o;
                if (GV.Str(m.Get("id", "")) == MyId)
                    return GMath.Clampi(GV.Int(m.Get("team", -1L)), -1, 1);
            }
            return -1;
        }

        /// cloud.gd room_resume: back in the lobby after a room's match (room_keep): the host opens the same room again
        /// (same ID, password, rules, listed as before); a player asks to be let in again and waits for the host up to
        /// REJOIN_TIMEOUT_MS (room_waiting_host). False when there is no room to come back to.
        public bool RoomResume()
        {
            GDict r = RoomAgain;
            RoomAgain = new GDict();
            if (r.IsEmpty() || MyId == "" || InSession || SessionMulti || RoomCode != "" || JoinState != "" || !Group.IsEmpty())
            {
                RoomAwayEnd(r);
                return false;
            }
            if (GV.Truthy(r.Get("host")))
            {
                OpenRoomNow(GV.Str(r.Get("pin", "")), r.Get("rules") as GDict ?? new GDict(), GV.Str(r.Get("code", "")),
                    GV.Int(r.Get("size", 1L)), GV.Truthy(r.Get("public")));
                RoomKicked = (r.Get("kicked") as GDict ?? new GDict()).Duplicate();     // (KICKed before the match: still not let in)
                away.WasPaid = away.KeptPaid;
                return true;
            }
            Join = new GDict
            {
                { "code", GV.Str(r.Get("code", "")) }, { "key", r.Get("key") }, { "t", clock.TicksMs }, { "ask_t", 0.0 }, { "again", true },
                { "pw", GV.Truthy(r.Get("pw")) }, { "an", GStr.HexEncode(GCrypto.GenerateRandomBytes(8)) },
                { "host", GV.Str(r.Get("hid", "")) }, { "pk", GV.Str(r.Get("pk", "")) },
            };
            JoinState = "asking";
            RoomNotice = "";
            away.WasPaid = away.KeptPaid;
            RoomChanged?.Invoke();
            return true;
        }

        /// [C#] Whether the room this phone came back to after its match (RoomResume) was a paid one: it is open again with no entry
        /// fee, and its page says so once (UI/Screens/Rooms/RoomsHost.cs: RoomWasPaidSaid). Out of the room it is false too.
        public bool RoomWasPaid() => away.WasPaid;

        /// [C#] .. and the player was told.
        public void RoomWasPaidSaid() => away.WasPaid = false;

        /// cloud.gd room_locked: whether the room this phone hosts or sits in has a password (a player: it typed one
        /// to get in).
        public bool RoomLocked() => RoomCode != "" ? RoomPin != "" : GV.Truthy(Join.Get("pw"));

        /// cloud.gd room_listed: whether the room this phone hosts or sits in is listed for every player: 1 yes, 0 no,
        /// -1 not known (a player in a room of a host before 1.12, joined by its ID).
        public long RoomListed() => RoomCode != "" ? (RoomPublic ? 1 : 0) : JoinedPublic;

        /// cloud.gd room_waiting_host: asking to be let back into the room this phone played a match from, while its
        /// host is not back yet.
        public bool RoomWaitingHost() => JoinState == "asking" && GV.Truthy(Join.Get("again"));

        /// cloud.gd room_held: asking to join a room whose host said it is in the room's match or on its results
        /// ("rwait", signed by the host this join is tied to): the join waits for as long as the host keeps saying so
        /// (HELD_GAP_MS after its last word) instead of giving up.
        public bool RoomHeld() => JoinState == "asking" && Join.Has("held");

        /// cloud.gd away_code: the ID of the room this phone hosts and plays the match of, or whose results it is on
        /// (room_again): asks to join it are still answered then (_on_room_ask_away). "" when none.
        public string AwayCode() => GV.Truthy(RoomAgain.Get("host")) ? GV.Str(RoomAgain.Get("code", "")) : "";

        /// cloud.gd _on_room_ask_away: the host away in its room's match (or on its results, room_again): a player with
        /// the room's password who asks to join is told to wait ("rwait", signed for that ask like "rin": only a join
        /// tied to this host takes it, _on_room_answer). The room opens again when this phone is back in the lobby
        /// (room_resume) and lets them in then; a KICKed player is not answered, a wrong password is answered once the
        /// room is open again. An asker without a nonce (a build before 1.11 that would not check the signature) is
        /// not answered either: it waits as before. Only the room's players at its START (room_again.ids) and the
        /// first AWAY_NEW others whose key loads are answered, the room's players with a signing budget of their own:
        /// made-up ids (anyone who knows the password can send asks under as many as it likes) cost this phone no
        /// signature and leave them unanswered.
        internal void OnRoomAskAway(GDict d)
        {
            string from = d.Get("from") as string ?? "";
            if (GV.Str(d.Get("t", "")) != "ask" || !IsIdText(from) || from == MyId || InboxBudget < 1.0 || (game != null && game.IsBlocked(from)))
                return;
            InboxBudget -= 1.0;
            if (!(d.Get("pk") is string pk) || GStr.Length(pk) > 1200 || from != GStr.Left(GStr.Sha256Text(pk), 32))
                return;
            string an = d.Get("an") is string a && GStr.Length(a) <= 32 && GStr.IsValidHexNumber(a) ? a : "";
            if (an == "" || (RoomAgain.Get("kicked") is GDict kicked && kicked.Has(from)))
                return;
            string code = GV.Str(RoomAgain.Get("code", ""));
            if (!RoomAgain.Has("k"))
                RoomAgain["k"] = RoomKey(code, GV.Str(RoomAgain.Get("pin", "")));   // (once: the key is slow to make on purpose)
            if (!(d.Get("mac") is string mac)
                || !GCrypto.ConstantTimeCompare(GStr.Utf8(RoomTag(RoomAgain["k"] as byte[], "ask", from)), GStr.Utf8(mac)))
                return;
            GDict asked = RoomAgain.Get("asked") as GDict ?? new GDict();
            GDict ids = RoomAgain.Get("ids") as GDict ?? new GDict();
            if (!ids.Has(from) && !asked.Has(from))
            {
                long others = 0;
                foreach (string id in asked.Keys())
                {
                    if (!ids.Has(id))
                        others += 1;
                }
                if (others >= AWAY_NEW || asked.Count >= AWAY_ASKERS || new CryptoKey().LoadFromString(pk, true) != CryptoKey.OK)
                    return;
            }
            if (asked.Has(from) || asked.Count < AWAY_ASKERS)
            {
                asked[from] = an;
                RoomAgain["asked"] = asked;
            }
            RoomAnswer(from, new GDict { { "t", "rwait" }, { "from", MyId }, { "code", code } }, an, code, ids.Has(from) ? "rsig-k" : "rsig");
        }

        /// cloud.gd _room_away_end: the room this host was away from (room_again) will not open again (another match
        /// started, or the lobby could not open it): its asks are no longer heard and each player who asked to come
        /// back hears so at once ("rend", signed: its join ends, _on_room_answer).
        internal void RoomAwayEnd(GDict r)
        {
            if (!GV.Truthy(r.Get("host")))
                return;
            string code = GV.Str(r.Get("code", ""));
            if (NetRooms.Hub().Hosting == code && RoomCode != code)
                NetRooms.Hub().Stop(this);       // (its PLAYING card goes: the room will not open again)
            if (Connected && RoomCode != code)
                Unsubscribe(ROOT + "/c/" + code);
            if (!(r.Get("asked") is GDict asked))
                return;
            foreach (string id in asked.Keys())
                RoomAnswer(id, new GDict { { "t", "rend" }, { "from", MyId }, { "code", code } }, GV.Str(asked[id]), code);
        }

        /// cloud.gd join_room: asks to join a custom room with its number and password; join_state tells how it goes.
        /// host: the room's card when it was picked from the list ({"id", "pk"}: NetRooms): only that host's signed
        /// answers count then, so nobody else can answer in its place. Without it (a typed ID) the first host that
        /// proves itself with a signed answer is this join's host; an answer without a signature (a 1.10.x host's)
        /// counts only when no signed one came within ANSWER_WAIT_MS.
        public void JoinRoom(string code, string pin, GDict host = null)
        {
            host ??= new GDict();
            away.WasPaid = false;
            if (!IsRoomCode(code))
            {
                Join = new GDict();              // (no room has that ID: never asked on a topic the relay refuses)
                JoinState = "none";
                RoomNotice = "";
                RoomChanged?.Invoke();
                return;
            }
            pin ??= "";
            Join = new GDict
            {
                { "code", code }, { "key", RoomKey(code, pin) }, { "t", clock.TicksMs }, { "ask_t", 0.0 }, { "pw", pin != "" },
                { "an", GStr.HexEncode(GCrypto.GenerateRandomBytes(8)) }, { "host", GV.Str(host.Get("id", "")) },
                { "pk", GV.Str(host.Get("pk", "")) }, { "long", !away.IsShut(code) },
            };
            JoinedPublic = !host.IsEmpty() ? 1 : -1;     // (picked from the list: a listed room)
            JoinState = "asking";
            RoomNotice = "";
            HostReopens = false;                 // (only this room's host can say it opens the room again: its roster)
            RoomChanged?.Invoke();
        }

        /// [C#] Whether this phone's join of a room goes on for GroupAway.WAIT_MS without an answer: its host may be in another app. Not
        /// where nobody lets it in again (GroupAway.Shut), nor in a room with an entry fee (its own waits).
        bool JoinWaits() => GV.Truthy(Join.Get("long")) && (JoinState == "asking" || InRoom()) && !RoomHasFee();

        /// [C#] Whether that join has heard nothing yet for long enough to say why (GroupAway.QUIET_MS): the room's page.
        public bool JoinQuiet() =>
            JoinState == "asking" && Connected && JoinWaits() && !RoomHeld() && !RoomWaitingHost()
            && clock.TicksMs - GV.Int(Join.Get("t")) > GroupAway.QUIET_MS;

        /// cloud.gd leave_join: stops joining; a player in the room's group leaves it ("gleave").
        public void LeaveJoin()
        {
            Join = new GDict();
            JoinState = "";
            HostReopens = false;
            away.WasPaid = false;
            if (InRoom() && GV.Str(Group.Get("leader", "")) != MyId)
            {
                GroupClose(true);
                GroupChanged?.Invoke();
            }
        }

        /// cloud.gd _room_enter: a joiner: the host's "rin" carries its room group's keys, RSA-wrapped for this phone's
        /// key and tagged with the password's key over the wrapped part and the host's id. This phone then joins the
        /// group as an invitee does (answer_group_invite): "gjoin" until the host's roster has it. hn (the host's
        /// counter in its signed YES, room_yes; -1 none): the host's messages count from the next one on, so one it
        /// sent before this phone came in, sent again off the relay, counts for nothing.
        void RoomEnter(string host, GDict d, long hn = -1)
        {
            string secText = d.Get("sec") as string ?? "";
            if (InRoom() || InSession || SessionMulti || Key == null || !RoomProof(host, d))
                return;
            byte[] sec = GCrypto.Decrypt(Key, GStr.FromBase64(secText));
            if (sec.Length != 81 || !(sec[80] == 1 || sec[80] == 2 || sec[80] == 4))
                return;
            if (!Group.IsEmpty())
                GroupClose(true);                // (a group this phone was in is left for the room)
            string gid = GStr.HexEncode(Slice(sec, 0, 16));
            Grp = new GDict
            {
                { "gid", gid }, { "aes", Slice(sec, 16, 48) }, { "mac", Slice(sec, 48, 80) }, { "seq", GroupSeq0() }, { "their", new GDict() },
                { "seen", new GDict() }, { "invited", new GDict() },
                { "leader_ms", clock.TicksMs }, { "join_ms", clock.TicksMs }, { "joining", true }, { "manual", true },
            };
            GrpBeatT = GROUP_BEAT_S;             // (_grp.beat_t, _grp.join_t: the Cloud's fields, Cloud.cs)
            GrpJoinT = 0.0;
            Group = new GDict
            {
                { "gid", gid }, { "leader", host },
                { "members", new List<object> { new GDict { { "id", host }, { "name", "HOST" }, { "bundle", "default" }, { "team", 0L }, { "slot", 0L } } } },
                { "status", "joining" }, { "mode", "lonewolf" }, { "size", (long)sec[80] }, { "room", GV.Str(Join.Get("code", "")) },
            };
            // (a host that proved itself: its roster, KICK, CLOSE and START count only with its signature, _on_group)
            Grp["host_pk"] = GV.Str(Join.Get("host", "")) == host ? GV.Str(Join.Get("pk", "")) : "";
            if (hn >= 0 && GV.Str(Grp["host_pk"]) != "")
            {
                Grp["ctl_n"] = hn;               // (_room_ctl: the host's signed roster, KICK, CLOSE and START)
                GrpTable("their")[host] = hn;    // (its other messages: the chat)
            }
            Subscribe(ROOT + "/g/" + gid);
            GroupChanged?.Invoke();
        }

        /// cloud.gd _room_proof: whether a host's "rin" proves the room's password: its keys ("sec") tagged with the
        /// password's key over the keys and the host's id ("rt"; only a phone that knows the password could make it).
        bool RoomProof(string host, GDict d) =>
            d.Get("sec") is string sec && d.Get("rt") is string rt && GStr.Length(sec) <= 1024
            && GCrypto.ConstantTimeCompare(GStr.Utf8(RoomTag(Join.Get("key") as byte[], "rin" + sec, host)), GStr.Utf8(rt));

        /// cloud.gd answer_other_numbers: whether a room host's answer says its game has other gun numbers than this
        /// one (same_numbers): a YES without this build's "wv" (hosts up to 1.13.0 say none), or a NO that names
        /// another. Such a host's room is never joined from here (join_state "version"): its match would not start,
        /// and a PAID CUSTOM room's fee comes back while the room has not started (ServerApi.follow_paid).
        public static bool AnswerOtherNumbers(GDict d)
        {
            if (GV.Str(d.Get("t", "")) == "rin")
                return !SameNumbers(d);
            return d.Has("wv") && !SameNumbers(d);
        }

        /// cloud.gd _on_room_answer: a room host's answer to this phone's ask ("rin": let in, with the room group's
        /// keys; "rno": a wrong password, or full). SIGNED (this version's host: its key, the ask's nonce "an", what it
        /// says): from the host this join is tied to it counts at once, from anyone else never; a join tied to no
        /// host yet (a typed ID) takes for its own the host of the first signed "rin" whose keys open THIS room (they
        /// are tagged with the password's key): a signature proves only its signer's key, and anyone who hears the
        /// ask in the clear could sign a YES of its own. A signed "rin" that proves no password (no keys, a wrong tag)
        /// ties nothing, changes nothing and does not renew the join's patience. NOT signed (a 1.10.x host), or a "rno"
        /// for a join tied to no host: held ANSWER_WAIT_MS (_room_answer_late), so whoever answers faster than the real
        /// host cannot turn the join away or into another room. "rwait" / "rend" (the host plays the room's match, or
        /// is on its results: _on_room_ask_away) count only signed by the host this join is tied to, while asking: the
        /// join waits on (room_held), or ends ("closed": the room will not open again).
        internal void OnRoomAnswer(string from, GDict d)
        {
            string bound = GV.Str(Join.Get("host", ""));
            string kind = GV.Str(d.Get("t", ""));
            bool later = kind == "rwait" || kind == "rend";
            if (d.Get("sig") is string sig)
            {
                if ((bound != "" && from != bound) || !(d.Get("pk") is string pk) || !(d.Get("an") is string an)
                    || an != GV.Str(Join.Get("an", "-")) || GStr.Length(pk) > 1200 || from != GStr.Left(GStr.Sha256Text(pk), 32))
                    return;
                string sec = d.Get("sec") as string ?? "";
                bool full = d.Get("full") is bool fb && fb;
                long hn = AnswerCounter(d.Get("hn"));
                long wv = AnswerCounter(d.Get("wv"));
                if (GStr.Length(sec) > 1024 || (later && bound == "") || !Bucket("ra" + from, 2.0, 6.0)
                    || !VerifySigned(pk, RoomAnswerText(kind, GV.Str(Join.Get("code", "")), MyId, an, full, sec, hn, wv), sig))
                    return;
                if (later)
                {
                    // The host this join is tied to plays the room's match (or is on its results): the join waits
                    // for it, for as long as it says so (room_held), or ends at its word ("rend").
                    if (JoinState != "asking")
                        return;
                    if (kind == "rend")
                    {
                        JoinState = "closed";
                        Join.Erase("held");
                        RoomChanged?.Invoke();
                        return;
                    }
                    Join["t"] = clock.TicksMs;
                    if (!Join.Has("held"))
                    {
                        Join["held"] = true;
                        RoomChanged?.Invoke();
                    }
                    return;
                }
                if (bound == "" && kind == "rin")
                {
                    // (a typed ID: tied to this host only once its keys open the room, the password's proof)
                    if (sec == "" || JoinState != "asking" || InRoom())
                        return;
                    if (AnswerOtherNumbers(d))
                    {
                        // (another version's host: its YES, proven by the password's tag, ends the join; it ties
                        // nothing and opens no group)
                        if (RoomProof(from, d))
                        {
                            Join.Erase("pend");
                            RoomAnswerApply(from, d, hn);
                        }
                        return;
                    }
                    Join["host"] = from;
                    Join["pk"] = pk;
                    RoomEnter(from, d, hn);
                    if (!InRoom())
                    {
                        Join["host"] = "";
                        Join["pk"] = "";
                        return;
                    }
                    bound = from;
                }
                if (bound != "")
                {
                    Join.Erase("pend");
                    RoomAnswerApply(from, d, hn);
                    return;
                }
            }
            else if (bound != "" || later)
                return;                      // (this join's host signs: an answer without a signature is not its)
            List<object> pend = Join.Get("pend") as List<object> ?? new List<object>();
            if (pend.Count < 4)
            {
                pend.Add(new GDict { { "from", from }, { "d", d }, { "ms", clock.TicksMs } });
                Join["pend"] = pend;
            }
        }

        /// cloud.gd _room_answer_late: the held room answers whose wait is over (no signed YES came): a YES that gets
        /// this phone in counts before a NO (whoever answers first with a NO does not turn the join away), else the
        /// first NO.
        internal void RoomAnswerLate(long now)
        {
            if (!(Join.Get("pend") is List<object> pend) || pend.Count == 0 || now - GV.Int(((GDict)pend[0])["ms"]) < ANSWER_WAIT_MS)
                return;
            Join.Erase("pend");
            if (!(JoinState == "asking" || JoinState == "in") || GV.Str(Join.Get("host", "")) != "")
                return;
            string was = JoinState;
            foreach (object o in pend)
            {
                var p = (GDict)o;
                var pd = (GDict)p["d"];
                if (GV.Str(pd.Get("t", "")) == "rin")
                {
                    RoomAnswerApply(GV.Str(p["from"]), pd);
                    if (JoinState == "in" && (was != "in" || InRoom()))
                        return;
                }
            }
            if (JoinState == "version")
                return;                      // (a YES of another version's host: that is the answer, not a NO)
            foreach (object o in pend)
            {
                var p = (GDict)o;
                var pd = (GDict)p["d"];
                if (GV.Str(pd.Get("t", "")) != "rin")
                {
                    RoomAnswerApply(GV.Str(p["from"]), pd);
                    return;
                }
            }
        }

        /// cloud.gd _room_answer_apply: (hn: the host's counter its signed YES carried, -1 for none: an unsigned
        /// answer's is never taken) A host of another version (answer_other_numbers): "version", the join ends (no
        /// keys taken).
        void RoomAnswerApply(string from, GDict d, long hn = -1)
        {
            string state = GV.Str(d.Get("t", "")) == "rin" ? "in" : (d.Get("full") is bool full && full ? "full" : "wrong");
            if (AnswerOtherNumbers(d))
                state = "version";
            if (state == "in" && d.Get("sec") is string)
            {
                RoomEnter(from, d, hn);          // a room with slots: its group's keys
                if (!InRoom())
                    return;                      // (keys that are not this room's: the join goes on asking, its patience not renewed)
            }
            Join["t"] = clock.TicksMs;
            if (state != JoinState)
            {
                JoinState = state;
                RoomChanged?.Invoke();
            }
        }

        /// cloud.gd room_answer_text: what a room's host signs in its answer to a join ask. hn: the host's message
        /// counter in a YES to a player of this version (room_yes), -1 for none (the text exactly as a 1.10.x / 1.11.0
        /// player checks it). wv: the host's gun numbers (Weapons.NUMBERS_V) in its answer to a player whose ask said
        /// its own (1.14 on), -1 for none (the text exactly as a player up to 1.13.0 checks it).
        public static string RoomAnswerText(string kind, string code, string to, string an, bool full, string sec, long hn = -1, long wv = -1)
        {
            string text = "ra|" + kind + "|" + code + "|" + to + "|" + an + "|" + (full ? "1" : "0") + "|" + sec;
            if (hn >= 0)
                text += "|hn" + hn.ToString(CultureInfo.InvariantCulture);
            return wv < 0 ? text : text + "|wv" + wv.ToString(CultureInfo.InvariantCulture);
        }

        /// cloud.gd answer_counter: the host's counter "hn" off the wire: a whole number >= 0 (a JSON number stays
        /// exact below 2^53), else -1 (none: the answer is checked as a 1.11.0 host signs it).
        public static long AnswerCounter(object v)
        {
            if (!GV.IsNum(v))
                return -1;
            double f = GV.Float(v);
            if (f != Math.Floor(f) || f < 0.0 || f > 9.0e15)
                return -1;
            return GV.Int(v);
        }

        /// cloud.gd room_ctl_text: what a room's host signs of a message only it may send in its room (ROOM_SIGNED):
        /// the room's group, the message's counter (an old one sent again is refused) and the message as text.
        public static string RoomCtlText(string gid, long n, string ct) =>
            "rc|" + gid + "|" + n.ToString(CultureInfo.InvariantCulture) + "|" + ct;

        /// cloud.gd _room_host_says: whether the START of a 1 vs 1 room ("inv" with the room's tag) comes from the
        /// room's host: the host this join is tied to (its signed challenge), else the host of the room this phone is
        /// in.
        internal bool RoomHostSays(string from, GDict d)
        {
            string bound = GV.Str(Join.Get("host", ""));
            if (bound != "")
                return from == bound && InviteProven(d, from);
            return !InRoom() || from == GV.Str(Group.Get("leader", ""));
        }

        /// cloud.gd _room_answer: the host's answer to a join ask, signed when the asker sent a nonce ("an": this
        /// version's does): nobody else can then answer in this host's place. The same answer is signed once. code:
        /// the room's ID (the open room's; the room of the match running here for "rwait" / "rend"). budget: the key
        /// of the signing budget ("rsig"; the room's own players asking a host away have "rsig-k").
        internal void RoomAnswer(string to, GDict msg, string an, string code = "", string budget = "rsig")
        {
            if (an != "" && Key != null)
            {
                string text = RoomAnswerText(GV.Str(msg.Get("t", "")), code != "" ? code : RoomCode, to, an, GV.Truthy(msg.Get("full")),
                    GV.Str(msg.Get("sec", "")), msg.Has("hn") ? GV.Int(msg["hn"]) : -1, msg.Has("wv") ? GV.Int(msg["wv"]) : -1);
                List<object> had = AnsSig.Get(to) as List<object> ?? new List<object>();
                if (had.Count != 2 || GV.Str(had[0]) != text)
                {
                    had = new List<object>();
                    if (Bucket(budget, 1.5, 6.0))     // (a flood of asks costs this phone no more signatures than that:
                    {
                        if (AnsSig.Count > 64)        //  an answer over it goes out unsigned, its asker asks again)
                            AnsSig.Clear();
                        had = new List<object> { text, Sign(text) };
                        AnsSig[to] = had;
                    }
                }
                if (had.Count == 2)
                {
                    msg["an"] = an;
                    msg["pk"] = PkPem;
                    msg["sig"] = GV.Str(had[1]);
                }
            }
            PublishJson(ROOT + "/u/" + to, msg);
        }

        /// cloud.gd _room_gone: this phone is out of the room it joined (KICK, the host closed it, the host gone): the
        /// join ends and the lobby says why once (room_notice with room_changed). A match that started from the room
        /// says nothing (the room closes then) [C#: a close after the room's START, with that match still on its way from
        /// the match server, is held for the lobby: HeldRoomNotice].
        internal void RoomGone(string why)
        {
            string code = GV.Str(Group.Get("room", ""));
            bool closed = why.IndexOf("CLOSED", StringComparison.Ordinal) >= 0;
            // (room_keep: a room its host CLOSED after the room's START came (_join.started) and a moment before this
            // phone's match start is the room of that match; a plain CLOSE ROOM, a KICK or a host that left never
            // brings a player back, whatever match starts next)
            LeftRoom = new GDict
            {
                { "j", Join.Duplicate() }, { "ok", HostReopens && JoinState == "in" && closed },
                { "ms", clock.TicksMs },
            };
            bool forItsMatch = closed && GV.Truthy(Join.Get("started", false));
            if (forItsMatch)
                KeepForItsMatch();               // [C#: Cloud.MatchCodes.cs]
            else if (closed || why == KickedFmt())
                away.Shut(code);
            GroupClose(false);
            Join = new GDict();
            JoinState = "";
            away.WasPaid = false;
            if (!InSession && !SessionMulti)
            {
                if (forItsMatch)
                    LeftRoom["say"] = GStr.Format(why, code);
                else
                    RoomNotice = GStr.Format(why, code);
            }
            RoomChanged?.Invoke();
            GroupChanged?.Invoke();
        }

        /// cloud.gd _room_let_in: the host lets a player with the right password into its room's group: a place waits
        /// for them (_grp.invited, as for a group invite, kept while they keep asking). False when the room is full.
        internal bool RoomLetIn(string from)
        {
            if (GroupHas(from))
                return true;
            GDict inv = GrpTable("invited");
            if (!inv.Has(from) && GroupList().Count + inv.Count >= NetGroup.Cap(GV.Int(Group.Get("size", 1L)), true))
                return false;
            inv[from] = clock.TicksMs;
            return true;
        }

        /// cloud.gd _room_sec: the room group's id, keys and size (16 + 32 + 32 + 1 bytes) RSA-wrapped for a player's
        /// key, as base64 ("" when that key is no key).
        internal string RoomSec(string pk)
        {
            var pub = new CryptoKey();
            if (pub.LoadFromString(pk, true) != CryptoKey.OK)
                return "";
            byte[] wrapped = GCrypto.Encrypt(pub, GroupSecret(GV.Int(Group.Get("size", 1L))));
            return wrapped.Length > 0 ? GStr.Base64(wrapped) : "";
        }

        /// cloud.gd _on_room_ask: an ask on this host's room topic ("/c/<code>"): a wrong password is answered "rno", a
        /// KICKed player not at all, an older build that would play the room's rules otherwise, or another build's
        /// gun numbers, ROOM IS FULL; a player with the right password gets its place (and the room group's keys:
        /// room_yes).
        internal void OnRoomAsk(GDict d)
        {
            string from = d.Get("from") as string ?? "";
            if (GV.Str(d.Get("t", "")) != "ask" || !IsIdText(from) || from == MyId || InboxBudget < 1.0 || (game != null && game.IsBlocked(from)))
                return;
            InboxBudget -= 1.0;
            if (!(d.Get("pk") is string pk) || GStr.Length(pk) > 1200 || from != GStr.Left(GStr.Sha256Text(pk), 32))
                return;
            byte[] key = RoomKey(RoomCode, RoomPin);
            bool right = d.Get("mac") is string mac && GCrypto.ConstantTimeCompare(GStr.Utf8(RoomTag(key, "ask", from)), GStr.Utf8(mac));
            string an = d.Get("an") is string a && GStr.Length(a) <= 32 && GStr.IsValidHexNumber(a) ? a : "";
            // (an asker that said its gun numbers, "wv" (1.14 on): every answer says this host's, signed with it)
            bool saysWv = GV.IsNum(d.Get("wv"));
            if (!right)
            {
                RoomAnswer(from, AnswerWv(new GDict { { "t", "rno" }, { "from", MyId }, { "code", RoomCode } }, saysWv), an);
                return;
            }
            if (RoomKicked.Has(from))
                return;                      // KICKed from this room: not let in again
            bool oldBuild = !GV.IsNum(d.Get("rv"));
            bool teamRoom = InRoom() && GV.Int(Group.Get("size", 1L)) > 1;
            if (oldBuild && (teamRoom ? !Core.Rules.RoomRules.IsClassic(RoomRules, true) : Core.Rules.RoomRules.NeedsNew(RoomRules)))
            {
                // An older build (no "rv") plays a DUO / SQUAD room by today's rules whatever the room's, and a SOLO
                // room by its rounds / ammo / walls / frags only: it would play this room's rules differently, so it
                // is not let in (it reads ROOM IS FULL).
                RoomAnswer(from, new GDict { { "t", "rno" }, { "from", MyId }, { "code", RoomCode }, { "full", true } }, an);
                return;
            }
            if (!SameNumbers(d))
            {
                // Another build's gun numbers (no "wv": every build up to 1.13.0; or another one): its match with
                // this room's players would never start (the handshake, same_numbers), so it is not let in, before
                // anyone's START and while a PAID CUSTOM room's fee still comes back (its game calls the join off:
                // ROOM IS FULL; this version's reads ANOTHER VERSION from the "wv").
                RoomAnswer(from, AnswerWv(new GDict { { "t", "rno" }, { "from", MyId }, { "code", RoomCode }, { "full", true } }, saysWv), an);
                return;
            }
            bool slots = InRoom();
            if (slots && !RoomLetIn(from))
            {
                RoomAnswer(from, AnswerWv(new GDict { { "t", "rno" }, { "from", MyId }, { "code", RoomCode }, { "full", true } }, saysWv), an);
                return;
            }
            if (slots)
                LetIn(from, pk);
            bool newReader = GV.IsNum(d.Get("hv"));
            if (slots && newReader)
            {
                // (this version's player: what it says in the room counts only with its "sg" under this key,
                // _on_group; an older player's, without "hv", as before)
                GDict signers = Grp.Get("signers") as GDict ?? new GDict();
                signers[from] = pk;
                Grp["signers"] = signers;
            }
            if (!slots && !RoomGuest.IsEmpty() && GV.Str(RoomGuest.Get("id", "")) != from)
                return;                      // the room is full (1 vs 1)
            string who = d.Get("name") is string name && game != null ? game.CleanName(name) : "";
            string b = SaveTables.BundleInfoId(d.Get("bundle") as string ?? "default");
            Peers[from] = new GDict { { "name", who != "" ? who : "PLAYER" }, { "bundle", b }, { "pk", pk }, { "seen", clock.TicksMs } };
            bool fresh = false;
            if (!slots || (GV.Int(Group.Get("size", 1L)) == 1 && RoomGuest.IsEmpty()))
            {
                fresh = RoomGuest.IsEmpty();
                RoomGuest = new GDict { { "id", from }, { "name", who != "" ? who : "PLAYER" } };   // (the 1 vs 1's other player)
            }
            var msg = new GDict { { "t", "rin" }, { "from", MyId }, { "code", RoomCode } };
            if (slots)
            {
                // [C#] Also one who is in the roster still: his game was ended and he joins again. Only what this host signs after
                // its YES ("hn") counts with him, so the roster, which is the same for the others, is signed anew.
                if (GroupHas(from))
                    Grp.Erase("ct");
                msg = RoomYes(pk, key, newReader);
            }
            RoomAnswer(from, AnswerWv(msg, true), an);
            if (fresh)
                RoomChanged?.Invoke();
        }

        /// cloud.gd _answer_wv: a host's answer with its gun numbers ("wv": Weapons.NUMBERS_V) when its asker said its
        /// own: signed with the answer (room_answer_text), so no copy on the way can change it.
        public static GDict AnswerWv(GDict msg, bool saysWv)
        {
            if (saysWv)
                msg["wv"] = NumbersV();
            return msg;
        }

        /// cloud.gd room_yes: the host's YES to a player it lets into its room's group: the group's keys RSA-wrapped
        /// for the player's key ("sec"), tagged with the password's key ("rt"); for a player of this version (its ask
        /// said "hv") also this host's message counter now ("hn"), signed with the answer (room_answer_text): a
        /// message the host sent before is then not taken from the relay again (_room_enter: nothing older than "hn"
        /// counts there). A 1.10.x / 1.11.0 player asks without "hv".
        public GDict RoomYes(string toPk, byte[] key, bool newReader)
        {
            var msg = new GDict { { "t", "rin" }, { "from", MyId }, { "code", RoomCode } };
            string sec = RoomSec(toPk);
            if (sec != "")
            {
                msg["sec"] = sec;
                msg["rt"] = RoomTag(key, "rin" + sec, MyId);
                if (newReader)
                    msg["hn"] = GV.Int(Grp.Get("seq", 0L));
            }
            return msg;
        }

        /// cloud.gd _room_key: the room password's key (stretched a little: it is only a few digits).
        public static byte[] RoomKey(string code, string pin)
        {
            byte[] k = GStr.Sha256Buffer("lonewolfarena-room|" + code + "|" + pin);
            byte[] c = GStr.Utf8(code);
            for (int i = 0; i < 2000; i++)
                k = GCrypto.HmacDigest(HashType.Sha256, k, c);
            return k;
        }

        /// cloud.gd _room_tag (an empty key, as an empty message, makes no tag: "").
        public static string RoomTag(byte[] key, string what, string sender) =>
            GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, key ?? Array.Empty<byte>(), GStr.Utf8(what + sender)));

        /// cloud.gd rules_from: a room's rules from untrusted data: known keys only, values in range (RoomRules.sanitize:
        /// today's four keys as before, and this build's other rules). _on_inbox reads with it the rules the host of the
        /// room this phone joined starts the match with (an older host sends only its four); _open_room keeps its
        /// room's with it.
        public static GDict RulesFrom(object v) => Core.Rules.RoomRules.Sanitize(v);

        /// cloud.gd room_rules_now: the rules of the room this phone is in: its own room's, or the one it joined ({}
        /// out of a room).
        public GDict RoomRulesNow()
        {
            if (!InRoom())
                return new GDict();
            return GV.Str(Group.Get("leader", "")) == MyId ? RoomRules : JoinedRules;
        }

        /// cloud.gd same_numbers ("the room (end-to-end encrypted)", 4146): whether a message comes from a build with
        /// this one's gun numbers: its "wv" is Weapons.NUMBERS_V (builds up to 1.13.0 say none). Two builds with other
        /// numbers never play each other.
        public static bool SameNumbers(GDict d)
        {
            object v = d.Get("wv");
            return GV.IsNum(v) && GV.Int(v) == NumbersV();
        }

        /// cloud.gd joining_code: the ID of the room this phone asks to join or is in as a player ("" when none).
        public string JoiningCode() => GV.Str(Join.Get("code", ""));

        /// cloud.gd room_started_code: the ID of the room whose START reached this phone as a player while its match is
        /// on its way: the join that START came for, or the room its host closed for that match a moment ago (room_keep's
        /// 10 s window); "" otherwise. A PAID CUSTOM room's challenge stays this match's meanwhile (ServerApi).
        public string RoomStartedCode()
        {
            if (GV.Truthy(Join.Get("started", false)))
                return GV.Str(Join.Get("code", ""));
            GDict j = LeftRoom.Get("j", new GDict()) as GDict ?? new GDict();
            if (GV.Truthy(j.Get("started", false)) && clock.TicksMs - GV.Int(LeftRoom.Get("ms", 0L)) < 10000)
                return GV.Str(j.Get("code", ""));
            return "";
        }

        /// cloud.gd join_card: the host this join is tied to, as join_room takes it ({"id", "pk", "code", "sv"}; {} when
        /// none: TRY ANOTHER PASSWORD asks the same host again).
        public GDict JoinCard()
        {
            if (GV.Str(Join.Get("host", "")) == "")
                return new GDict();
            return new GDict { ["id"] = GV.Str(Join.Get("host", "")), ["pk"] = GV.Str(Join.Get("pk", "")),
                ["code"] = GV.Str(Join.Get("code", "")), ["sv"] = NetRooms.SIGNS };
        }

        // ---------------------------------------------------------------- the port's helpers

        /// Weapons.NUMBERS_V (weapons.gd on main: 2), the gun numbers a room's answers and roster say ("wv"): the
        /// online lane's MatchProtocol.Numbers, the number the match server's HELLO carries (the top).
        public static long NumbersV() => global::WolfArena.Net.Protocol.Match.MatchProtocol.Numbers;

        /// OS.has_feature("template"): an exported game. [C#: a player build; never the Unity Editor or dotnet.]
        static bool ExportedBuild()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            return false;
#else
            return true;
#endif
        }

        /// String(Game.profile.name) as the room's card says it (NetRooms.my_fields): GameState.ProfileToShare()'s
        /// (carry-over rule 1); "" for a Cloud without a GameState.
        internal string ShareName() => game != null ? GV.Str(game.ProfileToShare().Get("name", "")) : "";

        /// What NetRooms.Process compares each frame to see that the profile's name may have changed (the object the
        /// profile holds: a new name is a new object), without making the card. null without a GameState.
        internal object ProfileNameStamp() => game?.Profile.Get("name");

        /// The other input of ShareName (ProfileToShare's rule: the name as it is while the profile verified, else
        /// cleaned): NetRooms.Process compares it each frame with ProfileNameStamp. True without a GameState.
        internal bool ProfileVerifiedStamp() => game == null || game.ProfileVerified;
    }
}
