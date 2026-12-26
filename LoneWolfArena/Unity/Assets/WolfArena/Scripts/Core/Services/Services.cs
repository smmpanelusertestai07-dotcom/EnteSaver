// CONTRACT (committed verbatim in core's pre-branch commit, PLAN 6; then owned by the foundation lane):
// Assets/WolfArena/Scripts/Core/Services/Services.cs
// The game's services (Godot's autoloads and engine singletons) behind interfaces, so engine-free code runs
// under dotnet with fakes and the App wires the real ones. Lifetimes: every service lives as long as the app
// (registered once by WolfArena.App.AppRoot at start, in the order of AppRoot's partial Register* steps);
// scene objects (arena, HUD, lobby pages) are never services.
using System;
using System.Collections.Generic;

namespace WolfArena.Core
{
    public static class Services
    {
        static readonly Dictionary<Type, object> All = new Dictionary<Type, object>();

        public static void Register<T>(T impl) where T : class
        {
            if (impl == null) throw new ArgumentNullException(nameof(impl));
            All[typeof(T)] = impl;
        }

        public static T Get<T>() where T : class
        {
            if (All.TryGetValue(typeof(T), out var found)) return (T)found;
            throw new InvalidOperationException("WolfArena service not registered: " + typeof(T).Name);
        }

        public static bool TryGet<T>(out T impl) where T : class
        {
            impl = All.TryGetValue(typeof(T), out var found) ? (T)found : null;
            return impl != null;
        }

        public static void Reset() => All.Clear();   // tests only
    }

    /// Time.get_ticks_msec / get_ticks_usec / get_unix_time_from_system; Cloud.unix_ms() = UnixMs.
    public interface IClock
    {
        long TicksMs { get; }
        long TicksUs { get; }
        double UnixTime { get; }
        long UnixMs { get; }
    }

    /// print / push_warning / push_error. Android log lines keep the Godot text exactly ("[LoneWolf] ...",
    /// design/INTERFACES.txt "Android log lines"): tools read them.
    public interface ILog
    {
        void Print(string line);
        void Warn(string line);
        void Error(string line);
    }

    /// user:// files. On Android Root is Context.getFilesDir() (where the Godot app kept user://), NOT
    /// Application.persistentDataPath. Each Godot script's own .tmp / .bak steps are ported with these.
    /// THE CONTRACT, which the game's store (the data lane's WolfArena.App.FileStore) and the tests' fake
    /// (WolfArena.Core.Tests.MemoryFileStore) both keep, checked by WolfArena.Core.Tests.FileStoreContract:
    ///   - A path is a user:// path: '\' reads as '/', and empty and "." parts are dropped ("user://a//b.json" is
    ///     "user://a/b.json"). A path that is not user:// (null too) or has a ".." part is refused: Exists false,
    ///     ReadText / ReadBytes null, WriteText / WriteBytes / Rename / Remove false, List none. "user://" itself
    ///     is the folder, never a file. Abs maps a user:// path below Root and gives any other path back as it is.
    ///   - Nothing throws: a missing file or folder, a refused path and an I/O error are false, null or none.
    ///   - Exists, ReadText and ReadBytes see files only (a folder is not one). ReadText is Godot's
    ///     get_file_as_string: a byte order mark skipped, a NUL byte ends the text, bad UTF-8 as U+FFFD.
    ///   - A write (FileAccess.WRITE) replaces the whole file: UTF-8 without a byte order mark for text. It fails
    ///     (false, nothing changed) when the file's folder is not there, onto a folder, and for a null text or
    ///     null bytes (no empty file is made).
    ///   - Rename replaces its target; a file renamed to itself is true and unchanged; false when the source is
    ///     missing or a folder, the target is a folder or the target's folder is not there.
    ///   - Remove removes a file; false for a folder (an empty one too: no port code removes folders) and for a
    ///     missing path.
    ///   - List gives the folder's file names, without folders and hidden names (a '.' first), sorted by code
    ///     point as Godot sorts; none for a folder that is not there, with nothing logged (Godot's get_files_at
    ///     prints "Couldn't open directory at path ..." there; no port code reads that line).
    /// The game's store also refuses every change to its snapshot folders (PLAN 2.5a) and logs each refused
    /// path; that is its own, not the contract's.
    public interface IFileStore
    {
        string Root { get; }
        string Abs(string userPath);                       // "user://a.json" -> Root + "/a.json"
        bool Exists(string userPath);                      // a file (not a folder)
        string ReadText(string userPath);                  // null when missing, a folder or unreadable
        byte[] ReadBytes(string userPath);                 // null when missing, a folder or unreadable
        bool WriteText(string userPath, string text);      // FileAccess.WRITE: replaces the file; null text: false
        bool WriteBytes(string userPath, byte[] data);     // the same; null bytes: false
        bool Rename(string fromUserPath, string toUserPath);   // replaces the target
        bool Remove(string userPath);                      // files only
        string[] List(string userDirPath);                 // file names, no folders; none (no log) when missing
    }

