// CONTRACT (server lane fills it): Assets/WolfArena/Scripts/Server/ServerApi.cs, assembly WolfArena.Server
// (engine-free; references Core, Core.Crypto, Core.Rules, Save). scripts/server_api.gd one to one: every func becomes a
// PascalCase method with the same parameters (Callable done -> Action<ServerReply>), every static func a
// static method, every signal a C# event, every const the same UPPER_SNAKE name. Listed here: what other lanes
// call first; the server lane adds the rest by the same rule. The HTTP itself is IHttp (WolfArena.Net.UnityHttp
// in the game, a fake in tests).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server
{
    /// One answer of the server as server_api.gd hands it to `done`: ok, the parsed JSON body, the error word.
    public sealed class ServerReply
    {
        public bool Ok;
        public GDict Data = new GDict();
        public string Err = "";
        public int Code;
    }

    public sealed class ServerApi : IServerLink
    {
        /// server_api.gd VERSION_CODE at the pin (sent as "ver" in hello, compared with the server's
        /// min_version_code): a ported constant, never the Unity test app's versionCode (1000 + n); at the
        /// switch-over it becomes the release's versionCode, as the Godot game keeps the two equal.
        public const long VERSION_CODE = 31;

        public ServerApi(IHttp http, IClock clock, IFileStore files, GameState game, ILog log) => throw new NotImplementedException();
        public ICloudLink Cloud { get; set; }                // set by App once Cloud exists (Game.cloud_service())

        public event Action<long> CoinsChanged;              // coins_changed(coins)
        public event Action InvitesChanged;
        public event Action OpenChanged;
        public event Action AccountChanged;
        public event Action PaidChanged;
        public event Action FullChanged;
        public event Action<long> CoinsAdded;
        public event Action ConfigChanged;
        public event Action BonusReady;
        public event Action RestoredReady;

        public bool HelloOk => throw new NotImplementedException();
        public bool Closed => throw new NotImplementedException();
        public bool AccountBlocked => throw new NotImplementedException();
        public bool Full => throw new NotImplementedException();
        public long ServerOffset => throw new NotImplementedException();

        public static string BaseUrl() => throw new NotImplementedException();
        public static string SignedText(string method, string path, long ts, string body) => throw new NotImplementedException();
        public static long NextTs(long nowMs, long last) => throw new NotImplementedException();
        public void Process(double delta) => throw new NotImplementedException();    // the node's _process: timers, polls
        public void Request(string method, string path, object body, Action<ServerReply> done = null, bool front = false) => throw new NotImplementedException();
        public void Hello() => throw new NotImplementedException();
        public void PollLobby() => throw new NotImplementedException();
        public void FetchMe(Action<ServerReply> done = null) => throw new NotImplementedException();
        public void FetchConfig(Action<ServerReply> done = null) => throw new NotImplementedException();
        public bool Feature(string what) => throw new NotImplementedException();
        public string Notice() => throw new NotImplementedException();
        public string Maintenance() => throw new NotImplementedException();
        public bool UpdateNeeded() => throw new NotImplementedException();
        public string UpdateUrl() => throw new NotImplementedException();
        public bool Reachable() => throw new NotImplementedException();
        public long TotalCoins() => throw new NotImplementedException();
        public bool WalletsKnown() => throw new NotImplementedException();
        public string WalletText(long n) => throw new NotImplementedException();
        public static string CoinsText(long n) => throw new NotImplementedException();
        public void Forget() => throw new NotImplementedException();
        void Unused()
        {
            CoinsChanged?.Invoke(0); InvitesChanged?.Invoke(); OpenChanged?.Invoke(); AccountChanged?.Invoke();
            PaidChanged?.Invoke(); FullChanged?.Invoke(); CoinsAdded?.Invoke(0); ConfigChanged?.Invoke();
            BonusReady?.Invoke(); RestoredReady?.Invoke();
        }
    }
}
