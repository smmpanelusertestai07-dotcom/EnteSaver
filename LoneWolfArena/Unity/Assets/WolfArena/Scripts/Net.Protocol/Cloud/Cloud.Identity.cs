// Relay lane, STEP 2b: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Identity.cs, ported from scripts/cloud.gd
// at the Godot pin 19eeff1 (Tools/ported_from/relay.txt), these functions BY NAME wherever they sit: _make_key,
// prepare_identity, _begin_identity, _settle_identity, _tick_identity, progress_back, _key_path, _use_key
// (cloud.gd 574-657), unix_ms, in_match_now (1726-1733), _sign, sign_text, public_key_pem, has_identity,
// key_text_ok, verify_signed (2900-2957), and _sign_with (3071; STEP 2c, for the relay's login). Their fields (and
// PK_LEN, PK_PATTERN, _pk_rx, key_texts_strict) are Cloud.cs's. Held to Godot's keys, key files, signatures and
// answers (Goldens/Crypto) by CloudIdentityTests and NetSecurityUnitTests (Tests/Net.Protocol/Relay), and read back
// by Godot (the reverse golden: Goldens/Relay/read_from_unity.gd).
// THE CARRY-OVER RULES (PLAN 2.5b) REPLACE _begin_identity's fallback. In Godot a key file that does not load is a
// first run: a new key, saved over it (a new player id: the account, its coins and friends gone). Here it is most
// likely a port bug, so the file is quarantined (CarryOver.Quarantine: a copy; the original only read), the
// "[LoneWolf] unreadable net_identity.key <why>" line and GameState.Unreadable's error say so, and the identity stays
// absent (has_identity false: no relay login, no signed request). While CarryOver.MIGRATION_WINDOW no key is ever
// made over an existing key file: a new key only where none is (a first run), and none written over a file that
// appeared while it was made (_settle_identity). Once the window ends, Godot's fallback is back.
// For the same reason a first run's key file is never left cut short: CryptoKey.save writes over the file in place,
// and a file cut short (the app killed in the middle of the write) is, by the rules above, a key file that does not
// load: no identity through the whole migration window, where Godot would make a new key. So KeepKey writes the
// same bytes the way game.gd write_json writes the game's saves: to <file>.tmp, read back, then renamed into place
// (the key file is whole or not there: then the next run is a first run again).
// A KEY THAT IS NOT ON THE DISK IS NO IDENTITY (not as Godot, which uses it for the run: Tools/ported_from/gap_keep.txt):
// the coins bought on it were gone at the next start. KeepKey writes it and reads it back first; until that went well
// nothing is signed and StorageGate says STORAGE IS FULL: FREE SOME SPACE (BUY and the paid rooms are shut with it).
// The C# differences: _keygen is the worker's Task (a key that could not be made ends it without one: the next ask
// begins again, as Godot's null key); restore is the IRestoreLink App gives (null before RegisterNet: nothing to
// look up, as an Android build without the restore); call_deferred runs at the start of the next Process
// (RunDeferred, Cloud.cs); the scene on screen is ISceneFlow's; _key_path's role is read where Godot reads it
// (the Editor and dotnet, never a player build); the key file is read and written through Cloud's own IFileStore
// (CryptoKey.Load(files, path); its bytes: SaveToString, the bytes CryptoKey.save writes). unix_ms is static in
// Godot: here it reads Cloud's IClock (an instance method; outside Cloud, IClock.UnixMs is Cloud.unix_ms()).
// THE KEY STORE (the usec lane; Identity/IdentityKey.cs and IdentityKeys.cs say what it is): a new account may keep its
// key in the phone's key store instead of the key file, while IdentityKeys' switch is on (off in every build so far).
// The key file is looked for first, always (every account so far, and every one the Godot game carries over); where none
// is, the key store's note next to it (IdentityKeys.NotePath) gives such an account, and a note that does not is
// quarantined as a key file that does not load is (no key made over it while the migration window lasts; and never,
// window or not, while it is not known to give no account: a store that could not be asked may answer the next time).
// A first run makes its key in the store when IdentityKeys.StoreForNewKey gives one (on a thread of its own: the store
// answers on the calling thread, slowly on some phones; DELETE MY DATA does not wait for it: DropStoreKeygen), else as
// before; the key is saved through its IIdentityKey (the key file, or the note). Signing and decrypting do not change:
// a key store's key is a CryptoKey.Held.
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the key (cloud.gd 574-657)

        /// [C#, not in Godot: a first run's key that is not on the disk yet is tried again when this runs out (KeepKey).]
        double keySaveT;

        /// (_make_key) On the worker thread: the new key, appended once and read on the main thread
        /// (_tick_identity). null when it could not be made (GCrypto.GenerateRsa: as Godot's generate_rsa).
        internal void MakeKey() => KeygenOut.Enqueue(GCrypto.GenerateRsa(2048));     // appended once; read on the main thread

        /// [C#, the usec lane: (_make_key) for a key in the phone's key store (IdentityKeys.StoreForNewKey: the switch
        /// on), on its own thread, for the run `run` (BeginIdentity). A store that makes none: the key file's key, as ever
        /// (the log says so). A run DELETE MY DATA dropped meanwhile (DropStoreKeygen) gives its key to nobody: it is
        /// deleted from the store.]
        void MakeKey(IIdentityKeystore store, StoreKeygen run)
        {
            KeystoreIdentityKey made = IdentityKeys.Make(store);
            if (made == null)
                log?.Warn("Cloud: the phone's key store made no key; this account keeps its key in a file.");
            if (!run.Give(KeygenOut, made != null ? made.Key : GCrypto.GenerateRsa(2048)))
                log?.Print("Cloud: DELETE MY DATA came while the phone's key store made a key; that key is deleted.");
        }

        /// [C#, the usec lane: one first run's key being made in the phone's key store (BeginIdentity): the state of its
        /// Keygen task (Task.AsyncState; a key file's keygen has none). Its worker gives the key to KeygenOut unless the run
        /// was dropped (DropStoreKeygen: DELETE MY DATA does not wait for the store); a key made for a dropped run is
        /// deleted from the store at once (a key file's: never written).]
        sealed class StoreKeygen
        {
            readonly object gate = new object();
            bool dropped;

            /// On the worker thread: `key` to `into` (true), or, the run dropped, forgotten (false).
            internal bool Give(ConcurrentQueue<CryptoKey> into, CryptoKey key)
            {
                lock (gate)
                {
                    if (!dropped)
                    {
                        into.Enqueue(key);
                        return true;
                    }
                }
                IdentityKeys.Of(key)?.Forget();
                return false;
            }

            /// On the main thread: nothing more goes to KeygenOut from this run.
            internal void Drop()
            {
                lock (gate)
                    dropped = true;
            }
        }

        /// [C#, the usec lane: ForgetMe's first step (DELETE MY DATA, on the main thread) for a first run's key that the
        /// phone's key store is making: forget_me waits for _keygen, but the store can take seconds (StrongBox), so this
        /// run is dropped instead of waited for: Keygen ends here, a key it gave already is deleted from the store, and the
        /// worker deletes the one it makes later (it never reaches Made). Nothing when no key store's key is being made:
        /// ForgetMe waits for the key file's, as Godot does. A key the store made that is not settled yet (Made: never
        /// used now) is deleted from it too.]
        internal void DropStoreKeygen()
        {
            IdentityKeys.Of(Made)?.Forget();       // (a key file's: nothing to delete)
            Made = null;
            keySaveT = 0.0;
            StorageGate.SetKey("");                // (no key waits for the disk any more: KeepKey)
            if (!(Keygen?.AsyncState is StoreKeygen run))
                return;
            run.Drop();
            Keygen = null;
            while (KeygenOut.TryDequeue(out CryptoKey given))
                IdentityKeys.Of(given)?.Forget();
        }

        /// Loads this phone's key, or starts making it (the first profile setup shows the player ID): my_id
        /// is set once the key exists; start_lobby() later reuses it. Nothing goes online but, on a first
        /// run, the restore look-up (_begin_identity).
        public void PrepareIdentity()
        {
            if (Key == null)
                BeginIdentity();
        }

        /// (_begin_identity) Loads this phone's key (true: it is there now), or starts making a new one on a worker
        /// thread. A new key means a first run (an install, or after DELETE MY DATA): meanwhile the game's server is
        /// asked for this phone's restore copy (DeviceRestore), and the key is used once that look-up is over
        /// (_settle_identity, in _process).
        /// [C#: a key file that is there and does not load is no first run (PLAN 2.5b): quarantined once a run,
        /// and while CarryOver.MIGRATION_WINDOW no key is made: false until the file loads. The usec lane: where no key
        /// file is, the key store's note is looked for (LoadHeldKey: the same rules), and a first run's key is made in
        /// the key store when IdentityKeys.StoreForNewKey gives one. A note whose account is not known to be gone (the
        /// note could not be read, no key store, a store that could not be asked: a failure that may pass) never gets a
        /// new key over it, window or not: false until the store answers. So is a key file that could not be read now
        /// (gap_keep.txt): the account may come back at the next ask. While the account that is there gives no key
        /// StorageGate says so: BUY and the paid rooms are shut with those words.]
        internal bool BeginIdentity()
        {
            if (Key != null)
                return true;
            if (Keygen != null || Made != null || RestoreBusy())
                return false;
            string path = KeyPath();
            if (files.Exists(path))
            {
                var saved = new CryptoKey();
                int err = saved.Load(files, path);
                if (err == CryptoKey.OK)
                {
                    UseKey(saved);
                    KeyUnreadable = "";
                    return true;
                }
                bool unread = err == CryptoKey.ERR_INVALID_PARAMETER;       // (CryptoKey.load: the file could not be opened)
                if (KeyUnreadable == "")
                {
                    KeyUnreadable = unread ? "could not be read" : "does not load: " + saved.LoadError;
                    CarryOver.Quarantine(files, clock, log, path, KeyUnreadable);
                }
                if (unread || IdentityKeys.MigrationWindow())
                    return NoAccountYet();
            }
            else if (files.Exists(IdentityKeys.NotePath(path)))
            {
                // (an account whose key is in the key store: as a key file)
                if (LoadHeldKey(path, out bool gone))
                    return true;
                if (!gone || IdentityKeys.MigrationWindow())
                    return NoAccountYet(); // (not known to be gone: never a new key over it; asked again the next time)
            }
            KeyUnreadable = "";
            Status = "preparing";
            IIdentityKeystore store = IdentityKeys.StoreForNewKey();
            Keygen = store == null ? Task.Run(MakeKey)
                : Task.Factory.StartNew(run => MakeKey(store, (StoreKeygen)run), new StoreKeygen(), CancellationToken.None,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Restore?.BeginLookup(this);
            return false;
        }

        /// [C#: an account is there and gives no key now: never a new key over it, the identity stays absent, and the game
        /// says why nothing that takes coins opens (StorageGate). False, for BeginIdentity.]
        static bool NoAccountYet()
        {
            StorageGate.SetKey(GStr.ToUpper(CarryOver.NOTICE));
            return false;
        }

        /// [C#, the usec lane: the account the key store's note next to the key file `path` names (IdentityKeys.Load:
        /// its key, checked against the store). A note that does not give it is quarantined as a key file that does not
        /// load is (once a run, with why); false then, and `gone` says whether it is known to give no account here
        /// (IdentityKeys.Load).]
        bool LoadHeldKey(string path, out bool gone)
        {
            string note = IdentityKeys.NotePath(path);
            KeystoreIdentityKey held = IdentityKeys.Load(files, note, IdentityKeys.Store(), out string why, out gone);
            if (held != null)
            {
                UseKey(held.Key);
                KeyUnreadable = "";
                log?.Print("Cloud: this account's key is in the phone's key store (" + held.Where() + ").");
                return true;
            }
            if (KeyUnreadable == "")
            {
                KeyUnreadable = why;
                CarryOver.Quarantine(files, clock, log, note, why);
            }
            return false;
        }

        /// (_settle_identity) The first run's key is settled once the restore look-up is over: saved and used as
        /// before, and a copy the look-up opened gives the profile its progress (DeviceRestore.apply: the name and
        /// the look too while the login has not made the profile yet; the copy never holds a key). Then online.
        /// [C#, not as Godot (gap_social.txt): the name and the look come back to a made profile too when the copy has played
        /// more: a name typed while the answer was on its way is an empty profile's, and the next copy would be saved with it
        /// over the player's own.]
        /// [C#: a key file there now (none was when the key was begun) is the account (PLAN 2.5b): it is loaded and
        /// the new key dropped, never saved over it; nothing is taken from the look-up then (not a first run). The usec
        /// lane: so is a key store's note there now, and a dropped key in the key store is deleted from it.]
        /// [C#, not as Godot, which uses a key it could not save for the run (gap_keep.txt): the key is this phone's
        /// identity only once it is kept (KeepKey); until then all of this waits, the restore copy too, StorageGate says
        /// STORAGE IS FULL: FREE SOME SPACE, and the same key is tried again every RETRY_S.]
        internal void SettleIdentity()
        {
            string path = KeyPath();
            if (IdentityKeys.MigrationWindow() && (files.Exists(path) || files.Exists(IdentityKeys.NotePath(path))))
            {
                IdentityKeys.Of(Made)?.Forget();
                Made = null;
                if (BeginIdentity() && WantLobby)
                    Connect();
                return;
            }
            if (!KeepKey(Made, path))
            {
                keySaveT = StorageGate.RETRY_S;
                return;
            }
            GDict back = Restore?.TakeCopy() ?? new GDict();
            UseKey(Made);
            Made = null;
            if (Key.Keeper is KeystoreIdentityKey held)
                log?.Print("Cloud: this account's key is in the phone's key store (" + held.Where() + ").");
            if (back.Count > 0)
            {
                bool look = !GV.Truthy(game.Profile.Get("guest_ok", false)) || GameState.PlayedMore(back, game.Profile);
                Restore.Apply(back, game.Profile, look);
                game.SaveProfile();
            }
            Restore?.Settled(MyId, back);
            if (back.Count > 0)
                ProgressBack();
            if (WantLobby)
                Connect();
        }

        /// (_key.save(_key_path()) in _settle_identity) Whether the new key `made` is on the disk now: CryptoKey.save's
        /// bytes, the private key's PEM text, and Godot's error (once) when they cannot be saved. [C#: written as game.gd
        /// write_json writes a save, not in place (the header says why): <file>.tmp, read back (a write that failed or
        /// came back otherwise leaves no .tmp), then renamed to the key file. A rename that fails leaves the .tmp, as
        /// write_json's. The usec lane: through the key's IIdentityKey (IdentityKeys.WriteWhole): the key file's bytes as
        /// above, or a key store's note (its own error line: the key stays in the store).]
        /// [C#, not in Godot (gap_keep.txt): then the account is read back from where the next start will look for it; one
        /// that does not come back goes again (it must not lie there as an account that does not load). A file that gives no
        /// account (only once CarryOver's window has ended: SettleIdentity) gets a copy's name first and is never written
        /// over: a rename needs no room, so it holds on a full phone too, where Quarantine could make no copy.]
        bool KeepKey(CryptoKey made, string path)
        {
            IIdentityKey key = IdentityKeys.Of(made);
            string line = key is KeystoreIdentityKey ? "Cloud: cannot save the key store's note '" + key.FilePath(path) + "'."
                : "Cannot save CryptoKeyMbedTLS file '" + path + "'.";
            try
            {
                if (!PutAside(path) || !PutAside(IdentityKeys.NotePath(path)))
                    line = "Cloud: an account's file that does not load could not be kept under another name; no key is written over it.";
                else if (key.Save(files, path))
                {
                    if (ReadsBack(made, path))
                    {
                        StorageGate.SetKey("");
                        return true;
                    }
                    files.Remove(key.FilePath(path));
                }
            }
            catch (Exception e)
            {
                line += " " + e.Message;       // (IFileStore says false; the frame lives through one that throws)
            }
            if (StorageGate.Key != StorageGate.FULL)
                log?.Error(line);
            StorageGate.SetKey(StorageGate.FULL);
            return false;
        }

        /// [C#: whether the next start would find the account of `made` at the key file `path` (or by its key store's note).]
        bool ReadsBack(CryptoKey made, string path)
        {
            if (made.Keeper is KeystoreIdentityKey)
            {
                KeystoreIdentityKey held = IdentityKeys.Load(files, IdentityKeys.NotePath(path), IdentityKeys.Store(), out _);
                return held != null && held.Key.SaveToString(true) == made.SaveToString(true);
            }
            var saved = new CryptoKey();
            return saved.Load(files, path) == CryptoKey.OK && saved.SaveToString() == made.SaveToString();
        }

        /// [C#: the file `path`, one that gives no account, is out of a new one's way, under a copy's name as
        /// CarryOver.Quarantine's (DELETE MY DATA takes those too); true when none is there.]
        bool PutAside(string path)
        {
            if (!files.Exists(path))
                return true;
            long ms = clock.UnixMs;
            string aside;
            do
                aside = path + CarryOver.COPY_MARK + (ms++).ToString(CultureInfo.InvariantCulture);
            while (files.Exists(aside));
            if (!files.Rename(path, aside))
                return false;
            log?.Warn("Cloud: a new account is made; the file of the one that does not load is kept as " + aside.Substring(aside.LastIndexOf('/') + 1));
            return true;
        }

        /// (_tick_identity) Each frame: a key made on the worker thread, the restore look-up and saves
        /// (DeviceRestore.tick), and the first run's key settled once both are over.
        /// [C#: a worker that ended without appending a key (an exception from the system's RSA) is taken as a key
        /// that could not be made: logged, and the next ask begins again. The log also says how long a new key took and
        /// who made it (CryptoKey.MadeHow: no key, no id): with DeviceRestore's line about its look-up, why the login
        /// showed CREATING... as long as it did.]
        internal void TickIdentity(double delta)
        {
            if (Keygen != null && (!KeygenOut.IsEmpty || Keygen.IsCompleted))
            {
                try
                {
                    Keygen.Wait();
                }
                catch (AggregateException e)
                {
                    log?.Error("Cloud: the new key could not be made: " + (e.InnerException ?? e).Message);
                }
                Keygen = null;
                if (KeygenOut.TryDequeue(out CryptoKey made) && Key == null)
                {
                    Made = made;       // (used once the restore look-up is over: _settle_identity)
                    if (made != null && made.MadeHow != "")
                        log?.Print("[LoneWolf] player key made " + made.MadeHow);
                }
                while (KeygenOut.TryDequeue(out _))
                {
                }
            }
            Restore?.Tick(delta, this);
            if (Key != null || Made == null || RestoreBusy())
                return;
            keySaveT -= delta;             // (a key that is not kept yet: tried again when it runs out)
            if (keySaveT <= 0.0)
                SettleIdentity();
        }

        /// Progress came back from this phone's restore copy (DeviceRestore): a lobby on screen opens again
        /// with it (its level; WELCOME BACK once).
        public void ProgressBack()
        {
            if (Services.TryGet(out ISceneFlow flow) && flow.Current == SceneNames.Lobby)
                CallDeferred(flow.GotoLobby);
        }

        /// (_key_path) The phone keeps its key, so its id (and the friend code friends know it by) stays the same.
        /// Local test runs share one data folder: each role (LW_NET_ROLE) keeps its own.
        /// [C#: the role is read where Godot reads it (not OS.has_feature("template")): the Unity Editor and dotnet,
        /// never a player build.]
        internal static string KeyPath()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            string role = Environment.GetEnvironmentVariable("LW_NET_ROLE") ?? "";
#else
            string role = "";
#endif
            return "user://net_identity" + (role != "" ? "_" + role : "") + ".key";
        }

        /// (_use_key) [C#: an account that gave its key says nothing of a file that did not (NoAccountYet).]
        internal void UseKey(CryptoKey k)
        {
            Key = k;
            StorageGate.SetKey("");
            PkPem = Key.SaveToString(true);
            MyId = GStr.Left(GStr.Sha256Text(PkPem), 32);
            if (!KeyTextOk(PkPem))
                KeyTextsStrict = false;     // (see key_text_ok: never stricter than this phone's own key)
        }

        bool RestoreBusy() => Restore != null && Restore.Busy();

        // ---------------------------------------------------------------- the lobby's clock (cloud.gd 1726-1733)

        /// The wall clock in milliseconds (what the signed lobby and search messages carry as "ts").
        public long UnixMs() => clock.UnixMs;

        /// Whether this phone is in a match now (a session running, or an all-human one starting).
        public bool InMatchNow() => InSession || SessionMulti;

        // ---------------------------------------------------------------- signatures (cloud.gd 2900-2957)

        /// (_sign)
        internal string Sign(string text) => SignWith(Key, text);

        /// This phone's signature over `text` (base64 of RSASSA-PKCS1-v1_5 / SHA-256 with its key, as every
        /// message it signs), "" while the key does not exist yet: the game's server checks its requests
        /// with it (ServerApi).
        public string SignText(string text) => Key != null ? Sign(text) : "";

        /// (_sign_with) The signature `key` makes over `text`, as _sign's with this phone's key: the relay's login
        /// signs with it (relay_password), and the card a key signs (the social lane's card_for, cloud.gd 3061).
        internal static string SignWith(CryptoKey key, string text)
        {
            FrameMarks.Set(FrameMarks.Signature);
            return GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text ?? ""), key));
        }

        /// This phone's public key as it shares it (PEM text: its id is the hash of exactly this text).
        public string PublicKeyPem() => PkPem;

        /// Whether this phone's key exists (prepare_identity is done): the id and signatures can be used.
        public bool HasIdentity() => Key != null && MyId != "";

        /// True for a public key text this phone takes as somebody's identity (cheap: no key is loaded).
        public static bool KeyTextOk(string pk)
        {
            pk ??= "";
            if (!KeyTextsStrict)
                return GStr.Length(pk) <= 1200;
            if (GStr.Length(pk) != PK_LEN)
                return false;
            PkRx ??= new Regex(PK_PATTERN, RegexOptions.CultureInvariant);
            return PkRx.IsMatch(pk);
        }

        /// Checks a signature made with the private key that belongs to `pk` (a PEM public key).
        public static bool VerifySigned(string pk, string text, string sig)
        {
            pk ??= "";
            sig ??= "";
            if (GStr.Length(sig) > 700 || !KeyTextOk(pk))
                return false;
            var pub = new CryptoKey();
            if (pub.LoadFromString(pk, true) != CryptoKey.OK)
                return false;
            byte[] raw = GStr.FromBase64(sig);
            if (raw.Length != 256)
                return false;
            return GCrypto.Verify(HashType.Sha256, GStr.Sha256Buffer(text ?? ""), raw, pub);
        }
    }
}
