// MONSOON BAY against real players on the server's side of the app: it is closed until the server's setting says that it is open
// (BayApi.cs), and the search for a seat there names the big map alone (MatchSearch.Quick's `maps`).
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Server.Tests
{
    public sealed class BayOnlineTests
    {
        [Test]
        public void TheBigMapIsClosedToRealPlayersUntilTheServerSaysItIsOpen()
        {
            var api = new ServerApi(new FakeHttp(), new TestClock(), new MemoryFiles(), null, new TestLog());
            Assert.That(api.BayOpen(), Is.False, "a server that has not answered");
            foreach (object not in new object[] { null, false, 1L, 1.0, "true", new GDict() })
            {
                api.SetCfg(ServerApi.CleanCfg(new GDict { ["bay_open"] = not }));
                Assert.That(api.BayOpen(), Is.False);
            }
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["bay_open"] = true }));
            Assert.That(api.BayOpen(), Is.True);
            api.SetCfg(ServerApi.CleanCfg(new GDict()));
            Assert.That(api.BayOpen(), Is.False, "closed again");
        }

        [Test]
        public void ASearchForOneMapNamesItAloneInEveryAskAndOnItsWayBack()
        {
            var asked = new List<GDict>();
            System.Action<ServerReply> answer = null;
            var s = new MatchSearch((body, done) =>
            {
                asked.Add(body);
                answer = done;
            }, () => "q1");
            s.Quick(4, 9, 2, null, "", BayOnline.MAPS);
            Assert.That(GodotJson.Stringify(asked[0]), Does.Contain("\"maps\":[3]").And.Contain("\"mode\":4"), "whole numbers, as wa-api takes them");
            answer(new ServerReply { Ok = true, Data = new GDict { ["wait"] = true, ["retry_ms"] = 500L, ["waiting"] = 3L } });
            s.Process(1.0);
            Assert.That(asked.Count, Is.EqualTo(2));
            Assert.That(asked[1].Get("maps"), Is.EqualTo(new List<object> { 3L }), "every ask");
            GDict kept = s.Fields;                                     // (MatchResume keeps them with the seat)
            s.Resume(kept, "q1");
            Assert.That(asked[2].Get("maps"), Is.EqualTo(new List<object> { 3L }), "the way back asks for the same map");
            s.Quick(1, 9, 2);
            Assert.That(((List<object>)asked[3].Get("maps")).Count, Is.EqualTo(Maps.Ids.Count), "another search: every map of the halls' modes");
            Assert.That(asked[3].Get("maps"), Has.No.Member(3L), "which the big map is none of");
        }

        [Test]
        public void AMatchKnowsWhetherItIsOnTheBigMap()
        {
            Assert.That(BayOnline.Is(null), Is.False);
            Assert.That(BayOnline.Is(new GDict()), Is.False);
            Assert.That(BayOnline.Is(new GDict { ["map"] = 1L }), Is.False);
            Assert.That(BayOnline.Is(new GDict { ["map"] = 3L }), Is.True);
        }
    }
}
