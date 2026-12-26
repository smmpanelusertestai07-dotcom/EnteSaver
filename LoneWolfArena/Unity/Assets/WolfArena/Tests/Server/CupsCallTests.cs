// When a cup calls its player (Scripts/Server/CupsCall.cs), new in Unity (design/CUPS.txt): what he must do now, until when, and
// how soon the server is asked again. The lists are those of Goldens/Server/cups_said.json, and some made here.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public sealed class CupsCallTests
    {
        const long START = 1798381800000, MIN = 60000;

        static List<CupCard> Said(string name) => CupsData.ListOf((GDict)((GDict)GodotJson.ParseString(Golden.Text("cups_said.json")))[name]);

        static CupCard Mine(string phase, long start = START, string me = CupsRules.IN, string kind = CupsRules.KNOCKOUT) =>
            new CupCard { Cid = "0123456789abcdef", Name = "NIGHT CUP", Kind = kind, Phase = phase, Me = me, Start = start, Most = 8 };

        [Test]
        public void TheCheckInCallsUntilItCloses_TheLastMinuteIsAnotherLook()
        {
            List<CupCard> list = Said("list_check");
            CupCall c = CupsCall.Of(list, START - 12 * MIN);
            Assert.That((c.Kind, c.Head, c.Sub, c.Urgent, c.Until), Is.EqualTo((CupCallKind.Check, "CHECK IN NOW", "EVENING CUP: UNTIL 7:55 PM", false, START - 6 * MIN)));
            c = CupsCall.Of(list, c.Until);
            Assert.That((c.Sub, c.Urgent, c.Until), Is.EqualTo(("EVENING CUP: THE LAST MINUTE", true, START - 5 * MIN)));
            Assert.That(CupsCall.Of(list, c.Until).Kind, Is.EqualTo(CupCallKind.None), "closed");
            foreach (CupCard x in list)
                x.Checked = true;
            Assert.That(CupsCall.Of(list, START - 12 * MIN).Kind, Is.EqualTo(CupCallKind.None));
        }

        [Test]
        public void AMatchThatIsCalledComesFirst_OneThatIsOnBeforeIt()
        {
            List<CupCard> list = Said("list_run");
            CupNext n = list.Single(x => x.Next != null).Next;
            list.Add(Mine(CupsRules.CHECK, n.At + 10 * MIN));
            CupCall c = CupsCall.Of(list, n.At + 1000);
            Assert.That((c.Kind, c.Head, c.Sub, c.Key, c.Until), Is.EqualTo((CupCallKind.Match, "YOUR MATCH: P7", "BE THERE BY 8:03 PM", n.Gid, n.Late - MIN)));
            c = CupsCall.Of(list, n.Late - 30000);
            Assert.That((c.Urgent, c.Sub, c.Until), Is.EqualTo((true, "THE LAST MINUTE: TAP TO GO", n.Late)));
            Assert.That(CupsCall.Of(list, n.Late).Kind, Is.EqualTo(CupCallKind.Check), "too late there: his other cup calls");
            n.Playing = true;
            Assert.That((CupsCall.Of(list, n.Late).Head, CupsCall.Of(list, n.Late).Urgent), Is.EqualTo(("YOUR MATCH IS ON", false)));
            n.Without = true;
            Assert.That(CupsCall.Of(list, n.Late).Kind, Is.EqualTo(CupCallKind.Check), "his team plays without him: nothing to go back to");
        }

        [Test]
        public void AMatchOfHisOwnChoiceIsAskedAboutTenMinutesBeforeHisCupAndWhileItRuns()
        {
            CupCard c = Mine(CupsRules.SET);
            var list = new List<CupCard> { c };
            Assert.That(CupsCall.Soon(list, START - 5 * MIN), Is.Null, "he has not checked in: the bar says so");
            c.Checked = true;
            Assert.That(CupsCall.Soon(list, START - 10 * MIN - 1), Is.Null, "there is time for a match");
            Assert.That(CupsCall.Soon(list, START - 10 * MIN), Is.SameAs(c));
            Assert.That(CupsCall.SoonText(c), Is.EqualTo("YOUR CUP STARTS AT 8:00 PM. PLAY ANYWAY?"));
            CupCard sooner = Mine(CupsRules.RUN, START - 20 * MIN);
            list.Add(sooner);
            Assert.That(CupsCall.Soon(list, START - 10 * MIN), Is.SameAs(sooner));
            Assert.That(CupsCall.SoonText(sooner), Is.EqualTo("YOUR CUP IS RUNNING. PLAY ANYWAY?"));
            sooner.Still = false;
            Assert.That(CupsCall.Soon(list, START - 11 * MIN), Is.Null, "out of the knock-out: nothing calls him any more");
            sooner.Kind = CupsRules.LEAGUE;
            Assert.That(CupsCall.Soon(list, START - 11 * MIN), Is.Null, "a league calls him only when he asks for a match");
            sooner.Next = new CupNext();
            Assert.That(CupsCall.Soon(list, START - 11 * MIN), Is.SameAs(sooner));
            foreach (string phase in new[] { CupsRules.DONE, CupsRules.PAID, CupsRules.OFF })
            {
                c.Phase = phase;
                Assert.That(CupsCall.Soon(new[] { c }, START), Is.Null, phase);
            }
            Assert.That(CupsCall.Soon(null, START), Is.Null);
        }

        [Test]
        public void WhoIsInNoCupIsNotCalledAndAsksNothing()
        {
            CupCard other = Mine(CupsRules.CHECK, me: "");
            other.Next = new CupNext { Gid = other.Cid, Late = START };
            foreach (List<CupCard> list in new[] { null, new List<CupCard>(), new List<CupCard> { other, Mine(CupsRules.PAID), Mine(CupsRules.OFF), Mine(CupsRules.CHECK, me: CupsRules.LEFT) } })
            {
                Assert.That(CupsCall.Of(list, START - 10 * MIN).Kind, Is.EqualTo(CupCallKind.None));
                Assert.That(CupsCall.AskS(list, START - 10 * MIN), Is.EqualTo(0.0));
            }
        }

        [Test]
        public void ItAsksEveryHalfMinuteBeforeTheCheckIn_ThenEveryFiveSecondsUntilHeIsOut()
        {
            double Ask(CupCard c, long now) => CupsCall.AskS(new List<CupCard> { c }, now);
            Assert.That(Ask(Mine(CupsRules.SIGN), START - 60 * MIN), Is.EqualTo(30.0));
            Assert.That(Ask(Mine(CupsRules.SIGN), START - 15 * MIN - 10000), Is.EqualTo(11.0), "just after the check-in opens");
            Assert.That(new[] { CupsRules.CHECK, CupsRules.SET, CupsRules.RUN }.Select(p => Ask(Mine(p), START)), Is.All.EqualTo(5.0));
            CupCard lost = Mine(CupsRules.RUN);
            lost.Still = false;
            Assert.That(Ask(lost, START), Is.EqualTo(0.0), "out of the knock-out");
            lost.Next = new CupNext { Gid = lost.Cid, Late = START };
            Assert.That(Ask(lost, START), Is.EqualTo(5.0), "the match for place 3");
            Assert.That(Ask(Mine(CupsRules.RUN, kind: CupsRules.LEAGUE), START), Is.EqualTo(30.0), "a league calls only who said he is ready");
            Assert.That(CupsCall.AskS(new List<CupCard> { Mine(CupsRules.SIGN), Mine(CupsRules.CHECK) }, START - 60 * MIN), Is.EqualTo(5.0), "the nearest one counts");
            Assert.That(CupsCall.Of(new List<CupCard> { Mine(CupsRules.SIGN) }, START - 60 * MIN).Until, Is.EqualTo(START - 15 * MIN), "it looks again when the check-in opens");
            Assert.That(CupsCall.Of(new List<CupCard> { Mine(CupsRules.SIGN) }, START - 15 * MIN).Kind, Is.EqualTo(CupCallKind.Check), "without waiting for the server");
        }
    }
}
