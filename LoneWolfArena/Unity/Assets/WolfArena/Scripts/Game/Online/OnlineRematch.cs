// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineRematch.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The results' IMatchRematch (MatchSeams.cs) after a match on the match server: arena.gd's hosted, ask_rematch, leave_session,
// rematch_asked, rematch_wanted and rematch_they_take. The Godot game asked the other phone over the match's session; here the
// two phones of a match share its talk room (OnlineTalk, Cloud.MatchTalk.cs), so REMATCH is asked there
// (Cloud.MatchTalk.Rematch.cs), and the match server's room is only left (OnlineMatch.Quit: LEAVE if its socket is still open in
// the 10 s after RESULT, {leave: true} to wa-api).
// A 1 VS 1 DECIDED IN ITS ROOM whose other player's id is known (CanAsk: his phone claimed its seat in the talk room):
//   Hosted()            this phone's player is on team 0. The room has no host; both phones must name the same one for whose
//                       challenge goes out (results_screen.gd _agree: the old host's when each takes the other's) and for
//                       whose side takes the first of the two side names
//   AskRematch(takes)   "rm" to the other phone, again until it answers; false once the session is gone (a tap then sends the
//                       fresh challenge itself)
//   RematchAsked        his "rm" came, once (RematchWanted, RematchTheyTake: whether he takes a challenge from here). It
//                       counts from this phone's RESULT on
//   the session gone    he left the talk ("bye": LOBBY, the scene gone), fell silent while this phone asked, or is blocked
//                       here; or this phone was away longer than its own session lasts (cloud.gd _check_away's
//                       self_grace_ms). This phone leaves the talk room too (Cloud.LeaveMatchTalk), which the results hear
//                       as session_ended: one that wants the rematch sends the fresh challenge (_on_session_ended)
//   LeaveSession()      both want it, or a fresh challenge goes out or is taken: out of the talk room and of the match
//                       server's room, once. The seats' ids stay with OnlineTalk (the results read them) until the scene goes
// THE SAME ON EVERY PHONE of any match (the results' two side names and the line under their title):
//   Side                the player's own side, its team in the room: team 0's takes the first of the two names. The seat of a
//                       match on the match server has no roster in game.gd's team_match to read it from
//   MatchSeed(what)     cloud.gd match_seed, an HMAC of `what` with the room's key: of the talk room made from the seat's
//                       room id (MatchTalkKeys), so it needs no talk room up and outlives the match
// ANY OTHER MATCH (a DUO / SQUAD, no id on the other seat, a match the room called off or put this phone out of): nobody to
// ask. PLAY AGAIN is the next match of the same kind on a NEW ticket (a new search: game.gd's team_match kept, the TeamArenaNet
// scene again, whose OnlineMatch asks wa-api for a seat as the first one did), the old room left first (LeaveSession).
//   Together            PLAY AGAIN TOGETHER: the match was the lobby group's own (its DUO / SQUAD search, its DUEL or
//                       its own match; not a custom room's) and the group still holds the player: it goes back to its
//                       lobby, where the leader's START goes again and the members follow it (unity/sp-start,
//                       App/MatchmakeHooks.cs: results_screen.gd team_again_offered, "after an all-human match (a
//                       GROUP's) only LOBBY: the group stays together in the lobby and its leader starts again from
//                       there"). Unset, GroupMatch says it for this match (the app's: where its seat came from; none:
//                       false, PLAY AGAIN alone), so a grouped player's 1 vs 1 with someone else is PLAY AGAIN alone. A
//                       group's DUEL is a 1 vs 1: REMATCH, while its other player's id is known.
//   ModeOf(team_match)  the mode PLAY AGAIN searches: a 1 vs 1 (team_match size 1) SOLO, else OnlineMatch.ModeFor (DUO,
//                       SQUAD). OnlineMatch.ModeFor itself is the online lane's (its file only gained `partial` here):
//                       TODO(matchmake): its entry line (Searches.ModeFor) asks SOLO for size 1 the same way; until it is
//                       in, TeamArenaNetEntry searches a DUO for it.
// The results screen takes it as ResultsScreen.Server before its Setup (REMATCH) and with ResultsScreen.TakeServerRematch after
// it (PLAY AGAIN): App/NetarenaHooks.cs OnlineScreens, which also runs Step every frame and closes it with the scene.
// Step allocates nothing but once a second (the look for a block) and as an ask goes out.
using System;
using System.Buffers.Binary;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;

