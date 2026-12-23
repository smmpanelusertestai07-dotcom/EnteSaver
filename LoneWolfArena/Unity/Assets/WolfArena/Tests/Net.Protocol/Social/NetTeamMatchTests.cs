// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetTeamMatchTests.cs (NUnit; dotnet and Unity).
// NetTeamMatch (scripts/net_team_match.gd at the pin 19eeff1) against Goldens/Social/net_team_match.txt, which the real
// Godot 4.7.2 made from the game's own net_team_match.gd (Goldens/Social/make_social.gd): FILL_S and fill_s() for 8
// values of LW_FILL_S; and tests/team_lobby_unit.gd's check of them. The golden's other numbers are the phone-to-phone
// search's, which the match server replaces (the owner, 5 Dec 22:40 IST: NetTeamMatch.cs says why).
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NetTeamMatchTests
    {
        const string FILE = "net_team_match.txt";

        /// net_team_match.gd's numbers of the phone-to-phone search.
        static readonly string[] REPLACED_CONSTS = { "SEEK_S", "SEEN_MS", "SNUB_MS" };

        [Test]
        public void EveryNetTeamMatchFunctionIsPorted()
        {
            var fns = new SortedSet<string>(StringComparer.Ordinal);
            foreach (GoldenCase c in SocialGolden.Cases(FILE))
                fns.Add(c.Fn);
            Assert.That(fns, Is.EquivalentTo(new[] { "const", "fill_s" }), "every function of " + FILE + " has its test here");
        }

        // FILL_S as Godot has it; the search's own numbers are not in NetTeamMatch (a port of one updates this list).
        [Test]
        public void Constants()
        {
            int n = SocialGolden.Check(FILE, "const", c =>
            {
                string name = (string)c.Args[0];
                FieldInfo f = typeof(NetTeamMatch).GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (Array.IndexOf(REPLACED_CONSTS, name) >= 0)
                {
                    Assert.That(f, Is.Null, name + " is the phone-to-phone search's");
                    return c.Out;
                }
                Assert.That(f, Is.Not.Null, "NetTeamMatch." + name);
                Assert.That(f.IsLiteral, Is.True, "NetTeamMatch." + name + " is a const");
                return f.GetRawConstantValue();
            });
            Assert.That(n, Is.EqualTo(4));
        }

        // fill_s's arg: LW_FILL_S's value ("": not set) in a test run of the editor binary.
        [Test]
        public void FillS()
        {
            int n = SocialGolden.Check(FILE, "fill_s", c => NetTeamMatch.FillSFrom((string)c.Args[0]));
            Assert.That(n, Is.EqualTo(8));
        }

        // Under dotnet and in the Unity Editor (Godot's editor binary) fill_s reads LW_FILL_S itself.
        [Test, Category("NotOnThePhone")]   // (a player's build never reads LW_FILL_S)
        public void FillSReadsLwFillSOutsideAPlayerBuild()
        {
            string before = Environment.GetEnvironmentVariable("LW_FILL_S");
            try
            {
                Environment.SetEnvironmentVariable("LW_FILL_S", "3");
                Assert.That(NetTeamMatch.FillS(), Is.EqualTo(3.0));
                Environment.SetEnvironmentVariable("LW_FILL_S", "0.5");
                Assert.That(NetTeamMatch.FillS(), Is.EqualTo(1.0));
                Environment.SetEnvironmentVariable("LW_FILL_S", null);
                Assert.That(NetTeamMatch.FillS(), Is.EqualTo(NetTeamMatch.FILL_S));
            }
            finally
            {
                Environment.SetEnvironmentVariable("LW_FILL_S", before);
            }
        }

        // tests/team_lobby_unit.gd b9fed5b _routing: 1 of its checks (the rest are the lobby's and GameState's).
        [Test]
        public void TheTeamSearchPlaysBotsAfterFillS()
        {
            Assert.That(NetTeamMatch.FillS() >= 1.0 && NetTeamMatch.FILL_S == 25.0, Is.True,
                "the team search plays bots after FILL_S (LW_FILL_S in tests)");
        }
    }
}
