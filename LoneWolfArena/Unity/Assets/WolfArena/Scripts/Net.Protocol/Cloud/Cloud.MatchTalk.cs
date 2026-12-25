// sp-talk lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchTalk.cs, assembly WolfArena.Net.Protocol (engine-free).
// THE TALK ROOM OF A MATCH ON THE MATCH SERVER (Game/Online/OnlineTalk.cs's IMatchTalkRoom, the Cloud's side). The Godot
// game's online matches ran phone to phone in a relay match room, so its talk went there; the match server runs Unity's
// (OWNER CHANGE of 5 Dec 22:40) and shares no room between the phones, so the talk takes one of its own: Godot's
// all-human match room (cloud.gd's session_multi, "the all-human match" and "who sent it" sections) entered for the talk
// alone. Ported by name from cloud.gd, as far as the talk goes:
//   _multi_enter + _multi_start   EnterMatchTalk: the session in the relay room ROOT/r/<room> at once, with no host, no
//                                 fighters' states, no events, no resume file and no direct paths (the match server
//                                 carries all of that); no session_started (the match is up already: a listening lobby
//                                 or results screen would load a 1 vs 1)
//   _on_multi, _multi_take        OnMulti, MultiTake: the talk's kinds only ("chat", "tc", "qc", "tq", "stk", "tm",
//                                 "vp", "vk", "vo", "vg"; Unity's "ac", "ao" and "ak": Cloud.MatchTalk.All.cs); "join",
//                                 "joined", "ka", "pi", "po", "st", "dh", "dc" and "ev"
//                                 (a "bye" too: the match server's ROSTER says who LEFT) are not this room's
//                                 while the match runs; at its end "ev" carries the rematch and who left the session
//                                 (Cloud.MatchTalk.Rematch.cs)
//   _on_multi_voice               OnMultiVoice
//   the pair keys (S-07)          Mk, MkText, MkBody, MkTick, MkSend, MkMemberPk, MkOn, MkTag, MkTagOk, MultiHold,
//                                 MultiRelease: no member speaks in another's name (everyone in the room holds its keys)
//   _check_members                CheckMembers: what it does with the held packets (the rest is the match server's)
//   _multi_reset                  MultiReset (the session's fields; the group's status is the lobby's, sp-start's)
// WHAT IS NEW (Unity only, the match server's doing): the match server's ROSTER names no player id (owner question), so
// the ids come from the phones: each one CLAIMS its own seat in the room, {"k": "seat", "s": slot, "pk": its public
// key, "has": the seats whose ids it holds, "sg": its signature over SeatText}, signed with its identity key (the id
// is the hash of that key: nobody claims with another's id). A seat claimed by two ids is CONTESTED: neither counts,
// and this phone's GROUP key is made again for the teammates left. Claims go out once this phone's seat is known (its
// first ROSTER), every CLAIM_EVERY_MS while some live seat's id is missing in the first CLAIM_FOR_MS from then, once
// after every new link to the relay, and as an answer (CLAIM_ANSWER_MS at most) to a claim whose "has" lacks this
// phone's seat. The pair keys' tags are laid out by SEAT (the match server's seats: every ROSTER lists the match's
// fixed seats, so the layout is the same on every phone once its first ROSTER came; an entry before it, a WELCOME read
// a frame earlier, says and tags nothing until then), not by Godot's sorted ids (learnt one by one here).
// WHAT A CLAIM CANNOT PROVE is the seat: every player of the match, on either team, can make the room's name and keys
// from the server room id, so a cheat can (a) claim a seat before its own phone does: that team's phones take it for a
// teammate and give it their GROUP keys (it reads their TEAM lines and markers and hears their team voice), or (b)
// claim an honest player's seat after it: the seat is CONTESTED for the rest of the match, so that honest player drops
// out of its team's talk (its teammates' GROUP keys are made again without it) and its id is gone from the seat (no
// REPORT, ADD FRIEND or RECENT for it). needs_integrator: the match server's ROSTER names each seat's account (its
// ticket's "p"); then a claim must match it and neither (a) nor (b) works. Each phone's GROUP key reaches a teammate
// whatever order the claims and keys arrive in: a phone that learns a new teammate says its "vp" (TalkAskKeys), and the
// teammate gives its GROUP key again, now to a phone that knows it. The counter starts
// at the wall clock's ms, so a phone back in the room after an app restart counts on past its old counters (Godot's
// session file kept the counter instead). The session's roster (session_roster) holds this phone's seat and each seat
// whose id is claimed and not contested, as cloud.gd's dictionaries {"slot", "id", "name", "bundle", "team", "left"}.
// WHO HEARS WHAT: Core.Rules' TalkReach. While STRANGERS is off (until the owner answers Q15) no plain "chat", "qc", "stk"
// or "vo" goes out or is taken; the team's kinds, sealed under each sender's GROUP key, stay; talk to everyone goes only
// while no stranger plays, sealed under each sender's ALL key (Cloud.MatchTalk.All.cs).
// A seat LEFT for good (the ROSTER; a KICK puts a cheater's seat there too) is no mate for the GROUP key: the teammates
// left make theirs again, so the one put out cannot open the team's talk. A claim makes the claimer's pair key at once
// (MkKeyFor): every packet this phone sends from then on carries its tag (one sent before the next "mk" waits in the
// claimer's hold, where an untagged one would be dropped as another member's speaking in this phone's name).
// Per frame (TickMatchTalk, CheckMembers and the HUD's reads: MatchTalkIdOf, VoiceMate, VoiceMates, TeamLineMates)
// nothing is allocated but a claim or a pair-key message as one goes out.
// Tests: CloudMatchTalkTests (three phones on MemRelay: ids, TEAM lines, markers, voice, strangers, forgeries, contested
// seats, a seat LEFT and a teammate put out, the frame's reads, the match room topic's two handlers).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol
{
    /// <summary>The talk room's own timings (Unity only; see Cloud.MatchTalk.cs's head).</summary>
    public static class MatchTalkRoom
    {
        /// <summary>The seat claim's kind in the room.</summary>
        public const string SEAT = "seat";
        /// <summary>A phone that still misses a seat's id claims its own again this often ... (ms)</summary>
        public const long CLAIM_EVERY_MS = Cloud.MK_EVERY_MS;
        /// <summary>... in its first so long in the room (ms).</summary>
        public const long CLAIM_FOR_MS = Cloud.MK_FOR_MS;
        /// <summary>An answer (a new member, one that asks, a new link) goes at most this often (ms).</summary>
        public const long CLAIM_ANSWER_MS = 500;

        /// <summary>What a seat claim signs: the room, the claimer, the packet's counter and the seat.</summary>
        public static string SeatText(string room, string from, long n, long slot) =>
            "seat|" + room + "|" + from + "|" + n.ToString(CultureInfo.InvariantCulture) + "|" + slot.ToString(CultureInfo.InvariantCulture);

        /// <summary>-1, boxed once (a dictionary's default: Get(key, def) with a literal boxes one each call).</summary>
        internal static readonly object NoSlot = -1L;

        static readonly string[] slotKeys = MakeSlotKeys();

        static string[] MakeSlotKeys()
        {
            var keys = new string[256];
            for (int i = 0; i < keys.Length; i++)
                keys[i] = i.ToString(CultureInfo.InvariantCulture);
            return keys;
        }

        /// <summary>A slot as a dictionary key (GV.Str of the number), with no new string for the 256 a byte holds.</summary>
        internal static string SlotKey(long slot) => slot >= 0 && slot < 256 ? slotKeys[slot] : GV.Str(slot);

        /// <summary>Whether two layouts list the same slots in the same order (null: none).</summary>
        internal static bool SameOrder(List<object> a, List<object> b)
        {
            if (a == null || b == null || a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (GV.Int(a[i]) != GV.Int(b[i]))
                    return false;
            }
            return true;
        }

        /// <summary>The seats' slots, each once, in order: the pair keys' tags' layout.</summary>
        internal static List<object> SlotOrder(List<object> seats)
        {
            var slots = new List<long>();
            foreach (object o in seats)
            {
                long s = GV.Int(((GDict)o)["slot"]);
                if (!slots.Contains(s))
                    slots.Add(s);
            }
            slots.Sort();
            var order = new List<object>(slots.Count);
            foreach (long s in slots)
                order.Add(s);
            return order;
        }
    }

    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- entering and leaving

        /// Whether this phone's session is the talk room of a match on the match server (EnterMatchTalk).
        public bool InMatchTalk() => SessionMulti && Multi.Get("talk") is bool t && t;

        /// (_multi_enter + _multi_start) The session in the talk room `room` (ROOT/r/room) sealed with `aes` and `mac`,
        /// `size` a team's players, `seats` the match's seats {"slot", "id", "name", "bundle", "team", "left"} (this
        /// phone's id on its own seat): entered and started at once (see the file's head).
        public void EnterMatchTalk(string room, byte[] aes, byte[] mac, long size, List<object> seats)
        {
            if (InSession)
                EndSession("left");
            ClearResume();
            // (if seeking: seek_stop(): QUICK MATCH's search is not ported, seeking stays false)
            if (Room != "")
                LeaveRoom();
            SessionMulti = true;
            // (numbers_clash = "": no such field on this branch, TODO(relay))
            SessionHostId = "";
            IsHost = false;
            SessionRules = new GDict();               // (room_rules_now(): the match server's room plays by its own)
            SessionTeam = new GDict { ["size"] = size, ["coop"] = false };
            long now = clock.TicksMs;
            Multi = new GDict
            {
                ["ids"] = new GDict(), ["seq"] = new GDict(), ["heard"] = new GDict(), ["live"] = new GDict(), ["ka"] = new GDict(),
                ["joined"] = new GDict(), ["left"] = new GDict(), ["state_t"] = new GDict(), ["t0"] = now,
                // (the talk room's own, see the file's head)
                ["talk"] = true, ["seats"] = new List<object>(), ["claims"] = new GDict(), ["contested"] = new GDict(),
                ["mine"] = -1L, ["seat_t"] = -1L, ["claim_t"] = -100000L, ["claim_dirty"] = true, ["vp_due"] = false,
                ["vp_t"] = -100000L,
            };
            Opponent = new GDict();
            Room = room ?? "";
            Aes = aes ?? Array.Empty<byte>();
            Mac = mac ?? Array.Empty<byte>();
            Seq = clock.UnixMs;                       // (a phone back after an app restart counts on past its old counters)
            TheirSeq = -1;
            JoinT = 0.0;
            LastHeard = now;
            if (Room != "")
                Subscribe(ROOT + "/r/" + Room);
            // _multi_start
            InSession = true;
            ResetAway();
            AcceptMs = 0;
            SessionMs = now;
            KeepT = 0.0;
            PeerRtt = -1;
            PeerPingT = 0.0;
            PeerPings.Clear();
            LastState = new List<object>();
            ChatIn = new List<object> { 2.0, now };
            ChatOutMs = 0;
            Queue.Clear();
            // (_direct_end(): the direct path is not ported, Direct stays null; its flags as StartSession clears them)
            DirectPeer = false;
            DirectVoice = false;
            StateInT = -1;
            RelayStatesOut = 0;
            RelayStatesIn = 0;
            ResumeOff = false;
            Resumed = false;
            ResumeNote = new GDict();
            InMatchUnix = clock.UnixTime;
            // (_save_resume(): no session file: the match server keeps the match; _pairs_begin(): no direct paths)
            DeclineWaiting();
            AkReset();                                // (talk to everyone: Cloud.MatchTalk.All.cs)
            MatchTalkRoster(seats);
        }

        /// The match's seats again (a ROSTER): who sits where, and who LEFT for good (_multi.left); the session's roster
        /// made again from them and the claims heard. This phone's seat: the one marked "me" (OnlineTalk), or the one
        /// with its id.
        public void MatchTalkRoster(List<object> seats)
        {
            if (!InMatchTalk())
                return;
            var kept = new List<object>();
            long mine = -1;
            if (seats != null)
            {
                foreach (object o in seats)
                {
                    if (!(o is GDict e) || !GV.IsNum(e.Get("slot")))
                        continue;
                    kept.Add(e.Duplicate());
                    if (GV.Truthy(e.Get("me", false)) || (MyId != "" && GV.Str(e.Get("id", "")) == MyId))
                        mine = GV.Int(e["slot"]);       // (OnlineTalk's "me": this phone's seat, its id or not)
                }
            }
            if (kept.Count == 0 && Multi.Get("seats") is List<object> had && had.Count > 0)
                return;                                 // (no seat at all: no ROSTER of the match server says that)
            Multi["seats"] = kept;
            Multi["mine"] = mine;
            if (mine >= 0 && GV.Int(Multi.Get("seat_t", MatchTalkRoom.NoSlot)) < 0)
                Multi["seat_t"] = clock.TicksMs;        // (this phone's seat known: its claims go from now)
            // the tags' layout: every seat, by slot. It follows the seats until they are there (an entry before the first
            // ROSTER had none: a layout fixed empty then tagged nothing and took no tag, for the whole match); every ROSTER
            // lists the same fixed seats to every phone, so it moves at most once, from none to the match's seats
            List<object> order = MatchTalkRoom.SlotOrder(kept);
            Multi["order"] = order;
            if (Multi.Get("mk") is GDict mk && !MatchTalkRoom.SameOrder(mk.Get("order") as List<object>, order))
                mk["order"] = order;
            TalkRosterBuild();
        }

        /// Out of the talk room for good: end_session("left") (its "bye" in the room, the room left, the session's fields
        /// cleared). Nothing while this phone is in no talk room.
        public void LeaveMatchTalk()
        {
            if (InMatchTalk())
                EndSession("left");
        }

        /// The id claimed on seat `slot` ("" none yet, contested, or this phone's own seat while it has no id).
        public string MatchTalkIdOf(long slot)
        {
            if (!InMatchTalk())
                return "";
            foreach (object o in SessionRoster)
            {
                if (o is GDict e && GV.IsNum(e.Get("slot")) && GV.Int(e.Get("slot")) == slot)
                    return GV.Str(e.Get("id", ""));
            }
            return "";
        }

        /// voice_buttons.gd channel_players' "group" branch: group_members() without this phone's own entry ("me"), each
        /// (id, name) in the group's order, into `into` (cleared first). No dictionary is made (GroupMembers makes one per
        /// member): NetVoice.GroupMates, which the match HUD asks every frame.
        public void GroupMatesInto(List<KeyValuePair<string, string>> into)
        {
            if (into == null)
                return;
            into.Clear();
            if (Group.IsEmpty() || !(Group.Get("members") is List<object> members))
                return;
            for (int i = 0; i < members.Count; i++)
            {
                if (!(members[i] is GDict m))
                    continue;
                string id = GV.Str(m.Get("id", ""));
                if (id == MyId)
                    continue;                         // (not bool(m.me))
                into.Add(new KeyValuePair<string, string>(id, GV.Str(m.Get("name", ""))));
            }
        }

        /// (_multi_reset) The all-human session's fields, cleared. [The group's status ("starting", "in_match" back to
        /// "idle"): Godot's for its relay match; a match on the match server is the lobby's to follow (sp-start).]
        internal void MultiReset()
        {
            SessionMulti = false;
            SessionRoster = new List<object>();
            SessionHostId = "";
            Multi = new GDict();
            AkReset();
        }

        // ---------------------------------------------------------------- the seats' ids (Unity only)

        // the seat dictionary of `slot` in the match's seats (null: no such seat)
        GDict SeatOf(long slot)
        {
            if (!(Multi.Get("seats") is List<object> seats))
                return null;
            foreach (object o in seats)
            {
                if (o is GDict e && GV.Int(e["slot"]) == slot)
                    return e;
            }
            return null;
        }

        /// session_roster again: this phone's seat and every seat with a claimed id that is not contested; _multi.ids
        /// (id -> slot) and _multi.left with it. A teammate no more (its seat contested, or LEFT for good on the match
        /// server's ROSTER, which a KICK puts there too): this phone's GROUP key is made again for the teammates left
        /// (_vk_sync), so the one that lost the seat, or a cheater the match server put out, cannot open what comes next.
        void TalkRosterBuild()
        {
            var roster = new List<object>();
            var ids = (GDict)Multi["ids"];
            var left = (GDict)Multi["left"];
            var claims = (GDict)Multi["claims"];
            ids.Clear();
            long mine = GV.Int(Multi["mine"]);
            foreach (object o in (List<object>)Multi["seats"])
            {
                var e = (GDict)o;
                long slot = GV.Int(e["slot"]);
                string id = slot == mine ? MyId : GV.Str(claims.Get(MatchTalkRoom.SlotKey(slot), ""));
                if (id == "")
                    continue;
                var entry = e.Duplicate();
                entry["id"] = id;
                entry["slot"] = slot;
                roster.Add(entry);
                ids[id] = slot;
                if (GV.Truthy(e.Get("left")) && id != MyId)
                    left[id] = true;
            }
            SessionRoster = roster;
            AkRosterChanged();                        // (and this phone's ALL key: Cloud.MatchTalk.All.cs)
            if (Vk.Get("mates") is GDict given && !given.IsEmpty() && GV.Str(Vk.Get("ch", "")) == VkChannel())
            {
                foreach (string id in given.Keys())
                {
                    if (!VoiceMate(id) || left.Has(id))
                    {
                        VkSync();                     // (fresh: a teammate is one no more, or LEFT for good: a KICK too)
                        break;
                    }
                }
            }
        }

        // whether a live seat (not this phone's, not LEFT, not contested) has no id yet
        bool TalkAsks()
        {
            if (!(Multi.Get("seats") is List<object> seats) || !(Multi.Get("claims") is GDict claims)
                || !(Multi.Get("contested") is GDict contested))
                return false;
            long mine = GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot));
            for (int i = 0; i < seats.Count; i++)
            {
                var e = (GDict)seats[i];
                long slot = GV.Int(e["slot"]);
                if (slot == mine || GV.Truthy(e.Get("left")))
                    continue;
                string key = MatchTalkRoom.SlotKey(slot);
                if (!claims.Has(key) && !contested.Has(key))
                    return true;
            }
            return false;
        }

        /// This phone's claim of its seat (see the file's head), with the seats whose ids it holds ("has").
        void SendSeatClaim(long now)
        {
            long mine = GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot));
            if (mine < 0 || Key == null || MyId == "" || PkPem == "")
                return;                               // (nothing to claim yet: it stays due)
            Multi["claim_t"] = now;
            Multi["claim_dirty"] = false;
            var has = new List<object>();
            foreach (string key in ((GDict)Multi["claims"]).Keys())
                has.Add(GV.Int(key));
            long n = Seq + 1;                         // (the counter _room_packet gives it)
            RoomSend(new GDict
            {
                ["k"] = MatchTalkRoom.SEAT, ["s"] = mine, ["pk"] = PkPem, ["has"] = has,
                ["sg"] = Sign(MatchTalkRoom.SeatText(Room, MyId, n, mine)),
            });
        }

        // whether a claim's "has" holds this phone's seat
        bool ClaimHasMine(GDict d)
        {
            long mine = GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot));
            if (mine < 0 || !(d.Get("has") is List<object> has))
                return true;                          // (nothing of this phone's to give)
            for (int i = 0; i < has.Count && i < 256; i++)
            {
                if (GV.IsNum(has[i]) && GV.Int(has[i]) == mine)
                    return true;
            }
            return false;
        }

        /// A seat claim (before the room knows the sender: how its id becomes known). A new id is taken only with its key
        /// (its hash is the id) and its signature over the claim's room, sender, counter and seat, within a budget of
        /// checks (per member and for all, as _mk_on's); an id claims one seat; a seat claimed by two ids is contested.
        /// A claim (new or known) that does not hold this phone's seat gets this phone's claim (CLAIM_ANSWER_MS at most).
        /// True when a new member was taken.
        internal bool TalkSeatOn(GDict d, string f, long n)
        {
            object s = d.Get("s");
            if (!GV.IsNum(s) || !(d.Get("pk") is string pem) || !(d.Get("sg") is string sig))
                return false;
            long slot = GV.Int(s);
            long mine = GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot));
            if (SeatOf(slot) == null || slot == mine)
                return false;                         // (no such seat, or this phone's own)
            var ids = (GDict)Multi["ids"];
            var claims = (GDict)Multi["claims"];
            var contested = (GDict)Multi["contested"];
            string key = MatchTalkRoom.SlotKey(slot);
            if (ids.Has(f))
            {
                if (GV.Int(ids[f]) == slot && !ClaimHasMine(d))
                    Multi["claim_dirty"] = true;      // (it misses this phone's id: its claim goes again)
                if (n > GV.Int(((GDict)Multi["seq"]).Get(f, MatchTalkRoom.NoSlot)))
                    TalkBack(f);                      // (a "bye" of its own came before: Cloud.MatchTalk.Rematch.cs)
                return false;
            }
            if (contested.Has(key))
                return false;
            if (GStr.Left(GStr.Sha256Text(pem), 32) != f || !KeyTextOk(pem) || !Bucket("seat" + f, 2.0, 6.0)
                || !Bucket("seatA", 16.0, 32.0) || !VerifySigned(pem, MatchTalkRoom.SeatText(Room, f, n, slot), sig))
                return false;
            string had = GV.Str(claims.Get(key, ""));
            if (had != "" && had != f)
            {
                claims.Erase(key);                    // (two ids for one seat: neither is believed)
                contested[key] = true;
                TalkRosterBuild();
                return false;
            }
            if (claims.Has(key))
                return false;
            foreach (string other in claims.Keys())
            {
                if (GV.Str(claims[other]) == f)
                    return false;                     // (one id, one seat: the first it claimed)
            }
            claims[key] = f;
            GDict mk = Mk();
            ((GDict)mk["pk"])[f] = pem;               // (its key, proven: the pair keys and the hold know it signs)
            MkKeyFor(mk, f);                          // (this phone's pair key for it, made now: what goes out is tagged for it)
            mk["dirty"] = true;                       // (and goes in this phone's next "mk")
            string ch = VkChannel();
            if (GV.Str(Vpks.Get("ch", "")) != ch)
                Vpks = new GDict { ["ch"] = ch };
            Vpks[f] = pem;                            // (as its "vp" would: this phone's GROUP key can go to it)
            long now = clock.TicksMs;
            ((GDict)Multi["seq"])[f] = n;
            ((GDict)Multi["heard"])[f] = now;
            ((GDict)Multi["live"])[f] = now;
            if (!ClaimHasMine(d))
                Multi["claim_dirty"] = true;          // (a new member that does not have this phone's claim yet)
            TalkRosterBuild();
            if (VoiceMate(f))
            {
                GDict keyBefore = Vk;
                VkSync();                             // (a teammate gets this phone's GROUP key: TEAM lines open at once)
                if (ReferenceEquals(keyBefore, Vk))
                    Multi["vp_due"] = true;           // (no new GROUP key, so no "vp" went: TalkAskKeys says it)
            }
            else if (GroupHas(f))
            {
                Multi["vp_due"] = true;               // (a group mate on the other team: its ALL key again, Cloud.MatchTalk.All.cs)
            }
            return true;
        }

        /// The link to the relay is new (its CONNACK, the room subscribed again): what went out meanwhile was lost, so this
        /// phone's claim and pair keys go again.
        internal void TalkLinked()
        {
            if (!InMatchTalk())
                return;
            Multi["claim_dirty"] = true;
            if (Multi.Get("mk") is GDict mk)
                mk["dirty"] = true;
        }

        // ---------------------------------------------------------------- the frame

        /// Every frame while connected (TickRoom), in the talk room: this phone's claim and its pair keys when due.
        /// Allocates nothing unless one goes out.
        internal void TickMatchTalk(long now)
        {
            if (!InSession || !InMatchTalk())
                return;
            long seatT = GV.Int(Multi.Get("seat_t", MatchTalkRoom.NoSlot));
            if (seatT < 0 || GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot)) < 0)
                return;                               // (this phone's seat not known yet: nothing to claim, nothing to tag)
            long since = now - GV.Int(Multi.Get("claim_t", MatchTalkRoom.NoSlot));
            bool dirty = Multi.Get("claim_dirty") is bool cd && cd;
            if ((dirty && since >= MatchTalkRoom.CLAIM_ANSWER_MS)
                || (since >= MatchTalkRoom.CLAIM_EVERY_MS && now - seatT <= MatchTalkRoom.CLAIM_FOR_MS && TalkAsks()))
                SendSeatClaim(now);
            TalkAskKeys(now);
            AkTick(now);                              // (talk to everyone with no stranger: Cloud.MatchTalk.All.cs)
            MkTick(now);
        }

        /// A new teammate learnt (its seat claim) while this phone's GROUP key stayed: this phone's "vp" (at most one every
        /// CLAIM_ANSWER_MS), so the teammate gives its GROUP key again (_vk_on: "vp" erases what it gave). The one it gave
        /// as this phone's claim reached it can have come before the teammate's own claim here, which drops it (OnMulti:
        /// nobody's packet counts before its claim), and nothing would give it again. Godot knows every id at _multi_start.
        void TalkAskKeys(long now)
        {
            if (!(Multi.Get("vp_due") is bool due) || !due || now - GV.Int(Multi.Get("vp_t", MatchTalkRoom.NoSlot)) < MatchTalkRoom.CLAIM_ANSWER_MS)
                return;
            Multi["vp_due"] = false;
            Multi["vp_t"] = now;
            VkOut(new GDict { ["k"] = "vp", ["pk"] = PkPem });
        }

        /// (_check_members) Every frame in an all-human match. The talk room's part: a member's held packets once its
        /// key for this phone has not come within BYE_WAIT_MS (_multi_release). Who is AWAY or LEFT is the match server's.
        internal void CheckMembers(long now)
        {
            if (!InMatchTalk() || !(Multi.Get("hold") is GDict hold) || hold.IsEmpty())
                return;
            foreach (string id in hold.Keys())
            {
                if (hold.Get(id) is GDict h && now - GV.Int(h["ms"]) >= BYE_WAIT_MS)
                    MultiRelease(id);             // (its key for this phone never came: it counts as before)
            }
        }

        // ---------------------------------------------------------------- the room's packets (cloud.gd 7391-7520)

        /// (_on_multi) A packet of the talk room, opened: a seat claim first; then only from a member whose id the room
        /// knows, not LEFT, not blocked; with that member's tag once its pair key is here (held meanwhile, S-07); each
        /// counter once; at most MULTI_RATE a second from one member.
        internal void OnMulti(GDict d)
        {
            if (!InMatchTalk())
                return;
            string f = GV.Str(d["f"]);
            if (f == MyId || f == "")
                return;
            object nv = d.Get("n");
            long n = GV.IsNum(nv) ? GV.Int(nv) : 0;  // (_unseal: a number, or none: 0)
            string k = GV.Str(d.Get("k", ""));
            if (k == MatchTalkRoom.SEAT)
            {
                TalkSeatOn(d, f, n);
                return;
            }
            if (!((GDict)Multi["ids"]).Has(f) || (game != null && game.IsBlocked(f)))
                return;
            if (((GDict)Multi["left"]).Has(f) && !(k == "ev" && TalkIsOver()))
                return;                               // (LEFT; its "rm" and "bye" at the match's end: Cloud.MatchTalk.Rematch.cs)
            if (k == "mk")
            {
                MkOn(d, f, n);                        // (before the counter: its signature sets the sender's counter)
                return;
            }
            var kin = (GDict)Mk()["kin"];
            if (kin.Has(f) && !MkTagOk(d, f, n, kin[f] as byte[]))
                return;                               // not from f: another member of the match speaking in its name
            if (!kin.Has(f) && MultiHold(d, f, n))
                return;                               // (S-07: it waits for f's pair key, before the counter moves)
            var seq = (GDict)Multi["seq"];
            if (n <= (seq.Has(f) ? GV.Int(seq[f]) : -1))
                return;                               // replayed
            if (!Bucket("m" + f, MULTI_RATE, MULTI_RATE))
                return;
            seq[f] = n;
            MultiTake(d, f);
        }

        /// (_multi_take) What a talk room's packet says, once it passed OnMulti's tests (or, held, MultiRelease's).
        internal void MultiTake(GDict d, string f)
        {
            long now = clock.TicksMs;
            ((GDict)Multi["heard"])[f] = now;
            string kind = TalkKind(d, GV.Str(d.Get("k", "")));
            if (!IsLoadKind(kind))
                ((GDict)Multi["live"])[f] = now;
            bool strangers = !AllSealed();            // (TalkReach: plain talk to everyone off until Q15)
            bool sealedAll = false;
            if (kind == "ac")
            {
                // talk to everyone with no stranger playing, sealed under the sender's ALL key (Cloud.MatchTalk.All.cs):
                // the "chat" packet Godot would have sent, as Godot takes it
                GDict line = AllLine(d, f);
                if (line == null)
                    return;
                d = line;
                kind = TalkKind(d, "chat");
                sealedAll = true;
            }
            switch (kind)
            {
                case "qc":
                case "stk":
                    if ((strangers || sealedAll) && InSession)   // (to everyone: TalkReach)
                        OnTalk(d, f);
                    break;
                case "tq":
                case "tm":
                    if (InSession)
                        OnTalk(d, f);
                    break;
                case "chat":
                case "tc":
                {
                    // ALL (plain: not while strangers' talk is off; sealed "ac": with no stranger playing), or a TEAM line
                    // ("tc": only a teammate's, opened with its GROUP key). Not from a player muted here.
                    if ((kind == "chat" && !strangers && !sealedAll) || Silenced(f))
                        return;
                    object x = kind == "chat" ? d.Get("x") : TeamLineOpen(d.Get("s"), f);
                    if (InSession && x is string text && ChatOn() && Bucket("c" + f, 1.0 / NetChat.RATE_S, 2.0))
                    {
                        string line = NetChat.Clean(GStr.Left(text, (int)(NetChat.MATCH_MAX * 4)), NetChat.MATCH_MAX);
                        if (line != "")
                        {
                            ChatReceived?.Invoke(line);
                            ChatFrom?.Invoke(line, f, kind == "tc");
                        }
                    }
                    break;
                }
                case EMOTE_KIND:
                    if (InSession)
                        OnEmote(d, f, false);         // (Cloud.Emotes.cs)
                    break;
                case "vp":
                case "vk":
                    if (InSession)
                        VkOn(d, f);
                    if (kind == "vp")
                        AkAsked(f);                   // (and this phone's ALL key goes to it again)
                    break;
                case "ak":
                    if (InSession)
                        AkOn(d, f);
                    break;
                case "vo":
                case "vg":
                case "ao":
                    OnMultiVoice(d, f);
                    break;
                case "ev":
                    TalkEvent(d, f);                  // (the rematch's "rm" and "bye": Cloud.MatchTalk.Rematch.cs)
                    break;
                // ("ka": heard, above; "join", "joined", "pi", "po", "st", "dh", "dc": the match server's, not the talk room's)
            }
        }

        /// (_on_multi_voice) A member's voice frame: "vo" to everyone (not while strangers' talk is off; "ao" sealed with no
        /// stranger playing: Cloud.MatchTalk.All.cs), "vg" to the
        /// sender's team only (under its GROUP key); with the SPEAKER on, never from a blocked player, at most
        /// NetVoice.MAX_FRAMES_S a second from one member, each a frame NetVoice can play.
        internal void OnMultiVoice(GDict d, string f)
        {
            string kind = GV.Str(d.Get("k", ""));
            bool strangers = !AllSealed();
            if (kind == "vo" && !strangers)
                return;
            bool all = kind == "vo" || kind == "ao";  // ("ao": to everyone with no stranger playing, sealed: Cloud.MatchTalk.All.cs)
            bool mate = VoiceMate(f);
            object a = kind == "vo" ? d.Get("au", d.Get("a")) : kind == "ao" ? AllFrame(d, f) : VkB64(d.Get("s"), f, mate);
            if (InSession && (all || kind == "vg") && a is string text && GStr.Length(text) <= NetVoice.MAX_B64
                && SpeakerModeNow() != NetVoice.OFF && (all || mate) && !(game != null && game.IsBlocked(f))
                && Bucket("v" + f, NetVoice.MAX_FRAMES_S, NetVoice.MAX_FRAMES_S))
            {
                byte[] frame = GStr.FromBase64(text);
                if (NetVoice.FrameOk(frame))
                    VoiceFrom?.Invoke(frame, f, mate);
            }
        }

        // ---------------------------------------------------------------- who sent it: the pair keys (cloud.gd 7212-7390)

        /// (_mk) This match's pair keys: "pk" the members' proven keys, "kin" the keys of their tags to this phone ("win":
        /// as they came wrapped), "kout" this phone's keys for them, "kw" those keys wrapped, "order" the tags' layout
        /// (the talk room's seats, by slot).
        internal GDict Mk()
        {
            if (!(Multi.Get("mk") is GDict mk))
            {
                if (!(Multi.Get("order") is List<object> order))
                    order = new List<object>();
                mk = new GDict
                {
                    ["pk"] = new GDict(), ["kin"] = new GDict(), ["win"] = new GDict(), ["kout"] = new GDict(), ["kw"] = new GDict(),
                    ["order"] = order, ["t"] = -100000L, ["t0"] = clock.TicksMs, ["dirty"] = true,
                };
                Multi["mk"] = mk;
            }
            return mk;
        }

        /// (mk_text) What a member's "mk" signs: the match room, the member, the packet's counter and the wraps.
        public static string MkText(string room, string from, long n, GDict w) =>
            "mk|" + room + "|" + from + "|" + n.ToString(CultureInfo.InvariantCulture) + "|" + GodotJson.Stringify(w);

        /// (mk_body) What a member's tags cover: the match room, the sender, the counter and the packet without "a", "f"
        /// and "n", as its JSON reads once parsed (`parsed`: it was; the same text on both phones).
        public static string MkBody(string room, string from, long n, GDict d, bool parsed)
        {
            GDict body = d.Duplicate();
            body.Erase("a");
            body.Erase("f");
            body.Erase("n");
            string text = parsed ? GodotJson.Stringify(body) : GodotJson.Stringify(GodotJson.ParseString(GodotJson.Stringify(body)));
            return room + "|" + from + "|" + n.ToString(CultureInfo.InvariantCulture) + "|" + text;
        }

        /// (_mk_tick) This phone's "mk" when something changed (a member's key learnt, a member back with new keys: at
        /// most two a second) and every MK_EVERY_MS in its first MK_FOR_MS (a packet sent before a member listened is
        /// lost).
        internal void MkTick(long now)
        {
            if (Key == null || Multi.IsEmpty() || MyId == "")
                return;
            GDict mk = Mk();
            bool dirty = mk.Get("dirty") is bool b && b;
            if (now - GV.Int(mk["t"]) < (dirty ? 500 : MK_EVERY_MS) || (!dirty && now - GV.Int(mk["t0"]) > MK_FOR_MS))
                return;
            mk["t"] = now;
            mk["dirty"] = false;
            MkSend();
        }

        /// (_mk_send) This phone's "mk": its key, and a pair key wrapped for every member whose key it knows (made once per
        /// member and match), signed with the counter this packet takes.
        internal void MkSend()
        {
            GDict mk = Mk();
            var kw = (GDict)mk["kw"];
            foreach (object slot in (List<object>)mk["order"])
            {
                string id = OrderId(slot);            // (Godot's sorted ids: the seats' members here)
                if (id != "" && id != MyId)
                    MkKeyFor(mk, id);
            }
            long n = Seq + 1;                         // (the counter _room_packet gives it)
            GDict w = kw.Duplicate();
            RoomSend(new GDict { ["k"] = "mk", ["pk"] = PkPem, ["w"] = w, ["mn"] = n, ["sg"] = Sign(MkText(Room, MyId, n, w)) });
        }

        /// (_mk_send's loop, one member) This phone's pair key for member `id` and its wrap under the member's key, made
        /// once per member and match; false while the member's key is not known. [Unity only: also called as a seat claim
        /// makes the member known (TalkSeatOn), so every packet this phone sends from then on carries the member's tag:
        /// one sent before this phone's next "mk" waits in the member's hold for it (MultiHold) and counts, where a
        /// packet with no tag for it would be dropped there as another member's speaking in this phone's name.]
        bool MkKeyFor(GDict mk, string id)
        {
            var kw = (GDict)mk["kw"];
            if (kw.Has(id))
                return true;
            string pem = MkMemberPk(id);
            var pub = new CryptoKey();
            if (pem == "" || pub.LoadFromString(pem, true) != CryptoKey.OK)
                return false;
            byte[] k = GCrypto.GenerateRandomBytes(32);
            ((GDict)mk["kout"])[id] = k;
            kw[id] = GStr.Base64(GCrypto.Encrypt(pub, k));
            return true;
        }

        /// (_mk_member_pk) A member's public key as this phone knows it: from its own "mk" (or its seat claim), its voice
        /// key, the lobby or its card; "" when none is proven to be the member's (its id is the hash of the key's text).
        internal string MkMemberPk(string id)
        {
            object[] known =
            {
                ((GDict)Mk()["pk"]).Get(id, ""), Vpks.Get(id, ""), (Peers.Get(id) as GDict)?.Get("pk", ""),
                (Directory.Get(id) as GDict)?.Get("pk", ""),
            };
            foreach (object pem in known)
            {
                if (pem is string text && text != "" && GStr.Left(GStr.Sha256Text(text), 32) == id && KeyTextOk(text))
                    return text;
            }
            return "";
        }

        /// (_mk_on) A member's "mk": cheap tests, a budget of signature checks (per member and for all), then the signature
        /// over its counter. Its wrap for this phone (decrypted only after the signature) is the key its tags here are
        /// checked with from now on; no wrap for this phone means its packets count unproven until it has.
        internal void MkOn(GDict d, string f, long n)
        {
            object w = d.Get("w");
            object pk = d.Get("pk");
            object mn = d.Get("mn");
            if (!(pk is string pem) || !(d.Get("sg") is string sg) || !(w is GDict wraps) || wraps.Count > MK_MAX_W
                || !GV.IsNum(mn) || GV.Int(mn) != n)
                return;
            foreach (object v in wraps.Values())
            {
                if (!(v is string sv) || GStr.Length(sv) > 400)
                    return;
            }
            GDict mk = Mk();
            var kin = (GDict)mk["kin"];
            object mine = wraps.Get(MyId);
            var seq = (GDict)Multi["seq"];
            if (kin.Has(f) && (n <= (seq.Has(f) ? GV.Int(seq[f]) : -1) || (mine is string m && m == GV.Str(((GDict)mk["win"]).Get(f, ""))
                && pem == GV.Str(((GDict)mk["pk"]).Get(f, "")))))
                return;                               // (an older "mk" of a proven member, or its same keys again)
            if (GStr.Left(GStr.Sha256Text(pem), 32) != f || !KeyTextOk(pem) || !Bucket("mk" + f, 2.0, 6.0)
                || !Bucket("mkA", 16.0, 32.0) || !VerifySigned(pem, MkText(Room, f, n, wraps), sg))
                return;
            ((GDict)mk["pk"])[f] = pem;
            byte[] had = kin.Get(f) as byte[] ?? Array.Empty<byte>();
            byte[] k = mine is string wrapped && Key != null ? GCrypto.Decrypt(Key, GStr.FromBase64(wrapped)) : Array.Empty<byte>();
            if (k.Length == 32)
            {
                kin[f] = k;
                ((GDict)mk["win"])[f] = (string)mine;
            }
            else
            {
                kin.Erase(f);
                ((GDict)mk["win"]).Erase(f);
            }
            if (!GCrypto.ConstantTimeCompare(had, kin.Get(f) as byte[]) || !((GDict)mk["kout"]).Has(f))
                mk["dirty"] = true;                   // (it gets this phone's key or pair key: new, or back with new ones)
            seq[f] = n;                               // (the true counter, whatever a made-up packet said before)
            ((GDict)Multi["heard"])[f] = clock.TicksMs;
            if (kin.Has(f))
                MultiRelease(f);                      // (what f said meanwhile: each one with f's tag counts)
        }

        /// (_mk_tag) This phone's tags on a packet it sends in the talk room (none while it gave no pair key): one MK_TAG
        /// bytes per seat of "order", zeros where it has no key for the seat's member.
        internal void MkTag(GDict d, long n)
        {
            d.Erase("a");
            GDict mk = Mk();
            var kout = (GDict)mk["kout"];
            if (kout.IsEmpty())
                return;
            byte[] text = GStr.Utf8(MkBody(Room, MyId, n, d, false));
            var order = (List<object>)mk["order"];
            var tags = new byte[MK_TAG * order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                string id = OrderId(order[i]);
                if (id != "" && kout.Get(id) is byte[] key)
                    Buffer.BlockCopy(GCrypto.HmacDigest(HashType.Sha256, key, text), 0, tags, i * (int)MK_TAG, (int)MK_TAG);
            }
            d["a"] = GStr.Base64(tags);
        }

        /// (_mk_tag_ok) True when a packet under `f`'s id carries the tag `f`'s pair key makes for this phone.
        internal bool MkTagOk(GDict d, string f, long n, byte[] key)
        {
            var order = (List<object>)Mk()["order"];
            int at = OrderIndex(order, GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot)));
            object a = d.Get("a");
            if (at < 0 || key == null || !(a is string text) || GStr.Length(text) > (MK_TAG * order.Count + 2) / 3 * 4 + 4)
                return false;
            byte[] tags = GStr.FromBase64(text);
            if (tags.Length != MK_TAG * order.Count)
                return false;
            byte[] want = GCrypto.HmacDigest(HashType.Sha256, key, GStr.Utf8(MkBody(Room, f, n, d, true)));
            return GCrypto.ConstantTimeCompare(Slice(want, 0, (int)MK_TAG), Slice(tags, at * (int)MK_TAG, (at + 1) * (int)MK_TAG));
        }

        // the member on seat order[i] ("" none known)
        string OrderId(object slot)
        {
            long s = GV.Int(slot);
            if (s == GV.Int(Multi.Get("mine", MatchTalkRoom.NoSlot)))
                return MyId;
            return Multi.Get("claims") is GDict claims ? GV.Str(claims.Get(MatchTalkRoom.SlotKey(s), "")) : "";
        }

        static int OrderIndex(List<object> order, long slot)
        {
            if (slot < 0)
                return -1;
            for (int i = 0; i < order.Count; i++)
            {
                if (GV.Int(order[i]) == slot)
                    return i;
            }
            return -1;
        }

        /// (_multi_hold) S-07, a member's first second: its talk (HOLD_KINDS) counts unproven until its pair key for this
        /// phone came, so another member could speak in its name meanwhile. From a member known to sign (its signed "mk"
        /// or seat claim came: every member of the talk room) such a packet is held, at most HOLD_MAX per member, before
        /// its counter moves, until that key comes (MultiRelease: only those with the member's tag count) or BYE_WAIT_MS
        /// passed since the first one (CheckMembers: then all count, as before). True when held.
        internal bool MultiHold(GDict d, string f, long n)
        {
            string k = GV.Str(d.Get("k", ""));
            if (!InSession || !(IsHoldKind(k) || k == "ac") || (k == "ev" && GV.Str(d.Get("e", "")) == "bye")
                || (Multi.Get("hold_done") is GDict done && done.Has(f)))
                return false;
            if (!((GDict)Mk()["pk"]).Has(f) && MemberKey(f) == ""
                && !(f == GV.Str(Group.Get("leader", "")) && GV.Str(Grp.Get("lpk", "")) != ""))
                return false;
            if (!(Multi.Get("hold") is GDict hold))
            {
                hold = new GDict();
                Multi["hold"] = hold;
            }
            if (!(hold.Get(f) is GDict mine))
            {
                mine = new GDict { ["ms"] = clock.TicksMs, ["p"] = new List<object>() };
                hold[f] = mine;
            }
            var held = (List<object>)mine["p"];
            foreach (object e in held)
            {
                if (GV.Int(((List<object>)e)[1]) == n)
                    return true;                      // (the same packet again)
            }
            if (held.Count < HOLD_MAX)
                held.Add(new List<object> { d, n });
            return true;
        }

        static bool IsHoldKind(string k)
        {
            for (int i = 0; i < HOLD_KINDS.Count; i++)
            {
                if (HOLD_KINDS[i] == k)
                    return true;
            }
            return false;
        }

        /// (_multi_release) What `f` said while held, in its order: with f's pair key for this phone only what carries
        /// f's tag, without one (it never came) all of it, as an unproven member's. f is not held again.
        internal void MultiRelease(string f)
        {
            if (!(Multi.Get("hold_done") is GDict done))
            {
                done = new GDict();
                Multi["hold_done"] = done;
            }
            done[f] = true;
            if (!(Multi.Get("hold") is GDict hold) || !(hold.Get(f) is GDict mine))
                return;
            var held = new List<object>((List<object>)mine["p"]);
            hold.Erase(f);
            held.Sort((x, y) => GV.Int(((List<object>)x)[1]).CompareTo(GV.Int(((List<object>)y)[1])));
            foreach (object o in held)
            {
                if (Multi.IsEmpty() || !(Multi.Get("left") is GDict left) || left.Has(f))
                    return;
                var e = (List<object>)o;
                var d = (GDict)e[0];
                long n = GV.Int(e[1]);
                var kin = (GDict)Mk()["kin"];
                if (kin.Has(f) && !MkTagOk(d, f, n, kin[f] as byte[]))
                    continue;                         // not f's: another member spoke in its name
                var seq = (GDict)Multi["seq"];
                seq[f] = Math.Max(seq.Has(f) ? GV.Int(seq[f]) : -1, n);
                MultiTake(d, f);
            }
        }
    }
}