namespace WolfArena.Game.Online
{
    /// What the results ask of a match on the match server besides IMatchRematch (ResultsScreen.Server).
    public interface IServerRematch : IMatchRematch
    {
        /// REMATCH can be asked for: a 1 vs 1 decided in its room, whose other player's id is known.
        bool CanAsk { get; }
        /// The player's side of the match, 0 or 1 (-1: no seat's team known).
        int Side { get; }
        /// cloud.gd match_seed(what): one number on every phone of the match (null: no seat's room known).
        long? MatchSeed(string what);
    }

    /// REMATCH and PLAY AGAIN after a match on the match server (see the file's head).
    public sealed class OnlineRematch : IServerRematch
    {
        /// How often a block of the other player is looked for (ms).
        const long LOOK_MS = 1000;

        readonly OnlineMatch match;
        readonly Action<Cloud, string, bool> onAsked;
        readonly Action<Cloud, string> onLeft;
        string opponent = "";
        bool listening, closed, asked, takes, wanted;
        bool theyTake = true;
        long lookMs, seenUnixMs = -1;

        public OnlineRematch(OnlineMatch match)
        {
            this.match = match;
            onAsked = OnAsked;
            onLeft = OnLeft;
        }

        /// Whether `match` was the lobby group's own match and the group still holds this phone (App/MatchmakeHooks.cs
        /// GroupsMatch; null: never). Together's when it is not set.
        public static Func<OnlineMatch, bool> GroupMatch;

        /// The player id heard on a seat of the match (OnlineTalk.IdOf; null: none is known).
        public Func<int, string> IdOf;

        /// The Cloud whose talk room the match's talk is in (unset: the game's, Services').
        public Func<Cloud> Relay = () => Services.TryGet(out Cloud c) ? c : null;

        /// The match's view (unset: the match's own).
        public Func<MatchView> ViewOf;

        /// The match server's id of the match's room, its seat's ("" or null: none known).
        public Func<string> RoomId;

        bool? together;

        /// PLAY AGAIN TOGETHER (a group's): see the file's head.
        public bool Together
        {
            get => together ?? (GroupMatch != null && GroupMatch(match));
            set => together = value;
        }

        /// LeaveSession was called (the old room left).
        public bool SessionLeft { get; private set; }

        /// The other player's id in a 1 vs 1 ("" not known, or a team match).
        public string Opponent
        {
            get
            {
                MatchView v = View();
                if (opponent.Length == 0 && IdOf != null && v != null && v.HasWelcome && !v.TeamMode)
                {
                    for (int i = 0; i < v.RosterCount && opponent.Length == 0; i++)
                    {
                        int slot = v.Player(i).Slot;
                        if (slot != v.Slot)
                            opponent = IdOf(slot) ?? "";
                    }
                }
                return opponent;
            }
        }

        /// The 1 vs 1 decided in its room (its RESULT is in, not a void one): arena.gd's Phase.END.
        bool Decided
        {
            get
            {
                MatchView v = View();
                return v != null && v.HasWelcome && !v.TeamMode && v.HasEnded && !v.End.Void;
            }
        }

        MatchView View() =>
            ViewOf != null ? ViewOf() : match != null && match.Session != null && match.Session.Client != null ? match.Session.Client.View : null;

        public bool CanAsk => Decided && Services.TryGet(out GameState g) && g.IsPlayerId(Opponent);

        public bool Hosted()
        {
            MatchView v = View();
            return v == null || v.Team <= 0;
        }

        public int Side
        {
            get
            {
                MatchView v = View();
                return v != null && v.HasWelcome && (v.Team == 0 || v.Team == 1) ? v.Team : -1;
            }
        }

