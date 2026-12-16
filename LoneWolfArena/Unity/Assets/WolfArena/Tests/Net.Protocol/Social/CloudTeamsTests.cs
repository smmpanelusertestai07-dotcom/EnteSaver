// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/CloudTeamsTests.cs (NUnit; dotnet and Unity).
// STEP 2d, Cloud.Teams.cs ("DUO / SQUAD", cloud.gd 2019-2151 at the pin 19eeff1), held to the Godot tests of team
// invites: tests/team_net_unit.gd _team_bytes, _team_invites and _play_again. Their search half (team_seek_start /
// team_seek_stop and the "seek" on ROOT/mm/t<size>: _team_seek, and the searches _team_invites starts) is the QUICK
// MATCH search the match server replaces (the owner, 5 Dec 22:40 IST; not ported): where a case searches, the test
// sets the search's state as team_seek_start sets it (Search), so _on_team_invite's quick rule, ported as it is, is
// still held to Godot's cases. end_session's clearing of session_team is the relay lane's (Cloud.RoomCrypto.cs, its
// STEP 3b). The phones are LobbyPhone's (CloudLobbyTests.cs): Godot's test keys, "connected" on a FakeWebSocketPeer
// with no relay behind it. Not [Category("Golden")]: no value is checked against a golden.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Social
{
    public class CloudTeamsTests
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

        static GDict Team(long size, bool coop) => new GDict { { "size", size }, { "coop", coop } };

        static GDict Team(long size, bool coop, bool quick) => new GDict { { "size", size }, { "coop", coop }, { "quick", quick } };

        static string Repeat(string s, int n) => string.Concat(System.Linq.Enumerable.Repeat(s, n));

        /// team_net_unit.gd _reset: nothing waiting either way, no room, no team, nothing said, every budget full.
        static void Reset(LobbyPhone me)
        {
            me.C.Incoming = new GDict();
            me.C.Outgoing = new GDict();
            me.C.LeaveRoom();
            me.C.SessionTeam = new GDict();
            me.Forget();
            me.C.InboxBudget = 8.0;
            me.C.Buckets.Clear();               // (the inbox's budgets per class too: every case starts with all of them full)
        }

        /// team_seek_start(size) / seek_stop(): the search is not ported (the match server's matchmaker pairs the players),
        /// so its state is set here as they set it (seeking, seek_team, quick_seen and _seek_heard cleared).
        static void Search(LobbyPhone me, long size)
        {
            me.C.Seeking = size >= 0;
            me.C.SeekTeam = Math.Max(size, 0);
            me.C.QuickSeen.Clear();
            me.C.SeekHeard.Clear();
        }

        static string Said(LobbyPhone p) => GV.Str(p.Last().Get("t", ""));

        // ---------------------------------------------------------------- team_net_unit.gd _team_bytes

        [Test]
        public void TeamBytes_TeamNetUnit()
        {
            bool ok = true;
            foreach (long size in new long[] { 2, 4 })
            {
                foreach (bool coop in new[] { false, true })
                {
                    foreach (bool quick in new[] { false, true })
                    {
                        long b = Cloud.TeamByte(size, coop, quick);
                        if (coop && quick)
                            ok = ok && b == -1;
                        else
                            ok = ok && b >= 0 && b < 256 && GV.Equal(Cloud.TeamFromByte(b), Team(size, coop, quick));
                    }
                }
            }
            Assert.That(ok, Is.True, "a team invite's byte packs and unpacks the size, coop and quick");
            Assert.That(Cloud.TeamByte(3, false, false) == -1 && Cloud.TeamByte(1, true, false) == -1 && Cloud.TeamByte(8, false, true) == -1, Is.True,
                "only DUO and SQUAD are team sizes");
            bool bad = true;
            foreach (long b in new long[] { -1, 0, 1, 3, 5, 6, 7, 2 | 8 | 16, 4 | 32, 255, 2 | 64 })
                bad = bad && Cloud.TeamFromByte(b).IsEmpty();
            Assert.That(bad, Is.True, "a byte naming no team (another size, coop and quick, high bits) is refused");
            // [C#] Godot's values, one by one: the size | coop << 3 | quick << 4.
            Assert.That(new[] { Cloud.TeamByte(2, false, false), Cloud.TeamByte(4, true, false), Cloud.TeamByte(2, false, true), Cloud.TeamByte(4, false, true) },
                Is.EqualTo(new long[] { 2, 12, 18, 20 }));
            Assert.That(Cloud.TeamInviteText("a", "b", "c"), Is.EqualTo("tinv|a|b|c"));
        }

        // ---------------------------------------------------------------- team_net_unit.gd _team_invites

        [Test]
        public void TeamInvites_TeamNetUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 2, lobby: false);           // (Godot: kb)
            var rival = new LobbyPhone(clock, 1, lobby: false);        // (Godot: ka)
            rival.C.Peers[me.Id] = new GDict { { "name", "ME" }, { "bundle", "default" }, { "pk", me.C.PkPem }, { "seen", 0L } };
            string rid = rival.Id;
            me.Game.Profile["blocked"] = new List<object>();
            me.Game.Profile["friends"] = new GDict { { rid, new GDict { { "name", "ACE" } } } };
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            var shown = new List<string>();
            Action<string> show = who => shown.Add(who);
            me.C.Invited += show;
            // A coop TEAM INVITE: signed, the team only inside the RSA part.
            Assert.That(!rival.C.TeamInvite(me.Id, 3, true) && !rival.C.TeamInvite(me.Id, 2, true, true) && rival.PublishCount() == 0, Is.True,
                "no team invite for another size, or a quick one into one's own team");
            Assert.That(rival.C.TeamInvite(me.Id, 2, true) && rival.PublishCount() == 1, Is.True, "a team invite goes out");
            GDict inv = rival.Last();
            List<string> keys = inv.Keys();
            keys.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(new[] { "bundle", "from", "name", "pk", "sec", "sig", "t" }), "a team invite carries a duel challenge's fields");
            Assert.That(GV.Str(inv.Get("t", "")) == "tinv" && rival.Published(Cloud.ROOT + "/u/" + me.Id).Count == 1, Is.True, "... kind tinv, to the player's inbox");
            Assert.That(GV.Equal(rival.C.SessionTeam, Team(2, true)) && rival.C.IsHost && rival.C.WaitingFor() == "ME", Is.True,
                "the inviter hosts, its session_team set");
            byte[] opened = GCrypto.Decrypt(me.C.Key, GStr.FromBase64(GV.Str(inv["sec"])));
            Assert.That(opened.Length == 81 && GV.Equal(Cloud.TeamFromByte(opened[80]), Team(2, true, false)), Is.True,
                "the RSA part is the 80 key bytes and the team byte");
            Assert.That(me.C.TeamInviteProven(inv, rid) && !me.C.TeamInviteProven(inv, Repeat("c3", 16)) && !me.C.InviteProven(inv, rid), Is.True,
                "its signature proves the sender for a team invite only (not as a duel challenge)");
            GDict changed = inv.Duplicate();
            string sec = GV.Str(inv["sec"]);
            changed["sec"] = sec.Substring(0, 10) + (sec[10] != 'A' ? "A" : "B") + sec.Substring(11);
            Assert.That(me.C.TeamInviteProven(changed, rid), Is.False, "a changed byte fails the signature");
            me.C.OnInbox(inv);
            Assert.That(shown.Count, Is.EqualTo(1), "a friend's coop team invite is shown");
            Assert.That(me.C.HasInvite() && GV.Equal(me.C.InviteFrom().Get("team", new GDict()), Team(2, true)) && GV.Str(me.C.InviteFrom()["id"]) == rid,
                Is.True, "invite_from names the team");
            Assert.That(GV.Str(me.C.InviteFrom()["name"]), Is.EqualTo("ROOKIE"), "... and the name the invite carries (the rival's profile: a new install's)");
            me.C.Answer(true);
            Assert.That(GV.Equal(me.C.SessionTeam, Team(2, true)) && !me.C.IsHost && Said(me) == "acc", Is.True,
                "accepting sets session_team on the guest too");
            Assert.That(rival.C.Tagged(me.Last(), rival.C.Outgoing, "acc", me.Id), Is.True, "... its \"acc\" proves it holds the invite's keys");
            // (end_session clears session_team: the relay lane's Cloud.RoomCrypto.cs, its STEP 3b)
            // The same invite from a stranger (signed) is never shown: declined at once.
            Reset(me);
            shown.Clear();
            me.Game.Profile["friends"] = new GDict();
            me.C.OnInbox(inv);
            Assert.That(shown.Count == 0 && !me.C.HasInvite() && Said(me) == "dec", Is.True, "a coop team invite from a non-friend is declined, never shown");
            me.Game.Profile["friends"] = new GDict { { rid, new GDict { { "name", "ACE" } } } };
            // Unsigned, or signed as a duel: ignored without an answer.
            Reset(me);
            GDict unsigned = inv.Duplicate();
            unsigned.Erase("sig");
            me.C.OnInbox(unsigned);
            GDict asDuel = inv.Duplicate();
            asDuel["sig"] = rival.C.Sign(Cloud.InviteText(rid, me.Id, GV.Str(inv["sec"])));
            me.C.OnInbox(asDuel);
            Assert.That(shown.Count == 0 && !me.C.HasInvite() && me.PublishCount() == 0, Is.True,
                "an unsigned team invite, or one signed as a duel, is ignored");
            // A duel's 80 key bytes sent as a team invite (properly signed): no team, ignored.
            Reset(me);
            var pub = new CryptoKey();
            pub.LoadFromString(me.C.PkPem, true);
            string shortSec = GStr.Base64(GCrypto.Encrypt(pub, GCrypto.GenerateRandomBytes(80)));
            me.C.OnInbox(new GDict
            {
                { "t", "tinv" }, { "from", rid }, { "name", "ACE" }, { "sec", shortSec }, { "pk", rival.C.PkPem },
                { "sig", rival.C.Sign(Cloud.TeamInviteText(rid, me.Id, shortSec)) },
            });
            // (Answered as a busy phone answers: whether a proven invite's keys open here or not, the sender
            // hears the same "dec": Cloud._dec_blind, security audit S-19.)
            Assert.That(!me.C.HasInvite() && shown.Count == 0 && me.PublishCount() == 1 && Said(me) == "dec", Is.True,
                "a team invite without its team byte is declined as a busy phone declines, never shown");
            // FRIENDS ONLY takes a friend's; NOBODY takes none; a blocked friend is ignored.
            Reset(me);
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            me.C.OnInbox(inv);
            Assert.That(shown.Count, Is.EqualTo(1), "with challenges from friends only, a friend's team invite is shown");
            Reset(me);
            shown.Clear();
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            me.C.OnInbox(inv);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "with challenges from nobody, a team invite is declined");
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            Reset(me);
            me.Game.Profile["blocked"] = new List<object> { new GDict { { "id", rid }, { "name", "ACE" } } };
            me.C.OnInbox(inv);
            Assert.That(shown.Count == 0 && me.PublishCount() == 0 && !me.C.HasInvite(), Is.True, "a blocked player's team invite is ignored");
            me.Game.Profile["blocked"] = new List<object>();
            // Busy (a challenge waiting here already): declined at once.
            Reset(me);
            me.C.Incoming = new GDict { { "id", Repeat("d4", 16) }, { "name", "OTHER" }, { "room", "00" }, { "mac", new byte[] { 1 } }, { "t", clock.TicksMs } };
            me.C.OnInbox(inv);
            Assert.That(shown.Count == 0 && Said(me) == "dec" && GV.Str(me.C.InviteFrom()["id"]) == Repeat("d4", 16), Is.True,
                "a team invite while busy is declined, the waiting one kept");
            // In a match nobody listens: declined at once.
            Reset(me);
            me.C.Invited -= show;
            me.C.OnInbox(inv);
            Assert.That(!me.C.HasInvite() && Said(me) == "dec", Is.True, "a team invite with nobody listening (in a match) is declined");
            me.C.Invited += show;
            // Quick: taken at once only while searching that size and having heard the seeker.
            rival.C.CancelInvite(false);
            Assert.That(rival.C.SessionTeam.IsEmpty(), Is.True, "calling a team invite off clears the inviter's session_team");
            rival.Forget();
            Assert.That(rival.C.TeamInvite(me.Id, 2, false, true), Is.True, "a quick team challenge goes out");
            GDict quick = rival.Last();
            foreach ((long size, bool heard, bool taken, string what) in new[]
                     {
                         (0L, true, false, "not searching"), (4L, true, false, "searching SQUAD"), (2L, false, false, "never heard it seek"),
                         (2L, true, true, "searching DUO, heard it"),
                     })
            {
                Reset(me);
                shown.Clear();
                if (size > 0)
                    Search(me, size);
                if (heard)
                    me.C.QuickSeen[rid] = clock.TicksMs;
                me.C.OnInbox(quick);
                Assert.That(shown.Count == 0 && Said(me) == (taken ? "acc" : "dec") && GV.Equal(me.C.SessionTeam, Team(2, false)) == taken, Is.True,
                    "a quick DUO team challenge " + what + ": " + (taken ? "taken at once" : "declined"));
                Search(me, -1);
            }
            // The 1 vs 1 quick challenge is not taken during a team search.
            Reset(me);
            Search(me, 2);
            me.C.QuickSeen[rid] = clock.TicksMs;
            rival.C.CancelInvite(false);
            rival.Forget();
            rival.C.Invite(me.Id, new GDict { { "quick", true } });
            me.C.OnInbox(rival.Last());
            Assert.That(Said(me), Is.EqualTo("dec"), "a 1 vs 1 quick challenge during a team search is declined");
            Search(me, -1);
            rival.C.CancelInvite(false);
            Assert.That(rival.C.SessionTeam.IsEmpty(), Is.True, "a duel challenge never carries a team");
        }

        // ---------------------------------------------------------------- team_net_unit.gd _play_again

        /// PLAY AGAIN TOGETHER / a team REMATCH (Cloud.play_again, set by the results screen's tap): a stranger's team
        /// invite (not quick) is declined as before, and reaches the results (which take it at once) only while this
        /// player wants another match with exactly that player, size and coop. Every other check stays: DUEL
        /// CHALLENGES FROM, blocked players, busy.
        [Test]
        public void PlayAgain_TeamNetUnit()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 2, lobby: false);
            var rival = new LobbyPhone(clock, 1, lobby: false);
            rival.C.Peers[me.Id] = new GDict { { "name", "ME" }, { "bundle", "default" }, { "pk", me.C.PkPem }, { "seen", 0L } };
            string rid = rival.Id;
            me.Game.Profile["friends"] = new GDict();
            me.Game.Profile["blocked"] = new List<object>();
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            Assert.That(rival.C.TeamInvite(me.Id, 2, false), Is.True, "a team REMATCH invite (not quick) goes out");
            GDict again = rival.Last();
            rival.C.CancelInvite(false);
            rival.Forget();
            rival.C.TeamInvite(me.Id, 2, true);
            GDict together = rival.Last();
            rival.C.CancelInvite(false);
            var shown = new List<string>();
            me.C.Invited += who => shown.Add(who);
            me.C.Invited += _ => me.C.Answer(true);           // (the results screen takes it at once)
            Reset(me);
            me.C.PlayAgain = new GDict();
            me.C.OnInbox(again);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "a stranger's team invite is declined while no play-again is wanted");
            foreach ((GDict wanted, string what) in new[]
                     {
                         (new GDict { { "id", rid }, { "size", 4L }, { "coop", false } }, "for SQUAD"),
                         (new GDict { { "id", rid }, { "size", 2L }, { "coop", true } }, "for co-op"),
                         (new GDict { { "id", Repeat("c3", 16) }, { "size", 2L }, { "coop", false } }, "with another player"),
                     })
            {
                Reset(me);
                shown.Clear();
                me.C.PlayAgain = wanted;
                me.C.OnInbox(again);
                Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "a play-again wanted " + what + " does not let this invite in");
            }
            Reset(me);
            shown.Clear();
            me.C.PlayAgain = new GDict { { "id", rid }, { "size", 2L }, { "coop", false } };
            me.C.OnInbox(again);
            Assert.That(shown.Count == 1 && Said(me) == "acc" && GV.Equal(me.C.SessionTeam, Team(2, false)) && !me.C.IsHost, Is.True,
                "while a REMATCH with that player (DUO, against them) is wanted, their team invite is taken");
            Reset(me);
            shown.Clear();
            me.C.PlayAgain = new GDict { { "id", rid }, { "size", 2L }, { "coop", true } };
            me.C.OnInbox(together);
            Assert.That(shown.Count == 1 && Said(me) == "acc" && GV.Equal(me.C.SessionTeam, Team(2, true)), Is.True,
                "while PLAY AGAIN TOGETHER with that player is wanted, their co-op invite is taken (friend or not)");
            // The checks before it still hold.
            Reset(me);
            shown.Clear();
            me.C.PlayAgain = new GDict { { "id", rid }, { "size", 2L }, { "coop", false } };
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            me.C.OnInbox(again);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "with challenges from nobody, a wanted play-again invite is declined");
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_FRIENDS;
            Reset(me);
            me.C.OnInbox(again);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "with challenges from friends only, a stranger's play-again invite is declined");
            me.Game.Settings["challenges_from"] = GameState.CHALLENGES_EVERYONE;
            Reset(me);
            me.Game.Profile["blocked"] = new List<object> { new GDict { { "id", rid }, { "name", "ACE" } } };
            me.C.OnInbox(again);
            Assert.That(shown.Count == 0 && me.PublishCount() == 0 && !me.C.HasInvite(), Is.True, "a blocked player's play-again invite is ignored");
            me.Game.Profile["blocked"] = new List<object>();
            Reset(me);
            me.C.Incoming = new GDict { { "id", Repeat("d4", 16) }, { "name", "OTHER" }, { "room", "00" }, { "mac", new byte[] { 1 } }, { "t", clock.TicksMs } };
            me.C.OnInbox(again);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "a play-again invite while busy is declined");
            GDict unsigned = again.Duplicate();
            unsigned.Erase("sig");
            Reset(me);
            me.C.OnInbox(unsigned);
            Assert.That(shown.Count == 0 && me.PublishCount() == 0 && !me.C.HasInvite(), Is.True, "an unsigned play-again invite is ignored");
            rival.Forget();
            rival.C.TeamInvite(me.Id, 2, false, true);
            GDict quick = rival.Last();
            rival.C.CancelInvite(false);
            Reset(me);
            me.C.OnInbox(quick);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "a quick team challenge is not a play-again: declined outside a search");
            me.C.PlayAgain = new GDict();
            Reset(me);
            me.C.OnInbox(again);
            Assert.That(shown.Count == 0 && Said(me) == "dec", Is.True, "once the results let go (play_again cleared) it is declined again");
        }

        // ---------------------------------------------------------------- not in the Godot tests

        /// play_again_wanted rule by rule: not quick, exactly that player, its size and coop; nothing without one wanted.
        [Test]
        public void APlayAgainIsWantedForExactlyThatPlayerSizeAndCoop()
        {
            var me = new LobbyPhone(NewClock(), 1, lobby: false);
            string x = Repeat("ab", 16);
            Assert.That(me.C.PlayAgainWanted(x, Team(2, false, false)), Is.False, "none wanted");
            me.C.PlayAgain = new GDict { { "id", x }, { "size", 2L }, { "coop", false } };
            Assert.That(me.C.PlayAgainWanted(x, Team(2, false, false)), Is.True);
            Assert.That(me.C.PlayAgainWanted(x, Team(2, false)), Is.True, "a team without its quick key is not quick");
            Assert.That(me.C.PlayAgainWanted(x, Team(2, false, true)), Is.False, "never a quick one");
            Assert.That(me.C.PlayAgainWanted(x, Team(4, false, false)), Is.False, "another size");
            Assert.That(me.C.PlayAgainWanted(x, Team(2, true, false)), Is.False, "another coop");
            Assert.That(me.C.PlayAgainWanted(Repeat("cd", 16), Team(2, false, false)), Is.False, "another player");
            Assert.That(me.C.PlayAgainWanted("", Team(2, false, false)), Is.False, "nobody");
            Assert.That(me.C.PlayAgainWanted(x, new GDict()), Is.False, "a team without its size");
            me.C.PlayAgain = new GDict { { "id", "" }, { "size", 2L }, { "coop", false } };
            Assert.That(me.C.PlayAgainWanted("", Team(2, false, false)), Is.False, "an empty id is nobody");
        }

        /// What a team invite says of this phone is GameState.ProfileToShare()'s (the data lane's carry-over rule 1): a
        /// profile that did not verify never leaves the phone (its name does, cleaned as a new install's profile holds it;
        /// its outfit is a new install's). A Cloud without a GameState (the relay lane's rigs) sends none.
        [Test]
        public void ATeamInviteCarriesOnlyWhatTheProfileMayShare()
        {
            FakeClock clock = NewClock();
            var me = new LobbyPhone(clock, 1, lobby: false);
            var other = new LobbyPhone(clock, 2, lobby: false);
            me.C.Peers[other.Id] = new GDict { { "name", "OTHER" }, { "bundle", "default" }, { "pk", other.C.PkPem }, { "seen", 0L } };
            me.Files.Files[GameState.PROFILE_PATH] = GStr.Utf8("{\"name\": \"OLD TIMER\", \"bundle\": \"default\", \"_sig\": \"0000\"}");
            me.Game.LoadAll();
            Assert.That(me.Game.ProfileVerified, Is.False, "(the edited file did not verify)");
            me.Game.Profile["name"] = " old timer ";      // (the profile holds these now; what may leave the phone is cleaned)
            me.Game.Profile["bundle"] = "edited";
            Assert.That(me.C.TeamInvite(other.Id, 2, true), Is.True);
            GDict inv = me.Last();
            Assert.That(GV.Str(inv["name"]) == "OLD TIMER" && GV.Str(inv["bundle"]) == "default", Is.True,
                "the name goes, the outfit is a new install's: " + GodotJson.Stringify(inv));
            var bare = new Cloud(new FakeNetFactory(), clock, new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            bare.UseKey(RelayGolden.Key(3));
            bare.Connected = true;
            bare.Peers[other.Id] = new GDict { { "name", "OTHER" }, { "bundle", "default" }, { "pk", other.C.PkPem }, { "seen", 0L } };
            Assert.That(bare.TeamInvite(other.Id, 2, true) || bare.Invite(other.Id), Is.False, "a Cloud without a GameState challenges nobody");
            Assert.That(bare.Outgoing.IsEmpty() && bare.Room == "", Is.True);
        }
    }
}
