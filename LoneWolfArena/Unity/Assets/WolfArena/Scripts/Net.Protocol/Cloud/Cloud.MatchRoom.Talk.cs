// The lan lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchRoom.Talk.cs, ported from scripts/cloud.gd on main
// (Tools/ported_from/lan.txt): the match chat, quick chat, stickers, markers and voice of the match room
// (Cloud.MatchRoom.cs), cloud.gd 4790-5031, in its order. STEP 2 ported what the room's _on_room hands on (_talk_kind,
// _on_talk, team_line_open); STEP 4 the sending half: send_chat, send_quick, send_sticker, send_marker, live_markers,
// send_voice, _hold_voice, _send_held_voice and _tick_held_voice. Their calls sit where cloud.gd has them: send_state's
// _send_held_voice (Cloud.MatchRoom.cs), _tick_room's _tick_held_voice (Cloud.Connection.cs) and _vk_out's _room_send
// in a match (Cloud.GroupVoice.cs: the GROUP keys "vp" and "vk" go in the match room); the voice hub sends through
// send_voice in its "match" channel (NetVoice.cs). Everything goes out through _room_send (RoomSend): on a Lan's
// connection; the online Cloud's match room sends nothing (OWNER CHANGE of 5 Dec 22:40, Cloud.MatchRoom.cs).
// The C# differences: Vector3 is GVec3 (its floats, as Godot's: a marker's numbers are read as doubles, checked, and
// kept as floats); Game.is_blocked and Game.settings are the GameState's (a check's Cloud without one blocks nobody and
// has CHAT on); _bucket is Cloud.Lobby.cs's Bucket; team_line_mates()[1] is TeamLineMates().Takers; `now :=
// Time.get_ticks_msec()` is an overload without it and `at := -1` stays -1 (now); live_markers() gives Godot's
// Dictionary (id -> GVec3), and for the match HUD, which asks every frame, it also fills a list the caller keeps
// (nothing is allocated while there is no marker, as in every 1 vs 1). NOT PORTED (OWNER CHANGE, as in
// Cloud.MatchRoom.cs): send_voice's direct paths (the 1 vs 1's NetDirect, an all-human match's pairs): Direct stays
// null and no pair is ever up, so every frame takes the room (Godot's relay path), as Godot's does without them.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the match's talk (cloud.gd 4790-4958)

        /// (send_chat) A chat line in the match (CHAT on, NetChat.clean, at most one per NetChat.RATE_S): "" when it
        /// went out, else why not ("WAIT" too soon, "OFF", "EMPTY", "NO TEAM": team_only with no teammate).
        /// team_only: to the own team only ("tc", sealed under this phone's GROUP key, which only the teammates hold:
        /// the other team and builds before 1.10 drop it); in the two-phone co-op the team is the other phone.
        public string SendChat(string text, bool teamOnly = false)
        {
            if (!InSession)
                return "OFF";
            if (!ChatOn())
                return "OFF";
            string line = NetChat.Clean(text, NetChat.MATCH_MAX);
            if (line == "")
                return "EMPTY";
            long now = clock.TicksMs;
            if (ChatOutMs > 0 && now - ChatOutMs < ChatRateMs())
                return "WAIT";
            if (teamOnly)
            {
                if (VoiceMates() == 0)
                    return "NO TEAM";
                if (TeamLineMates().Takers == 0)
                {
                    VkSync();
                    return "OLD TEAM";
                }
                ChatOutMs = now;
                VkSync();
                RoomSend(new GDict { ["k"] = "tc", ["s"] = GStr.Base64(VkSeal(GStr.Utf8(line))) });
                return "";
            }
            if (!TalkToAll())
                return "OFF";                            // [sp-talk] ALL in a match's talk room: off until Q15 (TalkReach)
            if (AllSealed())
            {
                if (!AllOut(new GDict { ["x"] = line }))   // [sp-talk] no stranger plays: sealed (Cloud.MatchTalk.All.cs)
                    return "OFF";
                ChatOutMs = now;
                return "";
            }
            ChatOutMs = now;
            RoomSend(new GDict { ["k"] = "chat", ["x"] = line });
            return "";
        }

        /// int(NetChat.RATE_S * 1000.0): the chat's rate in ms.
        static long ChatRateMs() => (long)(NetChat.RATE_S * 1000.0);

        /// [sp-talk] Whether talk to everyone (ALL chat, quick phrases and stickers to all, voice on ALL) may go out: in
        /// a match's talk room once strangers' talk is on (Core.Rules' TalkReach, owner question Q15), or while no stranger
        /// plays there (then sealed for the players alone: Cloud.MatchTalk.All.cs). Allocates nothing.
        public bool TalkToAll()
        {
            bool strangers = Core.Rules.Net.TalkReach.STRANGERS;   // (a local: the const alone would make code unreachable)
            return strangers || !InMatchTalk() || NoStrangerInTalk();
        }

        /// (_talk_kind) A quick phrase or sticker to everyone goes as a plain "chat" line that every build shows (its
        /// text in "x"), with the id beside it ("i" a NetChat.QUICK id, "stk" a sticker): builds from 1.10 take it as
        /// "qc" / "stk" by the id (their own copy of the phrase, the sticker's icon); 1.9.1 and older show "x" and
        /// never see a "qc" or "stk" message, which they would drop.
        internal static string TalkKind(GDict d, string kind)
        {
            if (kind != "chat" || !(d.Has("i") || d.Has("stk")))
                return kind;
            kind = d.Has("stk") ? "stk" : "qc";
            d["i"] = d.Get("stk", d.Get("i"));
            d["k"] = kind;
            return kind;
        }

        /// (_on_talk) The quick-chat bubble's messages from a match player: a quick phrase by id ("qc" {"i"} to all,
        /// "tq" sealed for the own team), a sticker ("stk" {"i"}) and a teammate's map marker ("tm", sealed: x, y, z).
        /// Never from a blocked player [C#: or a muted one, Silenced]; phrases and stickers with CHAT on and the chat's rate
        /// (NetChat.RATE_S, a burst of two), markers at most one per MARKER_EVERY_MS. Unknown ids, other teams' markers and
        /// points that are not finite or far out are dropped.
        internal void OnTalk(GDict d, string f)
        {
            string kind = GV.Str(d.Get("k", ""));
            if (f == "" || f == MyId || Silenced(f))
                return;
            if (kind == "tm")
            {
                object raw = TeamLineOpen(d.Get("s"), f);
                if (!(raw is string text) || !Bucket("tm" + f, 1000.0 / MARKER_EVERY_MS, 2.0))
                    return;
                List<string> parts = GStr.Split(text, ",");
                if (parts.Count != 3)
                    return;
                float x = 0f, y = 0f, z = 0f;
                for (int i = 0; i < 3; i++)
                {
                    double v = GStr.ToFloat(parts[i]);
                    if (!GStr.IsValidFloat(parts[i]) || double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 10000.0)
                        return;
                    if (i == 0)
                        x = (float)v;
                    else if (i == 1)
                        y = (float)v;
                    else
                        z = (float)v;
                }
                var pos = new GVec3(x, y, z);
                Markers[f] = new GDict { ["p"] = pos, ["t"] = clock.TicksMs };
                MarkerFrom?.Invoke(f, pos);
                return;
            }
            if (!ChatOn())
                return;
            if (kind == "stk")
            {
                if (NetChat.StickerOk(d.Get("i")) && Bucket("c" + f, 1.0 / NetChat.RATE_S, 2.0))
                    StickerFrom?.Invoke(GV.Int(d["i"]), f);
                return;
            }
            object id = d.Get("i");
            if (kind == "tq")
            {
                object raw = TeamLineOpen(d.Get("s"), f);
                id = null;
                if (raw is string text && GStr.IsValidInt(text))
                    id = GStr.ToInt(text);
            }
            string line = NetChat.QuickText(id);
            if (line != "" && Bucket("c" + f, 1.0 / NetChat.RATE_S, 2.0))
                ChatFrom?.Invoke(line, f, kind == "tq");
        }

        /// (send_quick) A quick phrase by its id (NetChat.quick_text) to everyone, or to the own team (sealed, "tq");
        /// the same rate and answers as send_chat.
        public string SendQuick(long id, bool teamOnly = false)
        {
            if (!InSession || !ChatOn())
                return "OFF";
            if (NetChat.QuickText(id) == "")
                return "EMPTY";
            long now = clock.TicksMs;
            if (ChatOutMs > 0 && now - ChatOutMs < ChatRateMs())
                return "WAIT";
            if (teamOnly)
            {
                if (VoiceMates() == 0)
                    return "NO TEAM";
                if (TeamLineMates().Takers == 0)
                {
                    VkSync();
                    return "OLD TEAM";
                }
                VkSync();
                ChatOutMs = now;
                RoomSend(new GDict { ["k"] = "tq", ["s"] = GStr.Base64(VkSeal(GStr.Utf8(GV.Str(id)))) });
                return "";
            }
            if (!TalkToAll())
                return "OFF";                            // [sp-talk] ALL in a match's talk room: off until Q15 (TalkReach)
            if (AllSealed())
            {
                if (!AllOut(new GDict { ["x"] = NetChat.QuickText(id), ["i"] = id }))   // [sp-talk] (Cloud.MatchTalk.All.cs)
                    return "OFF";
                ChatOutMs = now;
                return "";
            }
            ChatOutMs = now;
            RoomSend(new GDict { ["k"] = "chat", ["x"] = NetChat.QuickText(id), ["i"] = id });     // (_talk_kind: 1.9.1 shows the text)
            return "";
        }

        /// (send_sticker) A sticker (NetChat.STICKERS id) to everyone in the match, at the chat's rate.
        public string SendSticker(long id)
        {
            if (!InSession || !ChatOn())
                return "OFF";
            if (!NetChat.StickerOk(id))
                return "EMPTY";
            if (!TalkToAll())
                return "OFF";                            // [sp-talk] stickers go to everyone: off in a talk room until Q15
            long now = clock.TicksMs;
            if (ChatOutMs > 0 && now - ChatOutMs < ChatRateMs())
                return "WAIT";
            if (AllSealed())
            {
                if (!AllOut(new GDict { ["x"] = NetChat.STICKERS[(int)id], ["stk"] = id }))   // [sp-talk] (Cloud.MatchTalk.All.cs)
                    return "OFF";
                ChatOutMs = now;
                return "";
            }
            ChatOutMs = now;
            RoomSend(new GDict { ["k"] = "chat", ["x"] = NetChat.STICKERS[(int)id], ["stk"] = id });     // (_talk_kind: 1.9.1 shows its name)
            return "";
        }

        /// (send_marker) This player's map marker at `pos` to the own team only (sealed like a TEAM line), at most one
        /// per MARKER_EVERY_MS; it replaces the last one and is kept MARKER_MS here too. "" when placed.
        public string SendMarker(GVec3 pos)
        {
            if (!InSession)
                return "OFF";
            long now = clock.TicksMs;
            if (now - MarkerOutMs < MARKER_EVERY_MS)
                return "WAIT";
            if (VoiceMates() == 0)
                return "NO TEAM";
            MarkerOutMs = now;
            Markers[MyId] = new GDict { ["p"] = pos, ["t"] = now };
            VkSync();
            string point = GStr.Format("%.2f,%.2f,%.2f", (double)pos.x, (double)pos.y, (double)pos.z);
            RoomSend(new GDict { ["k"] = "tm", ["s"] = GStr.Base64(VkSeal(GStr.Utf8(point))) });
            return "";
        }

        /// (live_markers) The markers still live (MARKER_MS): id -> GVec3; the expired ones go (and so do those of a
        /// player who is no teammate any more).
        public GDict LiveMarkers() => LiveMarkers(clock.TicksMs);

        /// (live_markers(now)) The same at `now` (the tick clock's ms).
        public GDict LiveMarkers(long now)
        {
            var live = new GDict();
            if (Markers.IsEmpty())
                return live;
            foreach (string id in Markers.Keys())
            {
                if (MarkerGone(id, now, out object p))
                    Markers.Erase(id);
                else
                    live[id] = p;
            }
            return live;
        }

        /// live_markers() for the match HUD, which asks every frame: `into` cleared, then each live marker's player id
        /// and point, in the Dictionary's order. Nothing is allocated while there is no marker. [C#: what hud2's
        /// IHudNetLink.LiveMarkers(into) reads.]
        public void LiveMarkers(List<KeyValuePair<string, GVec3>> into) => LiveMarkers(clock.TicksMs, into);

        /// The same at `now`.
        public void LiveMarkers(long now, List<KeyValuePair<string, GVec3>> into)
        {
            into.Clear();
            if (Markers.IsEmpty())
                return;
            foreach (string id in Markers.Keys())
            {
                if (MarkerGone(id, now, out object p))
                    Markers.Erase(id);
                else if (p is GVec3 v)
                    into.Add(new KeyValuePair<string, GVec3>(id, v));
            }
        }

        /// live_markers' test of one marker: gone at `now` (MARKER_MS old, or someone's who is no teammate now), else
        /// its point ("p"). [C#: an entry that is not the {"p", "t"} Dictionary this file writes counts as gone, and so does
        /// the marker of a player muted since.]
        bool MarkerGone(string id, long now, out object p)
        {
            p = null;
            if (!(Markers.Get(id) is GDict m) || !GV.IsNum(m.Get("t")))
                return true;
            p = m.Get("p");
            return now - GV.Int(m.Get("t")) >= MARKER_MS || (id != MyId && (!VoiceMate(id) || NetVoice.Muted(id, game)));
        }

        /// (team_line_open) A teammate's TEAM line ("tc" "s") as text; null from anyone else, under a key it did not
        /// give this phone, or when it does not open.
        public object TeamLineOpen(object a, string from)
        {
            if (!VoiceMate(from) || !(a is string s) || GStr.Length(s) > 600)
                return null;
            byte[] raw = VkOpen(a, from);
            if (raw.Length == 0)
                return null;
            return GStr.FromUtf8(raw);
        }

        // ---------------------------------------------------------------- the match's voice (cloud.gd 4950-5031)

        /// (send_voice) One voice frame (NetVoice, only while the player speaks) to the match: everyone ("vo", what
        /// every build plays), or the own team only ("vg": older builds ignore it, the other team's drop it). When
        /// every phone it is for has its direct path up (the 1 vs 1's, or each recipient's pair) it goes over those
        /// paths only, else through the relay only (with the next state: _hold_voice). In an all-human match the frame
        /// is "au": "a" there is the member tags every packet of the match room carries (_mk_tag), which took the
        /// frame's place. [C#: no direct path and no pair (OWNER CHANGE): the room's way always; on the LAN, the
        /// connection.] at: the time (ms; tests, default now).
        public void SendVoice(byte[] frame, bool groupOnly = false, long at = -1)
        {
            if (!InSession || !NetVoice.FrameOk(frame))
                return;
            if (!TalkToAll())
            {
                if (VoiceMates() == 0)
                    return;                              // [sp-talk] voice to everyone in a match's talk room: off until
                groupOnly = true;                        // Q15 (TalkReach); to the teammates it goes as GROUP's does
            }
            var d = new GDict { ["k"] = "vo" };
            d[SessionMulti ? "au" : "a"] = GStr.Base64(frame);
            if (groupOnly)
            {
                VkSync();
                d = new GDict { ["k"] = "vg", ["s"] = GStr.Base64(VkSeal(frame)) };
            }
            else if (AllSealed())
            {
                d = AllVoice(frame);                     // [sp-talk] to everyone with no stranger playing: sealed ("ao")
                if (d == null)
                    return;
            }
            // Over the direct path when every phone it is for has one up (never both ways: no frame twice).
            long now = at >= 0 ? at : clock.TicksMs;
            // (not session_multi: direct != null and _direct_voice and direct.can_send(now): the direct path is not
            // ported, Direct stays null; session_multi: every recipient's pair up: none is, the all-human match is not
            // ported. OWNER CHANGE: the frame goes on as Godot's does without them.)
            if (RelayStalled(now))
            {
                RelayStallDrops += 1;            // (late by the stall: no use)
                VoiceHeld = new GDict();
                return;
            }
            RelayVoiceOut += 1;
            // (a state goes through the relay within state_interval: the player moves, the match runs; standing
            // still, states go only every STATE_IDLE_MS and the frame goes at once)
            if (SameN <= 1 && now - StateMs <= GMath.Roundi(StateInterval * 1000.0) + 20 && StatesByRelay(now))
            {
                HoldVoice(d, now);
            }
            else
            {
                SendHeldVoice(now);
                RoomSend(d);
            }
        }

        /// (_hold_voice) A voice frame for the relay waits for this phone's next state (VOICE_HOLD_MS at most) and goes
        /// out right after it, so both leave in one WebSocket message: the relay's host bills every message it gets,
        /// and a frame sent at once always took one of its own (a state goes out in the physics step, a voice frame
        /// later in the frame: two flushes). A moving player who talks sends 20 messages a second instead of 30. The
        /// other phone starts playing a talker only with NetVoice.START_FRAMES (200 ms) in hand, so the wait is not
        /// heard. [C#: on the LAN the frame goes on the connection right after the state, as Godot's Lan sends it.]
        internal void HoldVoice(GDict d, long now)
        {
            SendHeldVoice(now);                  // (one that met no state goes first: in order)
            VoiceHeld = d;
            VoiceHeldMs = now;
        }

        /// (_send_held_voice) The frame that waits (_hold_voice), now: right after a state, or alone
        /// (_tick_held_voice); while the link stalls it is dropped.
        internal void SendHeldVoice(long now)
        {
            if (VoiceHeld.IsEmpty())
                return;
            GDict d = VoiceHeld;
            VoiceHeld = new GDict();
            if (RelayStalled(now))
            {
                RelayStallDrops += 1;
                return;
            }
            RoomSend(d);
        }

        /// (_tick_held_voice) Every frame while connected: the frame that waits goes alone once it waited
        /// VOICE_HOLD_MS (no state came: a slow frame, or the player just stopped). [C#: allocates nothing while no
        /// frame waits.]
        internal void TickHeldVoice(long now)
        {
            if (!VoiceHeld.IsEmpty() && now - VoiceHeldMs >= VOICE_HOLD_MS)
                SendHeldVoice(now);
        }
    }
}
