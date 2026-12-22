// sp-e2e lane, tests only: Assets/WolfArena/Tests/Server/MatchSearchAppTests.cs, assembly WolfArena.Server.Tests (dotnet and
// Unity). KEEPING THE TWO GAMES APART, the phone's half (MatchSearch.APP_KEY): every ask of POST /v1/match/ticket says it
// comes from this port ("app": "unity"), whatever it asks for (a quick match alone or with its group, a custom room's
// code, a paid room's tid, the next ask of a wait, a fresh ticket for the same seat, the way back to a closed app's seat),
// inside the body the phone's key signs; {leave: true} stays alone; the server's refusal of the other game's room (409
// "other_app") ends the search at once. The server's half (wa-api reads the field, the matchmaker seats the two apps
// apart, a room of the other app is refused) is the integrator's: until then wa-api reads only the fields it knows.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class MatchSearchAppTests
    {
        readonly List<GDict> asked = new List<GDict>();
        readonly List<Action<ServerReply>> pending = new List<Action<ServerReply>>();
        int qs;

        MatchSearch NewSearch()
        {
            asked.Clear();
            pending.Clear();
            qs = 0;
            return new MatchSearch((body, done) =>
            {
                asked.Add(body);
                pending.Add(done);
            }, () => "q" + (++qs).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        void Give(ServerReply reply)
        {
            Assert.That(pending.Count, Is.GreaterThan(0), "an ask is out");
            Action<ServerReply> done = pending[0];
            pending.RemoveAt(0);
            done(reply);
        }

        static ServerReply Ok(GDict data)
        {
            data["ok"] = true;
            return new ServerReply { Ok = true, Data = data, Err = "", Code = 200 };
        }

        static ServerReply No(string err, int code) =>
            new ServerReply { Ok = false, Data = new GDict { { "ok", false }, { "err", err } }, Err = err, Code = code };

        static GDict Seat() => new GDict
        {
            { "room", "q-0123456789abcdef01234567" }, { "slot", 1.0 }, { "team", 1.0 }, { "mode", 2.0 },
            { "url", "wss://wa-match.example/v1/match/q-0123456789abcdef01234567" }, { "ticket", "eyJyIjoicS0xIn0.c2ln" },
        };

        static void Frames(MatchSearch s, double seconds)
        {
            for (int i = 0; i < (int)Math.Round(seconds * 60); i++)
                s.Process(1.0 / 60);
        }

        static void SaysTheApp(GDict body, string what)
        {
            Assert.That(body.Get(MatchSearch.APP_KEY), Is.EqualTo("unity"), what + ": \"app\": \"unity\"");
            Assert.That(GodotJson.Stringify(body), Does.Contain("\"app\":\"unity\""), what + ": in the JSON the phone signs");
        }

        [Test]
        public void EveryAskSaysThisPortsApp_WhateverItAsksFor()
        {
            Assert.That(MatchSearch.APP_KEY, Is.EqualTo("app"));
            Assert.That(MatchSearch.APP, Is.EqualTo("unity"), "the relay groups' marker too (Cloud.Apps.cs)");

            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            SaysTheApp(asked[0], "QUICK MATCH's DUO");
            Give(Ok(new GDict { { "wait", true }, { "retry_ms", 600.0 }, { "waiting", 1.0 } }));
            Frames(s, 1.0);
            Assert.That(asked.Count, Is.EqualTo(2), "the next ask of the wait");
            SaysTheApp(asked[1], "the wait's next ask");
            Give(Ok(Seat()));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            s.Again();
            SaysTheApp(asked[2], "a fresh ticket for the same seat (RECONNECT)");

            s = NewSearch();
            s.Quick(3, 1, 2, new[] { "a1", "b2" }, "wolf_01");
            SaysTheApp(asked[0], "a group's SQUAD");
            Assert.That(asked[0].Get("group"), Is.EqualTo(new List<object> { "a1", "b2" }), "its other fields as before");
            Assert.That(asked[0].Get("outfit"), Is.EqualTo("wolf_01"));

            s = NewSearch();
            s.Start(new GDict { { "code", "new" }, { "team", 0L }, { "rules", "{}" } });
            SaysTheApp(asked[0], "a new custom room");
            s = NewSearch();
            s.Start(new GDict { { "code", "123456" }, { "team", 1L } });
            SaysTheApp(asked[0], "a custom room's code");
            s = NewSearch();
            s.Start(new GDict { { "tid", "0123456789abcdef" } });
            SaysTheApp(asked[0], "a paid room's tid");
            s = NewSearch();
            s.Resume(new GDict { { "mode", 1L }, { "proto", 1L }, { "numbers", 2L } }, "SavedQ_0123456789abcdefgh");
            SaysTheApp(asked[0], "the way back to a closed app's seat");
            Assert.That(asked[0].Get("q"), Is.EqualTo("SavedQ_0123456789abcdefgh"));
        }

        [Test]
        public void TheSavedFieldsAndLeaveStayAsTheyWere()
        {
            MatchSearch s = NewSearch();
            s.Quick(1, 1, 2);
            Assert.That(s.Fields.Has(MatchSearch.APP_KEY), Is.False,
                "MatchResume keeps the search's own fields: the marker is the ask's, added to each one as it goes");
            s.Leave();
            Assert.That(GodotJson.Stringify(asked[1]), Is.EqualTo("{\"leave\":true}"), "{leave: true} alone (TICKETS)");
        }

        [Test]
        public void ARoomOfTheOtherGame_EndsTheSearchAtOnce()
        {
            Assert.That(MatchSearch.PASSING, Has.No.Member(MatchSearch.OTHER_APP_ERR), "not a passing error");
            MatchSearch s = NewSearch();
            var failed = new List<string>();
            s.Failed += failed.Add;
            s.Start(new GDict { { "code", "123456" }, { "team", 1L } });
            Give(No("other_app", 409));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Failed));
            Assert.That(s.Err, Is.EqualTo(MatchSearch.OTHER_APP_ERR));
            Assert.That(failed, Is.EqualTo(new[] { "other_app" }));
            Frames(s, 30);
            Assert.That(asked.Count, Is.EqualTo(1), "nothing asked after it");
        }
    }
}