        public long? MatchSeed(string what)
        {
            string room = RoomId?.Invoke();
            if (string.IsNullOrEmpty(room))
                return null;
            byte[] d = GCrypto.HmacDigest(HashType.Sha256, MatchTalkKeys.Mac(room), GStr.Utf8(MatchTalkKeys.Room(room) + "/" + what));
            return BinaryPrimitives.ReadInt64LittleEndian(d);
        }

        public bool AskRematch(bool takes)
        {
            Cloud c = Talking();
            if (c == null || !Decided || Opponent.Length == 0)
                return false;
            Hear();
            c.TalkMatchOver();
            if (!c.TalkAskRematch(opponent, takes))
                return false;                       // (he had left before this phone's RESULT: OnLeft)
            asked = true;
            this.takes = takes;
            return true;
        }

        public event Action RematchAsked;

        public bool RematchWanted => wanted;

        public bool RematchTheyTake => theyTake;

        /// Every frame once the match is on (OnlineScreens): from its RESULT on the other player's "rm" and "bye" count, this
        /// phone's ask goes again, and the session ends when its time has come (see the file's head).
        public void Step()
        {
            if (SessionLeft || closed || !Decided)
                return;
            Cloud c = Talking();
            if (c == null || Opponent.Length == 0)
                return;
            Hear();
            c.TalkMatchOver();
            if (asked && !c.TalkRematchAsked())
                c.TalkAskRematch(opponent, takes);  // (the talk room entered again since)
            c.TickTalkRematch();
            Look(c);
        }

        /// The match's scene goes: the Cloud heard no more.
        public void Close()
        {
            closed = true;
            Unhear();
        }

        /// Out of the match's session (its talk room) and of the old room on the match server (OnlineMatch.Quit), once.
        public void LeaveSession()
        {
            if (SessionLeft)
                return;
            SessionLeft = true;
            Unhear();
            Talking()?.LeaveMatchTalk();
            if (match != null)
                match.Quit();
        }

        // the Cloud while this match's talk room is its session, or null
        Cloud Talking()
        {
            Cloud c = Relay?.Invoke();
            return c != null && c.InSession && c.InMatchTalk() ? c : null;
        }

        void Hear()
        {
            if (listening)
                return;
            listening = true;
            RematchRelay.Asked += onAsked;
            RematchRelay.Left += onLeft;
        }

        void Unhear()
        {
            if (!listening)
                return;
            listening = false;
            RematchRelay.Asked -= onAsked;
            RematchRelay.Left -= onLeft;
        }

        // whether `id` on Cloud `c` is this match's other player
        bool Ours(Cloud c, string id) =>
            !SessionLeft && !closed && ReferenceEquals(c, Talking()) && opponent.Length != 0 && string.Equals(id, opponent, StringComparison.Ordinal);

        void OnAsked(Cloud c, string id, bool takesOurs)
        {
            if (wanted || !Ours(c, id))
                return;
            wanted = true;
            theyTake = takesOurs;
            RematchAsked?.Invoke();
        }

        void OnLeft(Cloud c, string id)
        {
            if (Ours(c, id))
                c.LeaveMatchTalk();
        }

        // the session's other ends: this phone away too long (measured on the wall clock: the tick clock stops while a phone
        // sleeps), the other player blocked here
        void Look(Cloud c)
        {
            if (!Services.TryGet(out IClock clock) || !ReferenceEquals(c, Talking()))
                return;
            long unix = clock.UnixMs;
            long away = seenUnixMs >= 0 ? unix - seenUnixMs : 0;
            seenUnixMs = unix;
            if (away > c.SelfGraceMs())
            {
                c.LeaveMatchTalk();
                return;
            }
            long now = clock.TicksMs;
            if (now - lookMs < LOOK_MS)
                return;
            lookMs = now;
            if (Services.TryGet(out GameState g) && g.IsBlocked(opponent))
                c.LeaveMatchTalk();
        }

        /// The mode the next match of game.gd's `teamMatch` searches (see the file's head).
        public static int ModeOf(GDict teamMatch)
        {
            long size = teamMatch != null ? GV.Int(teamMatch.Get("size", 2L)) : 2L;
            return size == 1 ? (int)MatchMode.Solo : OnlineMatch.ModeFor(teamMatch);
        }
    }
}
