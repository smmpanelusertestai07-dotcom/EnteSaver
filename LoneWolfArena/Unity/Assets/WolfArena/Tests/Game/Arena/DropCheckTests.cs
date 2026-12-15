// duelnet lane, tests only (EditMode): tests/drop_check.gd on main (50e2852; the file's last commit 2eed0be): online
// matches that end before their result, with two arenas over a LoopbackLink (tools/qa/run_checks.sh step "drop"). The
// Godot check plays its four matches one after the other on the same two copies; here each is a test of its own, on
// fresh profiles. A phone's absence is the link's (cloud.gd's AWAY, back, and the grace over) with its frames frozen.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Game.Tests
{
    public class DropCheckTests : DuelFixture
    {
        /// <summary>
        /// 0. The host's session ends while the guest's match is still loading: the guest's arena goes back to the lobby,
        /// which says the other player left, and never plays a match against the bot instead. arena.gd's _ready returns
        /// right after the room's rules: no zone wall, no fighters, no HUD bound, no ambience; the pause and the app's
        /// pause find nothing to open or record.
        /// </summary>
        [Test]
        public void ASessionOverDuringTheLoadGoesBackToTheLobby()
        {
            link.Host.EndSession("left");
            Run(1.0);                               // ("bye" reaches the guest's session: it is over)
            Assert.That(link.Guest.InSession, Is.False);
            Arena g = Load(guest);
            Assert.That(g.Online, Is.False, "no session to play over");
            Assert.That(guest.Game.Online, Is.False);
            Assert.That(guest.Flow.Lobby, Is.EqualTo(1), "back to the lobby");
            Assert.That(Arena.MatchNotice, Is.EqualTo(new List<object>
            {
                "OPPONENT LEFT", "The other player left before the match began. Nothing was counted.",
            }));
            Assert.That(link.Guest.Heard, Is.False, "the arena never listened to the session");
            Assert.That(g.Player, Is.Null, "no fighters: _ready returned before _spawn_fighters");
            Assert.That(g.Bot, Is.Null);
            Assert.That(g.ZoneWall, Is.Null, "no zone wall (_build_zone)");
            Assert.That(guest.Hud.Binds, Is.Zero, "no HUD bound");
            Assert.That(audio.Calls, Has.No.Member("PlayAmbience match_ambience -16"), "no match ambience");
            Assert.That(g.ModeName, Does.Not.Contain("LOCAL"));
            Use(guest);
            g.OpenPause();
            g.GoBack();
            g.AppPaused();
            Assert.That(guest.Screens.Calls, Has.No.Member("OpenPause"), "no pause menu over a match that never was");
            for (int i = 0; i < 600; i++)
                g.Tick(Dt);                         // (its frames until the lobby is up: nothing starts)
            Assert.That(g.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(g.PrepLeft, Is.EqualTo(Arena.PREP_TIME), "no prep runs");
            Assert.That(g.Counted, Is.False, "no match against the bot");
            Assert.That(guest.Count("matches"), Is.Zero);
            Assert.That(guest.History.Count, Is.Zero);
            Assert.That(guest.Session.Notes, Has.No.Member("recorded"));
        }

        /// <summary>
        /// 1. The guest's match takes 11 s to load: the host's arena waits in its first prep (never alone, its clock held).
        /// The guest then quits in the first prep (QUIT MATCH): the match never began, so the host counts no win, no XP and
        /// no match, and its lobby says the other player left; the guest counts nothing either.
        /// </summary>
        [Test]
        public void QuittingInTheFirstPrepCountsNothing()
        {
            Arena h = Load(host);
            Run(11.0);
            Assert.That(h.NetBegun, Is.False, "the first prep waits for the other phone");
            Assert.That(h.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(h.PrepLeft, Is.EqualTo(Arena.PREP_TIME), "its clock waits too");
            Assert.That(link.Host.InSession && link.Guest.InSession, Is.True, "the slow load was not taken for leaving");
            Arena g = Load(guest);
            Assert.That(RunUntil(() => h.NetBegun && g.NetBegun, 5.0), "the match never began after the slow load");
            Run(1.0);
            Assert.That(g.Phase, Is.EqualTo(ArenaPhase.Prep));
            Use(guest);
            g.RecordLeft();                         // QUIT MATCH, as the pause menu does it
            guest.Flow.GotoLobby();
            Assert.That(RunUntil(() => host.Left, 10.0), "the host stayed in the match after the guest quit");
            Assert.That(guest.Left, Is.True);
            Assert.That(h.CalledOff, Is.True);
            Assert.That(host.HudCalls("ShowCenter OPPONENT LEFT|2.6|80|THE MATCH DID NOT START"), Is.EqualTo(1));
            Assert.That(Arena.MatchNotice.Count, Is.EqualTo(2));
            Assert.That(Arena.MatchNotice[0], Is.EqualTo("OPPONENT LEFT"));
            Assert.That(GV.Str(Arena.MatchNotice[1]), Does.Contain("left before the match began"));
            foreach (Phone p in new[] { host, guest })
            {
                Assert.That(p.Count("matches"), Is.Zero, p.Name + ": no match counted");
                Assert.That(p.Count("wins"), Is.Zero, p.Name);
                Assert.That(p.Count("xp"), Is.Zero, p.Name);
                Assert.That(p.History.Count, Is.Zero, p.Name);
            }
        }

        /// <summary>
        /// 2. As its arena appears the guest freezes 8 s (a phone's first load compiles its shaders): neither phone takes
        /// that for leaving, the match begins. In the first fight the guest goes silent twice, well inside the grace (an
        /// app in the background, a phone out of signal): its fighter stands frozen on the host, which decides its HP: it
        /// damages it the first time (back, the guest shows no more HP than the host told it, and its reports heal nothing
        /// back) and eliminates it the second; both end with the same result (the host's VICTORY, the guest's DEFEAT), no
        /// forfeit, no LEFT.
        /// </summary>
        [Test]
        public void ShortAbsencesKeepTheMatch()
        {
            Arena h = Load(host, 1);
            Arena g = Load(guest, 1);
            guest.Frozen = true;
            Run(8.0);
            guest.Frozen = false;
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "the match never reached its fight");
            Assert.That(link.Host.InSession && link.Guest.InSession, Is.True, "a load that froze 8 s was taken for a disconnect");
            Run(1.0);
            RemoteFighter remote = host.Remote;
            for (int i = 0; i < 2; i++)
            {
                GoSilent(guest);
                Assert.That(RunUntil(() => remote.Away, 2.0), "absence " + (i + 1) + ": the guest's fighter was never taken for AWAY");
                Assert.That(remote.DecidedHere, Is.True);
                double goal = i == 0 ? 120.0 : 0.0;
                Use(host);
                for (int n = 0; n < 40 && remote.Alive && remote.HpValue > goal; n++)
                    remote.TakeDamage(30.0, "body", host.Player, host.Player.transform.position);
                if (i == 1)
                {
                    Assert.That(remote.Alive, Is.False, "the frozen fighter could not be eliminated here");
                    Run(5.0);
                    Assert.That(h.Phase, Is.EqualTo(ArenaPhase.End), "the host decided the match while the guest was away");
                    ComeBack(guest);
                    break;
                }
                Assert.That(remote.Alive && remote.HpValue <= goal, Is.True, "the frozen fighter could not be damaged here");
                double left = remote.HpValue;
                Run(5.0);
                ComeBack(guest);
                Assert.That(RunUntil(() => !link.Guest.Rejoining(), 3.0), "the host's word (\"sync\") never came");
                Run(0.5);
                Assert.That(link.Guest.InSession && g.Phase == ArenaPhase.Fight && guest.Player.Alive, Is.True,
                    "the match did not go on after the short absence");
                Assert.That(guest.Player.HpValue, Is.LessThanOrEqualTo(left + 0.5), "the guest kept more HP than the host told it");
                Run(2.0);
                Assert.That(remote.HpValue, Is.LessThanOrEqualTo(left + 0.5), "the guest's fighter healed back what it lost while away");
                Assert.That(h.Phase, Is.EqualTo(ArenaPhase.Fight));
                Run(1.0);
            }
            Assert.That(RunUntil(() => h.ResultShown && g.ResultShown, 30.0), "the match did not end with its result on both");
            Assert.That(host.LastEntry["result"], Is.EqualTo("won"));
            Assert.That(guest.LastEntry["result"], Is.EqualTo("lost"), "the guest's match ended as the host's did");
            Assert.That(h.Forfeit || g.Forfeit, Is.False, "no forfeit");
            Assert.That(HostFirst(host), Is.EqualTo("1:0"));
            Assert.That(HostFirst(guest), Is.EqualTo("1:0"));
            Assert.That(link.Host.InSession && link.Guest.InSession, Is.True);
        }

        /// <summary>
        /// 3. In the fight the guest goes silent past the grace: the host takes that for leaving: a forfeit, its VICTORY
        /// with the real score (no round added), the other player LEFT. The guest, back, knows it was the one away:
        /// CONNECTION LOST, the match counts as LEFT (a defeat), never a second win, and only once.
        /// </summary>
        [Test]
        public void AnAbsencePastTheGraceIsTheHostsWinAndTheGuestsLeft()
        {
            Arena h = Load(host, 2);
            Arena g = Load(guest, 2);
            Assert.That(RunUntil(() => BothFighting(1), 40.0), "the match never reached its fight");
            Run(1.0);
            long hostWins = host.Count("wins"), guestWins = guest.Count("wins"), guestMatches = guest.Count("matches");
            Assert.That(host.Count("matches"), Is.EqualTo(1));
            Assert.That(guestMatches, Is.EqualTo(1));
            GoSilent(guest);
            Run(3.0);
            link.PastGrace(link.Guest);
            Assert.That(RunUntil(() => h.ResultShown, 15.0), "the host's match did not end with its result");
            Assert.That(h.Forfeit, Is.True);
            Assert.That(h.Winner, Is.SameAs(host.Player));
            Assert.That(host.LastEntry["result"], Is.EqualTo("won"));
            Assert.That(host.LastEntry["left_by_them"], Is.EqualTo(true), "HISTORY: VICTORY, OPPONENT LEFT");
            Assert.That(host.Count("wins"), Is.EqualTo(hostWins + 1));
            Assert.That(HostFirst(host), Is.EqualTo("0:0"), "the forfeit added no round");
            Assert.That(host.LastEntry["score"], Is.EqualTo(0L));
            Assert.That(h.Result["opponent_left"], Is.EqualTo(true), "the VICTORY screen says the other player left");
            Assert.That(host.HudCalls("ShowCenter OPPONENT LEFT|2.5|80|YOU WIN"), Is.EqualTo(1));
            Assert.That(host.HudCalls("AddKillFeed GUEST||LEFT"), Is.EqualTo(1), "their fighter: LEFT, nobody's kill");
            // The guest, back after the grace.
            link.ComeBackPastGrace(link.Guest);
            guest.Frozen = false;
            Assert.That(RunUntil(() => guest.Left, 10.0), "the guest stayed in the match after it was away past the grace");
            Assert.That(g.CalledOff, Is.True);
            Assert.That(guest.LastEntry["result"], Is.EqualTo("left"), "the phone that stayed away: LEFT, a defeat");
            Assert.That(guest.History.Count, Is.EqualTo(1), "only once");
            Assert.That(guest.Count("wins"), Is.EqualTo(guestWins));
            Assert.That(guest.Count("matches"), Is.EqualTo(guestMatches), "the match counted once");
            Assert.That(guest.HudCalls("ShowCenter CONNECTION LOST|2.6|80|THE MATCH COUNTS AS LEFT"), Is.EqualTo(1));
            Assert.That(Arena.MatchNotice[0], Is.EqualTo("CONNECTION LOST"));
            Assert.That(GV.Str(Arena.MatchNotice[1]), Does.Contain("connection was lost"));
        }

        // Phone `p` goes silent (its app in the background, out of signal): its link AWAY, its frames frozen.
        void GoSilent(Phone p)
        {
            link.GoAway(p.Session);
            p.Frozen = true;
        }

        // Phone `p` is back within the grace: its frames run again, rejoining until the other phone's word.
        void ComeBack(Phone p)
        {
            p.Frozen = false;
            link.ComeBack(p.Session);
        }
    }
}
