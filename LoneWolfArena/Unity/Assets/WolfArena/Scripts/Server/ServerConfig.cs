using System;

namespace WolfArena.Server
{
    /// <summary>
    /// Where the game's server is and how long one call may take: scripts/server_api.gd (BASE_URL,
    /// HTTP_TIMEOUT_S, STATUS_PATH, base_url, base_path). The server does not change for the Unity port: the
    /// Unity game sends it what the Godot game sends.
    /// </summary>
    public static class ServerConfig
    {
        /// <summary>server_api.gd BASE_URL (ServerApi.BASE_URL is the same).</summary>
        public const string BaseUrl = "https://wa-api.wolfarena.workers.dev";

        /// <summary>One call's time limit (server_api.gd HTTP_TIMEOUT_S).</summary>
        public const double HttpTimeoutS = 8.0;

        /// <summary>GET /v1/status: unsigned, also before an account exists; the runtime settings (cfg).</summary>
        public const string StatusPath = "/v1/status";

        /// <summary>
        /// The environment's LW_SERVER_URL (tests, a local server), read only where Godot reads it: never in an
        /// exported game (Godot's "template" feature; here any player build), so a phone always talks to
        /// BASE_URL. In the Unity Editor and under dotnet it is read.
        /// </summary>
        public static string EnvUrl()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            return Environment.GetEnvironmentVariable("LW_SERVER_URL") ?? "";
#else
            return "";
#endif
        }

        /// <summary>
        /// server_api.gd base_url() for the environment's value `env` ("" none): BASE_URL, or `env`, without one
        /// trailing "/" (String.trim_suffix drops it once).
        /// </summary>
        public static string BaseUrlFrom(string env)
        {
            string url = string.IsNullOrEmpty(env) ? BaseUrl : env;
            return url.EndsWith("/", StringComparison.Ordinal) ? url.Substring(0, url.Length - 1) : url;
        }

        /// <summary>
        /// server_api.gd base_path(): the path part of a base URL as base_url() gives it ("" for a bare host): it
        /// starts every signed path. GDScript: base_url().get_slice("://", 1), then from its first "/" on.
        /// Godot's get_slice gives the WHOLE text when "://" is not in it ("x.test/api" -> "/api"), and the text
        /// between the first and the second "://" otherwise.
        /// </summary>
        public static string BasePath(string baseUrl)
        {
            string rest = baseUrl ?? "";
            int scheme = rest.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0)
            {
                rest = rest.Substring(scheme + 3);
                int next = rest.IndexOf("://", StringComparison.Ordinal);
                if (next >= 0)
                    rest = rest.Substring(0, next);
            }
            int at = rest.IndexOf('/');
            return at >= 0 ? rest.Substring(at) : "";
        }
    }
}
