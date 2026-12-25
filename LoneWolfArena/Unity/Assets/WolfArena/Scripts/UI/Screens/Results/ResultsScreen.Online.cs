using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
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
    /// REMATCH is off. A 1 vs 1 on the match server works the same with Server, the match's talk room as its session
    /// (Game/Online/OnlineRematch.cs), and the challenge's match is made on the match server (RematchLobby.cs) where Godot's began
    /// in the challenge's own session (_on_session). New in Unity (REPORT A PLAYER, no Godot source: OWNER CHANGE 15 Dec): REPORT, a small dark button left
    /// of ADD FRIEND's place, for the other real player (friends and blocked players too), opens the REPORT sheet. After a DUO or SQUAD
    /// on the match server it stands on every other player's own row of the two tables instead, a teammate's as well as the other team's.
    /// </summary>
    public sealed partial class ResultsScreen
    {
        /// <summary>LobbyFriends.session_team_match(cloud): the team match of the session that started (the lobby lane's); null until it lands.</summary>
        public static Func<Cloud, GDict> SessionTeamMatch;

        /// <summary>The result's referee room id of a match the game's server refereed (OnlineArenaView.MatchResult writes it;
        /// none: the report names no match, the server takes the day).</summary>
        public const string MATCH_ROOM_KEY = "match_room";
        /// <summary>A row's account id where the match's view was told it (OnlineArenaView.ScoreboardRows; none: no REPORT on it).</summary>
        public const string ROW_ID_KEY = "id";
        /// <summary>The place at the end of a team table's row for its REPORT, and the button in it.</summary>
        public const float REPORT_W = 72f;
        static readonly Vector2 REPORT_ON_ROW = new Vector2(68f, 44f);

        UiButton rematch, friend, reportButton;
        long reportT;                   // when the screen came up: the match's end for a report
        readonly HashSet<string> rowReports = new HashSet<string>(StringComparer.Ordinal);     // the accounts with REPORT on their own row
        Label status;
        bool want, theyWant, theyTake = true, starting, loading, rematchOver;
        long inviteMs, awaitMs, greyAtMs, blockLookMs;
        Cloud subscribed;
        IMatchRematch serverMatch;      // Server, once Setup found that a rematch can be asked for over it
        RematchLobby serverLobby;       // ... and where its match is made

        /// <summary>The match's side of a match on the match server, which has no Arena behind it (App's OnlineScreens; set before Setup):
        /// REMATCH is asked over it when it can be (IServerRematch.CanAsk), else the screen has PLAY AGAIN (TakeServerRematch).</summary>
        public IServerRematch Server;

        /// <summary>The search side such a match's rematch is made by (the app's; a test's own goes here before Setup).</summary>
        public Func<LobbyOnline> SearchSide = () => RoomTickets.Online;

        /// <summary>The way into the rematch's match once its seat is there (App's OnlineScreens: out of the old match, then LoadMatch).</summary>
        public Action StartRematch;

        static Cloud Cl() => Services.TryGet<Cloud>(out var c) ? c : null;

        bool CoopAgain => teamAgain && GV.Truthy(againTeam.Get("coop", false));
        /// The other one's phone takes no duels: there is no rematch, and it is his to change. (This phone's own: QuickSearch.NOBODY_TEXT.)
        public const string FRIEND_DUELS_OFF = "Your friend has duels turned off. No rematch.";
        string Caption => CoopAgain ? "PLAY AGAIN TOGETHER" : "REMATCH";
        string Word => CoopAgain ? "PLAY AGAIN" : "REMATCH";
        string What => CoopAgain ? "THE NEXT MATCH" : "THE REMATCH";
        string Wants => CoopAgain ? "WANTS TO PLAY AGAIN" : "WANTS A REMATCH";
        string PeerName => GStr.ToUpper(peerName);
        IMatchRematch Match => serverMatch ?? arena?.Rematch;
        GDict WantedTeam => teamAgain ? againTeam : new GDict();

        public bool Loading => loading;
        public bool Starting => starting;
        /// <summary>REPORT (node "Report"; null when there is nobody to report, or each player has it on his own row).</summary>
        public UiButton ReportButton => reportButton;

        /// <summary>The team tables' rows have a place for REPORT (a "Report" on each TeamRow_i whose player can be reported).</summary>
        bool RowReports => rowReports.Count > 0;

        /// <summary>What the two tables need beside Godot's 1120 for it (as much of it as the screen has).</summary>
        float ReportRoom => RowReports ? 2f * REPORT_W : 0f;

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

        bool CanReport(string id) => game != null && game.IsPlayerId(id) && ReportHooks.CanReport(id);

        /// <summary>The REPORT sheet over this screen for exactly `id`, called `who`, and the match ("match": the referee's room id
        /// when the result has one, the time the screen came up as the match's end).</summary>
        void Report(string id, string who) => ReportHooks.Open(new ReportTarget
        {
            Id = id, Name = who, Ctx = ReportRules.CTX_MATCH, CtxId = ReportRules.CtxIdOf(GV.Str(result.Get(MATCH_ROOM_KEY, ""))), CtxT = reportT,
        }, this);

        /// <summary>The account REPORT on a team table's row is for: another real player's whose id the match's view was told ("": none; the
        /// own row, a bot's, one that says no id).</summary>
        string ReportIdOf(GDict row)
        {
            if (GV.Truthy(row.Get("me", false)) || GV.Truthy(row.Get("bot", false))) return "";
            string id = GV.Str(row.Get(ROW_ID_KEY, ""));
            return CanReport(id) ? id : "";
        }

        /// <summary>That row's REPORT (null: none).</summary>
        UiButton ReportButtonOf(GDict row)
        {
            string id = ReportIdOf(row), who = GV.Str(row.Get("name", ""));
            if (id == "") return null;
            var b = UiKit.Button(ReportRules.REPORT, 14, "dark", REPORT_ON_ROW);
            b.name = "Report";
            b.Pressed += () => Report(id, who);
            return b;
        }

        /// <summary>The place for it at the row's end (null: nobody to report there, the place stays empty).</summary>
        static VisualElement ReportPlace(UiButton report)
        {
            var place = new VisualElement { pickingMode = PickingMode.Ignore };
            place.style.alignItems = Align.FlexEnd;
            if (report != null) place.Add(report);
            return Share(place, 0f, REPORT_W);
        }

        /// <summary>REPORT for `id` (another real player: ReportHooks.CanReport) without a row of his own that has it, left of ADD FRIEND on
        /// the head of the opponent's table, else left of its place in the button band.</summary>
        void AddReportButton(string id, string who)
        {
            if (!CanReport(id) || rowReports.Contains(id)) return;
            reportButton = UiKit.Button(ReportRules.REPORT, 20, "dark", new Vector2(0f, 46f));
            reportButton.name = "Report";
            reportButton.Pressed += () => Report(id, who);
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
            if (starting || rematch.Disabled || rematchOver) return;
            var cl = Cl();
            if (cl != null && cl.HasInvite() && ResultsRules.IsRematchInvite(cl.InviteFrom(), peerId, WantedTeam))
            {
                TakeChallenge();           // their fresh challenge is here already: this tap takes it
                return;
            }
            if (Blocked()) return;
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
                Say(host ? FRIEND_DUELS_OFF : QuickSearch.NOBODY_TEXT, UiKit.BAD);
                SetRematch(Caption, false);
                return;
            }
            if (!guestTakes && !hostTakes)
            {
                StopWanting();
                Say(QuickSearch.NOBODY_TEXT, UiKit.BAD);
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
            if (!cl.Peers.Has(peerId))
            {
                GiveUp(PeerName + " IS NOT ONLINE NOW");
                return;
            }
            serverLobby?.Open();
            if (!(teamAgain ? cl.TeamInvite(peerId, GV.Int(againTeam.Get("size", 0L)), GV.Truthy(againTeam.Get("coop", false))) : cl.Invite(peerId)))
                GiveUp("The challenge was not sent. Tap " + Caption + " again.");
            else Say(Word + ": WAITING FOR " + PeerName + "...", UiKit.ACCENT);
        }

        /// <summary>Takes the old opponent's fresh challenge (out of the old session first).</summary>
        void TakeChallenge()
        {
            starting = true;
            inviteMs = 0;
            awaitMs = 0;
            Match?.LeaveSession();
            serverLobby?.Open();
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
            serverLobby?.Close();
            Say(why, UiKit.BAD);               // (Cloud.PlayAgain stays: their next invite still comes here)
            SetRematch(Caption, true);
        }

        /// <summary>The other player was blocked here since (the REPORT sheet over these results: new in Unity, as REPORT is): no rematch with
        /// him, whatever was under way (his challenge taken here is given back, as on the way out). True when he is.</summary>
        bool Blocked()
        {
            if (game == null || !game.IsBlocked(peerId)) return false;
            bool taken = starting && serverMatch != null;
            starting = false;
            inviteMs = 0;
            awaitMs = 0;
            StopWanting();
            serverLobby?.Close();
            if (taken) Cl()?.RefuseChallengeCode();
            Say("");
            SetRematch(Caption, false);
            return true;
        }

        /// <summary>The rematch's match on the match server is there for both (RematchLobby: this phone's seat came, as _on_session's session
        /// was up): it loads.</summary>
        public void LoadRematch()
        {
            if (loading) return;
            starting = true;
            loading = true;
            inviteMs = 0;
            awaitMs = 0;
            if (game != null) game.Online = true;
            SetRematch("LOADING", false);
            if (friend != null) friend.Disabled = true;
            Say("LOADING " + What + "...", UiKit.ACCENT);
            (StartRematch ?? LoadMatch)();
        }

        /// <summary>The rematch's match on the match server did not start (RematchLobby): `gone`, the other phone never came to it.</summary>
        public void RematchFailed(bool gone)
        {
            if (starting && !loading) GiveUp(gone ? "COULD NOT REACH " + PeerName : "COULD NOT START " + What);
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
            if (want && !starting && !loading && !Blocked()) ChallengeNow();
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
            else Say(SocialTexts.NOT_SENT, UiKit.BAD);
        }

        void StepRematch()
        {
            if (rematchOver) return;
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
            if (starting && !loading && now >= blockLookMs)
            {
                blockLookMs = now + 1000;      // (blocked while a challenge is on its way: the Cloud took it back, no answer comes)
                if (Blocked()) return;
            }
            serverLobby?.Process();
        }

        void ExitTree()
        {
            hero?.Dispose();
            hero = null;
            LeaveRematch();
        }

        /// <summary>LOBBY and Android back: the rematch's part of the screen leaves first, as Godot's left the tree before its match's session
        /// ended (_exit_tree; the scene goes a moment later here): a rematch asked for sends no challenge on the way out.</summary>
        void ToLobby()
        {
            LeaveRematch();
            GoLobby();
        }

        /// <summary>_exit_tree: leaving (LOBBY, back) declines the old opponent's challenge waiting here, calls off the fresh challenge or
        /// team invite this screen sent and nobody took yet, and Cloud no longer takes a team invite for this screen. Unity only: a
        /// challenge taken here whose match is not there yet is given back (the match server's room takes longer than Godot's session
        /// did): the one who sent it hears it at once, and this player's lobby is not pulled into a match he left.</summary>
        void LeaveRematch()
        {
            if (rematchOver) return;
            rematchOver = true;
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
            serverLobby?.Close();              // (a rematch that loads has its seat already: only the search side lets these results go)
            if (loading) return;
            if (cl.HasInvite() && GV.Str(cl.InviteFrom().Get("id", "")) == peerId) cl.Answer(false);
            if (starting && !cl.InSession && cl.WaitingForId() == peerId && peerId != "") cl.CancelInvite();
            if (starting && serverMatch != null) cl.RefuseChallengeCode();     // (nothing unless a challenge taken here waits for its room)
        }

        // [sp-e2e] TakeServerRematch took PLAY AGAIN: StartMatch, never the lobby's pairing of a match over a session
        bool serverAgain;

        /// <summary>netarena: a match on the match server, with no Arena behind it (so no arena.Rematch): `server`'s PLAY AGAIN on a new ticket.
        /// After Setup: StartMatch leaves the old room (IMatchRematch.LeaveSession), then `playAgain` (the next match's search); PLAY AGAIN (PLAY
        /// AGAIN TOGETHER for a group, `together`: not after a forfeit, a player who LEFT or a match that ended, as team_again_offered has it) goes
        /// in its place when the screen made none (a DUO / SQUAD's online band has none without the other phone's player). A 1 vs 1 whose
        /// rematch is asked over Server keeps its band: REMATCH in PLAY AGAIN's place (results_screen.gd _build_online). Any other online band (a
        /// 1 vs 1 against a known player id with nobody to ask, a team match between two phones: teamAgain) goes first: its REMATCH asks over
        /// a session the server match does not have, so only its ADD FRIEND stays (with the status line it answers on), and PLAY AGAIN
        /// takes REMATCH's place.</summary>
        public void TakeServerRematch(IMatchRematch server, bool together, Action playAgain)
        {
            if (!built || server == null || playAgain == null) return;
            StartMatch = () => { server.LeaveSession(); playAgain(); };
            serverAgain = true;                 // [sp-e2e] PLAY AGAIN is the server's even after the lobby's online load
            if (online && serverMatch != null) return;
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
            if (again != null || roomMatch || (together && !ResultsRules.AllStayed(result))) return;
            var ag = UiKit.HeroButton(together ? "PLAY AGAIN TOGETHER" : "PLAY AGAIN", together ? 22 : 30, new Vector2(0f, 46f));
            ag.name = together ? "PlayAgainTogether" : "PlayAgain";
            Place(ag, together ? 0.56f : 0.661f, 0.819f);
            again = ag;
            ag.Pressed += PlayAgain;
            Add(ag);
        }
    }
}
