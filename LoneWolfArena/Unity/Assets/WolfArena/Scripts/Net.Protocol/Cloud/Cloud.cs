// CONTRACT: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.cs
// Owner: the relay lane (Cloud.cs); the social lane adds its own partial files. Assembly WolfArena.Net.Protocol
// (engine-free; references Core, Core.Crypto, Core.Rules, Save; NEVER Server: DeviceRestore is IRestoreLink).
// scripts/cloud.gd one to one as ONE partial class split by cloud.gd's own section headers ("# ----- <name>").
// Line numbers are those of cloud.gd at the Godot pin 19eeff1 (PLAN 0.1); when the pin moves, the SECTION
// HEADERS decide, not the numbers.
//   relay lane:  Cloud.cs = EVERY const, var, static var and signal of the WHOLE of cloud.gd, declared HERE
//                ONLY (lines 1-540 plus the 43 declared later: PK_LEN, PK_PATTERN, _pk_rx, key_texts_strict,
//                CAREER_KEYS, GVK_*, GROUP_JOIN_S, CODE_* and the code_* / _code_* vars, MM_* and _mm, MK_*,
//                BYE_WAIT_MS, HOLD_KINDS, HOLD_MAX);
//                Cloud.Identity.cs = these functions BY NAME wherever they sit: prepare_identity and the key file
//                (540-660), _sign, sign_text, public_key_pem, has_identity, key_text_ok, verify_signed
//                (2900-2960), unix_ms, in_match_now (1726-1733), progress_back;
//                Cloud.Connection.cs (540-1158 without the identity), Cloud.Mqtt.cs (1158-1623),
//                Cloud.SessionFile.cs (2546-2801), Cloud.RoomCrypto.cs (4072-4420), Cloud.Direct.cs (4420-5193),
//                Cloud.GroupVoice.cs (5193-5399)
//   social lane: Cloud.Lobby.cs (1623-2019 without unix_ms and in_match_now), Cloud.Teams.cs (2019-2151),
//                Cloud.QuickMatch.cs (2151-2546), Cloud.Friends.cs (2801-2880), Cloud.Cards.cs (2880-3217
//                without the identity block 2900-2960), Cloud.Chat.cs (3217-3314), Cloud.Rooms.cs (3314-4072),
//                Cloud.Groups.cs (5399-5684), Cloud.GroupCode.cs (5684-6052), Cloud.Seek.cs (6052-6934),
//                Cloud.Multi.cs (6934-7479). Social declares NO field: it asks relay (through the integrator).
// Same naming rule as ServerApi. The relay lane commits the full Cloud.cs (all fields and events) within its
// first hour; until then this skeleton is what the social lane compiles against.
using System;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud : ICloudLink
    {
        public const string RELAY_URL = "wss://wa-relay.wolfarena.workers.dev/mqtt";
        public const string ROOT = "lonewolfarena/v1";

        public Cloud(INetFactory net, IClock clock, IFileStore files, GameState game, IServerLink server, ILog log) => throw new NotImplementedException();

        public string MyId { get; private set; } = "";
        public string RoomTid { get; private set; } = "";
        public string JoinState { get; private set; } = "";
        public bool SessionMulti { get; private set; }
        public GDict Group { get; private set; } = new GDict();

        /// cloud.gd's `restore := DeviceRestore.new()`: App sets it (RegisterNet) from the registered IRestoreLink.
        public IRestoreLink Restore { get; set; }

        public event Action PeersChanged;                   // the first of cloud.gd's signals; relay lane adds the rest
        public void Process(double delta) => throw new NotImplementedException();    // the node's _process
        public void PrepareIdentity() => throw new NotImplementedException();
        public bool HasIdentity() => throw new NotImplementedException();
        public string PublicKeyPem() => throw new NotImplementedException();
        public string SignText(string text) => throw new NotImplementedException();
        public string JoiningCode() => throw new NotImplementedException();
        public string RoomStartedCode() => throw new NotImplementedException();
        public bool InSession() => throw new NotImplementedException();
        public bool InMatchNow() => throw new NotImplementedException();
        public void ProgressBack() => throw new NotImplementedException();
        void Unused() => PeersChanged?.Invoke();
    }
}
