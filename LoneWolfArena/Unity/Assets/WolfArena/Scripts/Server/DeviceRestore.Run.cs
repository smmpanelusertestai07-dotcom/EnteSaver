// Server lane, STEP 3b: Assets/WolfArena/Scripts/Server/DeviceRestore.Run.cs, assembly WolfArena.Server (engine-free),
// the rest of scripts/device_restore.gd at the Godot pin 19eeff1 (Tools/ported_from/server.txt; DeviceRestore.cs has
// the script's header, its consts, the keys and the copy): the phone (phone_id, plausible_id, looks_emulated,
// per_app_ids, enabled), apply and judge, the run (begin_lookup, busy, take_copy, settled, tick, _save_due, _may_save,
// _lobby_shown, _need, _go, _on_find, _take_late, _read, _save), DELETE MY DATA (stop, forget, send_owed, _send_forget,
// _forget_answered, _signer, _owed_now, read_owed, _write_owed, gone_ids, _owes, _drop_owed, reset) and the state file
// (_fresh_state, _state_for, _write_state). DeviceRestore is Core's IRestoreLink: Cloud (Net.Protocol) uses it without
// seeing this assembly.
// Not as in Godot:
// - THE LIVE SERVER (PLAN 2.6). The restore's calls (find, save, forget) leave this build only where ServerApi may
//   send a call: ServerConfig.MaySend (LiveWrites, a const false in every dev and test build, or a test server:
//   LW_SERVER_URL, read in the Editor and dotnet only; without it they ask ServerConfig.DeadUrl, a port of this
//   machine where every call fails as with no internet). Elsewhere nothing of the restore goes out and nothing waits
//   for it: begin_lookup ends at once with no copy, so the new key is never held. Its answer is "net" (the server was
//   not asked, as when it cannot be reached; ServerApi answers a call it may not send "net" too): settled keeps it for
//   the look before this account's first save in a build that may send it, where another account's copy found then
//   is taken as this phone's own from before the reinstall (judge: "take"), as after a look-up with no answer; "none"
//   would make it a second phone's ("shared": the restore off on this phone for good). tick looks at nothing (no keys
//   are made: no PBKDF2 for nothing); an owed forget stays owed; DELETE MY DATA's forget is signed and kept as with no
//   internet (done(false): the server was not told, the copy is never taken back here, and a build that may send asks
//   the server). The log says so once.
// - THE CARRY-OVER RULES (PLAN 2.5) for user://restore_state.json and user://restore_forget.owed, through SaveFiles as
//   the server's own files: read as Godot writes them (game.gd read_json: the file, else its .bak); a file that does
//   not read is quarantined once (CarryOver.Quarantine: a copy, "[LoneWolf] unreadable <file> <why>", a line in
//   GameState.Unreadable) and, in the migration window, what this run writes to it is kept for this run only (never
//   written over or deleted: the integrator's D2 writes in place only the server's money files); the keys a write does
//   not set are written back with it, but for an earlier build's, which Godot leaves out too (the state's "hold",
//   "free_of", "keep" and "from"; the owed file's "headers", read as one copy).
// - The data lane's rule 1 (Tools/ported_from/data.txt; GameState.ProfileToShare): no copy of the profile is filed
//   while GameState.ProfileReadOnly (_save_due is false and _save files no copy then): a read-only profile holds what
//   did not verify, or less than the player has. A copy is made of GameState.ProfileToShare(). The shared mark holds
//   nothing of the profile: it still goes.
// - The services are given (ServerApi as `server`, GameState as Game, IFileStore and IClock as Godot's files and Time,
//   ILog as print, IPlatform as OS and Engine), not reached as autoloads; DeviceRestore(id) has none: the keys and the
//   copy only (no call, no file, off unless a test gives the phone's id). A key derivation that ends without keys (an
//   exception: Godot's worker cannot) ends what waited for them as a call that failed: the first look-up with no copy
//   ("error"), a look or a save again SAVE_RETRY_MS later.
// - A PHONE WITH A WRONG DATE (Tools/ported_from/gap_small_tools.txt): DELETE MY DATA's forgets carry the server's time
//   (ForgetTime), and one refused for its time is signed again for the time the answer says (SignAgain); Godot's keep the
//   phone's, which the server refuses for half a day or for good.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server
{
    public sealed partial class DeviceRestore : IRestoreLink, IRestoreNotice
    {
        /// The state file's keys in _fresh_state's order (_state_for takes each one the file holds with its type).
        static readonly string[] StateKeys = { "id", "install", "was", "shared", "at", "sum", "took", "took_at", "keep_at" };

        /// An earlier build's state keys, which _state_for leaves out (git history of device_restore.gd: "hold",
        /// "free_of", "keep", "from"): a write of the state drops them; any other key the file holds goes back with it.
        static readonly string[] StateReplaced = { "hold", "free_of", "keep", "from" };

        /// An earlier build's single forget ({"path", "headers"}: read_owed reads it as one copy of its signer): a write
        /// of the forgets drops it.
        static readonly string[] OwedReplaced = { "headers" };

        /// The restore's calls stop takes out of the server's queue.
        static readonly string[] DropPaths = { FIND_PATH, SAVE_PATH };

        /// The log's line when the restore's calls may not leave this build (once per DeviceRestore).
        public const string LiveOffLine = "[LoneWolf] restore: live writes off in this build: no look-up, save or forget goes to the server";

        /// Time.get_ticks_msec() of a DeviceRestore with no clock: the ms since this class was first used.
        static readonly Stopwatch Started = Stopwatch.StartNew();

        readonly ServerApi server;              // (server) where the calls go; null: nowhere (the restore's calls are off)
        readonly GameState game;                // (Game) the profile a copy is made of and given to
        readonly IClock clock;                  // (Time) null: the system's
        readonly ILog log;                      // (print)
        readonly IPlatform platform;            // (OS, Engine) null: not a phone (phone_id "")
        readonly SaveFiles saves;               // (GameCode.read_json, write_json) with PLAN 2.5's carry-over rules

        /// (state_path) Where this phone keeps what it knows about its copy (tests use a file of their own).
        public string StatePath { get; set; } = STATE_PATH;

        /// (owed_path) Where DELETE MY DATA's forgets wait for the server's answer (tests use a file of their own).
        public string OwedPath { get; set; } = OWED_PATH;

        /// (lobby_only) Saves only with the lobby on screen (tests that have no lobby turn it off).
        public bool LobbyOnly { get; set; } = true;

        /// (answer) How this run's first look-up ended: "" (none yet), "off", "owed", "found", "gone" (a copy of an
        /// account deleted here), "shared", "newer", "old", "bad", "none", "net" (no answer; also: the restore's
        /// calls may not leave this build), "error" (any other answer).
        public string Answer { get; private set; } = "";

        /// (restored) This run's profile took a copy's progress.
        public bool Restored { get; private set; }

        /// (notice) WELCOME BACK still to be said (the login or the lobby, once: whoever says it sets it false).
        public bool Notice { get; set; }

        ICloudLink cloud;                       // (_cloud)
        string want = "";                       // (_want) what waits for the keys: "find", "check", "mark", "save", "shared"
        bool busy;                              // (_busy) a find or a save is out
        bool owedBusy;                          // (_owed_busy)
        bool looking;                           // (_looking) this run's first look-up is not over
        long lookupMs, lookupKeysMs;            // [Unity only] when it began and when its keys were there (ticks ms: LookupOver)
        GDict found = new GDict();              // (_found) the copy that look-up opened (its fields)
        GDict state = new GDict();              // (_state) what this phone keeps about its copy (StatePath), for state.id
        bool isChecked;                         // (_checked) this run's look before the first save is done ..
        bool waits;                             // (_waits) .. and it keeps a newer game's copy there for this run (no save)
        bool stopped;                           // (_stopped) DELETE MY DATA began: nothing more of this account goes out
        double t;                               // (_t)
        long retryMs;                           // (_retry_ms) nothing more before this (ticks ms)
        long owedMs;                            // (_owed_ms)
        GDict owed = new GDict();               // (_owed) OwedPath as this run knows it ({"copies", "gone"}; {} until read)
        readonly List<string> gone = new List<string>();     // (_gone) accounts DELETE MY DATA deleted in this run
        int gen;                                // (_gen) Stop and Reset make the answers of calls already out stale
        bool liveOffSaid;

        // ------------------------------------------------------------------ what the tests read and set (Godot's tests
        // read and set the script's own variables)

        internal GDict State { get => state; set => state = value ?? new GDict(); }
        internal bool Checked { get => isChecked; set => isChecked = value; }
        internal bool Waits { get => waits; set => waits = value; }
        internal bool Stopped => stopped;
        internal long RetryMs { get => retryMs; set => retryMs = value; }
        internal long OwedMs { get => owedMs; set => owedMs = value; }
        internal bool Looking => looking;

        // ------------------------------------------------------------------ the phone

        /// <summary>
        /// The id this phone's copy is made from (phone_id), "" where the restore is off: Android 8 or newer (an id per
        /// app signer: IPlatform.PerAppIds), an id that looks random (PlausibleId), not an emulator (LooksEmulated).
        /// `platform`: OS.get_unique_id() is IPlatform.UniqueId, the RAW ANDROID_ID (DeviceRestore.cs: THE KEYS);
        /// null: not a phone.
        /// </summary>
        public static string PhoneId(IPlatform platform)
        {
            if (platform == null || platform.OsName != "Android")
                return "";
            string id = GStr.ToLower(GStr.StripEdges(platform.UniqueId ?? ""));
            if (!PlausibleId(id) || LooksEmulated(platform.Model ?? "", platform.ArchitectureName ?? "") || !PerAppIds(platform))
                return "";
            return id;
        }

        /// Whether `id` looks like a per-app ANDROID_ID (plausible_id): 16 lowercase hex digits, not a value many phones
        /// share, not one digit or a short run of digits repeated.
        public static bool PlausibleId(string id)
        {
            id = id ?? "";
            if (GStr.Length(id) != 16 || Has(GENERIC_IDS, id))
                return false;
            foreach (char ch in id)
            {
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f')))
                    return false;
            }
            foreach (int n in new[] { 1, 2, 4, 8 })
            {
                string part = id.Substring(0, n);           // (16 ASCII hex digits here: left(n))
                string repeated = "";
                for (int i = 0; i < 16 / n; i++)
                    repeated += part;
                if (id == repeated)
                    return false;
            }
            return true;
        }

        /// Whether the model name or the engine's processor says emulator (looks_emulated: the game ships ARM code for
        /// phones; an x86 build is the CI emulator's). `arch`: IPlatform.ArchitectureName (Engine.get_architecture_name).
        public static bool LooksEmulated(string model, string arch)
        {
            if ((arch ?? "").StartsWith("x86", StringComparison.Ordinal))
                return true;
            string m = GStr.ToLower(model ?? "");
            foreach (string word in EMULATOR_MODELS)
            {
                if (m.Contains(word))
                    return true;
            }
            return false;
        }

        /// Whether the phone gives each app signer its own id (per_app_ids): Android 8 (API 26) or newer, which
        /// IPlatform.PerAppIds tells as Godot's did (PackageManager.canRequestPackageInstalls); false off Android.
        public static bool PerAppIds(IPlatform platform) => platform != null && platform.PerAppIds();

        /// Whether the restore is on (enabled: asks the phone once; the log says which on a phone).
        public bool Enabled()
        {
            if (Device == "?")
            {
                Device = PhoneId(platform);
                if (platform != null && platform.OsName == "Android")
                    log?.Print("[LoneWolf] restore " + (Device != "" ? "on" : "off"));
            }
            return Device != "";
        }

        // ------------------------------------------------------------------ apply and judge

        /// <summary>
        /// (apply) Takes a copy's progress into `profile`: the counts added to what this install made before the copy
        /// came (nothing, on a first run), and with `look` (a profile not made yet: the login's) the name, the outfit,
        /// the profile picture and the name card too (each only when this game knows it: game.CleanName, the outfits of
        /// CharacterModel.bundle_info, game.AvatarIds, GameState.BANNERS). A profile whose counts all reach the copy's
        /// already holds its progress (counts only grow) and keeps its own counts. Godot's is static and reads the Game
        /// autoload; here the GameState is given (needed for the look only).
        /// </summary>
        public static void Apply(GDict fields, GDict profile, GameState game, bool look = true)
        {
            fields = fields ?? new GDict();
            if (profile == null)
                return;
            if (look)
            {
                if (game == null)
                    throw new ArgumentNullException(nameof(game), "DeviceRestore.Apply: the look needs the GameState (Game.clean_name, Game.avatar_ids)");
                string n = game.CleanName(GV.Str(fields.Get("name", "")));
                if (n != "")
                {
                    profile["name"] = n;
                    profile["name_set"] = true;
                }
                profile["bundle"] = SaveTables.BundleInfoId(GV.Str(fields.Get("outfit", "")));
                string avatar = GV.Str(fields.Get("avatar", ""));
                if (game.AvatarIds().Contains(avatar))
                    profile["avatar"] = avatar;
                string banner = GV.Str(fields.Get("banner", ""));
                if (GameState.BANNERS.Contains(banner))
                    profile["banner"] = banner;
                profile["guest_ok"] = true;
            }
            bool holdsCopy = true;
            foreach (string k in CountKeys)
                holdsCopy = holdsCopy && Count(profile.Get(COUNTS[k])) >= Count(fields.Get(k));
            foreach (string k in CountKeys)
            {
                if (!holdsCopy)
                    profile[COUNTS[k]] = Math.Min(Count(profile.Get(COUNTS[k])) + Count(fields.Get(k)), COUNTER_MAX);
            }
        }

        /// IRestoreLink.Apply (Cloud's _settle_identity): Apply with this restore's GameState (Services' when it was
        /// not given one, as Godot's apply reaches the Game autoload).
        public void Apply(GDict fields, GDict profile, bool look = true) => Apply(fields, profile, Game(), look);

        GameState Game() => game ?? (Services.TryGet(out GameState registered) ? registered : null);

        /// <summary>
        /// (judge) What the look before a run's first save does with another install's copy it found (`c`, opened;
        /// `st` this account's state, `myId` its id): "save" over it (this account's own, or the copy this profile
        /// took, not saved again since), "take" its progress first (another account's copy before this key saved here,
        /// where the first look-up could not see: no answer, or an error), else "shared": another phone on this id
        /// (its copy turned up where this phone saw none, or after this key saved here, or the copy this profile took
        /// was saved again since).
        /// </summary>
        public static string Judge(GDict c, GDict st, string myId)
        {
            c = c ?? new GDict();
            st = st ?? new GDict();
            if (GV.Str(c.Get("id", "")) == myId)
                return "save";
            string took = GV.Str(st.Get("took", ""));
            if (took != "" && GV.Str(c.Get("install", "")) == took)
                return GV.Int(c.Get("at", 0L)) <= GV.Int(st.Get("took_at", 0L)) ? "save" : "shared";
            if (GV.Int(st.Get("at", 0L)) <= 0 && took == "" && Has(TAKE_LATER, GV.Str(st.Get("was", ""))))
                return "take";
            return "shared";
        }

        /// (_now_ms) The wall clock in ms (Cloud.unix_ms(): IClock.UnixMs; the system's without a clock).
        internal long NowMs() => clock != null ? clock.UnixMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// Time.get_ticks_msec(): IClock.TicksMs (without a clock, the ms since this class was first used).
        long Ticks() => clock != null ? clock.TicksMs : Started.ElapsedMilliseconds;

        // ------------------------------------------------------------------ the run

        /// Whether the restore's calls may leave this build (PLAN 2.6): ServerApi's own gate, ServerConfig.MaySend, for
        /// the server ServerApi talks to (all three are POSTs). No ServerApi: none.
        bool CallsOn() => server != null && ServerConfig.MaySend("POST", FIND_PATH, ServerApi.BaseUrl());

        /// The calls are off (CallsOn false): the log says so once.
        void SayLiveOff()
        {
            if (liveOffSaid)
                return;
            liveOffSaid = true;
            log?.Print(LiveOffLine);
        }

        /// <summary>
        /// (begin_lookup) A first run (no key yet): looks for this phone's copy while Cloud makes the new key; Busy()
        /// until the look-up is over, then TakeCopy() has what it found. A forget still owed goes first, instead. Where
        /// the calls may not leave this build, it ends at once with no copy ("net": the file's header says why).
        /// </summary>
        public void BeginLookup(ICloudLink cloud)
        {
            this.cloud = cloud;
            found = new GDict();
            Answer = "off";
            if (looking || !Enabled())
                return;
            if (Owes())
            {
                Answer = "owed";                // (a deleted account never comes back: no look-up before its forget went)
                SendOwed();
                return;
            }
            if (!CallsOn())
            {
                Answer = "net";                 // (nothing asked: nothing found, and the new key is not held)
                SayLiveOff();
                return;
            }
            Answer = "";
            looking = true;
            lookupMs = lookupKeysMs = Ticks();
            Need("find");
        }

        /// [Unity only] This run's first look-up is over with `answer`; the log says how long it took (LookupLine).
        void LookupOver(string answer)
        {
            looking = false;
            Answer = answer;
            log?.Print(LookupLine(answer, lookupKeysMs - lookupMs, Ticks() - lookupKeysMs));
        }

        /// [Unity only] The log's line of a first look-up that ended with `answer`: the seconds its keys (PBKDF2 on the
        /// worker) and the server took, which a new player's ID waited for (Cloud settles the new key after it). Nothing
        /// else: no id, no key, nothing of a copy.
        internal static string LookupLine(string answer, long keysMs, long serverMs) => "[LoneWolf] restore look-up over in "
            + Seconds(keysMs + serverMs) + " s (keys " + Seconds(keysMs) + " s, the server " + Seconds(serverMs) + " s): " + answer;

        static string Seconds(long ms) => (ms / 1000.0).ToString("0.00", CultureInfo.InvariantCulture);

        /// (busy) Whether this run's first look-up is still going (Cloud waits for it before it uses the new key).
        public bool Busy() => looking;

        /// (take_copy) The copy the look-up opened, once ({} when there is none).
        public GDict TakeCopy()
        {
            GDict f = found;
            found = new GDict();
            return f;
        }

        /// <summary>
        /// (settled) This phone's account is settled: the new key's `id`, whose profile took the progress of `copy`
        /// (the copy the look-up opened; null or {}: none). What the look-up said is kept for that key (`was`): the look
        /// before its first save reads it (judge).
        /// </summary>
        public void Settled(string id, GDict copy = null)
        {
            if (!Enabled() || Answer == "off")
                return;
            state = FreshState(id);
            state["was"] = Answer;
            state["shared"] = Answer == "shared";
            if (Answer == "newer")
                state["keep_at"] = NowMs();
            if (copy != null && !copy.IsEmpty())
            {
                state["took"] = GV.Str(copy.Get("install", ""));
                state["took_at"] = GV.Int(copy.Get("at", 0L));
                Restored = true;
                Notice = true;
                log?.Print("[LoneWolf] restore found");
            }
            WriteState();
        }

        /// <summary>
        /// (tick) Called every frame by Cloud: the key derivation's end at once, the rest every TICK_S: an owed forget,
        /// then this account's look and save (only with the server's hello answered, the lobby on screen and no match;
        /// nothing while the restore's calls may not leave this build).
        /// </summary>
        public void Tick(double delta, ICloudLink cloud)
        {
            bool deriving = Deriving;
            if (TakeDerived())
                Go();
            else if (deriving && !Deriving)
                DeriveFailed();
            t -= delta;
            if (t > 0.0 || Device == "")
                return;
            t = TICK_S;
            this.cloud = cloud;
            if (Deriving || looking || !Enabled() || !CallsOn())
                return;
            long now = Ticks();
            if (Owes() && now >= owedMs && !owedBusy)
                SendOwed();
            if (stopped || busy || now < retryMs || cloud == null || !cloud.HasIdentity() || (LobbyOnly && !LobbyShown())
                || cloud.InMatchNow())
                return;
            GDict st = StateFor(cloud.MyId);
            if (IsTrue(st.Get("shared")))
            {
                if (!isChecked && MaySave())
                    Need("mark");               // (once a run: the mark again where the other phone's save replaced it)
            }
            else if (!waits && SaveDue(st))
                Need(isChecked ? "save" : "check");
        }

        /// A key derivation that ended without keys (TakeDerived: an exception) ends what waited for them as a call that
        /// failed: this run's first look-up with no copy ("error": it could not see what is filed), anything else again
        /// SAVE_RETRY_MS later. The next Need begins a derivation again.
        void DeriveFailed()
        {
            want = "";
            if (looking)
            {
                lookupKeysMs = Ticks();
                LookupOver("error");
                found = new GDict();
                return;
            }
            retryMs = Ticks() + SAVE_RETRY_MS;
        }

        /// <summary>
        /// (_save_due) Whether a save is due: the server's hello answered for this account, the restore not shared
        /// here, the profile one that may be filed (not GameState.ProfileReadOnly: the file's header), and the copy
        /// never saved, changed (SAVE_GAP_MS after the last) or REFRESH_MS old.
        /// </summary>
        bool SaveDue(GDict st)
        {
            if (IsTrue(st.Get("shared")) || !MaySave() || !ProfileFileable())
                return false;
            long at = GV.Int(st.Get("at", 0L));
            long wall = NowMs();
            if (at <= 0)
                return true;
            GDict f = FieldsOf(game.ProfileToShare(), "", "", 0);
            return wall - at >= REFRESH_MS || (SumOf(f) != GV.Str(st.Get("sum", "")) && wall - at >= SAVE_GAP_MS);
        }

        /// Whether a copy of the profile may be filed (the data lane's rule 1): a GameState whose profile is not
        /// read-only.
        bool ProfileFileable() => game != null && !game.ProfileReadOnly;

        /// (_may_save) Whether this account may file anything: the server's hello answered it, and it is open.
        bool MaySave()
        {
            return server != null && server.HelloOk && !server.Closed && !server.Full && cloud != null && cloud.HasIdentity();
        }

        /// (_lobby_shown) The lobby is the scene on screen (ISceneFlow, as ServerApi's).
        static bool LobbyShown() => Services.TryGet(out ISceneFlow flow) && flow.Current == SceneNames.Lobby;

        /// (_need) Something needs the keys: now, or once the worker thread made them (BeginDerive; Tick takes them).
        void Need(string what)
        {
            want = what;
            if (keys != null)
                Go();
            else
                BeginDerive();
        }

        /// (_go) What waited for the keys. (Every way here passed CallsOn: `server` is there, and ServerApi's own gate
        /// answers "net" to a call that may not leave.)
        void Go()
        {
            string what = want;
            want = "";
            switch (what)
            {
                case "find":
                case "check":
                case "mark":
                    busy = true;
                    if (looking)
                        lookupKeysMs = Ticks();
                    int asked = gen;
                    server.Request("POST", FIND_PATH, new GDict { ["dev"] = keys.Dev }, r => OnFind(r.Ok, r.Data, r.Err, what, asked));
                    break;
                case "save":
                    Save(false);
                    break;
                case "shared":
                    Save(true);
                    break;
            }
        }

        /// (_on_find) A find's answer: the first run's look-up, the look before a save, or the look of a phone that
        /// filed the shared mark.
        void OnFind(bool ok, GDict data, string err, string what, int asked)
        {
            if (asked != gen)
                return;                         // (asked before DELETE MY DATA)
            busy = false;
            GDict got = Read(ok, data, err);
            string said = GV.Str(got["answer"]);
            var fields = (GDict)got["fields"];
            if (looking)
            {
                LookupOver(said);
                found = said == "found" ? fields : new GDict();
                return;
            }
            if (cloud == null || !cloud.HasIdentity())
                return;
            GDict st = StateFor(cloud.MyId);
            if (what == "mark")
            {
                switch (said)
                {
                    case "shared":
                    case "newer":
                        isChecked = true;
                        break;
                    case "found":
                    case "none":
                    case "bad":
                    case "old":
                    case "gone":
                        isChecked = true;
                        Need("shared");         // (the other phone's save replaced it, or nothing is there)
                        break;
                    default:
                        retryMs = Ticks() + SAVE_RETRY_MS;
                        break;
                }
                return;
            }
            // The look before this run's first save.
            switch (said)
            {
                case "none":
                case "bad":
                case "old":
                case "gone":
                    isChecked = true;
                    Need("save");
                    break;
                case "found":
                    isChecked = true;
                    switch (Judge(fields, st, cloud.MyId))
                    {
                        case "save":
                            Need("save");
                            break;
                        case "take":
                            TakeLate(fields, st);
                            Need("save");
                            break;
                        default:
                            Need("shared");     // (another phone on this id)
                            break;
                    }
                    break;
                case "shared":
                    isChecked = true;
                    st["shared"] = true;
                    WriteState();
                    break;
                case "newer":
                    isChecked = true;
                    if (GV.Int(st.Get("keep_at", 0L)) <= 0)
                    {
                        st["keep_at"] = NowMs();
                        WriteState();
                    }
                    if (NowMs() - GV.Int(st.Get("keep_at", 0L)) >= KEEP_NEWER_MS)
                        Need("save");
                    else
                        waits = true;           // (kept for this run; looked at again in the next)
                    break;
                default:
                    retryMs = Ticks() + SAVE_RETRY_MS;
                    break;
            }
        }

        /// (_take_late) Another account's copy that the first look-up could not see: its progress joins this profile
        /// now (the counts, and the name and the look of whichever has played more: GameState.PlayedMore, as in Cloud's
        /// SettleIdentity), WELCOME BACK.
        void TakeLate(GDict fields, GDict st)
        {
            Apply(fields, game.Profile, game, GameState.PlayedMore(fields, game.Profile));
            game.SaveProfile();
            st["took"] = GV.Str(fields.Get("install", ""));
            st["took_at"] = GV.Int(fields.Get("at", 0L));
            WriteState();
            Restored = true;
            Notice = true;
            log?.Print("[LoneWolf] restore found");
            cloud.ProgressBack();
        }

        /// <summary>
        /// (_read) How a find ended: {"answer", "fields"}: "found" (a copy that opens), "gone" (one of an account DELETE
        /// MY DATA deleted here), "shared" (the mark of an id two phones share), "newer" (a newer game's copy), "old"
        /// (older than MAX_AGE_MS), "bad" (does not open with this phone's keys), "none" (no copy), "net" (no answer),
        /// "error" (anything else); "fields" the copy's for "found", else {}.
        /// </summary>
        GDict Read(bool ok, GDict data, string err)
        {
            if (!ok)
                return Said(err == "none" ? "none" : (err == "net" || err == ServerApi.DAY_CAP_ERR ? "net" : "error"));
            GDict opened = OpenBlob(data != null && data.Get("blob") is string blob ? blob : "", keys);
            if (GV.Str(opened["err"]) != "")
                return Said(GV.Str(opened["err"]));
            var fields = (GDict)opened["fields"];
            if (fields.Has("shared"))
                return Said("shared");
            if (NowMs() - GV.Int(fields["at"]) > MAX_AGE_MS)
                return Said("old");
            if (GoneIds().Contains(GV.Str(fields["id"])))
                return Said("gone");
            return new GDict { ["answer"] = "found", ["fields"] = fields };
        }

        static GDict Said(string answer) => new GDict { ["answer"] = answer, ["fields"] = new GDict() };

        /// <summary>
        /// (_save) Saves this account's copy (or, shared, the mark that this id is shared, after which nothing more is
        /// saved here). Once the server took it, no copy of an account deleted here is left under this phone's look-up
        /// id: the kept forgets go. A profile that may not be filed (ProfileFileable) gets no copy.
        /// </summary>
        void Save(bool shared)
        {
            string id = cloud.MyId;
            GDict st = StateFor(id);
            if (!shared && !ProfileFileable())
                return;                         // (the data lane's rule 1)
            GDict f = shared
                ? new GDict { ["shared"] = true, ["at"] = NowMs() }
                : FieldsOf(game.ProfileToShare(), id, GV.Str(st.Get("install", "")), NowMs());
            string blob = Seal(f, keys);
            if (shared)
            {
                st["shared"] = true;            // (whatever the server says: never again here)
                WriteState();
                log?.Print("[LoneWolf] restore shared");
            }
            if (GStr.Length(blob) > BLOB_MAX)
                return;
            busy = true;
            int asked = gen;
            server.Request("POST", SAVE_PATH, new GDict { ["dev"] = keys.Dev, ["blob"] = blob }, r =>
            {
                if (asked != gen)
                    return;
                busy = false;
                if (!r.Ok)
                {
                    retryMs = Ticks() + SAVE_RETRY_MS;
                    return;
                }
                DropOwed();
                if (shared || cloud == null || cloud.MyId != id)
                    return;
                GDict nowSt = StateFor(id);
                nowSt["at"] = GV.Int(f["at"]);
                nowSt["sum"] = SumOf(f);
                WriteState();
            });
        }

        // ------------------------------------------------------------------ DELETE MY DATA

        /// (stop) DELETE MY DATA's start: nothing more of this account goes out (no look-up, no save; those waiting in
        /// the server's queue are dropped) until Reset().
        public void Stop()
        {
            stopped = true;
            gen++;
            busy = false;
            want = "";
            server?.DropQueued(DropPaths);
        }

        /// <summary>
        /// (forget) DELETE MY DATA, before the key goes: stops the restore, then asks the server to delete this
        /// account's copy. FORGET_COPIES forgets are signed now, the first for a time FORGET_AHEAD_MS after the newest
        /// call signed so far (so no save signed before it is taken after it) and each next one a second later, and
        /// kept (OwedPath) with this account's id until the server answers; the first goes now. done(told) once:
        /// whether the server deleted the copy (or holds none it could give out); false when it did not say so (it is
        /// asked again later, and the copy is never taken here). Where the restore's calls may not leave this build the
        /// forgets are kept as with no internet: done(false). [Unity only] On a phone whose date is wrong they carry the
        /// server's time (ForgetTime, SignAgain), as ServerApi's own calls do there.
        /// </summary>
        public void Forget(ICloudLink cloud, Action<bool> done)
        {
            Stop();
            if (!Enabled() || cloud == null || !cloud.HasIdentity())
            {
                done?.Invoke(true);             // (no restore here, or no key: nothing filed)
                return;
            }
            string id = cloud.MyId;
            List<object> copies = SignForgets(cloud, ForgetTime());
            GDict owedNow = OwedNow();
            var goneNow = new List<object>((List<object>)owedNow["gone"]);
            goneNow.Remove(id);
            goneNow.Add(id);
            while (goneNow.Count > GONE_MAX)
                goneNow.RemoveAt(0);
            if (!gone.Contains(id))
                gone.Add(id);
            copies.AddRange((List<object>)owedNow["copies"]);
            WriteOwed(copies, goneNow);         // (this account's first; a full phone: sent all the same, not again later)
            owedBusy = false;                   // (an older account's forget still out: this one queues behind it)
            SendForget(done, cloud);
        }

        /// FORGET_COPIES forgets signed now, the first FORGET_AHEAD_MS after `ts` and each next one a second later.
        static List<object> SignForgets(ICloudLink cloud, long ts)
        {
            string body = GodotJson.Stringify(new GDict());
            var copies = new List<object>();
            for (long k = 0; k < FORGET_COPIES; k++)
                copies.Add(new List<object>(ServerApi.SignedHeaders(cloud, "POST", FORGET_PATH, body, ts + FORGET_AHEAD_MS + k * 1000)));
            return copies;
        }

        /// How far ahead of its own clock the server takes a call's time (server/src/config.js TS_AHEAD: 409 "clock" past it).
        const long DATE_OFF_MS = 12 * 3600 * 1000;

        /// The time DELETE MY DATA's forgets follow: now, and the newest call signed so far. Now is the phone's own while the
        /// server takes its date, as for every other call (a forget for the server's earlier time could be older than one of
        /// them), and the server's once it is wrong (ServerOffset: every answer says it); a call signed for a time the server
        /// takes from nobody was never taken.
        long ForgetTime()
        {
            long now = NowMs();
            if (server == null)
                return now;
            if (Math.Abs(server.ServerOffset) > DATE_OFF_MS)
                now += server.ServerOffset;
            long last = server.LastTs();
            return last > now + DATE_OFF_MS ? now : Math.Max(now, last + 1);
        }

        /// <summary>
        /// [Unity only] A forget refused for its time while the key that signed it is still here: this phone's date is ahead
        /// (409 "clock"), or behind ("ts": the account's last call is newer than every copy kept). The answer says the
        /// server's time, so that account's forgets are signed again for it, in place of the refused ones: whether they
        /// were. (Godot asks again a minute later for the same time, until the server takes it: half a day, or never.)
        /// </summary>
        bool SignAgain(ICloudLink cloud, List<object> sent, ServerReply r)
        {
            string id = Signer(sent);
            object now = r.Data.Get("now"), last = r.Data.Get("last");
            if (!cloud.HasIdentity() || cloud.MyId != id || !GV.IsNum(now))
                return false;
            GDict owedNow = OwedNow();
            var kept = (List<object>)owedNow["copies"];
            long ts = GV.Int(now);
            if (r.Err == "ts")
            {
                long taken = GV.IsNum(last) ? GV.Int(last) : 0;
                if (taken <= 0 || kept.Exists(h => Signer(h) == id && TimeOf(h) > taken))
                    return false;                   // (the next copy is newer: sent as it is)
                ts = Math.Max(ts, taken + 1);
            }
            List<object> copies = SignForgets(cloud, ts);
            copies.AddRange(kept.FindAll(h => Signer(h) != id));
            WriteOwed(copies, new List<object>((List<object>)owedNow["gone"]));
            return true;
        }

        /// (send_owed) Sends the first forget DELETE MY DATA left (OwedPath), as it was signed: the key that signed it
        /// is gone.
        public void SendOwed() => SendForget(null, null);

        /// (_send_forget) done(told) as Forget's (null: nobody waits). Nothing goes while one is out, none is owed, or
        /// the restore's calls may not leave this build: done(false). `cloud`: the key that signed it, for a time the server
        /// refuses (SignAgain: once for each reason, as ServerApi's own calls); null: it goes as it is.
        void SendForget(Action<bool> done, ICloudLink cloud, bool clockAgain = false, bool tsAgain = false)
        {
            var copies = (List<object>)OwedNow()["copies"];
            if (owedBusy || copies.Count == 0 || !CallsOn())
            {
                if (copies.Count > 0 && !CallsOn())
                    SayLiveOff();
                done?.Invoke(false);
                return;
            }
            owedBusy = true;
            var sent = (List<object>)copies[0];
            server.RequestSigned(FORGET_PATH, Texts(sent), r =>
            {
                owedBusy = false;
                bool clock = r.Err == "clock" && !clockAgain, ts = r.Err == "ts" && !tsAgain;
                if (cloud != null && (clock || ts) && SignAgain(cloud, sent, r))
                {
                    SendForget(done, cloud, clockAgain || clock, tsAgain || ts);
                    return;
                }
                string next = ForgetAnswered(sent, r.Err);
                if (next == "again")
                    SendForget(done, cloud, clockAgain, tsAgain);
                else
                    done?.Invoke(next == "told");
            });
        }

        /// <summary>
        /// (_forget_answered) What the server's answer to a forget (`sent`: the copy it was) changes, and what comes
        /// next: "told" (deleted, or nothing there that could be found again: that account's forgets go), "again" (its
        /// time was not newer than one the server took: the next copy, now), else "later": the server's rate limit took
        /// its time (the next copy, OWED_RETRY_MS later); refused for good (blocked, a bad signature: no more asking;
        /// the next account's save replaces the copy); anything else (no answer, a server error) the same copy
        /// OWED_RETRY_MS later. The account's id stays in `gone` either way.
        /// </summary>
        string ForgetAnswered(List<object> sent, string err)
        {
            string who = Signer(sent);
            if (who != "" && !gone.Contains(who))
                gone.Add(who);
            GDict owedNow = OwedNow();
            var copies = new List<object>((List<object>)owedNow["copies"]);
            var goneNow = new List<object>((List<object>)owedNow["gone"]);
            string next = "later";
            if (Has(FORGET_DONE, err ?? ""))
            {
                copies = copies.FindAll(h => Signer(h) != who);
                goneNow.Remove(who);
                next = "told";
            }
            else if (copies.Count > 0 && SameCopy(copies[0], sent))
            {
                switch (err)
                {
                    case "ts":
                        copies.RemoveAt(0);
                        next = copies.Count > 0 && Signer(copies[0]) == who ? "again" : "later";
                        break;
                    case "slow":
                        copies.RemoveAt(0);
                        owedMs = Ticks() + OWED_RETRY_MS;
                        break;
                    case "blocked":
                    case "sig":
                    case "bad":
                        copies = copies.FindAll(h => Signer(h) != who);
                        break;
                    default:
                        owedMs = Ticks() + OWED_RETRY_MS;
                        break;
                }
            }
            else
                return "later";                 // (an answer to a copy this phone moved on from, or none kept)
            WriteOwed(copies, goneNow);
            return next;
        }

        /// (_signer) The account id a signed request's headers name (X-WA-Id), "" when there is none.
        internal static string Signer(object headers) => Header(headers, "X-WA-Id: ");

        /// The time a signed request's headers name (X-WA-Ts), 0 when there is none.
        static long TimeOf(object headers) =>
            long.TryParse(Header(headers, "X-WA-Ts: "), NumberStyles.None, CultureInfo.InvariantCulture, out long ts) ? ts : 0;

        static string Header(object headers, string name)
        {
            if (headers is IEnumerable list && !(headers is string) && !(headers is GDict))
            {
                foreach (object h in list)
                {
                    if (h is string s && s.StartsWith(name, StringComparison.Ordinal))
                        return s.Substring(name.Length);
                }
            }
            return "";
        }

        /// Godot's `copies[0] == sent`: two copies with the same headers (Array ==, element by element).
        static bool SameCopy(object a, List<object> b)
        {
            if (!(a is List<object> x) || x.Count != b.Count)
                return false;
            for (int i = 0; i < x.Count; i++)
            {
                if (!(x[i] is string s) || !(b[i] is string u) || s != u)
                    return false;
            }
            return true;
        }

        /// A kept copy's headers (four texts: ReadOwed keeps no other).
        static string[] Texts(List<object> headers)
        {
            var texts = new string[headers.Count];
            for (int i = 0; i < texts.Length; i++)
                texts[i] = headers[i] as string ?? "";
            return texts;
        }

        /// <summary>
        /// (_owed_now) What OwedPath holds: {"copies": [the headers of each signed forget], "gone": [deleted account
        /// ids]}, read once a run (then kept here: a full phone that could not write it still sends what it holds).
        /// </summary>
        GDict OwedNow()
        {
            if (owed.IsEmpty())
                owed = ReadOwed(OwedPath);
            return owed;
        }

        /// <summary>
        /// (read_owed) What a forgets file holds ({"path", "copies", "gone"}): {"copies", "gone"} with only copies of
        /// four texts whose X-WA-Id is a player ID, and only player IDs, each once; none, or not one this game wrote
        /// ("path" not FORGET_PATH): no copies, no ids. An earlier build's single forget ({"path", "headers"}) reads as
        /// one copy of its signer. Godot's is static; here it reads through this restore's files (SaveFiles: the
        /// carry-over rules).
        /// </summary>
        internal GDict ReadOwed(string path)
        {
            GDict d = saves.Read(path);
            if (GV.Str(d.Get("path", "")) != FORGET_PATH)
                return new GDict { ["copies"] = new List<object>(), ["gone"] = new List<object>() };
            object old = d.Get("headers");
            object raw = d.Has("copies") ? d["copies"] : (old != null ? new List<object> { old } : new List<object>());
            var copies = new List<object>();
            if (raw is List<object> rawList)
            {
                foreach (object h in rawList)
                {
                    if (h is List<object> hs && hs.Count == 4 && hs.TrueForAll(x => x is string) && SaveTables.IsIdText(Signer(hs)))
                        copies.Add(hs);
                }
            }
            object ids = d.Has("gone") ? d["gone"] : (old != null ? new List<object> { Signer(old) } : new List<object>());
            var goneNow = new List<object>();
            if (ids is List<object> idList)
            {
                foreach (object id in idList)
                {
                    if (id is string s && SaveTables.IsIdText(s) && !goneNow.Contains(s))
                        goneNow.Add(s);
                }
            }
            return new GDict { ["copies"] = copies, ["gone"] = goneNow };
        }

        /// (_write_owed) The forgets and the deleted accounts kept (OwedPath: {"path", "copies", "gone"}); none of
        /// either: the file goes.
        internal void WriteOwed(List<object> copies, List<object> goneNow)
        {
            if (copies.Count == 0 && goneNow.Count == 0)
            {
                DropOwed();
                return;
            }
            owed = new GDict { ["copies"] = copies, ["gone"] = goneNow };
            saves.Write(OwedPath, new GDict { ["path"] = FORGET_PATH, ["copies"] = copies, ["gone"] = goneNow }, replaced: OwedReplaced);
        }

        /// (gone_ids) The accounts DELETE MY DATA deleted here whose copies are never taken: this run's and the ones
        /// OwedPath keeps.
        public List<string> GoneIds()
        {
            var ids = new List<string>(gone);
            foreach (object id in (List<object>)OwedNow()["gone"])
            {
                if (id is string s && !ids.Contains(s))
                    ids.Add(s);
            }
            return ids;
        }

        /// (_owes) Whether a forget is owed.
        bool Owes() => ((List<object>)OwedNow()["copies"]).Count > 0;

        /// (_drop_owed) No forget owed: OwedPath, its .bak and its .tmp go (a read-only one stays: SaveFiles).
        void DropOwed()
        {
            owed = new GDict { ["copies"] = new List<object>(), ["gone"] = new List<object>() };
            saves.Drop(OwedPath);
        }

        /// <summary>
        /// (reset) This run forgets everything it knew (DELETE MY DATA: the files go with erase_files), but for the
        /// forgets it owes and the accounts deleted in it (never taken back in this run). A key derivation still
        /// running is waited for and dropped; the keys already made stay (the phone's, not the account's).
        /// </summary>
        public void Reset()
        {
            DropDerive();
            gen++;
            busy = false;
            owedBusy = false;                   // (a forget still queued was dropped with the server's queue: sent again)
            want = "";
            looking = false;
            found = new GDict();
            state = new GDict();
            isChecked = false;
            waits = false;
            stopped = false;
            retryMs = 0;
            owedMs = 0;
            Answer = "";
            Restored = false;
            Notice = false;
        }

        // ------------------------------------------------------------------ the state file

        /// <summary>
        /// (_fresh_state) What this phone keeps about the copy of account `id`: `install` (this install's random id),
        /// `was` (the first look-up's answer), `shared`, `at` and `sum` (the last save: when, of what), `took` and
        /// `took_at` (the install and the time of the copy whose progress this profile took), `keep_at` (when a newer
        /// game's copy was first seen there).
        /// </summary>
        static GDict FreshState(string id)
        {
            return new GDict
            {
                ["id"] = id ?? "",
                ["install"] = GStr.HexEncode(GCrypto.GenerateRandomBytes(16)),
                ["was"] = "",
                ["shared"] = false,
                ["at"] = 0L,
                ["sum"] = "",
                ["took"] = "",
                ["took_at"] = 0L,
                ["keep_at"] = 0L,
            };
        }

        /// (_state_for) What this phone keeps about the copy of account `id` (read once; a fresh one for another id;
        /// each value the file holds with its type, the times as whole numbers; the keys of an earlier build that are
        /// not kept now are left out).
        internal GDict StateFor(string id)
        {
            if (GV.Str(state.Get("id", "")) == id)
                return state;
            GDict st = saves.Read(StatePath);
            GDict fresh = FreshState(id);
            if (GV.Str(st.Get("id", "")) != id)
            {
                state = fresh;
                return state;
            }
            foreach (string k in StateKeys)
            {
                object v = st.Get(k);
                if (GV.TypeOf(v) == GV.TypeOf(fresh[k]) || (GV.IsNum(v) && GV.IsNum(fresh[k])))
                    fresh[k] = v;
            }
            foreach (string k in new[] { "at", "took_at", "keep_at" })
                fresh[k] = GV.Int(fresh[k]);
            state = fresh;
            return state;
        }

        /// (_write_state) StatePath with what this phone keeps (the file's other keys back with it, but an earlier
        /// build's: StateReplaced).
        internal void WriteState()
        {
            if (!state.IsEmpty())
                saves.Write(StatePath, state, replaced: StateReplaced);
        }

        // ------------------------------------------------------------------ helpers

        /// `s in list` (ordinal).
        static bool Has(IReadOnlyList<string> list, string s)
        {
            foreach (string x in list)
            {
                if (x == s)
                    return true;
            }
            return false;
        }

        /// bool(v) of a state's flag (a bool: _state_for keeps its type).
        static bool IsTrue(object v) => v is bool b && b;
    }
}
