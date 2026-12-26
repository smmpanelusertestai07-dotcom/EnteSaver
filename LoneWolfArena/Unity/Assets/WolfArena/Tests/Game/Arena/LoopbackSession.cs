// duelnet lane, tests only (EditMode): the two ends of a 1 vs 1 session in one process, as the arena's ISession sees
// them, in the stead of the lan lane's match room (App's LanArenaSession: its Cloud.MatchRoom behind ISession) and of
// tests/mqtt_mock.gd (which holds every message 300 ms). Nothing leaves the process: no socket, no relay.
using System.Collections.Generic;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// A host's and a guest's session joined in memory. What one end sends reaches the other DelayMs later (FighterBase's
    /// clock, which the tests hold), events through Godot's JSON (every number arrives a double), states with the sender's
    /// clock (last_state_sent_ms). An end delivers only when it is pumped (its phone's frame). "bye" (EndSession) ends the
    /// other end with "left". AWAY as cloud.gd reports it: GoAway freezes one end (nothing in or out, what was on its way to
    /// it lost) and the other hears peer_away_changed(id, true) once what it had sent is in; ComeBack makes it rejoining
    /// (until the other phone's "sync") and the other hears it back. An absence past the grace (PastGrace) ends the end
    /// that stayed with "left"; the end away then ends with "connection lost" as it comes back (ComeBackPastGrace). Both
    /// ends draw the same match_seed from one text, and their round trip is twice the delay (LOCAL: the LAN's tag).
    /// </summary>
    sealed class LoopbackLink
    {
        public readonly LoopbackSession Host;
        public readonly LoopbackSession Guest;
        public readonly string Seed;
        public long DelayMs;
        long seq;

        public LoopbackLink(string hostName, string guestName, long delayMs = 300, string seed = "loopback duel")
        {
            DelayMs = delayMs;
            Seed = seed;
            Host = new LoopbackSession(this, true, "0123456789abcdef0123456789abcdef", hostName);
            Guest = new LoopbackSession(this, false, "fedcba9876543210fedcba9876543210", guestName);
            Host.Other = Guest;
            Guest.Other = Host;
        }

        /// <summary>Time.get_ticks_msec() of both phones: the fighters' clock in whole ms.</summary>
        public static long NowMs() => (long)(FighterBase.Clock() * 1000.0);

        internal long NextSeq() => ++seq;

        /// <summary>
        /// `end`'s phone goes silent (an app in the background, out of signal): the other end hears it AWAY once what it had
        /// already sent is in. cloud.gd takes a player for AWAY when it was silent AWAY_AFTER_MS (3 s), so its last states
        /// always arrive before that word; here the word comes sooner, the link's delay from now, right after the last of
        /// them (a state of its own arriving after AWAY would hand the frozen fighter back the HP the other phone took).
        /// </summary>
        public void GoAway(LoopbackSession end)
        {
            end.Away = true;
            end.DropInbox();
            end.Other.Note(LoopbackSession.Kind.AwayNote, "", DelayMs);
        }

        /// <summary>`end`'s phone is back within the grace: rejoining until the other phone's word; the other end hears it.</summary>
        public void ComeBack(LoopbackSession end)
        {
            end.Away = false;
            end.SetRejoining();
            end.Other.Note(LoopbackSession.Kind.BackNote, "");
        }

        /// <summary>`end` stayed silent past the grace: the other end's session is over ("left": the other phone left).</summary>
        public void PastGrace(LoopbackSession end) => end.Other.Note(LoopbackSession.Kind.EndNote, "left");

        /// <summary>`end`'s phone, back after PastGrace, finds its session gone: "connection lost".</summary>
        public void ComeBackPastGrace(LoopbackSession end)
        {
            end.Away = false;
            end.Note(LoopbackSession.Kind.EndNote, "connection lost");
        }
    }

    /// <summary>One end of a LoopbackLink (see there). Sent, StatesSent and Notes record what this end's arena did.</summary>
    sealed class LoopbackSession : ISession
    {
        internal enum Kind { Event, State, Bye, AwayNote, BackNote, EndNote, Chat, Sticker, Emote }

        sealed class Item
        {
            public long DueMs, Seq, SentMs, Id;
            public Kind Kind;
            public string Name;         // the event's kind, a chat line, an end's reason
            public string Json;         // an event's data as the wire carries it
            public float[] State;
            public bool TeamOnly;
        }

        readonly LoopbackLink link;
        readonly List<Item> inbox = new List<Item>();
        bool inSession = true;
        bool rejoining;

        /// <summary>The kinds of the events this end sent, in order.</summary>
        public readonly List<string> Sent = new List<string>();

        /// <summary>Their data as it went out (Godot's JSON), in the same order.</summary>
        public readonly List<string> SentData = new List<string>();

        /// <summary>note_match and match_recorded as this end's arena called them.</summary>
        public readonly List<string> Notes = new List<string>();

        public int StatesSent;

        /// <summary>app_paused(): what this end answers (the app in the background).</summary>
        public bool Paused;

        internal LoopbackSession(LoopbackLink link, bool host, string id, string name)
        {
            this.link = link;
            IsHost = host;
            MyId = id;
            Name = name;
        }

        public LoopbackSession Other { get; internal set; }

        /// <summary>The player's name the other end sees (opponent.name).</summary>
        public string Name { get; }

        /// <summary>This phone is silent: it hears and says nothing.</summary>
        public bool Away { get; internal set; }

        public bool InSession => inSession;
        public bool IsHost { get; }
        public bool Local => true;
        public string MyId { get; }

        public GDict Opponent => new GDict { { "id", Other.MyId }, { "name", Other.Name }, { "bundle", "default" } };

        public List<object> Queue { get; } = new List<object>();
        public bool Resumed => false;
        public GDict ResumeNote { get; } = new GDict();
        public string LastEndReason { get; private set; } = "";
        public List<object> RejoinNotice { get; } = new List<object>();
        public double StateInterval => 0.05;
        public long LastStateSentMs { get; private set; } = -1;
        public long PeerRtt => 2 * link.DelayMs;
        public long RelayRtt => -1;

        public event System.Action<string, List<object>> EventReceived;
        public event System.Action<float[]> StateReceived;
        public event System.Action<string> SessionEnded;
        public event System.Action<string, bool> PeerAwayChanged;
        public event System.Action<string, string, bool> ChatFrom;
        public event System.Action<long, string> StickerFrom;
        public event System.Action<int, string> EmoteFrom;
        public readonly List<long> EmotesSaid = new List<long>();

        /// <summary>Whether anything listens to this end's events (an arena between its NetSetup and its leaving).</summary>
        public bool Heard => EventReceived != null;

        public void SendEvent(string kind, List<object> data = null)
        {
            if (!inSession)
                return;
            string json = GodotJson.Stringify(data ?? new List<object>());
            Sent.Add(kind);
            SentData.Add(json);
            Post(new Item { Kind = Kind.Event, Name = kind, Json = json });
        }

        public bool SendState(float[] state)
        {
            if (!inSession || state == null)
                return false;
            StatesSent++;
            Post(new Item { Kind = Kind.State, State = (float[])state.Clone() });
            return true;
        }

        public void EndSession(string reason = "left")
        {
            if (!inSession)
                return;
            Post(new Item { Kind = Kind.Bye });
            End(reason);
        }

        public bool Rejoining() => rejoining;
        public void Rejoined() => rejoining = false;

        /// <summary>FNV-1a (64 bits) of the link's seed and `what`: the same number on both ends.</summary>
        public long MatchSeed(string what)
        {
            ulong h = 14695981039346656037UL;
            foreach (byte b in Encoding.UTF8.GetBytes(link.Seed + "/" + what))
            {
                h ^= b;
                h *= 1099511628211UL;
            }
            return unchecked((long)h);
        }

        public void NoteMatch(bool counted, long mine, long theirs, string mode, long roundOn = 0, string picks = "",
            string modeId = "lonewolf") =>
            Notes.Add(GStr.Format("note %s %d:%d round %d", counted ? "counted" : "not counted", mine, theirs, roundOn));

        public void MatchRecorded() => Notes.Add("recorded");
        public bool AppPaused() => Paused;
        public bool ResumeAllowed() => false;
        public long MatchPing() => inSession ? PeerRtt : -1;
        public string LinkTag() => "LOCAL";

        public string SendChat(string text, bool teamOnly = false)
        {
            if (!inSession)
                return "OFF";
            if (string.IsNullOrEmpty(text))
                return "EMPTY";
            if (teamOnly)
                return "NO TEAM";
            Post(new Item { Kind = Kind.Chat, Name = text });
            return "";
        }

        public string SendQuick(long id, bool teamOnly = false)
        {
            if (!inSession)
                return "OFF";
            if (teamOnly)
                return "NO TEAM";
            Post(new Item { Kind = Kind.Chat, Name = GStr.Format("#%d", id) });
            return "";
        }

        public string SendSticker(long id)
        {
            if (!inSession)
                return "OFF";
            Post(new Item { Kind = Kind.Sticker, Id = id });
            return "";
        }

        public string SendEmote(long emote)
        {
            if (!inSession)
                return "OFF";
            EmotesSaid.Add(emote);
            Post(new Item { Kind = Kind.Emote, Id = emote });
            return "";
        }

        /// <summary>This phone's frame: everything due by now, in the order it was sent.</summary>
        public void Pump()
        {
            if (Away)
                return;
            long now = LoopbackLink.NowMs();
            var due = new List<Item>();
            foreach (Item it in inbox)
            {
                if (it.DueMs <= now)
                    due.Add(it);
            }
            if (due.Count == 0)
                return;
            inbox.RemoveAll(it => it.DueMs <= now);
            due.Sort((a, b) => a.DueMs != b.DueMs ? a.DueMs.CompareTo(b.DueMs) : a.Seq.CompareTo(b.Seq));
            foreach (Item it in due)
                Deliver(it);
        }

        void Deliver(Item it)
        {
            switch (it.Kind)
            {
                case Kind.Event:
                    if (!inSession)
                        return;
                    var data = GodotJson.ParseString(it.Json) as List<object> ?? new List<object>();
                    if (EventReceived == null)
                    {
                        if (Queue.Count < 32)
                            Queue.Add(new List<object> { it.Name, data });     // (cloud.gd: heard before the arena listened)
                    }
                    else
                    {
                        EventReceived(it.Name, data);
                    }
                    break;
                case Kind.State:
                    if (!inSession)
                        return;
                    LastStateSentMs = it.SentMs;
                    StateReceived?.Invoke(it.State);
                    break;
                case Kind.Bye:
                    End("left");
                    break;
                case Kind.EndNote:
                    End(it.Name);
                    break;
                case Kind.AwayNote:
                case Kind.BackNote:
                    if (inSession)
                        PeerAwayChanged?.Invoke(Other.MyId, it.Kind == Kind.AwayNote);
                    break;
                case Kind.Chat:
                    if (inSession)
                        ChatFrom?.Invoke(it.Name, Other.MyId, it.TeamOnly);
                    break;
                case Kind.Sticker:
                    if (inSession)
                        StickerFrom?.Invoke(it.Id, Other.MyId);
                    break;
                case Kind.Emote:
                    if (inSession)
                        EmoteFrom?.Invoke((int)it.Id, Other.MyId);
                    break;
            }
        }

        void End(string reason)
        {
            if (!inSession)
                return;
            inSession = false;
            rejoining = false;
            LastEndReason = reason;
            SessionEnded?.Invoke(reason);
        }

        // What this end sends: to the other end's inbox, DelayMs from now; nothing while either phone is silent.
        void Post(Item it)
        {
            if (Away || Other == null || Other.Away)
                return;
            long now = LoopbackLink.NowMs();
            it.SentMs = now;
            it.DueMs = now + link.DelayMs;
            it.Seq = link.NextSeq();
            Other.inbox.Add(it);
        }

        // What this end's own session learns (AWAY, back, its end): at its next frame from now, or `afterMs` later.
        // (AWAY's `afterMs`: what the silent end had already sent comes first, at the same ms too: its Seq is lower)
        internal void Note(Kind kind, string name, long afterMs = 0)
        {
            inbox.Add(new Item { Kind = kind, Name = name, DueMs = LoopbackLink.NowMs() + afterMs, Seq = link.NextSeq() });
        }

        internal void DropInbox() => inbox.Clear();

        internal void SetRejoining() => rejoining = true;
    }
}
