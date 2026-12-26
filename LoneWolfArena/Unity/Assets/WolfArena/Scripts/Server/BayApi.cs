// MONSOON BAY against real players, new in Unity: whether the app looks for them there is the server's setting `bay_open`
// (GET /v1/status), off unless it says otherwise. The seat itself comes through the match server's door (MatchSearch).
namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        internal const string BAY_KEY = "bay_open";

        /// Whether MONSOON BAY is open to real players; false until the server says so: the match against bots.
        public bool BayOpen() => Cfg.Get(BAY_KEY) is bool on && on;
    }
}
