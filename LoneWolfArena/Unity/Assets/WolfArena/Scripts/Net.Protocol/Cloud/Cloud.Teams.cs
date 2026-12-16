// Social lane, STEP 2d: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Teams.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/social.txt): "DUO / SQUAD" (cloud.gd 2019-2151): team_invite, team_byte,
// team_from_byte, team_invite_text, team_invite_proven, _on_team_invite and play_again_wanted.
// NOT PORTED: team_seek_start, team_seek_stop and _seek_topic, the team QUICK MATCH search on ROOT/mm/t<size>: the
// phone-to-phone pairing the match server's matchmaker replaces (the owner, 5 Dec 22:40 IST: Cloud.QuickMatch.cs's
// top). Nothing here starts a search, so seeking stays false and seek_team 0, and a quick team challenge is declined
// as _on_team_invite declines one outside a search; the rule itself is ported as it is (Seeking, SeekTeam and
// QuickSeen are Cloud.cs's, and STEP 3's seam to the match server may set them).
// The fields they keep (session_team, play_again, _outgoing, _incoming ...) are Cloud.cs's. Held to the Godot tests by
// Tests/Net.Protocol/Social/CloudTeamsTests.cs.
// The C# differences:
// - What a team invite says of this phone (its name and outfit) comes from GameState.ProfileToShare(), never Profile:
//   the data lane's carry-over rule 1 (Cloud.Lobby.cs's top). A Cloud made without a GameState (the relay lane's own
//   tests make one) invites nobody, and reads no invite (Cloud.Lobby.cs's OnInbox).
// - NetMatch.allowed(from, my_id) is NetMatch.Allowed(game, from, MyId): the same rule (net_match.gd) over this Cloud's
//   own GameState.
// - CharacterModel.bundle_info(id).id is SaveTables.BundleInfoId (CATCH-UP hero: CharacterModel's port), Game.* the
//   GameState, Time.get_ticks_msec() the IClock's TicksMs; invited.get_connections().is_empty() is Invited == null.
// - The team byte is appended to the 80 random bytes in a new array of 81 (Godot appends to its PackedByteArray).
using System;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- DUO / SQUAD (cloud.gd 2019-2151)

        /// A team invite ("tinv", a kind builds before 1.4.0 ignore, so they never take it for a duel): a
        /// friend into this player's team against bots (coop), or a team QUICK MATCH challenge (quick: each
        /// player with bot teammates against the other). Like invite(): the other phone's public key wraps
        /// a fresh room name and the room's keys, and one more byte with the team (team_byte), so the relay
        /// sees only that one player sent another a team invite; the whole is signed (team_invite_text).
        /// The session it starts is a 1 vs 1 session (this phone hosts) whose session_team says the team.
        /// False when it did not go out. [C#: never without a GameState (the top).]
        public bool TeamInvite(string peerId, long size, bool coop, bool quick = false)
        {
            GDict info = ChallengeTarget(peerId, quick);
            if (game == null || TeamByte(size, coop, quick) < 0 || InSession || SessionMulti || !Outgoing.IsEmpty() || info.IsEmpty() || !Connected)
                return false;
            var pub = new CryptoKey();
            if (pub.LoadFromString(GV.Str(info.Get("pk", "")), true) != CryptoKey.OK)
                return false;
            var sec = new byte[81];
            Buffer.BlockCopy(GCrypto.GenerateRandomBytes(80), 0, sec, 0, 80);
            sec[80] = (byte)TeamByte(size, coop, quick);
            byte[] wrapped = GCrypto.Encrypt(pub, sec);
            if (wrapped.Length == 0)
                return false;
            Outgoing = new GDict
            {
                { "id", peerId }, { "name", info.Get("name", "") }, { "bundle", info.Get("bundle", "") }, { "room", GStr.HexEncode(Slice(sec, 0, 16)) },
                { "aes", Slice(sec, 16, 48) }, { "mac", Slice(sec, 48, 80) }, { "t", clock.TicksMs }, { "quick", quick },
            };
            IsHost = true;
            SessionRules = new GDict();
            SessionTeam = new GDict { { "size", size }, { "coop", coop } };
            EnterRoom(Outgoing);
            string secText = GStr.Base64(wrapped);
            GDict shared = game.ProfileToShare();
            PublishJson(ROOT + "/u/" + peerId, new GDict
            {
                { "t", "tinv" }, { "from", MyId }, { "name", GV.Str(shared.Get("name", "")) }, { "bundle", GV.Str(shared.Get("bundle", "")) },
                { "sec", secText }, { "pk", PkPem }, { "sig", Sign(TeamInviteText(MyId, peerId, secText)) },
            });
            return true;
        }

        /// The byte after a team invite's 80 key bytes: the size (2 or 4) | coop << 3 | quick << 4; -1 for a
        /// team that cannot be (another size, or a quick challenge into one's own team).
        public static long TeamByte(long size, bool coop, bool quick)
        {
            if ((size != 2 && size != 4) || (coop && quick))
                return -1;
            return size | (coop ? 8L : 0L) | (quick ? 16L : 0L);
        }

        /// The team a team invite's last byte names ({"size", "coop", "quick"}), {} when it names none.
        public static GDict TeamFromByte(long b)
        {
            var t = new GDict { { "size", b & 7 }, { "coop", (b & 8) != 0 }, { "quick", (b & 16) != 0 } };
            return b >= 0 && b < 32 && TeamByte(b & 7, (b & 8) != 0, (b & 16) != 0) == b ? t : new GDict();
        }

        /// What a team invite signs: who sends it, to whom, and the wrapped room keys with the team:
        /// "tinv|%s|%s|%s".
        public static string TeamInviteText(string from, string to, string sec) => "tinv|" + from + "|" + to + "|" + sec;

        /// A team invite signed by its sender's key, whose hash is the id it claims (always required).
        public bool TeamInviteProven(GDict d, string from)
        {
            if (!(d.Get("pk") is string pk) || !(d.Get("sig") is string sig) || !(d.Get("sec") is string sec))
                return false;
            return GStr.Length(pk) <= 1200 && from == GStr.Left(GStr.Sha256Text(pk), 32)
                && VerifySigned(pk, TeamInviteText(from, MyId, sec), sig);
        }

        /// (_on_team_invite) A "tinv" in this phone's inbox. Unsigned, from a blocked player or naming no team:
        /// ignored. Busy (busy_for_challenge: in a match, a challenge going out or waiting here, a room handshake
        /// under way): declined at once, as a duel. A quick one is taken at once, never shown, only while this
        /// phone searches that size (seek_team) and heard that seeker, as NetMatch.allowed lets it; any other
        /// quick one is declined. Any other one is shown (invited, invite_from().team) only when it comes from a
        /// friend, or is the play-again this phone's results asked for (play_again_wanted: that player, size and
        /// coop), from a player this phone takes challenges from (NetMatch.allowed), and only while someone
        /// listens (the lobby, or the results asking for it; in a match nobody does); otherwise declined at once.
        /// [C#: called by OnInbox (Cloud.Lobby.cs), which reads nothing without a GameState.]
        internal void OnTeamInvite(string from, GDict d)
        {
            if (!(d.Get("sec") is string sec) || game.IsBlocked(from) || !TeamInviteProven(d, from))
                return;
            byte[] secret = GCrypto.Decrypt(Key, GStr.FromBase64(sec));
            GDict team = secret.Length == 81 ? TeamFromByte(secret[80]) : new GDict();
            if (team.IsEmpty())
            {
                DecBlind(from);
                return;
            }
            long size = GV.Int(team["size"]);
            var inv = new GDict
            {
                { "id", from }, { "room", GStr.HexEncode(Slice(secret, 0, 16)) }, { "aes", Slice(secret, 16, 48) }, { "mac", Slice(secret, 48, 80) },
                { "team", new GDict { { "size", size }, { "coop", GV.Truthy(team["coop"]) } } },
            };
            if (BusyForChallenge())
            {
                PublishJson(ROOT + "/u/" + from, new GDict { { "t", "dec" }, { "from", MyId }, { "mac", Tag(inv, "dec", MyId) } });
                return;
            }
            string who = d.Get("name") is string name ? game.CleanName(name) : "";
            inv["name"] = who != "" ? who : "PLAYER";
            inv["bundle"] = SaveTables.BundleInfoId(d.Get("bundle") is string bundle ? bundle : "default");
            inv["t"] = clock.TicksMs;
            Incoming = inv;
            if (GV.Truthy(team["quick"]))
            {
                // (as cloud.gd 2108 has it: unlike the 1 vs 1 quick challenge, 1937, it does not wait for a GROUP
                // INVITE waiting here to be answered; ported as it is, BRIEF rule 7: the lane's STEP 2d report)
                Answer(Seeking && SeekTeam == size && QuickSeen.Has(from) && Room == "" && NetMatch.Allowed(game, from, MyId));
                return;
            }
            if (!(game.IsFriend(from) || PlayAgainWanted(from, team)) || !NetMatch.Allowed(game, from, MyId) || Invited == null)
            {
                Answer(false);
                return;
            }
            Invited?.Invoke(GV.Str(Incoming["name"]));
        }

        /// Whether a team invite from `from` naming `team` ({"size", "coop", "quick"}) is the play-again
        /// this phone's results asked for: not quick, from exactly the player in play_again, with its size
        /// and coop.
        public bool PlayAgainWanted(string from, GDict team) =>
            !PlayAgain.IsEmpty() && from != "" && GV.Str(PlayAgain.Get("id", "")) == from
            && GV.Int(PlayAgain.Get("size", 0L)) == GV.Int(team.Get("size", -1L))
            && GV.Truthy(PlayAgain.Get("coop", false)) == GV.Truthy(team.Get("coop", false))
            && !GV.Truthy(team.Get("quick", false));
    }
}
