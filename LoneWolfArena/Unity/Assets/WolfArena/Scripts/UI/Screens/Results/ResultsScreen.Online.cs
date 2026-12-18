using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// results_screen.gd's online part: REMATCH / PLAY AGAIN TOGETHER and ADD FRIEND. REMATCH needs both players: while the
    /// match's session is still up a tap tells the other phone (IMatchRematch.AskRematch), whose screen then says
    /// "&lt;NAME&gt; WANTS A REMATCH". Once both want it both leave the old session and a fresh duel challenge goes from the
    /// phone whose challenge the other takes (the old host when both do), INVITE_DELAY_MS later; the other phone takes it at
    /// once. With the session gone a tap sends the fresh challenge itself (the old guest first waits GUEST_GRACE_MS for the
    /// host's). DUO / SQUAD between two phones works alike with the other phone's player (PLAY AGAIN TOGETHER after a co-op
    /// match, REMATCH after one against them; the fresh invite is a team invite of the same size and coop). After a forfeit
    /// REMATCH is off. New in Unity (REPORT A PLAYER, no Godot source: OWNER CHANGE 15 Dec): REPORT, a small dark button left
    /// of ADD FRIEND's place, for the other real player (friends and blocked players too), opens the REPORT sheet.
    /// </summary>
    public sealed partial class ResultsScreen
    {
        /// <summary>LobbyFriends.session_team_match(cloud): the team match of the session that started (the lobby lane's); null until it lands.</summary>
        public static Func<Cloud, GDict> SessionTeamMatch;

        /// <summary>The result's referee room id of a match the game's server refereed (the online lanes' result gives it;
        /// none: the report names no match, the server takes the day).</summary>
        public const string MATCH_ROOM_KEY = "match_room";

        UiButton rematch, friend, reportButton;
        long reportT;
        Label status;
        bool want, theyWant, theyTake = true, starting, loading;
        long inviteMs, awaitMs, greyAtMs;
        Cloud subscribed;

        static Cloud Cl() => Services.TryGet<Cloud>(out var c) ? c : null;

        bool CoopAgain => teamAgain && GV.Truthy(againTeam.Get("coop", false));
        string Caption => CoopAgain ? "PLAY AGAIN TOGETHER" : "REMATCH";
        string Word => CoopAgain ? "PLAY AGAIN" : "REMATCH";
        string What => CoopAgain ? "THE NEXT MATCH" : "THE REMATCH";
        string Wants => CoopAgain ? "WANTS TO PLAY AGAIN" : "WANTS A REMATCH";
        string PeerName => GStr.ToUpper(peerName);
        IMatchRematch Match => arena?.Rematch;
        GDict WantedTeam => teamAgain ? againTeam : new GDict();

        public bool Loading => loading;
        public bool Starting => starting;
        /// <summary>REPORT (node "Report"; null when there is nobody to report).</summary>
        public UiButton ReportButton => reportButton;

        void MakeStatus()
        {
            status = UiKit.Outlined(UiKit.Label("", 19, UiKit.TEXT, "bold"), 4);
            status.name = "RematchStatus";
            UiKit.Anchor(status, 0.40f, 0.815f, 0.992f, 0.87f);
            status.style.unityTextAlign = TextAnchor.MiddleRight;
            Add(status);
        }

        /// <summary>_build_online: REMATCH (yellow, PLAY AGAIN's place), ADD FRIEND left of it while the two are not friends, and a status line above.</summary>
        void BuildOnline()
        {
            MakeStatus();
            rematch = UiKit.HeroButton(Caption, CoopAgain ? 22 : 30, new Vector2(0f, 46f));
            rematch.name = CoopAgain ? "PlayAgainTogether" : "Rematch";
            Place(rematch, CoopAgain ? 0.56f : 0.661f, 0.819f);
            rematch.Pressed += OnRematch;
            Add(rematch);
            if (GV.Truthy(result.Get("opponent_left", false)))
            {
                // The button keeps its yellow a moment (it cannot be taken), then greys out with OPPONENT LEFT.
                SetRematch(Caption, false);
                rematch.style.opacity = 1f;
                greyAtMs = UiTime.TicksMs + ResultsRules.REMATCH_GREY_MS;
                Say(PeerName + " LEFT: NO REMATCH", UiKit.TEXT_DIM);
            }
            AddReportButton(peerId, teamAgain ? peerName : GV.Str(result.Get("enemy", "")));
            var cl = Cl();
            if (!CoopAgain && game != null && !game.IsFriend(peerId) && !game.IsBlocked(peerId))
            {
                bool asked = cl != null && cl.FriendAsked(peerId);
                friend = UiKit.Button(asked ? "REQUEST SENT" : "ADD FRIEND", 22, asked ? "dark" : "light", new Vector2(0f, 46f));
                friend.name = "AddFriend";
                friend.Disabled = asked;
                friend.Pressed += OnAddFriend;
                AddFriendButton();
            }
            if (rematch.Disabled || cl == null) return;
            if (teamAgain)
                cl.PlayAgain = new GDict { { "id", peerId }, { "size", GV.Int(againTeam.Get("size", 0L)) }, { "coop", GV.Truthy(againTeam.Get("coop", false)) } };
            subscribed = cl;
            cl.Invited += OnInvited;
            cl.InviteAnswered += OnAnswered;
            cl.InviteCancelled += OnTheirChallengeGone;
            cl.InviteFailed += OnFailed;
            cl.SessionStarted += OnSession;
            cl.SessionEnded += OnSessionEnded;
            if (Match != null)
            {
                Match.RematchAsked += OnTheyWant;
                if (Match.RematchWanted) OnTheyWant();
            }
        }

        /// <summary>ADD FRIEND on the head of the opponent's table (page 2), else in the button band.</summary>
        void AddFriendButton()
        {
            if (friendSlot != null)
            {
                UiLayout.SetCustomMinimumSize(friend, new Vector2(190f, 44f));
                UiLayout.SetSizeFlagsVertical(friend, UiLayout.SIZE_SHRINK_CENTER);
                friendSlot.Add(friend);
            }
            else
            {
                Place(friend, 0.47f, 0.645f);
                page2.Add(friend);
            }
        }

        /// <summary>_build_team_online: a DUO / SQUAD between two phones, or a custom room's match (no REMATCH there): PLAY AGAIN TOGETHER / REMATCH
        /// as the 1 vs 1's when offered, else ADD FRIEND for the other player of a match against them, in PLAY AGAIN's place.</summary>
        void BuildTeamOnline()
        {
            if (teamAgain)
            {
                BuildOnline();
                return;
            }
            AddReportButton(enemyId, GV.Str(result.Get("enemy", "")));
            if (game == null || !game.IsPlayerId(enemyId) || game.IsFriend(enemyId) || game.IsBlocked(enemyId)) return;
            MakeStatus();
            bool asked = Cl() != null && Cl().FriendAsked(enemyId);
            friend = UiKit.Button(asked ? "REQUEST SENT" : "ADD FRIEND", 22, asked ? "dark" : "light", new Vector2(0f, 46f));
            friend.name = "AddFriend";
            friend.Disabled = asked;
            friend.Pressed += OnAddFriend;
            AddFriendButton();
        }

        /// <summary>REPORT for `id` (another real player: ReportHooks.CanReport), left of ADD FRIEND on the head of the
        /// opponent's table, else left of its place in the button band: the REPORT sheet over this screen for the match
        /// ("match": the referee's room id when the result has one, the time the screen came up as the match's end).</summary>
        void AddReportButton(string id, string who)
        {
            if (game == null || !game.IsPlayerId(id) || !ReportHooks.CanReport(id)) return;
            reportT = Services.TryGet<IClock>(out var clock) ? clock.UnixMs : 0L;
            reportButton = UiKit.Button(ReportRules.REPORT, 20, "dark", new Vector2(0f, 46f));
            reportButton.name = "Report";
            reportButton.Pressed += () => ReportHooks.Open(new ReportTarget
            {
                Id = id, Name = who, Ctx = ReportRules.CTX_MATCH, CtxId = ReportRules.CtxIdOf(GV.Str(result.Get(MATCH_ROOM_KEY, ""))),
                CtxT = reportT,
            }, this);
            if (friendSlot != null)
            {
                UiLayout.SetCustomMinimumSize(reportButton, new Vector2(130f, 44f));
                UiLayout.SetSizeFlagsVertical(reportButton, UiLayout.SIZE_SHRINK_CENTER);
                friendSlot.Add(reportButton);
            }
            else
            {
                Place(reportButton, 0.36f, 0.455f);
                page2.Add(reportButton);
            }
        }

        bool TakesChallenges()
        {
            long who = game != null ? GV.Int(game.Settings.Get("challenges_from", GameState.CHALLENGES_EVERYONE)) : GameState.CHALLENGES_EVERYONE;
            return who == GameState.CHALLENGES_EVERYONE || (who == GameState.CHALLENGES_FRIENDS && game != null && game.IsFriend(peerId));
        }

        void Say(string text, Color? col = null)
        {
            if (status == null) return;
            status.text = text;
            status.style.color = col ?? UiKit.TEXT;
        }

        void SetRematch(string text, bool enabled)
        {
            if (rematch == null) return;
            UiKit.SetCaption(rematch, text);
            rematch.Disabled = !enabled;
            rematch.style.opacity = enabled ? 1f : 0.6f;
        }

        void OnRematch()
        {
            if (starting || rematch.Disabled) return;
            var cl = Cl();
            if (cl != null && cl.HasInvite() && ResultsRules.IsRematchInvite(cl.InviteFrom(), peerId, WantedTeam))
            {
                TakeChallenge();           // their fresh challenge is here already: this tap takes it
                return;
            }
            want = true;
            if (teamAgain && cl != null)
                cl.PlayAgain = new GDict { { "id", peerId }, { "size", GV.Int(againTeam.Get("size", 0L)) }, { "coop", GV.Truthy(againTeam.Get("coop", false)) } };
            if (Match != null && Match.AskRematch(TakesChallenges()))
            {
                if (theyWant) Agree();
                else
                {
                    SetRematch("ASKED", false);
                    Say(Word + " ASKED: WAITING FOR " + PeerName);
                }
                return;
            }
            ChallengeNow();                // the match's session is gone
        }

        /// <summary>The other player tapped REMATCH ("rm"): this screen asks, or both want it now.</summary>
        void OnTheyWant()
        {
            if (theyWant) return;
            theyWant = true;
            theyTake = Match == null || Match.RematchTheyTake;
            if (want) Agree();
            else if (!starting)
            {
                SetRematch(Caption, true);
                Say(PeerName + " " + Wants, UiKit.ACCENT);
            }
        }

        /// <summary>Both want the rematch: out of the old session; the phone whose challenge the other takes sends a fresh one a moment later.</summary>
        void Agree()
        {
            bool iTake = TakesChallenges();
            bool host = Match == null || Match.Hosted();
            bool guestTakes = host ? theyTake : iTake;
            bool hostTakes = host ? iTake : theyTake;
            bool iInvite = host ? guestTakes : (!guestTakes && hostTakes);
            if (teamAgain && !guestTakes)
            {
                StopWanting();
                Say("DUEL CHALLENGES FROM LEAVES THE HOST OUT: NO " + Word, UiKit.BAD);
                SetRematch(Caption, false);
                return;
            }
            if (!guestTakes && !hostTakes)
            {
                StopWanting();
                Say("DUEL CHALLENGES ARE OFF ON BOTH PHONES: NO REMATCH", UiKit.BAD);
                SetRematch("REMATCH", false);
                return;
            }
            starting = true;
            SetRematch("STARTING", false);
            Say("STARTING " + What + "...", UiKit.ACCENT);
            Match?.LeaveSession();
            if (iInvite) inviteMs = UiTime.TicksMs + ResultsRules.INVITE_DELAY_MS;
            else
            {
                awaitMs = UiTime.TicksMs + ResultsRules.AWAIT_MS;
                var cl = Cl();
                if (cl != null && cl.HasInvite() && ResultsRules.IsRematchInvite(cl.InviteFrom(), peerId, WantedTeam)) TakeChallenge();
            }
        }

        /// <summary>The match's session is gone: a fresh challenge from here (the old guest first gives the old host's a moment).</summary>
        void ChallengeNow()
        {
            starting = true;
            SetRematch("STARTING", false);
            Say(CoopAgain ? "INVITING " + PeerName + " AGAIN..." : "SENDING " + PeerName + " A REMATCH CHALLENGE...");
            Match?.LeaveSession();
            bool host = Match == null || Match.Hosted();
            inviteMs = UiTime.TicksMs + (host ? ResultsRules.INVITE_DELAY_MS : ResultsRules.GUEST_GRACE_MS);
        }

        void SendChallenge()
        {
            var cl = Cl();
            if (cl == null)
            {
                GiveUp(PeerName + " IS NOT ONLINE NOW");
                return;
            }
            if (cl.HasInvite() && GV.Str(cl.InviteFrom().Get("id", "")) == peerId)
            {
                TakeChallenge();           // theirs came first: take it rather than cross it
                return;
            }
            if (cl.WaitingFor() != "" && GV.Str(cl.Opponent.Get("id", "")) == peerId) return;     // (already sent)
            if (!cl.Peers.Has(peerId)) GiveUp(PeerName + " IS NOT ONLINE NOW");
            else if (!(teamAgain ? cl.TeamInvite(peerId, GV.Int(againTeam.Get("size", 0L)), GV.Truthy(againTeam.Get("coop", false))) : cl.Invite(peerId)))
                GiveUp("COULD NOT SEND THE CHALLENGE: TAP " + Caption + " AGAIN");
            else Say(Word + ": WAITING FOR " + PeerName + "...", UiKit.ACCENT);
        }

        /// <summary>Takes the old opponent's fresh challenge (out of the old session first).</summary>
        void TakeChallenge()
        {
            starting = true;
            inviteMs = 0;
            awaitMs = 0;
            Match?.LeaveSession();
            Cl()?.Answer(true);
            SetRematch("STARTING", false);
            Say("STARTING " + What + "...", UiKit.ACCENT);
        }

        void GiveUp(string why)
        {
            starting = false;
            want = false;
            inviteMs = 0;
            awaitMs = 0;
            Say(why, UiKit.BAD);               // (Cloud.PlayAgain stays: their next invite still comes here)
            SetRematch(Caption, true);
        }

        void StopWanting()
        {
            want = false;
            ForgetPlayAgain();
        }

        void ForgetPlayAgain()
        {
            var cl = Cl();
            if (teamAgain && cl != null && GV.Str(cl.PlayAgain.Get("id", "")) == peerId) cl.PlayAgain = new GDict();
        }

        void OnInvited(string who)
        {
            var cl = Cl();
            if (cl == null || !cl.HasInvite()) return;       // (answered already)
            var inv = cl.InviteFrom();
            if (loading || !ResultsRules.IsRematchInvite(inv, peerId, WantedTeam))
            {
                cl.Answer(false);
                return;
            }
            if (want || starting) TakeChallenge();
            else
            {
                theyWant = true;
                SetRematch("ACCEPT", true);
                Say(PeerName + " " + Wants, UiKit.ACCENT);
            }
        }

        void OnAnswered(bool accepted, string who)
        {
            if (!accepted && starting && !loading) GiveUp(PeerName + " DID NOT TAKE " + What);
        }

        void OnTheirChallengeGone()
        {
            if (theyWant && !starting && !loading)
            {
                theyWant = false;
                SetRematch(Caption, true);
                Say(PeerName + " CALLED " + What + " OFF", UiKit.TEXT_DIM);
            }
        }

        void OnFailed(string who)
        {
            if (starting && !loading) GiveUp("COULD NOT REACH " + PeerName);
        }

        /// <summary>The rematch's session is up: its match loads (after a team match it is that session's team match).</summary>
        void OnSession(bool host)
        {
            if (!starting || loading) return;
            var cl = Cl();
            if (cl == null) return;
            if (teamAgain)
            {
                var tm = GV.Equal(cl.SessionTeam, againTeam) ? SessionTeamMatch?.Invoke(cl) : null;
                if (tm == null || tm.IsEmpty())
                {
                    cl.EndSession("left");         // (not the team asked for: nothing loads)
                    GiveUp("COULD NOT START " + What);
                    return;
                }
                if (game != null) game.TeamMatch = tm;
            }
            else if (!cl.SessionTeam.IsEmpty())
            {
                cl.EndSession("left");             // (a team session on a 1 vs 1's results never loads as a duel)
                GiveUp("COULD NOT START " + What);
                return;
            }
            loading = true;
            inviteMs = 0;
            awaitMs = 0;
            ForgetPlayAgain();
            if (game != null)
            {
                game.Online = true;
                game.RoomRules = cl.SessionRules.Duplicate();
            }
            SetRematch("LOADING", false);
            if (friend != null) friend.Disabled = true;
            Say("LOADING " + What + "...", UiKit.ACCENT);
            StartMatch();
        }

        /// <summary>The match's session ended: the other player went back to the lobby. One that wanted the rematch gets a fresh challenge there.</summary>
        void OnSessionEnded(string reason)
        {
            if (want && !starting && !loading) ChallengeNow();
        }

        void OnAddFriend()
        {
            if (friend == null || friend.Disabled) return;
            var cl = Cl();
            if (cl != null && cl.RequestFriend(enemyId))
            {
                friend.text = "REQUEST SENT";
                friend.Disabled = true;
            }
            else Say("COULD NOT SEND THE FRIEND REQUEST: TRY AGAIN", UiKit.BAD);
        }

        void StepRematch()
        {
            long now = UiTime.TicksMs;
            if (greyAtMs > 0 && now >= greyAtMs)
            {
                greyAtMs = 0;
                if (rematch != null)
                {
                    // results_screen.gd: modulate Color(0.55, 0.55, 0.58, 0.85)
                    rematch.style.opacity = 0.85f;
                    rematch.style.unityBackgroundImageTintColor = new Color(0.55f, 0.55f, 0.58f);
                }
                Say("OPPONENT LEFT", UiKit.TEXT_DIM);
            }
            if (inviteMs > 0 && now >= inviteMs)
            {
                inviteMs = 0;
                SendChallenge();
            }
            if (awaitMs > 0 && now >= awaitMs)
            {
                awaitMs = 0;
                if (!loading) GiveUp("NO CHALLENGE CAME FROM " + PeerName);       // (a team match's play-again stops here too)
            }
        }

        /// <summary>_exit_tree: leaving (LOBBY, back) declines the old opponent's challenge waiting here, calls off the fresh challenge or
        /// team invite this screen sent and nobody took yet, and Cloud no longer takes a team invite for this screen.</summary>
        void ExitTree()
        {
            hero?.Dispose();
            hero = null;
            var cl = subscribed ?? Cl();
            if (subscribed != null)
            {
                subscribed.Invited -= OnInvited;
                subscribed.InviteAnswered -= OnAnswered;
                subscribed.InviteCancelled -= OnTheirChallengeGone;
                subscribed.InviteFailed -= OnFailed;
                subscribed.SessionStarted -= OnSession;
                subscribed.SessionEnded -= OnSessionEnded;
                subscribed = null;
            }
            if (Match != null) Match.RematchAsked -= OnTheyWant;
            if (!(online || teamAgain) || cl == null) return;
            ForgetPlayAgain();
            if (loading) return;
            if (cl.HasInvite() && GV.Str(cl.InviteFrom().Get("id", "")) == peerId) cl.Answer(false);
            if (starting && !cl.InSession && cl.WaitingForId() == peerId && peerId != "") cl.CancelInvite();
        }

        // [sp-e2e] TakeServerRematch took PLAY AGAIN: StartMatch, never the lobby's pairing of a match over a session
        bool serverAgain;

        /// <summary>netarena: a match on the match server, with no Arena behind it (so no arena.Rematch): `server`'s PLAY AGAIN on a new ticket.
        /// After Setup: StartMatch leaves the old room (IMatchRematch.LeaveSession), then `playAgain` (the next match's search); PLAY AGAIN (PLAY
        /// AGAIN TOGETHER for a group, `together`) goes in its place when the screen made none (a DUO / SQUAD's online band has none without the
        /// other phone's player). The online band of a 1 vs 1 against a known player id (online) or of a team match between two phones
        /// (teamAgain) goes first: its REMATCH asks the other phone over a session the server match does not have, so only its ADD FRIEND
        /// stays (with the status line it answers on), and PLAY AGAIN takes REMATCH's place.</summary>
        public void TakeServerRematch(IMatchRematch server, bool together, Action playAgain)
        {
            if (!built || server == null || playAgain == null) return;
            StartMatch = () => { server.LeaveSession(); playAgain(); };
            serverAgain = true;                 // [sp-e2e] PLAY AGAIN is the server's even after the lobby's online load
            if (online || teamAgain)
            {
                if (subscribed != null)
                {
                    subscribed.Invited -= OnInvited;
                    subscribed.InviteAnswered -= OnAnswered;
                    subscribed.InviteCancelled -= OnTheirChallengeGone;
                    subscribed.InviteFailed -= OnFailed;
                    subscribed.SessionStarted -= OnSession;
                    subscribed.SessionEnded -= OnSessionEnded;
                    subscribed = null;
                }
                if (Match != null) Match.RematchAsked -= OnTheyWant;
                ForgetPlayAgain();             // (while teamAgain still says whose it is)
                if (rematch != null)
                {
                    rematch.Pressed -= OnRematch;
                    rematch.RemoveFromHierarchy();
                    rematch = null;
                }
                greyAtMs = 0;
                Say("");
                online = false;
                teamAgain = false;
            }
            if (again != null || roomMatch) return;
            var ag = UiKit.HeroButton(together ? "PLAY AGAIN TOGETHER" : "PLAY AGAIN", together ? 22 : 30, new Vector2(0f, 46f));
            ag.name = together ? "PlayAgainTogether" : "PlayAgain";
            Place(ag, together ? 0.56f : 0.661f, 0.819f);
            again = ag;
            ag.Pressed += PlayAgain;
            Add(ag);
        }
    }
}
