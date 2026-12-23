// The lan lane, STEP 1: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanPairing.cs, ported from scripts/lan.gd on main
// a404eb58 (Tools/ported_from/lan.txt, gap_lan_page.txt), its pairing (pairing_key, pair_text, room_keys, pair_message,
// check_pair) and the frame a message goes on the connection in (_frame_to). Byte for byte as that main's
// (Goldens/Lan/lan.json: Godot's keys for each code, Godot's pairing messages and its host's answers to them;
// LanGoldenTests), though a Unity phone and a Godot phone never pair (Lan.PROTOCOL). The crypto is Core.Crypto's
// (Godot's Crypto: HMAC-SHA256, RSA PKCS#1 v1.5, constant_time_compare), the signatures Cloud's own (_sign,
// verify_signed).
// THE C# DIFFERENCES: Godot's Arrays here are List<object> ([message, [aes, mac]], [aes, mac]) and its Dictionaries GDict,
// as Cloud's port keeps them. A pairing message whose "t" is a number, a bool, an array or a dictionary: Godot's != with
// "pair" is a script error (the host's _poll_server stops there and never answers it); here it is refused as "bad".
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Lan
    {
        // ---------------------------------------------------------------- pairing

        /// The key the pairing code stretches to (the host's nonce and id make it new for each HOST).
        public static byte[] PairingKey(string pin, string nonce, string hostId)
        {
            byte[] k = GStr.Sha256Buffer("lonewolfarena-lan|" + pin + "|" + nonce + "|" + hostId);
            byte[] salt = GStr.Utf8(nonce);
            for (long i = 0; i < STRETCH; i++)
                k = GCrypto.HmacDigest(HashType.Sha256, k, salt);
            return k;
        }

        /// What a pairing message signs and tags: who asks whom (with the name and outfit it shows), the wrapped secret, the
        /// host's nonce and the guest's caps (none: an empty last field).
        public static string PairText(string guestId, string hostId, string box, string nonce, string who, string bundle,
            IReadOnlyList<string> caps = null) =>
            "lanpair|" + guestId + "|" + hostId + "|" + box + "|" + nonce + "|" + who + "|" + bundle + "|"
            + string.Join(",", caps ?? Array.Empty<string>());

        /// The room's AES-256 and HMAC keys from the guest's secret and the pairing key: [aes, mac].
        public static List<object> RoomKeys(byte[] secret, byte[] pkey) => new List<object>
        {
            GCrypto.HmacDigest(HashType.Sha256, pkey, Joined(secret, "aes")),
            GCrypto.HmacDigest(HashType.Sha256, pkey, Joined(secret, "mac")),
        };

        /// secret.duplicate() with the label's UTF-8 appended.
        static byte[] Joined(byte[] secret, string label)
        {
            secret ??= Array.Empty<byte>();
            byte[] tail = GStr.Utf8(label);
            var all = new byte[secret.Length + tail.Length];
            Buffer.BlockCopy(secret, 0, all, 0, secret.Length);
            Buffer.BlockCopy(tail, 0, all, secret.Length, tail.Length);
            return all;
        }

        /// The guest's "pair" message for a listed host and the code typed: [message, [aes, mac]] ([] when the host's key
        /// does not load).
        public List<object> PairMessage(GDict h, string pin)
        {
            var pub = new CryptoKey();
            if (pub.LoadFromString(GV.Str(h["pk"]), true) != CryptoKey.OK)
                return new List<object>();
            byte[] secret = GCrypto.GenerateRandomBytes(32);
            byte[] wrapped = GCrypto.Encrypt(pub, secret);
            if (wrapped.Length == 0)
                return new List<object>();
            string box = GStr.Base64(wrapped);
            string hostId = GV.Str(h["id"]), nonce = GV.Str(h["nonce"]);
            string name = GV.Str(game.Profile["name"]), bundle = GV.Str(game.Profile["bundle"]);
            byte[] pkey = PairingKey(pin, nonce, hostId);
            string text = PairText(Cloud.MyId, hostId, box, nonce, name, bundle, Caps);
            var msg = new GDict
            {
                ["lw"] = Proto, ["t"] = "pair", ["id"] = Cloud.MyId, ["name"] = name, ["bundle"] = bundle,
                ["pk"] = Cloud.PkPem, ["box"] = box, ["nonce"] = nonce, ["caps"] = Texts(Caps),
                ["tag"] = GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, pkey, GStr.Utf8(text))),
                ["sig"] = Cloud.Sign(text),
            };
            return new List<object> { msg, RoomKeys(secret, pkey) };
        }

        /// The host's check of a "pair" message now (the Lan's clock): CheckPair(d, now).
        public GDict CheckPair(GDict d) => CheckPair(d, clock.TicksMs);

        /// The host's check of a "pair" message at `now` (ticks ms): {"ok": true, "who": {id, name, bundle}, "keys": [aes,
        /// mac], "caps": the features both list} or {"ok": false, "why": "code" | "busy" | "bad" | "later" | "locked" |
        /// "version"}. The 21 Dec LAN fixes, as main's check_pair: one try is checked a second ("later" is a try that came
        /// within WRONG_GAP_MS of the last one checked: nothing of it is checked, PollServer asks again once the gap is
        /// over); a wrong code counts towards MAX_TRIES and the last one makes a new code, after which no try is checked
        /// for LOCK_MS ("locked": Unity only, where main answers "busy"; Tools/ported_from/unity_only.txt); while a guest
        /// asks this player (Asking) every other is "busy". A pairing message of another protocol is "version", whatever
        /// else it carries (another version of the game may write it in another shape; Unity only, where main answers
        /// "bad", which its guest reads as "busy": Tools/ported_from/gap_lan_page.txt).
        public GDict CheckPair(GDict d, long now)
        {
            long lw = ProtocolOf(d);
            if (lw > 0 && lw != Proto && Kind(d) == "pair")
                return Refused("version");
            foreach (string k in PairTexts)
            {
                if (!(d.Get(k) is string s) || GStr.Length(s) > 1200)
                    return Refused("bad");
            }
            string id = (string)d["id"];
            // (KeyTextOk: one key, one id, so a player this phone blocked does not ask under another)
            if (lw != Proto || Kind(d) != "pair" || id == Cloud.MyId || !Cloud.KeyTextOk((string)d["pk"])
                || id != GStr.Left(GStr.Sha256Text((string)d["pk"]), 32) || !CapsOk(d.Get("caps")))
                return Refused("bad");
            if (Role != "host" || Cloud.Room != "" || Cloud.InSession || Asking != null)
                return Refused("busy");
            if (game.IsBlocked(id))
                return Refused("busy");
            if ((string)d["nonce"] != Nonce)
                return Refused("code");         // made for an older code
            if (now < LockUntil)
                return Refused("locked");       // (MAX_TRIES wrong codes: no try counts for now; main says "busy")
            if (now < NextCheckMs)
                return Refused("later");
            NextCheckMs = now + WRONG_GAP_MS;
            List<string> caps = CapsOf(d.Get("caps"));
            byte[] pkey = PairingKey(Code, Nonce, Cloud.MyId);
            string text = PairText(id, Cloud.MyId, (string)d["box"], Nonce, (string)d["name"], (string)d["bundle"], caps);
            byte[] tag = GCrypto.HmacDigest(HashType.Sha256, pkey, GStr.Utf8(text));
            string theirs = (string)d["tag"];
            // (HexOk first: hex_decode logs a line for a character that is no hex digit, a stranger's to choose)
            if (!HexOk(theirs, 64) || !GCrypto.ConstantTimeCompare(tag, GStr.HexDecode(theirs)))
            {
                Tries += 1;
                if (Tries >= MAX_TRIES)
                {
                    LockUntil = now + LOCK_MS;
                    ShowNewCode();
                }
                return Refused("code");
            }
            if (!Cloud.VerifySigned((string)d["pk"], text, (string)d["sig"]))
                return Refused("bad");
            byte[] secret = GCrypto.Decrypt(Cloud.Key, GStr.FromBase64((string)d["box"]));
            if (secret.Length != 32)
                return Refused("bad");
            string who = game.CleanName(GStr.Left((string)d["name"], 64));
            return new GDict
            {
                ["ok"] = true, ["keys"] = RoomKeys(secret, pkey), ["caps"] = Texts(SharedCaps(caps, Caps)),
                ["who"] = new GDict
                {
                    ["id"] = id, ["name"] = who != "" ? who : "PLAYER",
                    ["bundle"] = SaveTables.BundleInfoId(GStr.Left((string)d["bundle"], 32)),
                },
            };
        }

        static readonly string[] PairTexts = { "id", "name", "bundle", "pk", "box", "nonce", "tag", "sig" };

        /// (_poll_server's read of a pairing frame) The host's answer to a pairing message's bytes: CheckPair's, read
        /// quietly (ReadJson), "bad" when they are no JSON object of this game. The 21 Dec LAN fixes, as main's lan.gd.
        internal GDict CheckPairFrame(byte[] frame) => CheckPairFrame(frame, clock.TicksMs);

        internal GDict CheckPairFrame(byte[] frame, long now)
        {
            GDict d = ReadJson(frame);
            return !d.IsEmpty() ? CheckPair(d, now) : Refused("bad");
        }

        static GDict Refused(string why) => new GDict { ["ok"] = false, ["why"] = why };

        /// The host's "no" with why, as the guest reads it (OnFrame). To another version of the game it also says which one
        /// this phone has ("lw" and "v", as the beacon's), so that its player is told which phone needs the update.
        GDict No(string why)
        {
            var d = new GDict { ["t"] = "no", ["why"] = why };
            if (why == "version")
            {
                d["lw"] = Proto;
                d["v"] = AppVersion();
            }
            return d;
        }

        // ---------------------------------------------------------------- frames

        /// (_frame_to) A pairing answer ("wait", "no") on a connection that is not this phone's match, as one frame (its
        /// JSON's UTF-8 after a 2-byte length): a few bytes that a fresh connection always takes at once
        /// (put_partial_data: never waits; the 21 Dec LAN fixes, as main's lan.gd).
        internal void FrameTo(ITcpPeer tcp, GDict d) => tcp.PutPartialData(Frame(GStr.Utf8(GodotJson.Stringify(d))), 0, out int _);

        /// A frame: the 2-byte length (big-endian; Godot keeps only its low 16 bits), then the bytes.
        internal static byte[] Frame(byte[] b)
        {
            var f = new byte[2 + b.Length];
            f[0] = (byte)(b.Length >> 8 & 0xFF);
            f[1] = (byte)(b.Length & 0xFF);
            Buffer.BlockCopy(b, 0, f, 2, b.Length);
            return f;
        }
    }
}
