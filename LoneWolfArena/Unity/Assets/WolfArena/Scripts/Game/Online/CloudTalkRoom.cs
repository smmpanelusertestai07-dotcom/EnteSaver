// sp-talk lane: Assets/WolfArena/Scripts/Game/Online/CloudTalkRoom.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The match talk room OnlineTalk reads (IMatchTalkRoom, its TODO(lan)): the game's Cloud (Game.cloud) in a match's talk
// room, Net.Protocol's Cloud.MatchTalk.cs (cloud.gd's all-human match room entered for the talk alone: _multi_enter and
// _multi_start, _on_multi, _multi_take's talk kinds, the pair keys; the seats' ids each phone claims, Unity only).
// Every call is the Cloud's by cloud.gd's name (send_chat, send_quick, send_sticker, send_marker, live_markers,
// voice_mate, voice_mates, team_line_mates, chat_from, sticker_from); App's TalkHooks registers it in Services.
// The Cloud is made on first use only by Enter (Game.cloud_service()); before that (none made yet) the room is out
// of its session and every read answers as cloud.gd's out of a session. Reads every frame (InSession, IdOf,
// LiveMarkers, VoiceMate, VoiceMates, TeamLineMates) allocate nothing.
// Who hears what (Core.Rules' TalkReach: talk with strangers off until the owner answers Q15) is the Cloud's.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.Game.Online
{
    /// <summary>IMatchTalkRoom over the game's Cloud (see the file's head).</summary>
    public sealed class CloudTalkRoom : IMatchTalkRoom
    {
        readonly Func<Cloud> made;       // Game.cloud: null until made
        readonly Func<Cloud> service;    // Game.cloud_service(): made on first use
        Cloud heard;                     // the Cloud whose chat_from and sticker_from reach this room's listeners
        Action<string, string, bool> chatFrom;
        Action<long, string> stickerFrom;
        readonly Action<string, string, bool> onChat;
        readonly Action<long, string> onSticker;
        Action<int, string> emoteFrom;
        readonly Action<int, string> onEmote;

        /// <summary>`made`: the Cloud if one is made (null none); `service`: the Cloud, made on first use (null: `made`'s).</summary>
        public CloudTalkRoom(Func<Cloud> made, Func<Cloud> service = null)
        {
            this.made = made ?? throw new ArgumentNullException(nameof(made));
            this.service = service ?? made;
            onChat = (text, from, team) => chatFrom?.Invoke(text, from, team);
            onSticker = (id, from) => stickerFrom?.Invoke(id, from);
            onEmote = (e, from) => emoteFrom?.Invoke(e, from);
        }

        Cloud Now => made();

        // the Cloud in a talk room, or null
        Cloud Talking
        {
            get
            {
                Cloud c = made();
                return c != null && c.InSession && c.InMatchTalk() ? c : null;
            }
        }

        public void Enter(string room, byte[] aes, byte[] mac, long size, List<object> roster)
        {
            Cloud c = service();
            if (c == null)
                return;
            Hear(c);
            c.EnterMatchTalk(room, aes, mac, size, roster);
        }

        public void Roster(List<object> roster) => Now?.MatchTalkRoster(roster);

        public void Leave() => Now?.LeaveMatchTalk();

        public bool InSession => Talking != null;

        public string IdOf(long slot)
        {
            Cloud c = Talking;
            return c != null ? c.MatchTalkIdOf(slot) : "";
        }

        public string SendChat(string text, bool teamOnly = false)
        {
            Cloud c = Talking;
            return c != null ? c.SendChat(text, teamOnly) : OnlineNetView.OFF;
        }

        public string SendQuick(long id, bool teamOnly = false)
        {
            Cloud c = Talking;
            return c != null ? c.SendQuick(id, teamOnly) : OnlineNetView.OFF;
        }

        public string SendSticker(long id)
        {
            Cloud c = Talking;
            return c != null ? c.SendSticker(id) : OnlineNetView.OFF;
        }

        public string SendEmote(long e)
        {
            Cloud c = Talking;
            return c != null ? c.SendEmote(e) : OnlineNetView.OFF;
        }

        public string SendMarker(GVec3 pos)
        {
            Cloud c = Talking;
            return c != null ? c.SendMarker(pos) : OnlineNetView.OFF;
        }

        public void LiveMarkers(List<KeyValuePair<string, GVec3>> into)
        {
            if (into == null)
                return;
            Cloud c = Talking;
            if (c != null)
                c.LiveMarkers(into);
            else
                into.Clear();
        }

        public bool VoiceMate(string id)
        {
            Cloud c = Talking;
            return c != null && c.VoiceMate(id);
        }

        public long VoiceMates()
        {
            Cloud c = Talking;
            return c != null ? c.VoiceMates() : 0;
        }

        public (long Mates, long Takers) TeamLineMates()
        {
            Cloud c = Talking;
            return c != null ? c.TeamLineMates() : (0, 0);
        }

        /// <summary>Whether talk to everyone (ALL, stickers) goes out in the room now (TalkReach: off until Q15).</summary>
        public bool ToAll
        {
            get
            {
                Cloud c = Talking;
                return c != null && c.TalkToAll();
            }
        }

        public event Action<string, string, bool> ChatFrom
        {
            add
            {
                chatFrom += value;
                Hear(Now);
            }
            remove => chatFrom -= value;
        }

        public event Action<long, string> StickerFrom
        {
            add
            {
                stickerFrom += value;
                Hear(Now);
            }
            remove => stickerFrom -= value;
        }

        public event Action<int, string> EmoteFrom
        {
            add
            {
                emoteFrom += value;
                Hear(Now);
            }
            remove => emoteFrom -= value;
        }

        // the Cloud's chat_from and sticker_from to this room's listeners (once per Cloud)
        void Hear(Cloud c)
        {
            if (c == null || ReferenceEquals(c, heard))
                return;
            if (heard != null)
            {
                heard.ChatFrom -= onChat;
                heard.StickerFrom -= onSticker;
                heard.EmoteFrom -= onEmote;
            }
            c.ChatFrom += onChat;
            c.StickerFrom += onSticker;
            c.EmoteFrom += onEmote;
            heard = c;
        }
    }
}