    /// The OS and Android calls the Godot game makes (OS.*, DisplayServer.*, Input.vibrate_handheld, JNI).
    public interface IPlatform
    {
        string OsName { get; }                // OS.get_name(): "Android", "Linux", "Windows", "macOS"
        string UniqueId { get; }              // OS.get_unique_id(): on Android the RAW Settings.Secure.ANDROID_ID
        string Model { get; }                 // OS.get_model_name()
        bool HasFeature(string tag);          // OS.has_feature("template_release"), "debug", "mobile"...
        void Vibrate(int ms);                 // Input.vibrate_handheld(ms)
        int VirtualKeyboardHeight { get; }    // DisplayServer.virtual_keyboard_get_height(), pixels
        string ClipboardGet();
        void ClipboardSet(string text);
        void OpenUrl(string url);             // OS.shell_open (UPI links, the update page)
        float ScreenRefreshRate { get; }      // DisplayServer.screen_get_refresh_rate(): the fastest the screen can run at
        float[] SafeAreaInsets { get; }       // left, top, right, bottom in screen pixels (display cutout)
        bool MicGranted { get; }
        void RequestMic(Action<bool> done);   // RECORD_AUDIO
        /// guard.gd _signature_state()'s Android part: "ok", "mismatch", or "unknown (<why>)" with Godot's words.
        string SigningCheck(IList<byte[]> acceptedCertSha256);
        /// Engine.get_architecture_name(): "arm64", "arm32", "x86_64", "x86_32" (device_restore.gd looks_emulated).
        string ArchitectureName { get; }
        /// device_restore.gd per_app_ids(): Android gives each signing key its own ANDROID_ID (8.0 and up: the
        /// PackageManager has canRequestPackageInstalls). False off Android.
        bool PerAppIds();
    }

    /// The rate the phone's screen runs at now, which can be less than its fastest (IPlatform.ScreenRefreshRate): the game's
    /// own frame rate sets it, as Android's frame pacing asks for a screen that fits it (60 FPS: 60 Hz on a 120 Hz phone).
    /// Not in the Godot game, which asks the screen for nothing, so not in IPlatform; App's Platform has it.
    public interface IScreenRateNow
    {
        float ScreenRateNow { get; }
    }

    /// What closed the phone's keyboard. Not in IPlatform, as Godot has no such question: its Android code hands the
    /// keyboard's done key on as ENTER, while Unity's only closes the keyboard, as the phone's back does. App's Platform
    /// asks Android; where a platform has no answer, it was not the done key (UI's KeyboardLift).
    public interface IKeyboardDoneKey
    {
        /// True when the app itself put away the keyboard that a field had open and that is closed now: it does so for the
        /// keyboard's done key, and for the phone's back where that comes to the app as a key, so who asks looks for that
        /// key too. False when the keyboard went by itself: for the phone's back which it took, or for its own hide key.
        /// Asked before the field lets go of the keyboard.
        bool KeyboardDoneKey { get; }
    }

    /// The phone's share sheet: Android's chooser of the apps that take a text (WhatsApp and the rest). Not in the
    /// Godot game (NOTES 11.05: a room's invite only went to the clipboard), so not in IPlatform: the platform that has
    /// one also implements this (App's Platform), and its users ask `Services.TryGet(out IPlatform p) && p is IShareSheet`.
    public interface IShareSheet
    {
        /// Opens the share sheet with the text under the title; false where there is none (off Android) or when it did
        /// not open (the caller then copies the text instead).
        bool ShareText(string text, string title);
    }

