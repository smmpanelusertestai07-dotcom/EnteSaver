// Who stands on the page after a DUO or a SQUAD (ResultsTeam): the player in front, his mates beside him, the best of them first, nobody
// who left, two on a small phone.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class ResultsTeamTests
    {
        static GDict Row(string name, bool ally, bool me = false, string status = "up", string bundle = "neon") => new GDict
        {
            { "name", name }, { "ally", ally }, { "me", me }, { "status", status }, { "bundle", bundle },
        };

        static string Names(List<ResultsTeam.One> team) => string.Join(" ", team.Select(o => o.Name + (o.Best ? "*" : "")));

        [Test]
        public void TheWholeTeamStandsThereTheBestMateFirst()
        {
            var rows = new List<GDict> { Row("ME", true, true), Row("ANN", true), Row("BOB", true, bundle: "royal"), Row("CAT", true, bundle: ""), Row("EVE", false) };
            List<ResultsTeam.One> team = ResultsTeam.Of(rows, 2, "wolf", ResultsTeam.ALL);
            Assert.That(Names(team), Is.EqualTo("ME BOB* ANN CAT"));
            Assert.That(team.Select(o => o.Bundle), Is.EqualTo(new[] { "wolf", "royal", "neon", "default" }), "each in what he wore");
            Assert.That(team.Select(o => o.Me), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That(team.Select(o => o.X), Is.EqualTo(new[] { 0f, -0.75f, 0.75f, -1.5f }));
            Assert.That(team.Select(o => o.Back), Is.EqualTo(new[] { 0f, 0.4f, 0.4f, 0.4f }));
        }

        [Test]
        public void ThePlayerIsTheBestWhenHeIsAndWhenNobodyIs()
        {
            var rows = new List<GDict> { Row("ME", true, true), Row("ANN", true) };
            Assert.That(Names(ResultsTeam.Of(rows, 0, "", ResultsTeam.ALL)), Is.EqualTo("ME* ANN"));
            Assert.That(Names(ResultsTeam.Of(rows, -1, "", ResultsTeam.ALL)), Is.EqualTo("ME* ANN"));
            Assert.That(Names(ResultsTeam.Of(null, -1, null, ResultsTeam.ALL)), Is.EqualTo("*"), "no rows: he alone");
        }

        [Test]
        public void WhoLeftIsNotThereAndTheOthersCloseUp()
        {
            var rows = new List<GDict> { Row("ME", true, true), Row("ANN", true, status: "left"), Row("BOB", true, status: "out") };
            List<ResultsTeam.One> team = ResultsTeam.Of(rows, -1, "", ResultsTeam.ALL);
            Assert.That(Names(team), Is.EqualTo("ME* BOB"));
            Assert.That(team[1].X, Is.EqualTo(-ResultsTeam.BESIDE));
            Assert.That(ResultsTeam.Of(new List<GDict> { Row("ME", true, true), Row("ANN", true, status: "left") }, -1, "", 4).Count, Is.EqualTo(1));
        }

        [Test]
        public void ASmallPhoneShowsTwoAndOneOfThemHasThePose()
        {
            Assert.That(ResultsTeam.Most(0, 12000), Is.EqualTo(2), "the lowest graphics");
            Assert.That(ResultsTeam.Most(2, 3700), Is.EqualTo(2), "4 GB");
            Assert.That(ResultsTeam.Most(1, 5600), Is.EqualTo(4));
            Assert.That(ResultsTeam.Most(1, 0), Is.EqualTo(4), "a phone that does not say");
            var rows = new List<GDict> { Row("ME", true, true), Row("ANN", true), Row("BOB", true) };
            Assert.That(Names(ResultsTeam.Of(rows, 2, "", 2)), Is.EqualTo("ME BOB*"), "the best mate is the one who is shown");
        }
    }
}
