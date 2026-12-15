// The lan lane: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.MatchRoom.Talk.cs, ported from scripts/cloud.gd on main
// (Tools/ported_from/lan.txt): the match chat, quick chat, stickers, markers and voice of the match room
// (Cloud.MatchRoom.cs). STEP 2 ports what the room's _on_room hands on: _talk_kind, _on_talk and team_line_open. STEP 4
// ports the sending half here (send_chat, send_quick, send_sticker, send_marker, live_markers, send_voice, _hold_voice,
// _send_held_voice, _tick_held_voice).
// The C# differences: Vector3 is GVec3 (its floats, as Godot's: a marker's numbers are read as doubles, checked, and
// kept as floats); Game.is_blocked and Game.settings are the GameState's (a check's Cloud without one blocks nobody and
// has CHAT on); _bucket is Cloud.Lobby.cs's Bucket.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the match's talk (cloud.gd 4794-4960)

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
        /// Never from a blocked player; phrases and stickers with CHAT on and the chat's rate (NetChat.RATE_S, a burst
        /// of two), markers at most one per MARKER_EVERY_MS. Unknown ids, other teams' markers and points that are not
        /// finite or far out are dropped.
        internal void OnTalk(GDict d, string f)
        {
            string kind = GV.Str(d.Get("k", ""));
            if (f == "" || f == MyId || (game != null && game.IsBlocked(f)))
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
    }
}
