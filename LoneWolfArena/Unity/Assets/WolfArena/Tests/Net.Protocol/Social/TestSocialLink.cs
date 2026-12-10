// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/TestSocialLink.cs (NUnit; dotnet and Unity).
// The social classes' links for the tests (NetRooms.ILink, NetGroup.ILink, NetMatch.ILink, NetChat.ILink): the
// friends, blocked players, lobby peers, settings and automated run a test sets (Godot's tests set Game.profile.friends
// / blocked, Game.cloud.peers, Game.settings and Game.autotest), and stand-ins of the Godot functions those classes
// read through those links, ported line by line from the Godot game at the pin 19eeff1 for the tests only:
//   autoload/game.gd    clean_name, clean_text, _fold_letter, NAME_MAX, FOLD               (data lane: GameState)
//   scripts/cloud.gd    is_room_code, key_text_ok, PK_LEN, PK_PATTERN, verify_signed       (relay lane: Cloud)
// The goldens check them together with NetRooms (signed.txt's rooms.check: names cleaned, keys and signatures
// checked) and NetGroup (net_group.txt's _name, members_from, roster_from, unit_from: names cleaned).
// room_rules.gd's (clean_name, default_name, parse: the room's name and full rules on a card) left in round 4: NetRooms
// calls the foundation lane's Core.Rules RoomRules, so rooms.check holds the real one to Godot's answers.
// CATCH-UP data / relay: GameState and Cloud have theirs now; a stand-in here goes with its ILink member, when the
// class that reads it is handed the game's GameState and Cloud (NetRooms with Cloud.Rooms.cs, STEP 3).
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using WolfArena.Core;
using WolfArena.Core.Crypto;

namespace WolfArena.Net.Protocol.Tests.Social
{
    internal sealed class TestSocialLink : NetRooms.ILink, NetGroup.ILink, NetMatch.ILink, NetChat.ILink
    {
        /// Game.profile.friends' ids.
        public readonly HashSet<string> Friends = new HashSet<string>(StringComparer.Ordinal);
        /// Game.profile.blocked's ids.
        public readonly HashSet<string> Blocked = new HashSet<string>(StringComparer.Ordinal);
        /// Game.cloud.peers' ids; null: no Cloud (Game.cloud == null).
        public HashSet<string> Peers;
        /// Game.settings: empty, so each setting reads as its default until a test sets it.
        public GDict Settings { get; } = new GDict();
        /// Game.autotest: "" (a player's game: NetChat reads and writes user://chat.json) unless a test names its run.
        public string Autotest { get; set; } = "";

        public bool IsFriend(string id) => Friends.Contains(id);
        public bool IsBlocked(string id) => Blocked.Contains(id);
        public bool IsPeer(string id) => Peers != null && Peers.Contains(id);

        // --- game.gd -----------------------------------------------------------------------------------------------

        const int NAME_MAX = 14;

        /// game.gd clean_name: player names: upper-case A-Z, 0-9, space, _ - . and at most 14 characters.
        public string CleanName(string t) => CleanText(t, NAME_MAX);

        /// game.gd clean_text: upper-case A-Z, 0-9, space, _ - . and at most max_len characters (code points).
        /// Accented Latin letters become their plain letter (JOSÉ -> JOSE, MÜLLER -> MULLER, ß -> SS); anything
        /// else (other scripts, symbols) is dropped.
        public string CleanText(string t, int maxLen)
        {
            var sb = new StringBuilder();
            string up = GStr.ToUpper(GStr.StripEdges(t));
            int i = 0;
            while (i < up.Length)
            {
                // `for ch in ...`: one code point at a time (Godot's strings are UTF-32)
                int units = i + 1 < up.Length && char.IsHighSurrogate(up[i]) && char.IsLowSurrogate(up[i + 1]) ? 2 : 1;
                string ch = up.Substring(i, units);
                int cp = units == 2 ? char.ConvertToUtf32(up[i], up[i + 1]) : up[i];
                i += units;
                if ((cp >= 'A' && cp <= 'Z') || (cp >= '0' && cp <= '9') || cp == ' ' || cp == '_' || cp == '-' || cp == '.')
                    sb.Append(ch);
                else if (cp >= 0xC0)              // ch >= "À"
                    sb.Append(FoldLetter(ch));
            }
            return GStr.Substr(GStr.StripEdges(sb.ToString()), 0, maxLen);
        }

