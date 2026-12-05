using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace WolfArena.Server
{
    /// <summary>
    /// The "WA1" request signing text (scripts/server_api.gd signed_text, next_ts). Every call but
    /// GET /v1/status carries X-WA-Id, X-WA-Ts and X-WA-Sig: the RSA signature of this text, made with
    /// the phone's own key (the key and the signature itself are the server lane's).
    /// </summary>
    public static class Wa1
    {
        /// <summary>
        /// The text a request's signature covers: "WA1", the method, the path with its query exactly as
        /// sent, the time in ms and the SHA-256 (hex) of the body's UTF-8 bytes, one per line, LF line
        /// ends and no LF at the end.
        /// </summary>
        public static string SignedText(string method, string path, long ts, string body)
        {
            return "WA1\n" + method + "\n" + path + "\n" + ts.ToString(CultureInfo.InvariantCulture) + "\n" + Sha256Hex(body ?? "");
        }

        /// <summary>A request's time: the clock in ms, and always above the last one sent.</summary>
        public static long NextTs(long nowMs, long last)
        {
            return Math.Max(nowMs, last + 1);
        }

        /// <summary>The SHA-256 of a text's UTF-8 bytes, lower-case hex (GDScript String.sha256_text).</summary>
        public static string Sha256Hex(string text)
        {
            byte[] hash;
            using (var sha = SHA256.Create())
                hash = sha.ComputeHash(new UTF8Encoding(false).GetBytes(text ?? ""));
            var hex = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash)
                hex.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return hex.ToString();
        }
    }
}
