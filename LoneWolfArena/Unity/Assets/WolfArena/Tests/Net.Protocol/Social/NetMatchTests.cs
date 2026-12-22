// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetMatchTests.cs (NUnit; dotnet and Unity).
// NetMatch (scripts/net_match.gd at the pin 19eeff1) against Goldens/Social/net_match.txt, which the real Godot 4.7.2
// made from the game's own net_match.gd (Goldens/Social/make_social.gd): allowed() under every DUEL CHALLENGES FROM
// (missing, 0, 1, 2, 1.0 and 3) for this phone, a friend, a blocked friend and a stranger. The golden's other cases
// (the search's numbers and skip_ms) are the phone-to-phone pairing, which the match server replaces (the owner, 5 Dec
// 22:40 IST): NetMatch.cs says why, and these tests hold that nothing of it is ported unnoticed. And the rule half of
// tests/team_net_unit.gd's checks of DUEL CHALLENGES FROM on team invites (TeamInvitesFollowDuelChallengesFrom). The
// allowed cases run twice: through NetMatch.Link (Allowed) and over a GameState (AllowedOverAGameState: Cloud's call).
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NetMatchTests
    {
        const string FILE = "net_match.txt";

        static readonly string[] PORTED = { "allowed" };

        /// The golden's functions the match server replaces, each with what it was.
        static readonly Dictionary<string, string> REPLACED = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["skip_ms"] = "how long a seeker that left this phone's quick challenge unanswered is skipped",
            ["fill_snubbed"] = "a step of skip_ms's golden run (its list of skipped seekers overflowing)",
        };

        /// net_match.gd's numbers, all the phone-to-phone search's.
        static readonly string[] REPLACED_CONSTS = { "SEEK_S", "SEEK_ALONE_S", "SEEN_MS", "SNUB_MS", "SILENT_MS", "SILENT_AGAIN_MS", "SNUBBED_MAX" };

        TestSocialLink link;

        [SetUp]
        public void SetUp() => NetMatch.Link = link = new TestSocialLink();

        [TearDown]
        public void TearDown() => NetMatch.Link = null;

        [Test]
        public void EveryNetMatchFunctionIsPortedOrReplaced()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            var placed = new SortedSet<string>(PORTED, StringComparer.Ordinal) { "const" };
            placed.UnionWith(REPLACED.Keys);
            Assert.That(fns, Is.EquivalentTo(placed), "every function of " + FILE + " is ported or replaced by the match server");
        }

        // The search's numbers are the match server's now: none is in NetMatch (a port of one updates this list).
        [Test]
        public void TheSearchNumbersAreNotPorted()
        {
            var names = new List<string>();
            foreach (GoldenCase c in SocialGolden.Of(FILE, "const"))
                names.Add((string)c.Args[0]);
            Assert.That(names, Is.EquivalentTo(REPLACED_CONSTS));
            foreach (string name in names)
                Assert.That(typeof(NetMatch).GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static), Is.Null, name);
        }

        // allowed's args: [id, mine, the state: challenges_from (null: not in the settings), friends, blocked].
        [Test]
        public void Allowed()
        {
            int n = SocialGolden.Check(FILE, "allowed", c =>
            {
                NetMatch.Link = link = new TestSocialLink();
                var state = (GoldenObject)c.Args[2];
                if (state["challenges_from"] != null)
                    link.Settings["challenges_from"] = state["challenges_from"];
                foreach (object id in (List<object>)state["friends"])
                    link.Friends.Add((string)id);
                foreach (object id in (List<object>)state["blocked"])
                    link.Blocked.Add((string)id);
                return NetMatch.Allowed((string)c.Args[0], (string)c.Args[1]);
            });
            Assert.That(n, Is.EqualTo(30));
        }

        // The same 30 cases over a GameState (what Cloud asks: NetMatch.Allowed(game, id, mine), the rule over the
        // Cloud's own GameState: its friends and blocks in the profile, DUEL CHALLENGES FROM in the settings), with no
        // NetMatch.Link set at all.
        [Test]
        public void AllowedOverAGameState()
        {
            NetMatch.Link = null;
            int n = SocialGolden.Check(FILE, "allowed", c =>
            {
                var game = new GameState(new MemoryFileStore(), new FakeClock(), null, new RecordingLog());
                var state = (GoldenObject)c.Args[2];
                if (state["challenges_from"] != null)
                    game.Settings["challenges_from"] = state["challenges_from"];
                else
                    game.Settings.Erase("challenges_from");      // (null: not in the settings, not a new install's 0)
                var friends = new GDict();
                foreach (object id in (List<object>)state["friends"])
                    friends[(string)id] = new GDict { { "name", "PAL" } };
                game.Profile["friends"] = friends;
                var blocked = new List<object>();
                foreach (object id in (List<object>)state["blocked"])
                    blocked.Add(new GDict { { "id", (string)id }, { "name", "" }, { "t", 0L } });
                game.Profile["blocked"] = blocked;
                return NetMatch.Allowed(game, (string)c.Args[0], (string)c.Args[1]);
            });
            Assert.That(n, Is.EqualTo(30));
            Assert.That(NetMatch.Allowed(null, "fedcba9876543210fedcba9876543210", "0123456789abcdef0123456789abcdef"), Is.False,
                "[C#] no GameState: nobody (DUEL CHALLENGES FROM is the profile's)");
        }

        // tests/team_net_unit.gd 762307b _team_invites and _play_again: 7 of their checks, the rule half (Cloud shows or
        // takes a team invite, a play-again's too, only from a player NetMatch.allowed lets in: cloud.gd 2110). 5 of them
        // turn on allowed's answer; for the 2 of a blocked player Cloud ignores the invite before it asks, and allowed
        // refuses that player as well. What Cloud then does (shows the invite, declines it with "dec", ignores it) needs a
        // Cloud: Cloud.Teams (STEP 2d) ports these checks whole.
        [Test]
        public void TeamInvitesFollowDuelChallengesFrom()
        {
            const string ME = "0123456789abcdef0123456789abcdef", RIVAL = "fedcba9876543210fedcba9876543210";
            bool Allowed(bool friend, long challengesFrom, bool blocked = false)
            {
                NetMatch.Link = link = new TestSocialLink();
                if (friend)
                    link.Friends.Add(RIVAL);
                if (blocked)
                    link.Blocked.Add(RIVAL);
                link.Settings["challenges_from"] = challengesFrom;
                return NetMatch.Allowed(RIVAL, ME);
            }
            // _team_invites: the rival is a friend.
            Assert.That(Allowed(true, GameState.CHALLENGES_FRIENDS), Is.True, "with challenges from friends only, a friend's team invite is shown");
            Assert.That(Allowed(true, GameState.CHALLENGES_NOBODY), Is.False, "with challenges from nobody, a team invite is declined");
            Assert.That(Allowed(true, GameState.CHALLENGES_EVERYONE, blocked: true), Is.False, "a blocked player's team invite is ignored");
            // _play_again: the rival is not a friend; this phone wants to play again with them.
            Assert.That(Allowed(false, GameState.CHALLENGES_EVERYONE), Is.True,
                "while PLAY AGAIN TOGETHER with that player is wanted, their co-op invite is taken (friend or not)");
            Assert.That(Allowed(false, GameState.CHALLENGES_NOBODY), Is.False, "with challenges from nobody, a wanted play-again invite is declined");
            Assert.That(Allowed(false, GameState.CHALLENGES_FRIENDS), Is.False,
                "with challenges from friends only, a stranger's play-again invite is declined");
            Assert.That(Allowed(false, GameState.CHALLENGES_EVERYONE, blocked: true), Is.False, "a blocked player's play-again invite is ignored");
        }

        // NetMatch reads Game's friends, blocks and settings through NetMatch.Link: without one, a call that needs it
        // says so; no id and this phone's own id are refused before it is read, as in Godot.
        [Test]
        public void WithoutItsLinkAllowedSaysWhatIsMissing()
        {
            NetMatch.Link = null;
            Assert.That(NetMatch.Allowed("", "0123456789abcdef0123456789abcdef"), Is.False);
            Assert.That(NetMatch.Allowed("0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef"), Is.False);
            var ex = Assert.Throws<InvalidOperationException>(() => NetMatch.Allowed("fedcba9876543210fedcba9876543210", "0123456789abcdef0123456789abcdef"));
            Assert.That(ex.Message, Does.Contain("NetMatch.Link is not set"));
        }
    }
}
