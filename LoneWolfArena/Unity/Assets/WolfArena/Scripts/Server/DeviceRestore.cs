// Server lane, STEP 3a: Assets/WolfArena/Scripts/Server/DeviceRestore.cs, assembly WolfArena.Server (engine-free),
// ported from scripts/device_restore.gd at the Godot pin 19eeff1 (Tools/ported_from/server.txt): every const, the keys
// (pbkdf2_sha256, derive; made on a worker thread: _derive_job, and the lines of _need, tick and reset that start,
// take and drop that work: BeginDerive, TakeDerived, DropDerive) and the copy (fields_of, sum_of, seal, open_blob,
// clean_fields, _count, _is_num, _b64_rx), through the relay lane's Core.Crypto (GCrypto.HmacDigest, AesContext,
// ConstantTimeCompare, GenerateRandomBytes). Held to Godot's keys, bytes and answers by Goldens/Server/restore.json
// (make_restore.gd) and read back by Godot (the reverse golden: Goldens/Server/read_from_unity.gd's open_blob).
// The rest of the script (STEP 3b) is DeviceRestore.Run.cs: the phone's id (phone_id, plausible_id, looks_emulated,
// per_app_ids, enabled), apply and judge, the state machine and its calls (gated as ServerApi's: ServerConfig.MaySend),
// user://restore_state.json and restore_forget.owed with the carry-over rules, and Core's IRestoreLink.
//
// device_restore.gd's own header, kept (it says WHY):
// RESTORE AFTER A REINSTALL ON THE SAME PHONE (the contract's part D; the server's side is server/src/restore.js). A
// reinstall wipes user://: the key behind the player ID (Cloud._key_path) and the profile (autoload/game.gd). This keeps
// an encrypted copy of the player's PROGRESS on the game's server, filed under a look-up id; both the look-up id and
// the copy's keys come from the phone's own id, so the same phone can find and open its copy again after a reinstall,
// and nothing else can read it. The copy never holds the key: a reinstall makes a new key (a new player ID) and the new
// profile takes the copy's name, look, level and counts (WELCOME BACK). The coins stay on the server with the old
// player ID; its recovery code moves them to the new one (RESTORE COINS), as before. So a copy that reaches the wrong
// phone gives away no account, no coins and no DIAMONDS. One instance per Cloud (Cloud.restore); only the online
// service's does anything.
// THE KEYS. OS.get_unique_id() is Android's ANDROID_ID (here IPlatform.UniqueId: the RAW Settings.Secure.ANDROID_ID,
// never Unity's SystemInfo.deviceUniqueIdentifier, a hash of it: other keys, and the Godot game's copy would never be
// found). Since Android 8 the phone makes it for each app signing key and each user (an HMAC of the signer under a
// random key the phone keeps per user): 16 hex digits that stay the same over an uninstall and a reinstall of this
// game and change with a factory reset. From it (derive):
//   secret = SHA-256(LABEL + id), stretched by PBKDF2-HMAC-SHA256 (ROUNDS rounds, SALT) into `root`;
//   dev = HMAC-SHA256(root, "dev") in hex: the look-up id the server files the copy under;
//   enc = HMAC-SHA256(root, "enc"): the AES-256 key; mac = HMAC-SHA256(root, "mac"): the MAC key.
// None of the three tells the others, the root or the id.
// THE COPY (seal / open_blob), base64, BLOB_MAX characters at most: VERSION, a random IV, AES-256-CBC of the JSON of
// FIELDS and nothing else (the player ID that saved it; the name; the outfit, profile picture and name card; XP, which
// makes the level, and the match, win and kill counts; when it was made; a random id of the install that made it),
// then HMAC-SHA256 over all of that. Encrypt-then-MAC: the MAC is checked, in constant time, before anything is
// decrypted. A copy of version 1 (an earlier test build's, which held the key) is never opened: this phone's next save
// replaces it.
// WHEN. find: only on a run that has no key yet (the first after an install, or after DELETE MY DATA), while the new
// key is made (Cloud._begin_identity); the key is used once that look-up is over, and a copy that opens gives the new
// profile its progress (Cloud._settle_identity, apply: the name and the look too while the profile is not made yet) and
// the player hears WELCOME BACK once. save: once the server's hello answered, then when the copied fields change
// (SAVE_GAP_MS apart at least) or REFRESH_MS after the last one; only with the lobby on screen, never in a match.
// forget: DELETE MY DATA (stop, then forget). Any failure (no internet, no copy, a copy that does not open, a full
// phone) leaves the game as it is without this: a new profile, nothing shown. Log markers (no id, no key): "restore on"
// / "restore off", "restore found", "restore shared".
// ONE COPY PER PHONE. The server keeps one copy per look-up id: a save replaces whatever is filed there. So before the
// first save of every run the copy filed there is read back (`check`, judge): none, one that does not open or is too
// old, this account's own, the one this profile took (not saved again since), or a copy of an account DELETE MY DATA
// deleted here (`gone`): saved over. A newer game's: kept KEEP_NEWER_MS after it was first seen, then saved over.
// Another account's copy that the first look-up could not see (no answer, or an error: most likely this phone's
// account before the reinstall): its progress joins this profile now (the counts; WELCOME BACK), then this account
// saves over it. Any other account's copy means another phone on the same id: the mark below.
// WHO COULD GET WHAT (thought through as an attacker):
// - Nothing in a copy signs in anywhere: no key, no recovery code. Whoever opens one gets a name, a look and counts
//   (what the relay's public player card shows anyway, career on), never a player ID to sign in with, coins, DIAMONDS,
//   friends or chats.
// - Another app on the same phone gets its own id (another signer), hence other keys: it can neither find nor open
//   this game's copy. Before Android 8 all apps got one id, so it is off there (per_app_ids). An app signed with the
//   game's own release key is the owner's.
// - Another phone has another id. Guessing is hopeless: dev is 256 bits, and find answers a dev only when the server
//   holds it, 20 times a day per IP address (server RESTORE_FINDS_PER_IP). Even the right dev's copy is useless
//   without enc and mac, which come from the id, never from dev.
// - The server learns an opaque dev, an opaque copy, when it was saved and which account saved it (the account it
//   knows anyway); never the phone's id. Someone with the whole database would have to try 2^64 ids, each through
//   ROUNDS rounds of PBKDF2, before opening a single copy.
// - A rooted phone can make its id read anything, but reading someone's copy needs THEIR id: secret on their phone,
//   readable there only by this game or by root on that phone (which reads the profile itself). A rooted phone gains
//   nothing it did not have.
// - Someone who gets the phone: a factory reset (what a phone sold or given away normally gets) makes new ids, so
//   nothing comes back. Without a reset, a reinstall brings the progress back (never the account) as it would for its
//   owner: DELETE MY DATA before giving the phone away prevents that (the Privacy Notice says so), and a copy older
//   than MAX_AGE_MS is never taken.
// - Two phones with one id: emulators and phones copied from one image (cloud phones, an emulator's instances) can
//   share the per-user key the ids come from. Off on an emulator (looks_emulated) and on an id that is known to be
//   shared or does not look random (plausible_id). A pair not detected: the first install on the second phone takes
//   the first phone's progress (a name, a look and counts; never its account, which keeps its key on the first phone).
//   Then the look before each run's first save catches the pair (another account's copy where this phone saw none or
//   had saved, or the copy it took saved again since), and the phone files a mark there instead (shared), which every
//   later look-up on that id obeys (no restore, no save). The other phone saves without looking for the rest of a run
//   in which it has looked, which can replace the mark: so a phone with the mark looks once a run (`mark`) and files
//   it again over anything else it finds.
// - A deleted account's progress does not come back: DELETE MY DATA first stops the restore (stop: no look-up or save
//   of the account being deleted goes out any more, those waiting in the server's queue are dropped), then signs
//   FORGET_COPIES forgets for times FORGET_AHEAD_MS (and a second each) after any call signed here so far (the server
//   takes a signed call only when its time is newer than the last one it took: a save signed before the forget that
//   reaches it after the forget is refused), and keeps them (OWED_PATH, which erase_files leaves) with the deleted
//   account's id until the server answers: only "deleted", "no such account" or "closed" count (no answer, a server
//   error or its rate limit: asked again, the next copy when the time of one was taken). No look-up is made while one
//   is owed, and a copy of an account deleted here (`gone`) is never taken: the next account saves over it, and once
//   it has, the kept forgets go. (Deleted with no internet and then uninstalled before the game was online again, the
//   kept forgets go with the app and the copy stays on the server: a reinstall on this phone within MAX_AGE_MS of the
//   copy's last save brings that progress back, under a new player ID. DELETE MY DATA's notice says the server is
//   asked again the next time the game is online.)
// - Nothing secret is logged or shown: not the id, not dev, not the keys, not the copy.
//
// The C# differences (STEP 3a): derive's Dictionary {"dev", "enc", "mac"} is a RestoreKeys (null until derived, where
// Godot's _keys is {}); open_blob's answer is the same GDict {"err", "fields"}; _derive is the worker's Task (null while
// none runs, Godot's -1), and a worker that ends without its keys (an exception: Godot's cannot) is dropped, so the next
// _need begins again. Values Godot stops on with a script error, none of which the game makes (fields_of's String() of
// a profile's name, bundle, avatar or banner that is not a text: game.gd's sanitizer keeps texts there; open_blob with
// keys whose enc is not an AES key, which derive never makes: plain[-1] of nothing), are "" and "bad" here.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// <summary>
    /// derive()'s {"dev", "enc", "mac"}: the look-up id the server files this phone's copy under (64 hex digits), the
    /// AES-256 key and the HMAC-SHA256 key (32 bytes each), all three from the phone's id. Never logged or shown.
    /// </summary>
    public sealed class RestoreKeys
    {
        public readonly string Dev;
        public readonly byte[] Enc;
        public readonly byte[] Mac;

        public RestoreKeys(string dev, byte[] enc, byte[] mac)
        {
            Dev = dev ?? "";
            Enc = enc ?? new byte[0];
            Mac = mac ?? new byte[0];
        }
    }

    /// <summary>
    /// RESTORE AFTER A REINSTALL ON THE SAME PHONE (scripts/device_restore.gd; the header of DeviceRestore.cs says what
    /// it does and why). Here the consts, the keys (Derive, made on a worker thread) and the copy (Seal, OpenBlob);
    /// DeviceRestore.Run.cs the phone, the run (Core's IRestoreLink, which Cloud drives), DELETE MY DATA and the files.
    /// </summary>
    public sealed partial class DeviceRestore
    {
        // ------------------------------------------------------------------ the consts (device_restore.gd, in its order)

        public const long VERSION = 2;                          // (1: an earlier test build's copy, which held the key: never opened)
        public const string FIND_PATH = "/v1/restore/find";
        public const string SAVE_PATH = "/v1/restore/save";
        public const string FORGET_PATH = "/v1/restore/forget";
        public const long BLOB_MAX = 8192;                      // characters of base64 (the server's RESTORE_BLOB_MAX)
        public const string LABEL = "wolf-arena/device-id/v1|";
        public const string SALT = "wolf-arena/restore/v1";
        public const long ROUNDS = 100000;                      // PBKDF2 rounds: about 0.1 s on a desktop core, ~1 s on an old phone (a worker thread)
        public const long SAVE_GAP_MS = 5 * 60 * 1000;          // saves at least this far apart
        public const long REFRESH_MS = 7L * 24 * 3600 * 1000;   // saved again after this long even with nothing changed ..
        public const long MAX_AGE_MS = 60L * 24 * 3600 * 1000;  // .. since a copy older than this is never taken
        public const long KEEP_NEWER_MS = 30L * 24 * 3600 * 1000;   // a newer game's copy is kept this long after it was first seen
        public const long SAVE_RETRY_MS = 10 * 60 * 1000;       // a save (or the look before it) that failed: again this much later
        public const long OWED_RETRY_MS = 60 * 1000;            // an owed forget with no answer, or refused for now: again this much later
        public const long FORGET_COPIES = 6;                    // forgets DELETE MY DATA signs, each a second after the one before ..
        public const long FORGET_AHEAD_MS = 2 * 60 * 1000;      // .. the first this far after the newest call signed here
        public const long GONE_MAX = 4;                         // deleted accounts kept in OWED_PATH (the newest)
        public const double TICK_S = 2.0;                       // how often tick looks at what is due
        public const string STATE_PATH = "user://restore_state.json";
        public const string OWED_PATH = "user://restore_forget.owed";    // (not a save extension: DELETE MY DATA's erase_files leaves it)

        /// Everything a copy holds (the Privacy Notice lists it: tests/restore_unit.gd checks that).
        public static readonly IReadOnlyList<string> FIELDS = Array.AsReadOnly(new[]
            { "id", "name", "outfit", "avatar", "banner", "xp", "matches", "wins", "kills", "at", "install" });

        /// The counts a copy holds, in COUNTS' order (GDScript walks a Dictionary in its order: ported loops walk this).
        static readonly string[] CountKeys = { "xp", "matches", "wins", "kills" };

        /// Copy field -> profile key.
        public static readonly IReadOnlyDictionary<string, string> COUNTS = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(StringComparer.Ordinal) { { "xp", "xp" }, { "matches", "matches" }, { "wins", "wins" }, { "kills", "kills" } });

        /// The mark filed under an id two phones share (it holds nothing else).
        public static readonly IReadOnlyList<string> SHARED_FIELDS = Array.AsReadOnly(new[] { "shared", "at" });

        /// Ids that many phones report (an old emulator's, test values).
        public static readonly IReadOnlyList<string> GENERIC_IDS = Array.AsReadOnly(new[]
            { "9774d56d682e549c", "0123456789abcdef", "1234567890abcdef", "fedcba9876543210", "abcdef0123456789" });

        /// Words in an emulator's model name (Build.MODEL).
        public static readonly IReadOnlyList<string> EMULATOR_MODELS = Array.AsReadOnly(new[]
            { "sdk_gphone", "android sdk built for", "google_sdk", "emulator", "genymotion", "vbox" });

        /// First look-up answers that could not see what was filed: another account's copy found before this key saved
        /// is then most likely this phone's account before the reinstall (judge: "take").
        public static readonly IReadOnlyList<string> TAKE_LATER = Array.AsReadOnly(new[] { "net", "error" });

        /// A forget's answers after which its copy is gone or can never be found: deleted (""), no such account ("hello":
        /// deleted with it), closed (a recovery deletes its copy), no restore there ("route").
        public static readonly IReadOnlyList<string> FORGET_DONE = Array.AsReadOnly(new[] { "", "hello", "closed", "route" });

        /// game.gd's COUNTER_MAX (device_restore.gd's GameCode.COUNTER_MAX: lifetime counters are whole numbers from 0 to
        /// it), which clean_fields and _count read: the data lane's GameState.COUNTER_MAX (the golden holds game.gd's
        /// value, restore.json "counter_max").
        internal const long COUNTER_MAX = GameState.COUNTER_MAX;

        /// A copy's texts (clean_fields: each a String of at most 64 characters).
        static readonly string[] TextKeys = { "id", "name", "outfit", "avatar", "banner", "install" };

        /// What sum_of reads of a copy's fields.
        static readonly string[] SumKeys = { "name", "outfit", "avatar", "banner", "xp", "matches", "wins", "kills" };

        // ------------------------------------------------------------------ the keys' state (the run's: DeviceRestore.Run.cs)

        /// (device) The phone's id ("?" until it is asked: Enabled, PhoneId; "" = off here). Tests give their own.
        public string Device { get; set; } = "?";

        /// PBKDF2's rounds (ROUNDS; tests use fewer).
        public long Rounds { get; set; } = ROUNDS;

        RestoreKeys keys;           // (_keys) once derived; null until then (Godot: {})
        Task derive;                // (_derive) the worker's Task; null while none runs (Godot: its WorkerThreadPool task id, -1 none)
        readonly ConcurrentQueue<RestoreKeys> deriveOut = new ConcurrentQueue<RestoreKeys>();    // (_derive_out)
        int derivedOn;              // the thread the last keys were made on (DeriveJob; the tests read it)

        /// (_init(id)) `id`: the phone's id as phone_id gives it ("?": asked when needed). No services: the keys and the
        /// copy only (no call, no file; off unless `id` is given).
        public DeviceRestore(string id = "?") : this(null, null, null, null, null, null, id)
        {
        }

        /// <summary>
        /// (_init(id, api)) The game's restore: `api` the server its calls go through (Godot's `server`, else the
        /// Server autoload; null: no call), `game` the profile (the Game autoload), `files` the phone's user:// folder,
        /// `clock` Time and Cloud.unix_ms() (null: the system's), `log` print, `platform` the phone (OS and Engine:
        /// PhoneId; null: not a phone), `id` the phone's id ("?": asked from `platform` when needed).
        /// </summary>
        public DeviceRestore(ServerApi api, GameState game, IFileStore files, IClock clock, ILog log, IPlatform platform, string id = "?")
        {
            Device = id;
            server = api;
            this.game = game;
            this.clock = clock;
            this.log = log;
            this.platform = platform;
            saves = new SaveFiles(files, clock, log);
        }

        /// The keys this phone's copy is filed, encrypted and signed with: null until the worker made them.
        internal RestoreKeys Keys => keys;

        /// Whether the worker thread is making them (Godot: _derive != -1).
        internal bool Deriving => derive != null;

        /// The managed thread id DeriveJob last ran on (0: none yet).
        internal int DerivedOn => derivedOn;

        // ------------------------------------------------------------------ keys and the copy

        /// <summary>
        /// PBKDF2-HMAC-SHA256 with a 32-byte result (RFC 8018), the XOR of the rounds kept in four 64-bit words, as
        /// device_restore.gd's own: each round is Crypto.hmac_digest (GCrypto.HmacDigest), so a password HMAC refuses
        /// (an empty one; derive's is a SHA-256) gives what Godot gives: decode_u64 of nothing is 0, 32 zero bytes. Fewer
        /// than 1 round is 1 (`for i in iters - 1` runs no round). Slow on purpose (ROUNDS): the worker thread runs it.
        /// </summary>
        public static byte[] Pbkdf2Sha256(byte[] pw, byte[] salt, long iters)
        {
            pw = pw ?? new byte[0];
            salt = salt ?? new byte[0];
            var block = new byte[salt.Length + 4];
            Buffer.BlockCopy(salt, 0, block, 0, salt.Length);
            block[block.Length - 1] = 1;                        // (INT(1), big-endian: the first and only block)
            byte[] u = GCrypto.HmacDigest(HashType.Sha256, pw, block);
            ulong t0 = DecodeU64(u, 0), t1 = DecodeU64(u, 8), t2 = DecodeU64(u, 16), t3 = DecodeU64(u, 24);
            for (long i = 0; i < iters - 1; i++)
            {
                u = GCrypto.HmacDigest(HashType.Sha256, pw, u);
                t0 ^= DecodeU64(u, 0);
                t1 ^= DecodeU64(u, 8);
                t2 ^= DecodeU64(u, 16);
                t3 ^= DecodeU64(u, 24);
            }
            var output = new byte[32];
            EncodeU64(output, 0, t0);
            EncodeU64(output, 8, t1);
            EncodeU64(output, 16, t2);
            EncodeU64(output, 24, t3);
            return output;
        }

        /// PackedByteArray.decode_u64(at): the 8 bytes from `at`, little-endian; 0 where there are not 8 (Godot: an error
        /// line, then 0; only an HMAC that failed is that short, and derive's never does).
        static ulong DecodeU64(byte[] b, int at)
        {
            if (b == null || at < 0 || at > b.Length - 8)
                return 0;
            ulong v = 0;
            for (int i = 7; i >= 0; i--)
                v = (v << 8) | b[at + i];
            return v;
        }

        /// PackedByteArray.encode_u64(at, v): little-endian.
        static void EncodeU64(byte[] b, int at, ulong v)
        {
            for (int i = 0; i < 8; i++)
            {
                b[at + i] = (byte)v;
                v >>= 8;
            }
        }

        /// <summary>
        /// The look-up id and the two keys this phone's copy is filed, encrypted and signed with (derive): the root is
        /// PBKDF2 of SHA-256(LABEL + id) (its UTF-8) with SALT, `iters` rounds; dev is HMAC(root, "dev") in hex, enc and
        /// mac HMAC(root, "enc") and HMAC(root, "mac"). Any text is an id here: phone_id (STEP 3b) gives 16 lowercase hex
        /// digits, IPlatform.UniqueId's raw ANDROID_ID.
        /// </summary>
        public static RestoreKeys Derive(string id, long iters = ROUNDS)
        {
            byte[] root = Pbkdf2Sha256(GStr.Sha256Buffer(LABEL + id), GStr.Utf8(SALT), iters);
            var made = new RestoreKeys(GStr.HexEncode(GCrypto.HmacDigest(HashType.Sha256, root, GStr.Utf8("dev"))),
                GCrypto.HmacDigest(HashType.Sha256, root, GStr.Utf8("enc")),
                GCrypto.HmacDigest(HashType.Sha256, root, GStr.Utf8("mac")));
            Array.Clear(root, 0, root.Length);                  // (not Godot's: the root is needed no more)
            return made;
        }

        /// <summary>
        /// What a copy of account `id` holds (fields_of): FIELDS, taken from the profile (its name; its bundle as the
        /// outfit; its avatar and banner; the counts, whole numbers from 0 to COUNTER_MAX), with the time and the install's
        /// id, in Godot's order. A name, bundle, avatar or banner that is not a text, on which Godot stops (the game's
        /// profile holds texts there), is "".
        /// </summary>
        public static GDict FieldsOf(GDict profile, string id, string install, long nowMs)
        {
            profile = profile ?? new GDict();
            var f = new GDict
            {
                ["id"] = id ?? "",
                ["name"] = TextOf(profile.Get("name", "")),
                ["outfit"] = TextOf(profile.Get("bundle", "")),
                ["avatar"] = TextOf(profile.Get("avatar", "")),
                ["banner"] = TextOf(profile.Get("banner", "")),
                ["at"] = nowMs,
                ["install"] = install ?? "",
            };
            foreach (string k in CountKeys)
                f[k] = Count(profile.Get(COUNTS[k]));
            return f;
        }

        static string TextOf(object v) => v as string ?? "";

        /// What the copy's fields say beyond the account and the time (sum_of): a save is due when it changes. The
        /// SHA-256 (hex) of JSON.stringify's text of the name, outfit, avatar, banner and counts ("" for one not there).
        public static string SumOf(GDict fields)
        {
            fields = fields ?? new GDict();
            var parts = new List<object>(SumKeys.Length);
            foreach (string k in SumKeys)
                parts.Add(fields.Get(k, ""));
            return GStr.Sha256Text(GodotJson.Stringify(parts));
        }

        /// <summary>
        /// The copy (seal): base64 of VERSION, a random IV, the AES-256-CBC of the fields' JSON (JSON.stringify's text,
        /// its UTF-8, PKCS#7-padded) and the HMAC-SHA256 of all of that with the mac key.
        /// </summary>
        public static string Seal(GDict fields, RestoreKeys keys) => Seal(fields, keys, GCrypto.GenerateRandomBytes(16));

        /// seal with the IV given (the goldens: Godot's copy, made again from its IV, is the same text).
        internal static string Seal(GDict fields, RestoreKeys keys, byte[] iv)
        {
            byte[] text = GStr.Utf8(GodotJson.Stringify(fields ?? new GDict()));
            int pad = 16 - text.Length % 16;
            var plain = new byte[text.Length + pad];
            Buffer.BlockCopy(text, 0, plain, 0, text.Length);
            for (int i = text.Length; i < plain.Length; i++)
                plain[i] = (byte)pad;
            var aes = new AesContext();
            aes.Start(AesContext.Mode.CbcEncrypt, keys?.Enc, iv);
            byte[] cipher = aes.Update(plain);                  // (nothing when the key or the IV was refused, as Godot's)
            aes.Finish();
            iv = iv ?? new byte[0];
            var body = new byte[1 + iv.Length + cipher.Length];
            body[0] = (byte)VERSION;
            Buffer.BlockCopy(iv, 0, body, 1, iv.Length);
            Buffer.BlockCopy(cipher, 0, body, 1 + iv.Length, cipher.Length);
            byte[] mac = GCrypto.HmacDigest(HashType.Sha256, keys?.Mac, body);
            var all = new byte[body.Length + mac.Length];
            Buffer.BlockCopy(body, 0, all, 0, body.Length);
            Buffer.BlockCopy(mac, 0, all, body.Length, mac.Length);
            return GStr.Base64(all);
        }

        /// <summary>
        /// Opens a copy (open_blob): {"err": "", "fields": {...}} with its fields checked (FIELDS, or the SHARED_FIELDS
        /// mark: clean_fields), or {"err": "bad"} (not base64, cut short, not made with these keys, not the fields, or of
        /// an older version) or {"err": "newer"} (a newer game's version), with "fields" {} for both. The MAC is checked,
        /// in constant time, before anything is decrypted; the version before the MAC.
        /// </summary>
        public static GDict OpenBlob(string blob, RestoreKeys keys)
        {
            blob = blob ?? "";
            long length = GStr.Length(blob);
            if (length < 4 || length > BLOB_MAX || length % 4 != 0 || !Base64Text(blob))
                return Opened("bad");
            byte[] raw = GStr.FromBase64(blob);
            if (raw.Length < 1 + 16 + 16 + 32 || (raw.Length - 49) % 16 != 0)
                return Opened("bad");
            if (raw[0] != VERSION)
                return Opened(raw[0] > VERSION ? "newer" : "bad");
            if (keys == null)
                return Opened("bad");                           // (Godot: no keys is no MAC key; derive always makes them)
            byte[] body = Slice(raw, 0, raw.Length - 32);
            if (!GCrypto.ConstantTimeCompare(GCrypto.HmacDigest(HashType.Sha256, keys.Mac, body), Slice(raw, raw.Length - 32, raw.Length)))
                return Opened("bad");
            var aes = new AesContext();
            aes.Start(AesContext.Mode.CbcDecrypt, keys.Enc, Slice(body, 1, 17));
            byte[] plain = aes.Update(Slice(body, 17, body.Length));
            aes.Finish();
            if (plain.Length == 0)
                return Opened("bad");                           // (an enc that is no AES key: Godot stops on plain[-1])
            int pad = plain[plain.Length - 1];
            if (pad < 1 || pad > 16)
                return Opened("bad");
            for (int i = 0; i < pad; i++)
            {
                if (plain[plain.Length - 1 - i] != pad)
                    return Opened("bad");
            }
            if (!GodotJson.TryParse(GStr.FromUtf8(Slice(plain, 0, plain.Length - pad)), out object data, out _, out _) || !(data is GDict json))
                return Opened("bad");
            GDict fields = CleanFields(json);
            return new GDict { ["err"] = fields.IsEmpty() ? "bad" : "", ["fields"] = fields };
        }

        static GDict Opened(string err) => new GDict { ["err"] = err, ["fields"] = new GDict() };

        /// PackedByteArray.slice(begin, end), within the array.
        static byte[] Slice(byte[] b, int begin, int end)
        {
            var part = new byte[end - begin];
            Buffer.BlockCopy(b, begin, part, 0, part.Length);
            return part;
        }

        /// <summary>
        /// A copy's fields as they may be (clean_fields): exactly FIELDS with their types (a player ID, texts of at most
        /// 64 characters, counts from 0 to COUNTER_MAX, the time, the install's id), the counts and the time as whole
        /// numbers, in the copy's own order; or exactly SHARED_FIELDS ({"shared": true, "at": its time from 0 to 2^62});
        /// {} for anything else.
        /// </summary>
        public static GDict CleanFields(GDict d)
        {
            if (d == null)
                return new GDict();
            if (d.Count == SHARED_FIELDS.Count && d.Has("shared") && d.Has("at"))
            {
                // (keys == SHARED_FIELDS, both sorted: the same keys)
                return d["shared"] is bool shared && shared && GV.IsNum(d["at"])
                    ? new GDict { ["shared"] = true, ["at"] = Count(d["at"], 1L << 62) }
                    : new GDict();
            }
            if (d.Count != FIELDS.Count)
                return new GDict();
            foreach (string k in FIELDS)
            {
                if (!d.Has(k))
                    return new GDict();
            }
            foreach (string k in TextKeys)
            {
                if (!(d[k] is string s) || GStr.Length(s) > 64)
                    return new GDict();
            }
            foreach (string k in CountKeys)
            {
                object v = d[k];
                if (!GV.IsNum(v) || GV.Float(v) < 0.0 || GV.Float(v) > COUNTER_MAX)
                    return new GDict();
            }
            if (!GV.IsNum(d["at"]) || !SaveTables.IsIdText((string)d["id"]))
                return new GDict();
            GDict output = d.Duplicate();
            foreach (string k in CountKeys)
                output[k] = GV.Int(d[k]);
            output["at"] = GV.Int(d["at"]);
            return output;
        }

        /// (_count) A count as a whole number from 0 to `top` (clampi of int()); 0 for anything that is not a number.
        internal static long Count(object v, long top = COUNTER_MAX)
        {
            if (!GV.IsNum(v))
                return 0;
            long n = GV.Int(v);
            return n < 0 ? 0 : (n > top ? top : n);             // (clampi: CLAMP(n, 0, top))
        }

        /// (_b64_rx: ^[A-Za-z0-9+/]+={0,2}\z) Base64 digits, then at most two "=", then the end (no line end after).
        static bool Base64Text(string s)
        {
            int i = 0;
            while (i < s.Length && IsBase64Digit(s[i]))
                i++;
            if (i == 0)
                return false;
            for (int eq = 0; eq < 2 && i < s.Length && s[i] == '='; eq++)
                i++;
            return i == s.Length;
        }

        static bool IsBase64Digit(char c) =>
            (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/';

        // ------------------------------------------------------------------ the keys on a worker thread

        /// <summary>
        /// (_need's `_derive = WorkerThreadPool.add_task(_derive_job)`) The keys are made on a worker thread from Device
        /// and Rounds, unless they are there or being made. STEP 3b's _need calls it; tick takes them (TakeDerived).
        /// </summary>
        internal void BeginDerive()
        {
            if (keys != null || derive != null)
                return;
            string id = Device;
            long iters = Rounds;
            derive = Task.Run(() => DeriveJob(id, iters));
        }

        /// (_derive_job) On the worker thread: the keys, appended once and read on the main thread (TakeDerived).
        void DeriveJob(string id, long iters)
        {
            RestoreKeys made = Derive(id, iters);
            derivedOn = Environment.CurrentManagedThreadId;
            deriveOut.Enqueue(made);
        }

        /// <summary>
        /// (tick's first lines: "the key derivation's end at once") On the main thread, every frame: once the worker has
        /// made the keys, they are kept and true is answered (tick then goes on with what waited for them: _go). A worker
        /// that ended without keys (an exception, which Godot's cannot have) is dropped and logged, without the keys: the
        /// next _need begins again.
        /// </summary>
        internal bool TakeDerived()
        {
            if (derive == null || (deriveOut.IsEmpty && !derive.IsCompleted))
                return false;
            Wait(derive);
            derive = null;
            bool got = deriveOut.TryDequeue(out RestoreKeys made);
            if (got)
                keys = made;
            while (deriveOut.TryDequeue(out _))
            {
            }
            return got;
        }

        /// (reset's first lines) A derivation still running is waited for and its keys dropped (DELETE MY DATA). The keys
        /// already taken stay: they are the phone's, not the account's.
        internal void DropDerive()
        {
            if (derive == null)
                return;
            Wait(derive);
            derive = null;
            while (deriveOut.TryDequeue(out _))
            {
            }
        }

        /// WorkerThreadPool.wait_for_task_completion: the task's end; an exception it ended with is logged (never the id
        /// or a key: Derive puts neither in one).
        static void Wait(Task task)
        {
            try
            {
                task.Wait();
            }
            catch (AggregateException e)
            {
                if (Services.TryGet(out ILog log))
                    log.Error("DeviceRestore: the restore keys could not be made: " + (e.InnerException ?? e).GetType().Name);
            }
        }
    }
}