        // game.gd FOLD, in its order (the first entry that has the letter gives it).
        static readonly string[,] FOLD =
        {
            { "A", "ÀÁÂÃÄÅĀĂĄ" }, { "C", "ÇĆĈĊČ" }, { "D", "ÐĎĐ" }, { "E", "ÈÉÊËĒĔĖĘĚ" }, { "G", "ĜĞĠĢ" }, { "H", "ĤĦ" },
            { "I", "ÌÍÎÏĨĪĬĮİ" }, { "J", "Ĵ" }, { "K", "Ķ" }, { "L", "ĹĻĽĿŁ" }, { "N", "ÑŃŅŇ" }, { "O", "ÒÓÔÕÖØŌŎŐ" }, { "R", "ŔŖŘ" },
            { "S", "ŚŜŞŠ" }, { "T", "ŢŤŦ" }, { "U", "ÙÚÛÜŨŪŬŮŰŲ" }, { "W", "Ŵ" }, { "Y", "ÝŶŸ" }, { "Z", "ŹŻŽ" }, { "AE", "Æ" }, { "OE", "Œ" },
            { "SS", "ß" }, { "TH", "Þ" },
        };

        /// game.gd _fold_letter: a plain letter for an accented capital (Latin-1 and Latin Extended-A), "" for
        /// anything else.
        static string FoldLetter(string ch)
        {
            for (int k = 0; k < FOLD.GetLength(0); k++)
            {
                if (FOLD[k, 1].IndexOf(ch, StringComparison.Ordinal) >= 0)
                    return FOLD[k, 0];
            }
            return "";
        }

        // --- cloud.gd ----------------------------------------------------------------------------------------------

        /// cloud.gd is_room_code: a room code (CUSTOM ROOM, a public room's card): exactly 6 of 0-9.
        public bool IsRoomCode(string code)
        {
            if (GStr.Length(code) != 6)
                return false;
            for (int i = 0; i < 6; i++)
            {
                int c = GStr.UnicodeAt(code, i);
                if (c < 48 || c > 57)
                    return false;
            }
            return true;
        }

        // cloud.gd PK_LEN and PK_PATTERN: a public key's text exactly as this game writes its own (RSA-2048, the
        // exponent 65537, base64 in lines of 64); key_texts_strict is true on every phone that made its own key.
        const int PK_LEN = 451;
        static readonly Regex PkRx = new Regex(
            "^-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA[g-z0-9+/][A-Za-z0-9+/]{19}\n"
            + "(?:[A-Za-z0-9+/]{64}\n){5}[A-Za-z0-9+/][Qw]IDAQAB\n-----END PUBLIC KEY-----\n\\z", RegexOptions.CultureInvariant);

        /// cloud.gd key_text_ok (key_texts_strict): a public key text this phone takes as somebody's identity.
        internal static bool KeyTextOk(string pk) => GStr.Length(pk) == PK_LEN && PkRx.IsMatch(pk);

        /// cloud.gd verify_signed: checks a signature made with the private key that belongs to `pk` (a PEM
        /// public key).
        public bool VerifySigned(string pk, string text, string sig)
        {
            if (GStr.Length(sig) > 700 || !KeyTextOk(pk))
                return false;
            var pub = new CryptoKey();
            if (pub.LoadFromString(pk, true) != CryptoKey.OK)
                return false;
            byte[] raw = GStr.FromBase64(sig);
            if (raw.Length != 256)
                return false;
            return GCrypto.Verify(HashType.Sha256, GStr.Sha256Buffer(text), raw, pub);
        }
    }
}
