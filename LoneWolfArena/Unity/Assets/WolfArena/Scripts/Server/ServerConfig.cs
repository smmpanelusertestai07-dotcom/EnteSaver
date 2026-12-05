using System;

namespace WolfArena.Server
{
    /// <summary>
    /// Where the game's server is and how long one call may take: scripts/server_api.gd (BASE_URL,
    /// HTTP_TIMEOUT_S, STATUS_PATH, base_path). The server does not change for the Unity port: the
    /// Unity game sends it what the Godot game sends.
    /// </summary>
    public static class ServerConfig
    {
        public const string BaseUrl = "https://wa-api.wolfarena.workers.dev";

        /// <summary>One call's time limit (server_api.gd HTTP_TIMEOUT_S).</summary>
        public const double HttpTimeoutS = 8.0;

        /// <summary>GET /v1/status: unsigned, also before an account exists; the runtime settings (cfg).</summary>
        public const string StatusPath = "/v1/status";

        /// <summary>
        /// The path part of a base URL ("" for a bare host): it starts every signed path
        /// (server_api.gd base_path). Like base_url(), one "/" at the end is dropped first.
        /// </summary>
        public static string BasePath(string baseUrl)
        {
            string url = baseUrl ?? "";
            if (url.EndsWith("/", StringComparison.Ordinal))
                url = url.Substring(0, url.Length - 1);
            // GDScript: base_url().get_slice("://", 1), then from the first "/" on.
            int scheme = url.IndexOf("://", StringComparison.Ordinal);
            if (scheme < 0)
                return "";
            string rest = url.Substring(scheme + 3);
            int next = rest.IndexOf("://", StringComparison.Ordinal);
            if (next >= 0)
                rest = rest.Substring(0, next);
            int at = rest.IndexOf('/');
            return at >= 0 ? rest.Substring(at) : "";
        }
    }
}
