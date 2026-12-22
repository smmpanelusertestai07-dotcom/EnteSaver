// Social lane: Assets/WolfArena/Tests/Net.Protocol/Social/NetRoomsListTests.cs (NUnit; dotnet and Unity).
// The live room list (NetRooms: scripts/net_rooms.gd at the pin 19eeff1) against what anyone on the relay can send,
// ported check by check, with Godot's words, from tests/menus_unit.gd's _rooms and _rooms_guard: real cards signed
// with 2048-bit keys, the list's queue and budget, the time window, a wrong clock, dead rooms, the order, QUICK JOIN;
// and the room card checks of tests/login_check.gd (what the Privacy Notice lists) and tests/relay_unit.gd (6-digit
// room IDs). Not here yet (STEP 3, with Cloud.Rooms.cs): the checks that go through a Cloud (this phone's own card:
// my_fields, publish_room_card, Cloud._on_room_card, the relay coming back, a typed room ID's join) and RoomRules'
// own name checks (foundation). Godot's `now` is the wall clock; here it is a fixed time (every check is relative to
// it).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// RSA-2048 keys for the room tests, made once a run as a phone makes its own (GCrypto.GenerateRsa: about a
    /// second each in the Editor's Mono). Cloud.verify_signed takes 2048-bit keys only, as the phones make.
    internal static class TestKeys
    {
        static readonly CryptoKey[] Keys = new CryptoKey[3];

        public static CryptoKey Get(int i)
        {
            lock (Keys)
            {
                if (Keys[i] == null)
                {
                    Keys[i] = GCrypto.GenerateRsa(2048);
                    Assert.That(Keys[i], Is.Not.Null, "a 2048-bit key");
                }
                return Keys[i];
            }
        }

        /// key.save_to_string(true): the public key's PEM text (the card's "pk").
        public static string Pem(CryptoKey key) => key.SaveToString(true);

        /// The player id: the PEM text's SHA-256, its first 32 hex digits.
        public static string Id(CryptoKey key) => GStr.Left(GStr.Sha256Text(Pem(key)), 32);
    }

    [Category("Golden")]
    public class NetRoomsListTests
    {
        const long NOW = 1793800000;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        TestSocialLink link;

        [SetUp]
        public void SetUp() => NetRooms.Link = link = new TestSocialLink();

        [TearDown]
        public void TearDown() => NetRooms.Link = null;

        // menus_unit.gd _room_card: a card as its host publishes it (id_override: a card for another key's id).
        static byte[] RoomCard(CryptoKey key, GDict f, long ts, string idOverride = "")
        {
            string pk = TestKeys.Pem(key);
            string id = idOverride != "" ? idOverride : GStr.Left(GStr.Sha256Text(pk), 32);
            return GStr.Utf8(NetRooms.CardJson(f, id, pk, ts, key));
        }

        static GDict Fields(string rules) => new GDict
        {
            { "host", "HOSTY" }, { "name", "FRIDAY FIGHTS" }, { "size", 2L }, { "filled", 1L }, { "total", 4L }, { "rules", rules }, { "pw", false },
            { "code", "123456" },
        };

        static GDict Card(NetRooms r, string id) => (GDict)r.Cards[id];

        static string Code(GDict e) => GV.Str(e.Get("code", ""));

        static string Codes(List<GDict> rows)
        {
            var sb = new StringBuilder();
            foreach (GDict e in rows)
                sb.Append(sb.Length == 0 ? "" : ",").Append(Code(e));
            return sb.ToString();
        }

        static string Zeros(long n, int digits) => n.ToString("D" + digits.ToString(Inv), Inv);

        static void Ok(bool ok, string what) => Assert.That(ok, Is.True, what);

        // menus_unit.gd _rooms, up to "what this phone lists of its own room" (a Cloud's: STEP 3).
        [Test]
        public void Rooms()
        {
            CryptoKey key = TestKeys.Get(0), other = TestKeys.Get(1);
            string id = TestKeys.Id(key), oid = TestKeys.Id(other);
            const long now = NOW;
            const long tk = 5000000;                         // this phone's tick clock (ms), moved by hand below
            const long age = NetRooms.MAX_AGE_S;
            GDict f = Fields("FIRST TO 4 - HP 200");
            var r = new NetRooms();
            Ok(r.Take(id, RoomCard(key, f, now), now, "", true, tk) && r.List(tk).Count == 1 && (string)r.List(tk)[0]["name"] == "FRIDAY FIGHTS"
               && GV.Int(r.List(tk)[0]["total"]) == 4, "a signed public room card is listed");
            // one per host: a newer card replaces it, an older one does not, an empty message removes it
            GDict f2 = f.Duplicate();
            f2["filled"] = 3L;
            Ok(r.Take(id, RoomCard(key, f2, now + 1), now + 1, "", false, tk) && r.Cards.Count == 1 && GV.Int(Card(r, id)["filled"]) == 3,
                "a newer card replaces the host's card");
            Ok(!r.Take(id, RoomCard(key, f, now - 5), now + 1, "", false, tk) && GV.Int(Card(r, id)["filled"]) == 3, "an older card does not");
            // LIVE: the count follows a second change within the same second (an older version's host stamps both alike)
            GDict f3 = f.Duplicate();
            f3["filled"] = 4L;
            Ok(r.Take(id, RoomCard(key, f3, now + 1), now + 1, "", false, tk) && GV.Int(Card(r, id)["filled"]) == 4,
                "a card of the same second that shows another count replaces it when its host sent it just now");
            Ok(!r.Take(id, RoomCard(key, f3, now + 1), now + 1, "", false, tk), "the same card again changes nothing");
            Ok(!r.Take(id, RoomCard(key, f2, now + 1), now + 1, "", true, tk) && GV.Int(Card(r, id)["filled"]) == 4,
                "the relay's kept card of the same second does not replace it");
            const long t20 = tk + 20000;
            byte[] c20 = RoomCard(key, f3, now + 20);
            Ok(!r.Take(id, c20, now + 20, "", false, t20) && GV.Int(Card(r, id)["seen"]) == t20,
                "a refreshed card that shows the same is no change to draw, and keeps the room listed");
            // An empty message proves nothing (anyone on the relay can send one on any host's topic): it no
            // longer takes a room away at once (1.10.x: it did). The room goes DOUBT_MS later unless its host
            // says its card again; only the host's signed closing card takes it away at once.
            Ok(!r.Take(id, new byte[0], now + 20, "", false, t20) && r.Cards.Count == 1, "an empty message alone takes no room away at once");
            Ok(!r.Take(id, c20, now + 20, "", false, t20 + 500) && r.List(t20 + NetRooms.DOUBT_MS + 1).Count == 1,
                "the host's same card again (it heard its topic cleared) keeps the room listed");
            r.Take(id, new byte[0], now + 21, "", false, t20 + 1000);
            Ok(r.List(t20 + 1000 + NetRooms.DOUBT_MS - 1).Count == 1 && r.List(t20 + 1000 + NetRooms.DOUBT_MS).Count == 0,
                "an empty message its host does not answer takes the room away DOUBT_MS later (a closed room of a 1.10.x host)");
            Ok(!r.Take(id, new byte[0], now + 24, "", false, t20 + 4000) && r.Cards.Count == 0, "an empty message for no card changes nothing");
            Ok(!r.Take(id, c20, now + 24, "", false, t20 + 4000) && r.Cards.Count == 0, "the card of a room that went, sent again by anyone, lists nothing");
            Ok(r.Take(id, RoomCard(key, f, now + 25), now + 25, "", false, t20 + 5000) && r.List(t20 + 5000).Count == 1, "the host's next card lists the room again");
            string pem = TestKeys.Pem(key);
            Ok(!r.Take(id, GStr.Utf8(NetRooms.GoneJson(id, pem, "123456", now + 26, other)), now + 26, "", false, t20 + 6000) && r.Cards.Count == 1,
                "a closing card signed with another key takes nothing away");
            Ok(r.Take(id, GStr.Utf8(NetRooms.GoneJson(id, pem, "123456", now + 26, key)), now + 26, "", false, t20 + 6000) && r.Cards.Count == 0,
                "the host's signed closing card takes the room away at once");
            Ok(!r.Take(id, RoomCard(key, f, now + 25), now + 26, "", false, t20 + 6500) && r.Cards.Count == 0, "the card from before the closing card lists nothing");
            Ok(r.Take(id, RoomCard(key, f, now + 27), now + 27, "", false, t20 + 7000) && r.List(t20 + 7000).Count == 1, "a card after the closing card lists the room again");
            r.Reset();
            Ok(r.Cards.Count == 0 && r.List(tk).Count == 0, "the list starts from nothing when the listening starts again");
            // the signature, the key and the topic must agree
            var badSig = (GDict)GodotJson.ParseString(GStr.FromUtf8(RoomCard(key, f, now)));
            badSig["name"] = "CHANGED";
            Ok(NetRooms.Check(GStr.Utf8(GodotJson.Stringify(badSig)), id, now).IsEmpty(), "a changed field breaks the signature");
            Ok(!r.Take(id, GStr.Utf8(GodotJson.Stringify(badSig)), now, "", false, tk) && r.Cards.Count == 0, "... and lists nothing");
            Ok(NetRooms.Check(RoomCard(other, f, now, id), id, now).IsEmpty(), "a card for another key's id is refused");
            Ok(NetRooms.Check(RoomCard(key, f, now), oid, now).IsEmpty(), "a card on another host's topic is refused");
            Ok(NetRooms.Check(RoomCard(key, f, now), id, now, id).IsEmpty(), "this phone's own card is not listed");
            // the time: a signed card is believed only for a while (MAX_AGE_S was 120 and CARD_EVERY_S 30 before the live list)
            Ok(NetRooms.Check(RoomCard(key, f, now - age - 1), id, now).IsEmpty(), "a card older than MAX_AGE_S is dropped");
            Ok(NetRooms.Check(RoomCard(key, f, now + 600), id, now).IsEmpty(), "a card from the future is dropped");
            Ok(!r.Take(id, RoomCard(key, f, now - age - 1), now, "", true, tk) && r.Cards.Count == 0,
                "the relay's kept card older than MAX_AGE_S is a dead room's: not listed");
            Ok(!r.Take(id, RoomCard(key, f, now - NetRooms.LIVE_AGE_S - 1), now, "", false, tk) && r.Cards.Count == 0, "an old card sent again lists nothing");
            Ok(!r.Take(id, RoomCard(key, f, now + 600), now, "", false, tk) && r.Cards.Count == 0, "a card from the future lists nothing");
            Ok(r.Take(id, RoomCard(key, f, now - 100), now, "", false, tk) && r.List(tk + (age - 1) * 1000).Count == 1,
                "a card its host sends now is listed though that host's clock is 100 s slow");
            r.Reset();
            r.Take(id, RoomCard(key, f, now - 50), now, "", true, tk);
            Ok(r.List(tk + (age - 51) * 1000).Count == 1 && r.List(tk + (age - 49) * 1000).Count == 0,
                "a kept card 50 s old leaves the list once no card came for MAX_AGE_S (a host whose app died)");
            r.Take(id, RoomCard(key, f, now), now, "", false, tk);
            Ok(r.List(tk + age * 1000).Count == 1 && r.List(tk + age * 1000 + 1).Count == 0, "a room leaves the list MAX_AGE_S after its last card was heard");
            Ok(NetRooms.CARD_EVERY_S * 3.0 <= age && 30.0 * 2.0 <= age, "MAX_AGE_S outlasts three cards of this version and two of the last one");
            // blocked hosts never show
            link.Blocked.Add(id);
            Ok(NetRooms.Check(RoomCard(key, f, now), id, now).IsEmpty(), "a blocked host's card is refused");
            r.Cards[id] = new GDict
            {
                { "id", id }, { "ts", now }, { "seen", tk }, { "first", 1L }, { "size", 1L }, { "filled", 1L }, { "total", 2L }, { "pw", false }, { "code", "123456" },
            };
            Ok(r.List(tk).Count == 0 && GV.Int(r.Count(tk)["rooms"]) == 0, "a host blocked later leaves the list (and the count)");
            link.Blocked.Clear();
            r.Cards.Clear();
            // malformed and over-long fields
            var bad = new (string, object)[]
            {
                ("size", 3L), ("total", 6L), ("filled", 0L), ("filled", 9L), ("code", "12345"), ("code", "12a456"), ("pw", "no"),
                ("name", new string('X', (int)RoomRules.NAME_MAX + 1)), ("host", new string('H', (int)NetRooms.FIELD_MAX + 1)), ("rules", "a|b"),
                ("rules", new string('R', (int)NetRooms.FIELD_MAX + 1)),
            };
            foreach ((string k, object v) in bad)
            {
                GDict g = f.Duplicate();
                g[k] = v;
                Ok(NetRooms.Check(RoomCard(key, g, now), id, now).IsEmpty(), "a card with " + k + " = " + GV.Str(v) + " is refused");
            }
            var big = new byte[Cloud.MAX_MESSAGE + 1];
            Ok(NetRooms.Check(big, id, now).IsEmpty() && NetRooms.Check(GStr.Utf8("[1,2]"), id, now).IsEmpty(), "junk is refused");
            // The order: rooms with a free place first, full ones last; among those in the order they CAME
            // (changed on purpose: the newest used to go on top, which moved every row under a finger each
            // time a room opened; now a new room goes under the listed ones). The filters; the count.
            void Mk(long n, long size, long filled, bool pw) => r.Cards["h" + n.ToString(Inv)] = new GDict
            {
                { "id", "h" + n.ToString(Inv) }, { "ts", now }, { "seen", tk }, { "first", n }, { "name", "R" + n.ToString(Inv) }, { "host", "H" }, { "rules", "" },
                { "size", size }, { "filled", filled }, { "total", 2 * size }, { "pw", pw }, { "code", Zeros(n, 6) }, { "sv", NetRooms.SIGNS }, { "rank", 2L },
            };
            Mk(1, 1, 1, false);
            Mk(2, 2, 4, false);          // full
            Mk(3, 4, 7, true);
            Mk(4, 2, 1, false);
            Ok(Codes(r.List(tk)) == "000001,000003,000004,000002", "the list: open rooms first in the order they came, a full room last (" + Codes(r.List(tk)) + ")");
            Ok(Codes(r.List(tk, 2)) == "000004,000002" && Codes(r.List(tk, 2, true)) == "000004" && r.List(tk, 4, true).Count == 1,
                "the team-size tab and OPEN ONLY narrow the list");
            Ok(GV.Equal(r.Count(tk), new GDict { { "rooms", 4L }, { "open", 3L } }), "the count: 4 rooms, 3 with a free place (" + GV.Str(r.Count(tk)) + ")");
            // QUICK JOIN (changed on purpose: it took the room nearest to full, which a made-up room could
            // always be): one by chance among the rooms with a free place and no password. (Godot's
            // quick_pick(tk, 4) draws randi() for a pick it does not use; here the pick is given.)
            Ok(Code(r.QuickPick(tk, 0, 0)) == "000001" && Code(r.QuickPick(tk, 0, 1)) == "000004" && Code(r.QuickPick(tk, 2, 7)) == "000004"
               && r.QuickPick(tk, 4, 0).IsEmpty(), "QUICK JOIN: one by chance among the rooms with a free place and no password; the tab's size only");
            Card(r, "h4")["rank"] = 1L;      // (its host is a player seen in the lobby)
            Ok(Codes(r.List(tk)) == "000004,000001,000003,000002" && Code(r.QuickPick(tk, 0, 0)) == "000004" && Code(r.QuickPick(tk, 0, 1)) == "000004",
                "a room of a host this phone knows is listed first, and QUICK JOIN takes it");
            Card(r, "h4")["sv"] = 1L;        // (a 1.10.x host: it cannot prove its answers)
            Ok(Code(r.QuickPick(tk, 0, 0)) == "000001" && r.QuickPick(tk, 2, 0).IsEmpty() && r.List(tk).Count == 4,
                "a room of a host on an older version stays listed, QUICK JOIN never takes it");
            Ok(NetRooms.Shown(Card(r, "h1")) != NetRooms.Shown(Card(r, "h4")) && NetRooms.Shown(Card(r, "h1")).IndexOf("ts", StringComparison.Ordinal) < 0,
                "a row is its visible fields");
            r.Cards.Clear();
            // The list keeps MAX_CARDS at most. Changed on purpose: a full list used to drop the card heard
            // longest ago for any new one (made-up rooms pushed real ones out); now it takes no room of a host
            // this phone does not know, and a friend's room takes the place of the unknown one that came last.
            for (long i = 0; i < NetRooms.MAX_CARDS; i++)
            {
                r.Cards["h" + Zeros(i, 3)] = new GDict
                {
                    { "id", "h" + Zeros(i, 3) }, { "ts", now - 60 + i % 50 }, { "seen", tk - 60000 + i * 10 }, { "first", i + 1 }, { "size", 1L }, { "filled", 2L },
                    { "total", 2L }, { "pw", false }, { "code", Zeros(i, 6) }, { "sv", NetRooms.SIGNS }, { "rank", 2L },
                };
            }
            Ok(!r.MakePlace(2) && !r.Take(id, RoomCard(key, f, now + 30), now + 30, "", false, tk) && r.Cards.Count == NetRooms.MAX_CARDS && !r.Cards.Has(id),
                "a full list (" + NetRooms.MAX_CARDS.ToString(Inv) + " rooms) takes no room of a host this phone does not know");
            link.Friends.Add(id);
            Ok(r.Take(id, RoomCard(key, f, now + 30), now + 30, "", false, tk) && r.Cards.Count == NetRooms.MAX_CARDS && r.Cards.Has(id)
               && !r.Cards.Has("h" + Zeros(NetRooms.MAX_CARDS - 1, 3)) && r.Cards.Has("h000") && GV.Int(Card(r, id)["rank"]) == 0,
                "a friend's room takes the place of the unknown room that came last");
            link.Friends.Clear();
            Ok(Code(r.QuickPick(tk, 0, 0)) == "123456", "QUICK JOIN: the room with a free place among full ones");
            GDict locked = f.Duplicate();
            locked["pw"] = true;
            r.Take(id, RoomCard(key, locked, now + 31), now + 31, "", false, tk);
            Ok(r.QuickPick(tk, 0, 0).IsEmpty() && GV.Truthy(r.ByCode("123456", tk).Get("pw", false)), "QUICK JOIN skips a room with a password");
        }

        // menus_unit.gd _rooms_guard: the room list against what anyone on the relay can send: the queue and its
        // budget, the same card again, a wrong clock, a 1.10.x card, room names. (Its parts through a Cloud:
        // STEP 3.)
        [Test]
        public void RoomsGuard()
        {
            const long now = NOW;
            const long tk = 9000000;
            GDict f = Fields("FIRST TO 4");
            CryptoKey[] keys = { TestKeys.Get(0), TestKeys.Get(1), TestKeys.Get(2) };
            string[] ids = { TestKeys.Id(keys[0]), TestKeys.Id(keys[1]), TestKeys.Id(keys[2]) };
            // the queue: nothing is checked when a message comes; a frame checks CHECKS_PER_FRAME at most, a host once in HOST_GAP_MS
            var r = new NetRooms();
            string junk = "{\"t\":\"room\",\"ts\":" + now.ToString(Inv) + "}";
            for (long i = 0; i < 50; i++)
                r.Offer("f" + Zeros(i, 31), GStr.Utf8(junk), false, tk);
            r.Offer(ids[0], RoomCard(keys[0], f, now), false, tk);
            Ok(r.Cards.Count == 0 && r.Queue.Count == 51, "a flood of room cards only waits in a queue (nothing is checked as it comes)");
            r.Pump(now, "", tk);
            // (changed on purpose, review of 1.11.0: a message that fails its check no longer uses up its host's turn)
            Ok(r.Queue.Count == 51 - NetRooms.CHECKS_PER_FRAME && r.Checked.Count == 0,
                "a frame checks " + NetRooms.CHECKS_PER_FRAME.ToString(Inv) + " waiting cards at most (" + r.Queue.Count.ToString(Inv) + " left), junk uses up no host's turn");
            int frames = 1;
            while (r.Queue.Count != 0 && frames < 100)
            {
                r.Pump(now, "", tk + frames * 16);
                frames += 1;
            }
            Ok(r.Cards.Count == 1 && r.Cards.Has(ids[0]) && frames <= 14, "the real room behind the flood is listed " + frames.ToString(Inv) + " frames later");
            GDict f2 = f.Duplicate();
            for (long i = 0; i < 20; i++)
            {
                f2["filled"] = 1 + i % 4;
                r.Offer(ids[0], RoomCard(keys[0], f2, now + 1 + i), false, tk + 300);      // (one host, many cards: only its newest waits)
            }
            Ok(r.Queue.Count == 1, "one host's cards wait as one, the newest");
            r.Pump(now + 20, "", tk + 300);
            Ok(r.Queue.Count == 1 && GV.Int(Card(r, ids[0])["filled"]) == 1, "a host is checked once in HOST_GAP_MS (its newest card waits)");
            Ok(r.Pump(now + 20, "", tk + 300 + NetRooms.HOST_GAP_MS) && GV.Int(Card(r, ids[0])["filled"]) == 4 && r.Queue.Count == 0, "... and then its newest card counts");
            // Review of 1.11.0: other bytes on a host's topic (here another host's card) fail their check and use up
            // no turn of that host: its real card that comes next is checked in the next frame
            r.Reset();
            r.Offer(ids[0], RoomCard(keys[1], f, now), false, tk);
            r.Pump(now, "", tk);
            r.Offer(ids[0], RoomCard(keys[0], f, now), false, tk + 16);
            Ok(r.Pump(now, "", tk + 16) && r.Cards.Has(ids[0]), "junk on a host's topic does not hold its real card back for HOST_GAP_MS");
            // an empty message that overtakes the card's check starts the doubt with it; the queue's order is kept
            r.Reset();
            r.Offer(ids[1], RoomCard(keys[1], f, now), true, tk);
            r.Offer(ids[1], new byte[0], false, tk + 10);
            r.Pump(now, "", tk + 20);
            Ok(r.List(tk + 10 + NetRooms.DOUBT_MS - 1).Count == 1 && r.List(tk + 10 + NetRooms.DOUBT_MS).Count == 0,
                "an empty message that came while the card waited takes the room away DOUBT_MS after it");
            // a card of a 1.10.x host (no "sv"): the same signed text, listed, marked as an older version's
            var old = (GDict)GodotJson.ParseString(GStr.FromUtf8(RoomCard(keys[2], f, now)));
            Ok(GV.Int(old["v"]) == 1 && GV.Int(old["sv"]) == NetRooms.SIGNS, "this version's card is a v 1 card that says it signs (sv " + NetRooms.SIGNS.ToString(Inv) + ")");
            Ok(NetRooms.CardText(new GDict
               {
                   { "id", "i" }, { "name", "N" }, { "host", "H" }, { "size", 2L }, { "filled", 1L }, { "total", 4L }, { "rules", "R" }, { "pw", true },
                   { "code", "123456" }, { "ts", 7L },
               }) == "room|i|N|H|2|1|4|R|1|123456|7", "the signed text of a card is 1.10's: a 1.10.x phone checks this version's cards with it");
            old.Erase("sv");
            GDict e = NetRooms.Check(GStr.Utf8(GodotJson.Stringify(old)), ids[2], now);
            Ok(!e.IsEmpty() && GV.Int(e["sv"]) == 1 && GV.Int(NetRooms.Check(RoomCard(keys[2], f, now), ids[2], now)["sv"]) == NetRooms.SIGNS,
                "a 1.10.x host's card (no sv) is listed as before, known as an older version's");
            // a wrong clock on THIS phone: one card that is off stays hidden and is counted; two hosts off alike teach the clock
            r.Reset();
            const long ahead = now + 3 * 3600;
            Ok(!r.Take(ids[0], RoomCard(keys[0], f, ahead), now, "", false, tk) && r.Cards.Count == 0 && r.HiddenForTime(tk) == 1 && r.Skew == 0,
                "a room whose time is 3 h off this phone's clock is not listed, the page can say one is hidden");
            Ok(r.Take(ids[1], RoomCard(keys[1], f, ahead + 4), now, "", false, tk) && r.Cards.Count == 2 && Math.Abs(r.Skew - 3 * 3600) <= 4
               && r.HiddenForTime(tk) == 0, "two hosts off alike: this phone's clock is the wrong one, both rooms are listed (skew " + r.Skew.ToString(Inv) + " s)");
            Ok(r.Take(ids[2], RoomCard(keys[2], f, ahead + 9), now, "", true, tk) && r.Cards.Count == 3, "... and the next room of the network's time is listed at once");
            Ok(!r.Take(ids[2], RoomCard(keys[2], f2, ahead - 400), now, "", false, tk) && GV.Int(Card(r, ids[2])["filled"]) == 1, "an old card of it sent again changes nothing");
            // Changed on purpose (the review of 1.11.0): what was learned of the clock held across listenings, so
            // the dead rooms' kept cards that fitted it came back at every opening. It holds for one listening
            // now, and a card that agrees with this phone's clock takes the rooms listed by it off the list.
            r.Reset();
            Ok(r.Skew == 0 && r.Cards.Count == 0, "the listening starts again: what was learned of the clock goes too (the live cards prove it again)");
            r.Take(ids[0], RoomCard(keys[0], f, ahead), now, "", false, tk);
            r.Take(ids[1], RoomCard(keys[1], f, ahead + 4), now, "", false, tk);
            Ok(r.Skew != 0 && r.Cards.Count == 2, "... two hosts off alike teach it again (skew " + r.Skew.ToString(Inv) + " s)");
            Ok(r.Take(ids[2], RoomCard(keys[2], f, now), now, "", false, tk) && r.Skew == 0 && r.Cards.Count == 1 && r.Cards.Has(ids[2]),
                "a room whose time agrees with this phone's clock ends the correction and takes the rooms listed by it off the list");
            // DEAD rooms (review of 1.11.0): the relay's KEPT card of a room whose host is gone is outside the
            // window; it is dropped as it comes and says nothing about this phone's clock (after a relay's outage
            // all of them carry nearly the same old time: they once taught a false correction and ghost rows)
            r.Reset();
            const long dead = now - 3 * 3600;
            Ok(!r.Take(ids[0], RoomCard(keys[0], f, dead), now, "", true, tk) && r.Cards.Count == 0 && r.HiddenForTime(tk) == 0
               && r.Skew == 0 && r.Off.Count == 0, "a dead room's kept card (3 h old) is dropped: no row, no RoomsClock line");
            Ok(!r.Take(ids[1], RoomCard(keys[1], f, dead + 40), now, "", true, tk) && r.Cards.Count == 0 && r.Skew == 0
               && r.HiddenForTime(tk) == 0 && r.QuickPick(tk, 0, 0).IsEmpty(), "two dead rooms' kept cards 40 s apart list nothing and teach no clock");
            r.Reset();
            r.Take(ids[0], RoomCard(keys[0], f, now), now, "", false, tk);
            r.Take(ids[1], RoomCard(keys[1], f, ahead), now, "", false, tk);
            Ok(!r.Take(ids[2], RoomCard(keys[2], f, ahead + 2), now, "", false, tk) && r.Skew == 0 && r.Cards.Count == 1 && r.HiddenForTime(tk) == 0,
                "while a listed room agrees with this phone's clock, cards that are off teach nothing and nothing is said (made-up times move no clock)");
            // room names: 24 characters, an apostrophe kept (the default "<NAME>'S ROOM" of a long name is whole)
            string longName = RoomRules.DefaultName("ABCDEFGHIJKL");
            GDict named = f.Duplicate();
            named["name"] = longName;
            Ok(longName == "ABCDEFGHIJKL'S ROOM" && GV.Str(NetRooms.Check(RoomCard(keys[0], named, now), ids[0], now).Get("name", "")) == longName,
                "... and the list shows it whole");
        }

        // Cloud.MAX_MESSAGE is 4096 in cloud.gd at the pin: NetRooms reads a card of 4096 bytes and nothing longer
        // (it reads the relay lane's Cloud.MAX_MESSAGE, as net_rooms.gd reads cloud.gd's).
        [Test]
        public void ACardOfMaxMessageBytesIsReadOneMoreIsNot()
        {
            CryptoKey key = TestKeys.Get(0);
            string id = TestKeys.Id(key);
            string card = GStr.FromUtf8(RoomCard(key, Fields("FIRST TO 4"), NOW));
            string full = card + new string(' ', 4096 - GStr.Utf8(card).Length);     // (JSON takes the spaces after it)
            Assert.That(GStr.Utf8(full).Length, Is.EqualTo(4096));
            Assert.That(NetRooms.Check(GStr.Utf8(full), id, NOW).IsEmpty(), Is.False, "4096 bytes: read");
            Assert.That(NetRooms.Check(GStr.Utf8(full + " "), id, NOW).IsEmpty(), Is.True, "4097 bytes: not");
            var r = new NetRooms();
            r.Offer(id, GStr.Utf8(full + " "), false, 0);
            Assert.That(r.Queue, Is.Empty, "offer drops a longer one as it comes");
            Assert.That(r.Take(id, GStr.Utf8(full), NOW, "", false, 0), Is.True);
        }

        // net_rooms.gd cleared and again: this phone's own card is said again RESEND_MS after the last time at the
        // earliest, only while its room is open and its card said; again() makes the next frame say it.
        [Test]
        public void ClearedAndAgain()
        {
            var r = new NetRooms();
            r.Cleared(5000);
            Assert.That(r.ResendAt, Is.EqualTo(0), "no room hosted: nothing to say again");
            r.Hosting = "123456";
            r.Cleared(5000);
            Assert.That(r.ResendAt, Is.EqualTo(0), "a card not said yet: nothing to say again");
            r.SentSig = "sent";
            r.Cleared(5000);
            Assert.That(r.ResendAt, Is.EqualTo(5000), "said again at once when the last time was long ago");
            r.Cleared(6000);
            Assert.That(r.ResendAt, Is.EqualTo(5000), "asked once until it is said");
            r.ResendAt = 0;
            r.ResentMs = 5000;
            r.Cleared(5200);
            Assert.That(r.ResendAt, Is.EqualTo(5000 + NetRooms.RESEND_MS), "at most once in RESEND_MS");
            r.Every = 7.5;
            r.Again();
            Assert.That(r.Every, Is.EqualTo(0.0), "the relay is back: the card is said at once");
        }

        // NetRooms reads the rest of the game through NetRooms.Link: without one, a call that needs it says so.
        [Test]
        public void WithoutALinkACheckSaysWhatIsMissing()
        {
            NetRooms.Link = null;
            CryptoKey key = TestKeys.Get(0);
            var ex = Assert.Throws<InvalidOperationException>(() => NetRooms.Check(RoomCard(key, Fields("R"), NOW), TestKeys.Id(key), NOW));
            Assert.That(ex.Message, Does.Contain("NetRooms.Link is not set"));
            Assert.That(NetRooms.CardText(new GDict
            {
                { "id", "i" }, { "name", "N" }, { "host", "H" }, { "size", 1L }, { "filled", 1L }, { "total", 2L }, { "rules", "" }, { "pw", false },
                { "code", "123456" }, { "ts", 1L },
            }), Is.EqualTo("room|i|N|H|1|1|2||0|123456|1"), "the texts need no link");
        }

        // tests/login_check.gd (ab0fb96): a PUBLIC room's card carries what the Privacy Notice lists: the room's name,
        // the host's name, ID and public key, the room ID, its mode (size) and rules, the players in it, whether it has
        // a password and the version of the room messages the host's game uses ("sv"). A card that carries more needs
        // the notice changed.
        [Test]
        public void ARoomCardCarriesWhatThePrivacyNoticeLists()
        {
            var card = (GDict)GodotJson.ParseString(NetRooms.CardJson(new GDict
            {
                { "host", "H" }, { "name", "R" }, { "size", 1L }, { "filled", 1L }, { "total", 2L }, { "rules", "X" }, { "pw", false }, { "code", "123456" },
            }, "id", "pk", 1, TestKeys.Get(0)));
            List<string> keys = card.Keys();
            keys.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(new[] { "code", "filled", "host", "id", "name", "pk", "pw", "rules", "sig", "size", "sv", "t", "total", "ts", "v" }),
                "a public room's card carries what the notice lists (" + string.Join(", ", keys) + ")");
        }

        // tests/relay_unit.gd (93e76dd): a room card whose ID is not 6 digits (its host's own signature over it) is not
        // listed. (Its other half, a typed room ID that is not 6 digits is not asked for, is Cloud's join: STEP 3.)
        [Test]
        public void ARoomCardIsListedOnlyWithASixDigitId()
        {
            CryptoKey other = TestKeys.Get(1);
            string o = TestKeys.Id(other), opk = TestKeys.Pem(other), me = TestKeys.Id(TestKeys.Get(0));
            var fields = new GDict { { "host", "H" }, { "name", "R" }, { "size", 1L }, { "filled", 1L }, { "total", 2L }, { "rules", "X" }, { "pw", false } };
            bool Listed(string code)
            {
                fields["code"] = code;
                return !NetRooms.Check(GStr.Utf8(NetRooms.CardJson(fields, o, opk, NOW, other)), o, NOW, me).IsEmpty();
            }
            Assert.That(Listed("123456") && !Listed("+12345") && !Listed("-12345") && !Listed(" 12345"), Is.True,
                "a public room's card is listed only with a 6-digit ID");
        }
    }
}