    /// autoload/audio.gd. Names are the Godot sound names (file stems under Assets/WolfArena/Resources/Audio).
    public interface IAudio
    {
        void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0);
        void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0);
        void PlayMusic(string soundName, double volumeDb = -3.0);
        void StopMusic();
        void DuckMusic(double db);
        void PlayAmbience(string soundName, double volumeDb = -10.0);
        void StopAmbience();
    }

    /// HTTPRequest. Result is Godot's HTTPRequest.Result (0 SUCCESS, 2 CANT_CONNECT, 3 CANT_RESOLVE,
    /// 4 CONNECTION_ERROR, 5 TLS_HANDSHAKE_ERROR, 6 NO_RESPONSE, 13 TIMEOUT ...).
    public sealed class HttpReq
    {
        public string Method = "GET";
        public string Url = "";
        public string[] Headers = new string[0];   // "Name: value", as Godot's PackedStringArray
        public string Body = "";
        public double TimeoutS = 8.0;
    }

    public sealed class HttpResp
    {
        public int Result;
        public int Code;
        public string[] Headers = new string[0];
        public byte[] Body = new byte[0];
    }

    public interface IHttp
    {
        /// done runs once, on the main thread (in the frame loop), like request_completed.
        void Send(HttpReq req, Action<HttpResp> done);
    }

    public enum WsState { Connecting = 0, Open = 1, Closing = 2, Closed = 3 }

    /// Godot's WebSocketPeer, polled from the frame loop (cloud.gd ports line by line). Ints are Godot Error
    /// codes (0 = OK).
    public interface IWebSocketPeer
    {
        string[] SupportedProtocols { get; set; }
        string[] HandshakeHeaders { get; set; }         // "Name: value", lines of the request that opens the link
        double HeartbeatInterval { get; set; }
        int InboundBufferSize { get; set; }
        int OutboundBufferSize { get; set; }
        int MaxQueuedPackets { get; set; }
        int ConnectToUrl(string url);
        void Poll();
        WsState GetReadyState();
        int GetAvailablePacketCount();
        byte[] GetPacket();
        int Send(byte[] data);                          // a binary frame
        int GetCurrentOutboundBufferedAmount();
        void Close(int code = 1000, string reason = "");
        int GetCloseCode();
        string GetCloseReason();
        string GetSelectedProtocol();
        /// The HTTP status a request that brought HandshakeHeaders was refused with (401, 403, 503 ...); 0: none known.
        /// (Not Godot's, which only prints it.)
        int GetHandshakeStatus();
    }

    /// Godot's PacketPeerUDP (the direct path, STUN, LAN).
    public interface IUdpPeer
    {
        int Bind(int port, string bindAddress = "*", int recvBufSize = 65536);
        bool IsBound();
        void Close();
        int SetDestAddress(string host, int port);
        int PutPacket(byte[] data);
        int GetAvailablePacketCount();
        byte[] GetPacket();
        string GetPacketIp();
        int GetPacketPort();
        int GetLocalPort();
        void SetBroadcastEnabled(bool on);
        int JoinMulticastGroup(string address, string interfaceName);
        int LeaveMulticastGroup(string address, string interfaceName);
    }

    public interface INetFactory
    {
        IWebSocketPeer NewWebSocket();
        IUdpPeer NewUdp();
    }

    /// What ServerApi and DeviceRestore read from Cloud (server_api.gd's and device_restore.gd's cloud.* uses).
    /// Implemented by Cloud (the relay lane: these members are its, PLAN 3.3).
    public interface ICloudLink
    {
        string MyId { get; }
        bool HasIdentity();
        bool InMatchNow();                  // cloud.gd in_match_now()
        void ProgressBack();                // cloud.gd progress_back(): a restore copy gave progress back
        string PublicKeyPem();
        string SignText(string text);       // base64 RSA-SHA256 signature; "" without a key
        string RoomTid { get; }
        string JoinState { get; }
        string JoiningCode();
        string RoomStartedCode();
        bool InSession();
        bool SessionMulti { get; }
        GDict Group { get; }
    }

    /// What Cloud and the account screens use of DeviceRestore (scripts/device_restore.gd), so Cloud (Net.Protocol)
    /// and DeviceRestore (Server) never reference each other (same layer). Cloud's first-run identity waits for it
    /// (cloud.gd _begin_identity / _settle_identity / _tick_identity: busy() gates the new key). Implemented by
    /// WolfArena.Server.DeviceRestore (server lane); App gives it to Cloud (Cloud.Restore). Its network calls stay
    /// off unless ServerConfig.LiveWrites is on (PLAN 2.6).
    public interface IRestoreLink
    {
        bool Enabled();
        bool Busy();
        void BeginLookup(ICloudLink cloud);
        GDict TakeCopy();
        /// static DeviceRestore.apply(fields, profile, look): a copy's progress into the profile.
        void Apply(GDict fields, GDict profile, bool look = true);
        void Settled(string id, GDict copy = null);
        void Tick(double delta, ICloudLink cloud);
        void Stop();
        void Reset();
        void Forget(ICloudLink cloud, Action<bool> done);
        void SendOwed();
        List<string> GoneIds();
    }

    /// device_restore.gd `notice`: WELCOME BACK still to be said, once: by the login's profile step (login.gd
    /// _welcome_back) or by the lobby (lobby_friends.gd _say_welcome_back), whichever says it sets it false.
    /// Implemented by WolfArena.Server.DeviceRestore beside IRestoreLink; an interface of its own (as IShareSheet beside
    /// IPlatform), so an IRestoreLink that has no notice (a test's stand-in) needs no change: the readers ask
    /// `restore as IRestoreNotice`.
    public interface IRestoreNotice
    {
        bool Notice { get; set; }
    }

    /// What Cloud reads from ServerApi (cloud.gd's Server.* uses). Implemented by ServerApi.
    public interface IServerLink
    {
        bool HelloOk { get; }
        bool Closed { get; }
        bool AccountBlocked { get; }
        bool Full { get; }
        long ServerOffset { get; }
        void Hello();
    }

    /// Why the game's server made no account for this phone, in the player's words, when IServerLink.Full is not SERVER IS FULL
    /// ("" then, and while nothing was refused). Not in Godot (gap_doors.txt NO ACCOUNT FOR THIS PHONE). Implemented by ServerApi; an
    /// interface of its own (as IRestoreNotice), so a stand-in without it needs no change: Cloud asks `server as INoAccountWhy`.
    public interface INoAccountWhy
    {
        string NoAccountLine();
    }

    /// What SecureNum (Core.Rules, scripts/secure_num.gd) uses of the Guard autoload (autoload/guard.gd), so the
    /// masked numbers never reference the Save layer. Implemented by WolfArena.Save.Guard (data lane), which the App
    /// registers as this service too (RegisterData): SecureNum's own constructor takes it from Services, as
    /// SecureNum.new() reaches the one Guard autoload in Godot.
    public interface IGuardLink
    {
        /// next_mask(): xorshift64*, a new mask for every write, so a value's bytes never repeat in memory.
        long NextMask();
        /// checksum(raw, mask): the low 62 bits of (raw * 0x9E3779B1) ^ (mask >> 7) ^ salt, wrapping.
        long Checksum(long raw, long mask);
        /// flag(reason): an integrity detection ("memory" from SecureNum), recorded and reported once per reason.
        void Flag(string reason);
    }

    /// Scene changes (game.gd goto_login / goto_lobby / goto_arena / goto_hud_editor). Implemented by App.
    public interface ISceneFlow
    {
        void GotoLogin();
        void GotoLobby();
        void GotoArena();
        void GotoHudEditor();
        string Current { get; }               // one of SceneNames
    }

    /// The Unity scenes, in build order (ProjectSetup adds the ones that exist; Bootstrap stays first).
    public static class SceneNames
    {
        public const string Bootstrap = "Bootstrap";
        public const string Loading = "Loading";
        public const string Login = "Login";
        public const string Lobby = "Lobby";
        public const string Arena = "Arena";
        public const string TeamArena = "TeamArena";
        public const string TeamArenaNet = "TeamArenaNet";
        public const string HudEditor = "HudEditor";
        public static readonly string[] All = { Bootstrap, Loading, Login, Lobby, Arena, TeamArena, TeamArenaNet, HudEditor };
    }
}
