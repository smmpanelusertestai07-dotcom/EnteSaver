// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudQuickMatchTests.cs (NUnit; dotnet and Unity).
// STEP 2d, Cloud.QuickMatch.cs ("QUICK MATCH (NetMatch)", cloud.gd 2151-2546 at the pin 19eeff1: the duel challenges,
// their answers and room keys, drop_player and DELETE MY DATA), held to the Godot tests of challenges:
// tests/net_feature_check.gd _reach (its challenge half), net_security_unit.gd _blind_answers and _quick_match (its
// challenge half: a quick challenge's short wait, the "acc" that ends it, a seeker challenged by its "seek"'s key),
// run_tests.gd _test_delete_my_data (forget_me; forget_everything is SettingsAccount's, STEP 4; the room card a
// connection clears, Cloud.Rooms.cs, STEP 3) and _test_blocking (drop_player and an acceptance from a blocked player;
// its friend-request half is CloudFriendsTests.cs's), relay_unit.gd _topics (its last 2 checks, DELETE MY DATA's deletes:
// what the mock relay's may_retain lets this phone delete, after a bye to the lobby) and group_lobby_unit.gd
// _quick_behind_popup.
// Not here, and why:
// - The QUICK MATCH search itself (seek_start, seek_stop, send_seek, seek_text, _on_seek, the "seek" checks of
//   _quick_match and nm.skip_ms, and of _quick_behind_popup's last case the search's end at ACCEPT of a friend's
//   challenge: answer's seek_stop): the phone-to-phone pairing the match server replaces (the owner, 5 Dec 22:40 IST; not
//   ported: Cloud.QuickMatch.cs's top). Where a case needs a search running, Search sets the state seek_start leaves,
//   and the seeker heard is put in quick_seen and _seek_heard as _on_seek would.
// - The popup's DECLINE (answer_group_invite: Cloud.Groups.cs, STEP 3; its "dec" is the one _decline_waiting says) and
//   what starts the session (the room's "join": _on_room, the relay lane's Cloud.RoomCrypto.cs, STEP 3b).
// The challenge halves of the lobby's own cases (_lobby_announce, _older_builds, _floods, _inbox_classes,
// _junk_senders) are CloudLobbyTests.cs's. The phones are LobbyPhone's (CloudLobbyTests.cs): Godot's test keys,
// "connected" on a FakeWebSocketPeer with no relay behind it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    [Category("Golden")]
    public class CloudQuickMatchTests
    {
        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        static FakeClock NewClock() => new FakeClock { TicksUs = 1000L * 1000 * 1000 };

        /// "<text>".sha256_text().left(32): the id the "public key" <text> makes (the Godot tests' players).
        static string Sha(string text) => GStr.Left(GStr.Sha256Text(text), 32);

        static string Repeat(string s, int n) => string.Concat(Enumerable.Repeat(s, n));

        static string Kind(GDict d) => GV.Str(d.Get("t", ""));

        static GDict Quick() => new GDict { { "quick", true } };

        static GDict Listed(string name, string pk, long seen) =>
            new GDict { { "name", name }, { "bundle", "default" }, { "pk", pk }, { "seen", seen } };

        /// net_security_unit.gd _hear: `me` hears an announce and checks its signature.
        static void Hear(LobbyPhone me, GDict hi)
        {
            me.C.OnLobby(hi);
            me.C.TickHellos();
        }

        /// net_security_unit.gd's take(topic): what `p` published on `topic`; all it said is then forgotten.
        static List<GDict> Take(LobbyPhone p, string topic)
        {
            List<GDict> found = p.Published(topic);
            p.Forget();
            return found;
        }

        /// seek_start(): the search as it leaves it (the search is not ported: the top).
        static void Search(LobbyPhone p)
        {
            p.C.Seeking = true;
            p.C.SeekTeam = 0;
            p.C.QuickSeen.Clear();
            p.C.SeekHeard.Clear();
        }

        /// mqtt_mock.gd may_retain(me, topic, empty): may_publish's rule for a retained message. A card class ("p",
        /// "rm") only on the writer's own topic; a letter class ("fr", "fa", "fm": <class>/<to>/<from>) written by its
        /// sender to a player id, or deleted (an empty retained message) by either end; nothing else is kept.
        static bool MayRetain(string me, string topic, bool empty)
        {
            string[] s = topic.Split('/');
            if (s.Length < 3)
                return false;
            if (s[2] == "p" || s[2] == "rm")
                return s.Length == 4 && s[3] == me;
            if (s[2] == "fr" || s[2] == "fa" || s[2] == "fm")
            {
                if (s.Length != 5)
                    return false;
                if (s[4] == me)
                    return (s[3].Length == 32 && s[3].All(ch => "0123456789abcdef".IndexOf(ch) >= 0)) || empty;
                return empty && s[3] == me;
            }
            return false;
        }

        // ---------------------------------------------------------------- net_feature_check.gd _reach

        /// tests/net_feature_check.gd _reach, its challenge half: a challenge is shown, or declined at once (the
        /// challenger hears "dec", nothing pops up here), as DUEL CHALLENGES FROM says; every challenge must prove its
        /// sender, whoever may challenge. (The settings' checks on load: the data lane's; the friend-request half:
        /// CloudCardsTests.cs.)
        [Test]
        public void Reach_NetFeatureCheck()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var rival = new LobbyPhone(clock, 2, lobby: false);       // the friend's phone: its challenge (Cloud.invite) is signed
            string friend = rival.Id, stranger = Repeat("b2", 16);
            rival.C.Peers[me.Id] = Listed("ME", me.C.PkPem, 0);
            Assert.That(rival.C.Invite(me.Id) && rival.PublishCount() == 1, Is.True, "a challenge goes out");
            GDict signed = rival.Last();
            Assert.That(me.C.InviteProven(signed, friend) && !me.C.InviteProven(signed, stranger), Is.True,
                "a challenge is signed with its sender's key, for its sender's id");
            var pub = new CryptoKey();
            Assert.That(pub.LoadFromString(me.C.PkPem, true), Is.EqualTo(CryptoKey.OK));
            GDict MadeUp(string from) => new GDict
            {
                { "t", "inv" }, { "from", from }, { "name", "RIVAL" }, { "sec", GStr.Base64(GCrypto.Encrypt(pub, GCrypto.GenerateRandomBytes(80))) },
            };
            var shown = new List<string>();
            me.C.Invited += who => shown.Add(who);
            me.Game.Profile["blocked"] = new List<object>();
            string[] choices = { "EVERYONE", "FRIENDS ONLY", "NOBODY" };     // (SettingsOnline.CHALLENGE_CHOICES)
            // Every challenge must prove its sender, whoever may challenge: an unsigned one is declined at
            // once also with EVERYONE (nobody challenges under another player's id, and BLOCK holds).
            var cases = new (long from, string id, GDict d, bool showIt, string what, bool friends)[]
            {
                (GameState.CHALLENGES_EVERYONE, stranger, MadeUp(stranger), false, "an unsigned stranger's", true),
                (GameState.CHALLENGES_EVERYONE, friend, MadeUp(friend), false, "an unsigned one in a friend's name", true),
                (GameState.CHALLENGES_EVERYONE, friend, signed, true, "a signed stranger's", false),
                (GameState.CHALLENGES_FRIENDS, friend, signed, false, "a signed stranger's", false),
                (GameState.CHALLENGES_FRIENDS, stranger, MadeUp(stranger), false, "a stranger's", true),
                (GameState.CHALLENGES_FRIENDS, friend, signed, true, "a friend's", true),
                (GameState.CHALLENGES_FRIENDS, friend, MadeUp(friend), false, "an unsigned one in a friend's name", true),
                (GameState.CHALLENGES_NOBODY, friend, signed, false, "a friend's", true),
            };
            foreach (var c in cases)
            {
                me.Game.Profile["friends"] = c.friends ? new GDict { { friend, new GDict { { "name", "ACE" } } } } : new GDict();
                me.Game.Settings["challenges_from"] = c.from;
                me.C.InboxBudget = 8.0;
                me.C.Incoming = new GDict();
                me.Forget();
                shown.Clear();
                me.C.OnInbox(c.d);
                List<(string topic, bool retained, byte[] payload)> sent = me.AllWrites();
                bool saidNo = sent.Count == 1 && sent[0].topic.EndsWith("/u/" + c.id, StringComparison.Ordinal)
                    && GodotJson.ParseString(GStr.FromUtf8(sent[0].payload)) is GDict answer && Kind(answer) == "dec";
                Assert.That(shown.Count == (c.showIt ? 1 : 0) && me.C.HasInvite() == c.showIt && saidNo != c.showIt, Is.True,
                    "challenges from " + choices[c.from] + ": " + c.what + " challenge is " + (c.showIt ? "shown" : "declined at once, never shown"));
            }
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            Assert.That(me.C.ChallengeAllowed(friend, signed), Is.True);
            me.C.TurnAway(true);
            Assert.That(me.C.ChallengeAllowed(friend, signed), Is.False, "DELETE MY DATA waits for the relay: nobody's, whatever the setting says");
            me.C.TurnAway(false);
        }

        // ---------------------------------------------------------------- net_security_unit.gd _blind_answers

        /// S-19: a proven challenge whose keys do not open here is answered as a busy phone answers; one that does not
        /// prove its sender is declined at once without being opened.
        [Test]
        public void BlindAnswers_NetSecurityUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var other = new LobbyPhone(clock, 2, lobby: false);
            Hear(me, other.C.HelloMsg());
            Hear(other, me.C.HelloMsg());
            Assert.That(other.C.Invite(me.Id), Is.True, "a challenge goes out");
            GDict inv = Take(other, Cloud.ROOT + "/u/" + me.Id).Last();
            GDict bad = inv.Duplicate();
            bad["sec"] = GStr.Base64(GCrypto.GenerateRandomBytes(256));
            bad["sig"] = other.C.Sign(Cloud.InviteText(other.Id, me.Id, GV.Str(bad["sec"])));
            me.C.OnInbox(bad);
            List<GDict> ans = Take(me, Cloud.ROOT + "/u/" + other.Id);
            Assert.That(ans.Count == 1 && Kind(ans[0]) == "dec" && me.C.Incoming.IsEmpty(), Is.True,
                "a proven challenge whose keys do not open is answered as a busy phone answers (" + ans.Count + ")");
            GDict unproven = inv.Duplicate();
            unproven.Erase("sig");
            me.C.OnInbox(unproven);
            List<GDict> no = Take(me, Cloud.ROOT + "/u/" + other.Id);
            Assert.That(no.Count == 1 && Kind(no[0]) == "dec" && me.C.Incoming.IsEmpty()
                && GV.Str(no[0].Get("mac", "")) != other.C.Tag(other.C.Outgoing, "dec", me.Id), Is.True,
                "a challenge that does not prove its sender is declined at once without being opened");
        }

        // ---------------------------------------------------------------- net_security_unit.gd _quick_match

        /// tests/net_security_unit.gd _quick_match, its challenge half (3 and on): a quick challenge waits
        /// QUICK_TIMEOUT_MS, a friend's INVITE_TIMEOUT_MS; an "acc" turns the short wait into the room's; a seeker heard
        /// long enough and not listed is challenged with its "seek"'s key.
        [Test]
        public void QuickMatch_NetSecurityUnit()
        {
            FakeClock clock = NewClock();
            var a = new LobbyPhone(clock, 1, lobby: false);
            var b = new LobbyPhone(clock, 2, lobby: false);
            LobbyPhone me = string.CompareOrdinal(a.Id, b.Id) < 0 ? a : b;       // (the lower id challenges)
            LobbyPhone other = me == a ? b : a;
            Search(me);
            // (1 and 2, the "seek"s: the search. What _on_seek keeps of the seeker heard:)
            me.C.QuickSeen[other.Id] = clock.TicksMs;
            me.C.SeekHeard[other.Id] = new GDict { { "ts", clock.UnixMs }, { "c", "0a0a0a0a" }, { "pk", other.C.PkPem }, { "ms0", clock.TicksMs } };
            // 3. A quick challenge waits QUICK_TIMEOUT_MS, a friend's INVITE_TIMEOUT_MS; the search tells
            // no answer from a decline.
            Hear(me, other.C.HelloMsg());
            var answers = new List<(bool ok, bool unanswered)>();
            me.C.InviteAnswered += (ok, _) => answers.Add((ok, me.C.InviteUnanswered));
            Assert.That(me.C.Invite(other.Id, Quick()), Is.True, "the seeker, listed from its signed announce, is challenged");
            me.C.TickInvites(clock.TicksMs + Cloud.QUICK_TIMEOUT_MS - 500);
            Assert.That(answers, Is.Empty, "a quick challenge waits for its answer");
            me.C.TickInvites(clock.TicksMs + Cloud.QUICK_TIMEOUT_MS + 500);
            Assert.That(answers.Count == 1 && answers[0] == (false, true) && me.C.WaitingFor() == "", Is.True,
                "five seconds without an answer: the quick challenge is over (unanswered)");
            me.C.Invite(other.Id);
            me.C.TickInvites(clock.TicksMs + Cloud.QUICK_TIMEOUT_MS + 500);
            Assert.That(answers.Count == 1 && me.C.WaitingFor() != "", Is.True, "a friend's challenge still waits for the person");
            me.C.CancelInvite(false);
            // A seeker that took the quick challenge ("acc") is no silent one: the room handshake that
            // follows has the long wait (a slow connection must not read as nobody there).
            me.Forget();
            other.C.Buckets.Clear();
            Hear(other, me.C.HelloMsg());
            Assert.That(me.C.Invite(other.Id, Quick()), Is.True, "challenged again");
            GDict quickInv = Take(me, Cloud.ROOT + "/u/" + other.Id).Last();
            other.C.InboxBudget = 8.0;
            other.C.Seeking = true;
            other.C.QuickSeen[me.Id] = clock.TicksMs;
            other.C.OnInbox(quickInv);
            List<GDict> accs = Take(other, Cloud.ROOT + "/u/" + me.Id);
            Assert.That(accs.Count == 1 && Kind(accs[0]) == "acc", Is.True,
                "the other seeker takes it by itself (" + string.Join(", ", accs.Select(Kind)) + ")");
            if (accs.Count > 0)
                me.C.OnInbox(accs[0]);
            me.C.TickInvites(clock.TicksMs + Cloud.QUICK_TIMEOUT_MS + 500);
            Assert.That(answers.Count == 1 && me.C.WaitingFor() != "", Is.True, "once its \"acc\" came a quick challenge waits for the room, not five seconds");
            me.C.TickInvites(clock.TicksMs + Cloud.INVITE_TIMEOUT_MS + 500);
            Assert.That(answers.Count == 2 && me.C.WaitingFor() == "", Is.True, "and still ends when the room never comes");
            other.C.LeaveRoom();
            // A seeker that is not listed (the places for strangers are full, or a clock is off) is still
            // challenged after a while: its signed "seek" proves its key. Never a friend's kind of challenge.
            me.C.CancelInvite(false);
            me.C.Peers.Erase(other.Id);
            Assert.That(me.C.Invite(other.Id, Quick()), Is.False, "a seeker just heard and not listed yet is not challenged (its announce may be on its way)");
            ((GDict)me.C.SeekHeard[other.Id])["ms0"] = clock.TicksMs - Cloud.SEEK_UNLISTED_MS - 1000;
            Assert.That(me.C.Invite(other.Id), Is.False, "a player who is not listed gets no ordinary challenge");
            me.Forget();
            Assert.That(me.C.Invite(other.Id, Quick()) && me.C.WaitingFor() == "PLAYER", Is.True, "heard long enough, it is challenged with its \"seek\"'s key");
            List<GDict> bySeek = Take(me, Cloud.ROOT + "/u/" + other.Id);
            other.C.InboxBudget = 8.0;
            if (bySeek.Count > 0)
                other.C.OnInbox(bySeek.Last());
            accs = Take(other, Cloud.ROOT + "/u/" + me.Id);
            Assert.That(accs.Count == 1 && Kind(accs[0]) == "acc", Is.True, "and that seeker can read the challenge and takes it");
            other.C.LeaveRoom();
            // [C#] Outside a search a seeker heard is only a stranger: no quick challenge to it.
            me.C.CancelInvite(false);
            me.C.Seeking = false;
            Assert.That(me.C.Invite(other.Id, Quick()), Is.False, "outside a search an unlisted seeker is nobody to challenge");
        }

        // ---------------------------------------------------------------- group_lobby_unit.gd _quick_behind_popup

        /// tests/group_lobby_unit.gd _quick_behind_popup: QUICK MATCH neither challenges nor takes a quick challenge
        /// while a popup waits (a duel challenge, a group invite); a challenge during the room handshake is declined at
        /// once. (The popup's DECLINE is answer_group_invite's, Cloud.Groups.cs in STEP 3: its "dec" is said here by
        /// _decline_waiting, which declines the waiting group invite the same way; the session start that declines a
        /// group invite that came meanwhile is the relay lane's _on_room, STEP 3b:
        /// WhatWaitsHereIsDeclinedWhenASessionStarts holds _decline_waiting. Of its last case, ACCEPT of a friend's
        /// challenge, the search's end is answer's seek_stop: the search's, not ported, the top.)
        [Test]
        public void QuickBehindPopup_GroupLobbyUnit()
        {
            FakeClock clock = NewClock();
            var a = new LobbyPhone(clock, 1, lobby: false);
            var b = new LobbyPhone(clock, 2, lobby: false);
            foreach ((LobbyPhone x, LobbyPhone y) in new[] { (a, b), (b, a) })
            {
                x.C.Peers[y.Id] = Listed("Y", y.C.PkPem, clock.TicksMs);
                Search(x);
                x.C.QuickSeen[y.Id] = clock.TicksMs;
            }
            // A friend's challenge waits on a's phone: a's search sends no quick challenge.
            a.C.Incoming = new GDict
            {
                { "id", Repeat("f", 32) }, { "name", "FRIEND" }, { "room", Repeat("00", 16) }, { "aes", Array.Empty<byte>() },
                { "mac", Array.Empty<byte>() }, { "t", clock.TicksMs },
            };
            Assert.That(a.C.AnswerWaiting() && !a.C.Invite(b.Id, Quick()) && a.C.Outgoing.IsEmpty(), Is.True,
                "a waiting DUEL CHALLENGE: QUICK MATCH sends no quick challenge");
            a.C.Incoming = new GDict();
            a.C.Ginv = new GDict
            {
                { "id", Repeat("f", 32) }, { "name", "FRIEND" }, { "gid", Repeat("00", 16) }, { "room", Repeat("00", 16) },
                { "aes", Array.Empty<byte>() }, { "mac", GCrypto.GenerateRandomBytes(32) }, { "size", 2L }, { "t", clock.TicksMs },
            };
            Assert.That(a.C.AnswerWaiting() && !a.C.Invite(b.Id, Quick()), Is.True, "a waiting GROUP INVITE: QUICK MATCH sends no quick challenge");
            // b's quick challenge reaches a while the GROUP INVITE waits: declined at once, nothing taken.
            Assert.That(b.C.Invite(a.Id, Quick()), Is.True, "the other seeker challenges");
            GDict quick = b.Last();
            a.C.InboxBudget = 8.0;
            a.C.OnInbox(quick);
            Assert.That(a.C.Opponent.IsEmpty() && a.C.Incoming.IsEmpty() && !a.C.Ginv.IsEmpty() && a.C.Seeking, Is.True,
                "a quick challenge behind a GROUP INVITE is declined; the invite still waits, the search goes on");
            Assert.That(Kind(a.Last()), Is.EqualTo("dec"), "... (said: \"dec\")");
            // DECLINE: the search goes on, and a quick challenge is taken again.
            a.C.DeclineWaiting();
            Assert.That(a.C.Seeking && !a.C.AnswerWaiting(), Is.True, "DECLINE of the popup lets the search go on");
            a.C.InboxBudget = 8.0;
            a.C.OnInbox(quick);
            Assert.That(GV.Str(a.C.Opponent.Get("id", "")) == b.Id && a.C.Seeking, Is.True, "with no popup waiting, the quick challenge is taken (the match follows)");
            // The room handshake runs (no "join" yet): a friend's duel challenge is declined at once, never shown.
            var g = new LobbyPhone(clock, 3, lobby: false);
            g.C.Peers[a.Id] = Listed("A", a.C.PkPem, clock.TicksMs);
            Assert.That(g.C.Invite(a.Id), Is.True, "a friend challenges during the handshake");
            int shown = 0;
            a.C.Invited += _ => shown++;
            a.C.InboxBudget = 8.0;
            a.Forget();
            a.C.OnInbox(g.Last());
            Assert.That(!a.C.InSession && a.C.BusyForChallenge() && a.C.Incoming.IsEmpty() && shown == 0
                && GV.Str(a.C.Opponent.Get("id", "")) == b.Id, Is.True, "a challenge during a QUICK MATCH handshake is declined at once (never shown)");
            Assert.That(a.Published(Cloud.ROOT + "/u/" + g.Id).Select(Kind), Is.EqualTo(new[] { "dec" }), "... the friend hears DECLINED");
            // A friend's challenge to a searching player waits for its answer while the search runs; ACCEPT
            // enters the friend's room. (That ACCEPT also ends the search, answer's seek_stop, is the search's.)
            var c = new LobbyPhone(clock, 1, lobby: false);
            var f = new LobbyPhone(clock, 2, lobby: false);
            Search(c);
            f.C.Peers[c.Id] = Listed("C", c.C.PkPem, clock.TicksMs);
            Assert.That(f.C.Invite(c.Id), Is.True, "a friend challenges a searching player");
            c.C.InboxBudget = 8.0;
            c.C.Incoming = new GDict();
            c.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            c.C.Invited += _ => { };
            c.C.OnInbox(f.Last());
            Assert.That(c.C.HasInvite() && c.C.Seeking, Is.True, "the friend's challenge waits for an answer; the search still runs");
            c.C.Answer(true);
            Assert.That(GV.Str(c.C.Opponent.Get("id", "")) == f.Id && c.C.Room == GV.Str(f.C.Outgoing["room"]), Is.True,
                "ACCEPT enters the friend's room");
        }

        // ---------------------------------------------------------------- run_tests.gd _test_blocking

        /// tests/run_tests.gd _test_blocking (ab0fb96), its challenge half: a blocked player's challenge is ignored, their
        /// acceptance of a challenge sent before the block starts nothing (their room's "join": the relay lane's _on_room,
        /// STEP 3b), and drop_player (BLOCK on a card) ends the challenge either way, their room seat and the friend
        /// request sent to them (offline its deletion waits: CloudFriendsTests.cs follows it to the next connection).
        /// The room request half (_on_room_ask): Cloud.Rooms.cs, STEP 3.
        [Test]
        public void Blocking_RunTests()
        {
            FakeClock clock = NewClock();
            var cl = new LobbyPhone(clock, 1, lobby: false, saves: true);
            cl.C.Connected = false;                          // (Godot's Cloud.new(): the relay is not connected)
            GDict p = cl.Game.Profile;
            string x = Sha("blocked-x"), y = Sha("player-y");
            int invited = 0, cancelled = 0, room = 0, friends = 0, group = 0;
            cl.C.Invited += _ => invited++;
            cl.C.InviteCancelled += () => cancelled++;
            cl.C.RoomChanged += () => room++;
            cl.C.FriendsChanged += () => friends++;
            cl.C.GroupChanged += () => group++;
            cl.Game.Block(x);
            cl.C.OnInbox(new GDict { { "t", "inv" }, { "from", x }, { "sec", "AAAA" }, { "name", "XENA" } });
            Assert.That(!cl.C.HasInvite() && invited == 0 && cl.C.RoomGuest.IsEmpty(), Is.True, "a blocked player's challenge is ignored");
            // A challenge sent before the block: their acceptance starts nothing.
            var invite = new GDict
            {
                { "id", x }, { "name", "XENA" }, { "bundle", "default" }, { "room", GStr.HexEncode(GCrypto.GenerateRandomBytes(16)) },
                { "aes", GCrypto.GenerateRandomBytes(32) }, { "mac", GCrypto.GenerateRandomBytes(32) }, { "t", clock.TicksMs },
            };
            cl.C.Outgoing = invite.Duplicate();
            cl.C.EnterRoom(invite);
            cl.C.LastHeard = 0;
            cl.C.OnInbox(new GDict { { "t", "acc" }, { "from", x }, { "mac", cl.C.Tag(invite, "acc", x) } });
            Assert.That(cl.C.LastHeard == 0 && !cl.C.InSession, Is.True, "a blocked player's acceptance starts no match");
            cl.Game.Unblock(x);
            cl.C.OnInbox(new GDict { { "t", "acc" }, { "from", x }, { "mac", cl.C.Tag(invite, "acc", x) } });
            Assert.That(cl.C.LastHeard, Is.GreaterThan(0), "the same acceptance from an unblocked player is taken (control)");
            // drop_player (BLOCK on a card) ends the challenge to them, theirs, their room seat and the
            // friend request sent to them; offline the request's deletion waits for the next connection.
            cl.C.Outgoing = invite.Duplicate();
            cl.C.EnterRoom(invite);
            cl.C.Incoming = invite.Duplicate();
            cl.C.RoomGuest = new GDict { { "id", x }, { "name", "XENA" } };
            ((GDict)p["friend_out"])[x] = new GDict { { "name", "XENA" }, { "t", 1L } };
            cl.C.Ginv = new GDict { { "id", x }, { "name", "XENA" }, { "gid", Repeat("00", 16) }, { "room", Repeat("00", 16) }, { "mac", invite["mac"] } };
            cancelled = 0;
            room = 0;
            friends = 0;
            group = 0;
            cl.C.DropPlayer(x);
            Assert.That(cl.C.WaitingFor() == "" && cl.C.Room == "" && cl.C.Opponent.IsEmpty() && !cl.C.HasInvite() && cancelled == 1
                && cl.C.RoomGuest.IsEmpty() && room == 1, Is.True, "drop_player calls off the challenge either way and frees their room seat");
            Assert.That(!cl.C.FriendAsked(x) && GV.Equal(p["withdrawn"], new List<object> { x }) && friends == 0, Is.True,
                "drop_player takes the friend request back without a friend-request alert; offline its deletion waits");
            Assert.That(cl.C.Ginv.IsEmpty() && group == 1, Is.True, "[C#] ... and drops their group invite waiting here (group_changed)");
            Assert.That(cl.PublishCount(), Is.EqualTo(0), "... offline, nothing goes out");
            cl.C.Outgoing = new GDict
            {
                { "id", y }, { "name", "YURI" }, { "bundle", "default" }, { "room", "00" }, { "aes", invite["aes"] }, { "mac", invite["mac"] }, { "t", 0L },
            };
            cl.C.DropPlayer(x);
            Assert.That(cl.C.WaitingFor(), Is.EqualTo("YURI"), "drop_player leaves a challenge to another player alone");
            // [C#] Online the challenge to them is called off with its "can"; in a session it is the match's.
            cl.C.Connected = true;
            cl.C.Outgoing = invite.Duplicate();
            cl.Forget();
            cl.C.DropPlayer(x);
            List<GDict> can = cl.Published(Cloud.ROOT + "/u/" + x);
            Assert.That(cl.C.WaitingFor() == "" && can.Count == 1 && Kind(can[0]) == "can" && GV.Str(can[0]["from"]) == cl.Id
                && GV.Str(can[0]["mac"]) == cl.C.Tag(invite, "can", cl.Id), Is.True, "online drop_player says \"can\", tagged with the challenge's keys");
            cl.C.Outgoing = invite.Duplicate();
            cl.C.InSession = true;
            cl.C.DropPlayer(x);
            Assert.That(cl.C.WaitingFor(), Is.EqualTo("XENA"), "in a session the challenge that started it stays (the match is the session's)");
        }

        // ---------------------------------------------------------------- run_tests.gd _test_delete_my_data, relay_unit.gd

        /// tests/run_tests.gd _test_delete_my_data (ab0fb96), its forget_me half, and relay_unit.gd _topics' DELETE MY
        /// DATA: the relay is asked to delete, with empty retained messages, the card, the public room card, the
        /// requests and answers either way and the last chat lines either way (each a delete the mock relay's
        /// may_retain lets this phone make), after a bye to the lobby; then DISCONNECT; and the key, the id and the
        /// lists are forgotten. (Godot's phone in _test_delete_my_data has no key, so it says no bye; this one has
        /// relay_unit.gd's. The custom room, room_code: close_room, Cloud.Rooms.cs in STEP 3.)
        [Test]
        public void DeleteMyData_RunTests()
        {
            FakeClock clock = NewClock();
            var cl = new LobbyPhone(clock, 1, lobby: true);
            string me = cl.Id;
            string f = Sha("friend-f"), o = Sha("asked-o"), i = Sha("asker-i"), w = Sha("withdrawn-w");
            GDict p = cl.Game.Profile;
            ((GDict)p["friends"])[f] = new GDict { { "name", "FRED" } };
            ((GDict)p["friend_out"])[o] = new GDict { { "name", "OLGA" }, { "t", 1L } };
            ((GDict)p["friend_in"])[i] = new GDict { { "name", "IGOR" }, { "t", 1L } };
            p["withdrawn"] = new List<object> { w };
            cl.C.Status = "online";
            cl.C.RelayRtt = 40;
            cl.C.Peers[f] = Listed("FRED", "", 0);
            cl.C.Directory[o] = new GDict { { "name", "OLGA" }, { "bundle", "default" }, { "pk", "" }, { "ts", 1L } };
            cl.C.DirWants["window"] = true;
            cl.C.RoomCode = "123456";
            // [C#] the rest forget_me forgets, each set here: a key still being made, the restore copy, the
            // announces and cards waiting for their checks, the room lists, this phone's card.
            var restore = new FakeRestoreLink();
            cl.C.Restore = restore;
            cl.C.Keygen = Task.CompletedTask;
            cl.C.KeygenOut.Enqueue(RelayGolden.Key(2));
            cl.C.HiKnown.Add(new GDict());
            cl.C.HiNew.Add(new GDict());
            cl.C.DirQueue.Add(new GDict());
            cl.C.RoomsWants["page"] = true;
            cl.C.RoomAgain = new GDict { { "code", "123456" } };
            cl.C.LeftRoom = new GDict { { "ok", true } };
            cl.C.CardSig = "card";
            cl.C.CardTs = 5;
            NetRooms.Hub().Cards[Repeat("ab", 16)] = new GDict { { "name", "ROOM" } };
            NetRooms.Hub().Skew = 3;

            bool told = cl.C.ForgetMe();
            List<(string topic, bool retained, byte[] payload)> writes = cl.AllWrites();
            List<(string topic, bool retained, byte[] payload)> deletes = writes.Where(m => m.retained).ToList();
            var topics = new HashSet<string>(deletes.Select(m => m.topic), StringComparer.Ordinal);
            string r = Cloud.ROOT;
            string[] want =
            {
                r + "/p/" + me, r + "/fr/" + o + "/" + me, r + "/fa/" + me + "/" + o, r + "/fr/" + w + "/" + me, r + "/fa/" + me + "/" + w,
                r + "/fr/" + me + "/" + i, r + "/fa/" + f + "/" + me, r + "/fm/" + f + "/" + me, r + "/fm/" + me + "/" + f, r + "/rm/" + me,
            };
            Assert.That(told && deletes.Count == want.Length && deletes.All(m => m.payload.Length == 0) && topics.SetEquals(want), Is.True,
                "forget_me deletes the card, the public room card, the requests and answers either way and the chat messages either way ("
                + string.Join(", ", topics) + ")");
            Assert.That(deletes.All(m => MayRetain(me, m.topic, true)), Is.True, "DELETE MY DATA's deletes are all this phone's to make (" + deletes.Count + ")");
            int byeAt = writes.FindIndex(m => m.topic == r + "/lobby" && !m.retained);
            int firstDelete = writes.FindIndex(m => m.retained);
            Assert.That(byeAt >= 0 && byeAt < firstDelete, Is.True, "... after a bye to the lobby (" + byeAt + ", " + firstDelete + ")");
            Assert.That(writes.Count(m => !m.retained) == 1 && Kind(GodotJson.ParseString(GStr.FromUtf8(writes[byeAt].payload)) as GDict ?? new GDict()) == "bye",
                Is.True, "... and nothing else is said");
            List<byte[]> packets = cl.Packets();
            Assert.That(packets.Count > 0 && packets.Last().SequenceEqual(new byte[] { 0xE0, 0x00 }), Is.True, "then it leaves the relay (DISCONNECT last)");
            Assert.That(cl.C.ByeAfterFlush && cl.C.ConnectT == 0.0, Is.True, "... the link closing once all of it is out (_flush)");
            Assert.That(cl.C.MyId == "" && cl.C.Key == null && cl.C.PkPem == "" && !cl.C.WantLobby && !cl.C.Connected && cl.C.Peers.IsEmpty()
                && cl.C.Directory.IsEmpty() && cl.C.DirWants.IsEmpty() && cl.C.Status == "offline" && cl.C.RelayRtt == -1, Is.True,
                "and forgets the key, the id, the lists");
            Assert.That(cl.C.Keygen == null && cl.C.KeygenOut.IsEmpty && cl.C.Made == null && restore.Calls.Contains("reset"), Is.True,
                "[C#] a key still being made is never saved, the restore copy starts over");
            Assert.That(cl.C.HiKnown.Count == 0 && cl.C.HiNew.Count == 0 && cl.C.DirQueue.Count == 0 && cl.C.RoomsWants.IsEmpty()
                && cl.C.RoomAgain.IsEmpty() && cl.C.LeftRoom.IsEmpty() && cl.C.CardSig == "" && cl.C.CardTs == 0, Is.True,
                "[C#] nothing waits for a check, no room to come back to, no card of this phone");
            Assert.That(NetRooms.Hub().Cards.IsEmpty() && NetRooms.Hub().Skew == 0, Is.True, "[C#] the public room list starts over (NetRooms.hub().reset())");
            var off = new LobbyPhone(clock, 2, lobby: false);
            off.C.Connected = false;
            Assert.That(!off.C.ForgetMe() && off.PublishCount() == 0 && off.C.MyId == "", Is.True, "offline the relay is told nothing; the id goes all the same");
            Assert.That(off.C.Ws == null && off.Ws.Closes == 1, Is.True, "[C#] ... and the link it had is closed");
        }

        // ---------------------------------------------------------------- not in the Godot tests

        /// _decline_waiting: a session starts (the relay lane's _on_room, STEP 3b), so a challenge and a group invite still
        /// waiting here are declined now, each with its tag, and their popups close.
        [Test]
        public void WhatWaitsHereIsDeclinedWhenASessionStarts()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            string f = Repeat("f", 32), lead = Repeat("e", 32);
            var inv = new GDict { { "id", f }, { "name", "FRIEND" }, { "room", Repeat("ab", 16) }, { "mac", GCrypto.GenerateRandomBytes(32) }, { "t", clock.TicksMs } };
            var ginv = new GDict
            {
                { "id", lead }, { "name", "LEADER" }, { "gid", Repeat("cd", 16) }, { "room", Repeat("ef", 16) }, { "mac", GCrypto.GenerateRandomBytes(32) },
                { "size", 2L }, { "t", clock.TicksMs },
            };
            me.C.Incoming = inv;
            me.C.Ginv = ginv;
            int cancelled = 0, changed = 0;
            me.C.InviteCancelled += () => cancelled++;
            me.C.GroupChanged += () => changed++;
            me.C.DeclineWaiting();
            List<GDict> toF = me.Published(Cloud.ROOT + "/u/" + f), toLead = me.Published(Cloud.ROOT + "/u/" + lead);
            Assert.That(toF.Count == 1 && Kind(toF[0]) == "dec" && GV.Str(toF[0]["from"]) == me.Id && GV.Str(toF[0]["mac"]) == me.C.Tag(inv, "dec", me.Id),
                Is.True, "the challenge waiting here is declined, tagged with its keys");
            Assert.That(toLead.Count == 1 && Kind(toLead[0]) == "dec" && GV.Str(toLead[0]["mac"]) == me.C.Tag(ginv, "dec", me.Id), Is.True,
                "and so is the group invite");
            Assert.That(me.C.Incoming.IsEmpty() && me.C.Ginv.IsEmpty() && cancelled == 1 && changed == 1, Is.True, "their popups close");
            me.Forget();
            me.C.DeclineWaiting();
            Assert.That(me.PublishCount() == 0 && cancelled == 1 && changed == 1, Is.True, "with nothing waiting nothing is said");
        }

        /// invite / answer / _enter_room / _leave_room / cancel_invite: the challenge wraps a fresh room name and the
        /// room's keys for the challenged player only; the answer enters that room on the other phone; leaving it
        /// forgets the keys; calling the challenge off is said with the room's tag.
        [Test]
        public void AChallengeCarriesFreshRoomKeysAndItsAnswerEntersThatRoom()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var rival = new LobbyPhone(clock, 2, lobby: false);
            me.C.Peers[rival.Id] = Listed("RIVAL", rival.C.PkPem, 0);
            me.C.SessionRules = new GDict { { "rounds", 3L } };
            me.C.SessionTeam = new GDict { { "size", 2L }, { "coop", true } };
            Assert.That(me.C.Invite(rival.Id, new GDict { { "quick", true }, { "t", "x" }, { "from", "y" }, { "extra", 7L } }), Is.True);
            GDict inv = me.Last();
            Assert.That(Kind(inv) == "inv" && GV.Str(inv["from"]) == me.Id && GV.Truthy(inv["quick"]) && GV.Int(inv["extra"]) == 7, Is.True,
                "the extra fields ride along; none replaces the challenge's own (" + GodotJson.Stringify(inv) + ")");
            Assert.That(me.Published(Cloud.ROOT + "/u/" + rival.Id).Count, Is.EqualTo(1), "... to the player's inbox");
            GDict out_ = me.C.Outgoing;
            Assert.That(GV.Str(out_["id"]) == rival.Id && GV.Str(out_["name"]) == "RIVAL" && GV.Str(out_["bundle"]) == "default"
                && GV.Str(out_["room"]).Length == 32 && ((byte[])out_["aes"]).Length == 32 && ((byte[])out_["mac"]).Length == 32
                && GV.Int(out_["t"]) == clock.TicksMs && GV.Truthy(out_["quick"]), Is.True, "_outgoing names the player and holds the room's keys");
            Assert.That(me.C.IsHost && me.C.SessionRules.IsEmpty() && me.C.SessionTeam.IsEmpty(), Is.True,
                "the challenger hosts a plain duel (no rules, no team)");
            Assert.That(me.C.Room == GV.Str(out_["room"]) && me.C.Aes.SequenceEqual((byte[])out_["aes"]) && me.C.Mac.SequenceEqual((byte[])out_["mac"]) && me.C.Subs.Has(Cloud.ROOT + "/r/" + me.C.Room)
                && GV.Str(me.C.Opponent["id"]) == rival.Id && me.C.Seq == 0 && me.C.TheirSeq == -1 && me.C.LastHeard == clock.TicksMs, Is.True,
                "it listens to the room at once (_enter_room)");
            byte[] opened = GCrypto.Decrypt(rival.C.Key, GStr.FromBase64(GV.Str(inv["sec"])));
            Assert.That(opened.Length == 80 && GStr.HexEncode(opened.Take(16).ToArray()) == me.C.Room
                && opened.Skip(16).Take(32).SequenceEqual(me.C.Aes) && opened.Skip(48).SequenceEqual(me.C.Mac), Is.True,
                "the RSA part opens, for the challenged player, to the room's name and keys");
            Assert.That(GCrypto.Decrypt(me.C.Key, GStr.FromBase64(GV.Str(inv["sec"]))), Is.Empty, "... and for nobody else");
            // The rival accepts: the same room, entered as the guest.
            int shown = 0;
            rival.C.Invited += _ => shown++;
            me.C.Outgoing.Erase("quick");             // (a friend's kind of challenge: shown, not taken)
            inv.Erase("quick");
            inv["sig"] = me.C.Sign(Cloud.InviteText(me.Id, rival.Id, GV.Str(inv["sec"])));
            rival.C.OnInbox(inv);
            Assert.That(shown == 1 && rival.C.HasInvite(), Is.True, "the challenge is shown");
            Assert.That(GV.Equal(rival.C.InviteFrom(), new GDict { { "id", me.Id }, { "name", "ROOKIE" }, { "team", new GDict() } }), Is.True,
                "invite_from: who, the name it carries, no team (" + GodotJson.Stringify(rival.C.InviteFrom()) + ")");
            var rules = new GDict { { "rounds", 3L } };
            rival.C.Answer(true, rules);
            List<GDict> acc = rival.Published(Cloud.ROOT + "/u/" + me.Id);
            Assert.That(acc.Count == 1 && Kind(acc[0]) == "acc" && me.C.Tagged(acc[0], me.C.Outgoing, "acc", rival.Id), Is.True,
                "ACCEPT says \"acc\" with the room's tag");
            Assert.That(!rival.C.IsHost && GV.Equal(rival.C.SessionRules, rules) && rival.C.SessionTeam.IsEmpty() && rival.C.Room == me.C.Room
                && rival.C.Aes.SequenceEqual(me.C.Aes) && rival.C.Mac.SequenceEqual(me.C.Mac) && rival.C.AcceptMs == clock.TicksMs
                && !rival.C.HasInvite() && rival.C.BusyForChallenge(), Is.True, "and enters the same room as the guest, with the rules it was given");
            rival.Forget();
            rival.C.Answer(true);
            rival.C.Answer(false);
            Assert.That(rival.PublishCount(), Is.EqualTo(0), "with nothing waiting an answer says nothing");
            string roomTopic = Cloud.ROOT + "/r/" + rival.C.Room;
            rival.C.VoiceHeld = new GDict { { "f", new byte[] { 1 } } };
            rival.C.LeaveRoom();
            Assert.That(rival.C.Room == "" && rival.C.Aes.Length == 0 && rival.C.Mac.Length == 0 && rival.C.Opponent.IsEmpty() && rival.C.AcceptMs == 0
                && rival.C.VoiceHeld.IsEmpty() && !rival.C.Subs.Has(roomTopic) && rival.Packets().Any(pk => pk[0] == 0xA2), Is.True,
                "_leave_room stops listening to the room and forgets its keys");
            // Calling it off: "can", tagged; the room left, the team cleared.
            me.Forget();
            me.C.CancelInvite();
            List<GDict> can = me.Published(Cloud.ROOT + "/u/" + rival.Id);
            Assert.That(can.Count == 1 && Kind(can[0]) == "can" && can[0].Get("mac") is string m && m.Length == 64, Is.True, "CANCEL says \"can\" with the room's tag");
            Assert.That(me.C.Outgoing.IsEmpty() && me.C.Room == "" && me.C.WaitingFor() == "" && me.C.WaitingForId() == "", Is.True, "and leaves the room");
            me.Forget();
            me.C.CancelInvite();
            Assert.That(me.PublishCount(), Is.EqualTo(0), "with no challenge out, CANCEL says nothing");
        }

        /// [C#] What a duel challenge says of this phone is GameState.ProfileToShare()'s (the data lane's carry-over rule 1;
        /// Cloud.QuickMatch.cs's top): a profile that did not verify never leaves the phone, whatever this run changed in
        /// it: its name goes as a new install's profile would hold it (cleaned), its outfit is a new install's, in a
        /// friend's challenge and a QUICK MATCH one alike, and the challenged phone shows that name.
        [Test]
        public void AChallengeCarriesOnlyWhatTheProfileMayShare()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var rival = new LobbyPhone(clock, 2, lobby: false);
            me.C.Peers[rival.Id] = Listed("RIVAL", rival.C.PkPem, 0);
            me.Files.Files[GameState.PROFILE_PATH] = GStr.Utf8("{\"name\": \"OLD TIMER\", \"bundle\": \"default\", \"_sig\": \"0000\"}");
            me.Game.LoadAll();
            Assert.That(me.Game.ProfileVerified, Is.False, "(the edited file did not verify)");
            me.Game.Profile["name"] = " old timer ";      // (the profile holds these now; what may leave the phone is cleaned)
            me.Game.Profile["bundle"] = "edited";
            foreach (GDict extra in new[] { new GDict(), Quick() })
            {
                me.Forget();
                Assert.That(me.C.Invite(rival.Id, extra), Is.True, "a challenge goes out " + GodotJson.Stringify(extra));
                List<GDict> sent = me.Published(Cloud.ROOT + "/u/" + rival.Id);
                GDict inv = sent.Count == 1 ? sent[0] : new GDict();
                Assert.That(Kind(inv) == "inv" && GV.Str(inv.Get("name", "")) == "OLD TIMER" && GV.Str(inv.Get("bundle", "")) == "default", Is.True,
                    "the challenge carries the name as it may leave the phone and a new install's outfit: " + GodotJson.Stringify(inv));
                me.C.CancelInvite(false);
            }
            var shown = new List<string>();
            rival.C.Invited += who => shown.Add(who);
            me.Forget();
            Assert.That(me.C.Invite(rival.Id), Is.True);
            rival.C.OnInbox(me.Last());
            Assert.That(shown, Is.EqualTo(new[] { "OLD TIMER" }), "the challenged player is shown that name");
        }

        /// busy_for_challenge, case by case, and the refusals of invite: in a session, an all-human match, a challenge
        /// out, a player nobody can reach, offline.
        [Test]
        public void ABusyPhoneTakesNoChallengeAndSendsNone()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var rival = new LobbyPhone(clock, 2, lobby: false);
            Assert.That(me.C.BusyForChallenge(), Is.False, "idle in the lobby: free");
            var busy = new List<string>();
            foreach (string what in new[] { "in_session", "session_multi", "_room", "_accept_ms", "_outgoing", "_incoming" })
            {
                me.C.InSession = what == "in_session";
                me.C.SessionMulti = what == "session_multi";
                me.C.Room = what == "_room" ? Repeat("ab", 16) : "";
                me.C.AcceptMs = what == "_accept_ms" ? clock.TicksMs : 0;
                me.C.Outgoing = what == "_outgoing" ? new GDict { { "id", rival.Id } } : new GDict();
                me.C.Incoming = what == "_incoming" ? new GDict { { "id", rival.Id } } : new GDict();
                if (me.C.BusyForChallenge())
                    busy.Add(what);
            }
            Assert.That(busy, Is.EqualTo(new[] { "in_session", "session_multi", "_room", "_accept_ms", "_outgoing", "_incoming" }), "each one makes the phone busy");
            me.C.Incoming = new GDict();
            Assert.That(me.C.BusyForChallenge(), Is.False);
            Assert.That(me.C.Invite(rival.Id), Is.False, "a player not listed (no key to wrap the room's keys) is not challenged");
            me.C.Peers[rival.Id] = Listed("RIVAL", rival.C.PkPem, 0);
            me.C.InSession = true;
            Assert.That(me.C.Invite(rival.Id), Is.False, "in a session: no challenge");
            me.C.InSession = false;
            me.C.SessionMulti = true;
            Assert.That(me.C.Invite(rival.Id), Is.False, "in an all-human match: no challenge");
            me.C.SessionMulti = false;
            me.C.Connected = false;
            Assert.That(me.C.Invite(rival.Id), Is.False, "offline: no challenge");
            me.C.Connected = true;
            me.C.Peers[rival.Id] = Listed("RIVAL", "not a key", 0);
            Assert.That(me.C.Invite(rival.Id) || me.C.Outgoing.Count > 0, Is.False, "a listed key that does not load: no challenge");
            me.C.Peers[rival.Id] = Listed("RIVAL", rival.C.PkPem, 0);
            Assert.That(me.C.Invite(rival.Id) && !me.C.Invite(rival.Id), Is.True, "one challenge out at a time");
            Assert.That(me.PublishCount(), Is.EqualTo(1));
        }

        /// _tag / _tagged: the HMAC (SHA-256, the invite's own mac key) over what is said, the room and who says it, as
        /// lower-case hex; _dec_blind's tag is made under fresh keys nobody holds.
        [Test]
        public void ATagProvesTheInvitesKeysAndABlindDeclineProvesNone()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            byte[] mac = GCrypto.GenerateRandomBytes(32);
            var inv = new GDict { { "room", "ab12" }, { "mac", mac } };
            string tag = me.C.Tag(inv, "acc", "sender");
            Assert.That(tag, Is.EqualTo(GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, mac, GStr.Utf8("accab12sender")))));
            Assert.That(tag.Length == 64 && tag == tag.ToLowerInvariant(), Is.True);
            Assert.That(me.C.Tagged(new GDict { { "mac", tag } }, inv, "acc", "sender"), Is.True, "the right tag proves the keys");
            Assert.That(me.C.Tagged(new GDict { { "mac", tag } }, inv, "dec", "sender") || me.C.Tagged(new GDict { { "mac", tag } }, inv, "acc", "other")
                || me.C.Tagged(new GDict { { "mac", tag } }, new GDict { { "room", "ab13" }, { "mac", mac } }, "acc", "sender")
                || me.C.Tagged(new GDict { { "mac", tag } }, new GDict { { "room", "ab12" }, { "mac", GCrypto.GenerateRandomBytes(32) } }, "acc", "sender"), Is.False,
                "another word, sender, room or key: not proven");
            Assert.That(me.C.Tagged(new GDict { { "mac", tag.ToUpperInvariant() } }, inv, "acc", "sender") || me.C.Tagged(new GDict(), inv, "acc", "sender")
                || me.C.Tagged(new GDict { { "mac", 5L } }, inv, "acc", "sender"), Is.False, "a tag in capitals, none, or one that is no text: not proven");
            me.C.DecBlind(Repeat("ab", 16));
            me.C.DecBlind(Repeat("ab", 16));
            List<GDict> said = me.Published(Cloud.ROOT + "/u/" + Repeat("ab", 16));
            Assert.That(said.Count == 2 && said.All(d => Kind(d) == "dec" && GV.Str(d["from"]) == me.Id && GV.Str(d["mac"]).Length == 64)
                && GV.Str(said[0]["mac"]) != GV.Str(said[1]["mac"]), Is.True, "a blind \"dec\" looks like any other, under fresh keys each time");
            Assert.That(Cloud.InviteText("a", "b", "c"), Is.EqualTo("inv|a|b|c"));
        }

        /// A Cloud without a GameState (the relay lane's rigs) challenges nobody and takes no challenge (DUEL CHALLENGES
        /// FROM is the profile's); DELETE MY DATA deletes its card and room card only (there is no profile with
        /// requests or friends) and still leaves the relay.
        [Test]
        public void ACloudWithoutAGameStateChallengesNobodyAndForgetsOnlyItsCards()
        {
            FakeClock clock = NewClock();
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            var bare = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            bare.UseKey(RelayGolden.Key(1));
            bare.Ws = ws;
            bare.Connected = true;
            bare.WantLobby = true;
            string id = bare.MyId;
            var other = new LobbyPhone(clock, 2, lobby: false);
            bare.Peers[other.Id] = Listed("OTHER", other.C.PkPem, 0);
            Assert.That(bare.Invite(other.Id) || bare.Invite(other.Id, Quick()) || bare.TeamInvite(other.Id, 2, true), Is.False, "it challenges nobody");
            Assert.That(bare.Outgoing.IsEmpty() && bare.Room == "" && bare.OutQ.Count == 0, Is.True);
            other.C.Peers[id] = Listed("BARE", bare.PkPem, 0);
            Assert.That(other.C.Invite(id), Is.True);
            GDict inv = other.Last();
            Assert.That(bare.InviteProven(inv, other.Id) && !bare.ChallengeAllowed(other.Id, inv), Is.True, "a proven challenge is still nobody's it may take");
            bare.DropPlayer(other.Id);
            Assert.That(bare.ForgetMe(), Is.True);
            var topics = new List<string>();
            var retained = new List<bool>();
            foreach (byte[] pk in bare.OutQ)
            {
                if (LobbyPhone.ReadPublish(pk, out string t, out byte[] payload))
                {
                    topics.Add(t);
                    retained.Add((pk[0] & 0x01) != 0 && payload.Length == 0);
                }
            }
            Assert.That(topics, Is.EqualTo(new[] { Cloud.ROOT + "/p/" + id, Cloud.ROOT + "/rm/" + id }), "its card and its room card are deleted, nothing else said");
            Assert.That(retained.All(k => k) && bare.OutQ.Last().SequenceEqual(new byte[] { 0xE0, 0x00 }) && bare.MyId == "", Is.True, "then it leaves the relay");
        }
    }
}
