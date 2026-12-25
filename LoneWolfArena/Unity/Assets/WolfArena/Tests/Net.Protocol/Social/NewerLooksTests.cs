// People lane, tests only: a look (or its portrait as a profile picture) that only a newer game has, on the way between
// phones (dotnet and Unity). Its id begins with w_ or m_ (Core.Rules/Character/Looks.cs): this game keeps it as it is and
// passes it on, in the lobby's announce, a player's card, a group, a room, a match's list, a challenge and PLAY WITHOUT
// INTERNET; an id that names no look is the first look's there, as before.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class NewerLooksTests
    {
        static readonly string[] NONE = { "xyz", "", new string('a', 200), "w_" + new string('a', 200), "W_LATER", "w_\u00e9", "w_<b>" };

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            var link = new TestSocialLink { Autotest = "unit" };      // (a friend's card keeps their key: chat.json is not written)
            NetRooms.Link = link;
            NetGroup.Link = link;
            NetChat.Link = link;
            NetMatch.Link = link;
        }

        [TearDown]
        public void Forget()
        {
            NetRooms.Link = null;
            NetGroup.Link = null;
            NetChat.Link = null;
            NetMatch.Link = null;
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) TwoPhones()
        {
            var r = new MemRelay();
            MemRelay.Phone a = r.Add("A", 1, "LEADA");
            MemRelay.Phone b = r.Add("B", 2, "JOINB");
            a.Game.Profile["bundle"] = "m_later";
            a.Game.Profile["avatar"] = "m_later";
            b.Game.Profile["bundle"] = "w_later";
            b.Game.Profile["avatar"] = "w_later";
            r.Online();
            a.Game.AddFriend(b.Id, "JOINB");
            b.Game.AddFriend(a.Id, "LEADA");
            return (r, a, b);
        }

        static GDict MemberOf(MemRelay.Phone p, string id)
        {
            if (p.C.Group.Get("members") is List<object> members)
                foreach (object o in members)
                    if (o is GDict m && GV.Str(m.Get("id", "")) == id)
                        return m;
            return null;
        }

        static string Worn(MemRelay.Phone on, MemRelay.Phone of) => GV.Str(MemberOf(on, of.Id)?.Get("bundle", ""));

        [Test]
        public void TheLobbyAndTheCardsCarryIt()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            a.C.AnnounceSoon(0.0);
            b.C.AnnounceSoon(0.0);
            r.Until(() => a.C.Peers.Has(b.Id) && b.C.Peers.Has(a.Id), 0.05, 400);
            Assert.That(GV.Str(((GDict)a.C.Peers[b.Id])["bundle"]), Is.EqualTo("w_later"), "the lobby's list");
            Assert.That(GV.Str(((GDict)b.C.Peers[a.Id])["bundle"]), Is.EqualTo("m_later"));
            GDict card = b.C.MyCard();
            Assert.That((GV.Str(card["bundle"]), GV.Str(card["avatar"])), Is.EqualTo(("w_later", "w_later")), "what the player's own card says");
            a.C.CheckCard(GStr.Utf8(Cloud.CardJson(card, b.Id, b.C.PkPem, GV.Int(r.Clock.UnixTime), b.C.Key)));
            var listed = (GDict)a.C.Directory[b.Id];
            Assert.That((GV.Str(listed["bundle"]), GV.Str(listed["avatar"])), Is.EqualTo(("w_later", "w_later")), "a friend's card");
            long ts = GV.Int(r.Clock.UnixTime);
            foreach (string none in NONE)
            {
                if (none.Length == 0 || none.Length > Cloud.CARD_FIELD_MAX)
                    continue;                    // (such a card is refused whole)
                card["bundle"] = none;
                card["avatar"] = none;
                a.C.CheckCard(GStr.Utf8(Cloud.CardJson(card, b.Id, b.C.PkPem, ++ts, b.C.Key)));
                listed = (GDict)a.C.Directory[b.Id];
                Assert.That(GV.Int(listed["ts"]), Is.EqualTo(ts), none + ": the card counts");
                Assert.That((GV.Str(listed["bundle"]), GV.Str(listed["avatar"])), Is.EqualTo(("default", "emblem")), none);
            }
        }

        [Test]
        public void AGroupCarriesItAndAMatchBeginsWithIt()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            a.C.AnnounceSoon(0.0);
            b.C.AnnounceSoon(0.0);
            r.Until(() => a.C.Peers.Has(b.Id) && b.C.Peers.Has(a.Id), 0.05, 400);
            string by = "";
            b.C.GroupInvited += who => by = who;
            Assert.That(a.C.GroupInvite(b.Id), Is.True);
            r.Until(() => by != "", 0.016, 200);
            Assert.That(GV.Str(b.C.GroupInviteFrom().Get("bundle", "")), Is.EqualTo("m_later"), "who invites");
            b.C.AnswerGroupInvite(true);
            r.Until(() => MemberOf(a, b.Id) != null && MemberOf(b, a.Id) != null && b.C.InGroup(), 0.016, 400);
            r.Run(1.0, 0.05);
            foreach (MemRelay.Phone on in new[] { a, b })
            {
                Assert.That(Worn(on, b), Is.EqualTo("w_later"), "in the lobby's line-up of " + on.Name);
                Assert.That(Worn(on, a), Is.EqualTo("m_later"), "in the lobby's line-up of " + on.Name);
            }
            // another one of the newer game's, chosen while the group is together
            b.Game.Profile["bundle"] = "w_even_later";
            r.Run(Cloud.CARD_CHANGE_S + 0.5, 0.05);
            Assert.That(Worn(a, b), Is.EqualTo("w_even_later"));
            // the list a match of the two against each other begins with, as it goes over the wire and comes in
            List<object> roster = NetGroup.MatchRoster((List<object>)a.C.Group["members"]);
            ((GDict)roster[1])["team"] = 1L;
            ((GDict)roster[1])["slot"] = NetGroup.PerTeam(2);
            List<object> back = NetGroup.RosterFrom(NetGroup.PackRoster(roster), 2);
            var outfits = new List<string>();
            foreach (object o in back)
                outfits.Add(GV.Str(((GDict)o)["bundle"]));
            Assert.That(outfits, Is.EquivalentTo(new[] { "m_later", "w_even_later" }));
        }

        [Test]
        public void ARoomCarriesItWithItsPicture()
        {
            (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = TwoPhones();
            string code = a.C.OpenRoom("4321", new GDict(), "", 2, false);
            r.Run(0.2);
            b.C.JoinRoom(code, "4321");
            r.Until(() => b.C.JoinState == "in" && b.C.InRoom() && MemberOf(a, b.Id) != null && MemberOf(b, a.Id) != null, 0.016, 600);
            r.Run(2.0, 0.05);
            foreach (MemRelay.Phone on in new[] { a, b })
            {
                Assert.That(Worn(on, b), Is.EqualTo("w_later"), "the room's list on " + on.Name);
                Assert.That(Worn(on, a), Is.EqualTo("m_later"), "the room's list on " + on.Name);
            }
            List<object> look = a.C.LookFrom(new List<object> { "w_later", "hive", 7L });
            Assert.That(look, Is.EqualTo(new List<object> { "w_later", "hive", 7L }), "a seat's picture");
            foreach (string none in NONE)
                Assert.That(a.C.LookFrom(new List<object> { none, "hive", 7L })[0], Is.EqualTo("emblem"), none);
        }

        [Test]
        public void AnIdThatNamesNoLookIsTheFirstLooksInEveryList()
        {
            foreach (string none in NONE)
            {
                Assert.That(NetGroup.Bundle(none), Is.EqualTo("default"), none);
                Assert.That(Looks.Of(NetGroup.Bundle(none)).Id, Is.EqualTo("default"));
            }
            foreach (string newer in new[] { "w_later", "m_later", "w_" + new string('a', 22) })
                Assert.That(NetGroup.Bundle(newer), Is.EqualTo(newer), "whole: a list keeps 32 characters of an id");
        }
    }
}
