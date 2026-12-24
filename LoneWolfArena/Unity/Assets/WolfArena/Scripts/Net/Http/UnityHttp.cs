// scripts/server_api.gd _http at the pin 19eeff1 (an HTTPRequest per call) on UnityWebRequest: the transport ServerApi
// sends with (IHttp, Core/Services.cs). App/RegisterServer.cs registers it and adds Process to App's Pump.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.Net
{
    /// <summary>
    /// Godot's HTTPRequest as scripts/server_api.gd _http uses it, on UnityWebRequest (IHttp). One request per call:
    /// POST when the method is "POST", else GET (_http's rule); the "Name: value" header lines as given, nothing added
    /// but what the HTTP stack itself sends (Host, Content-Length, User-Agent, Accept-Encoding); the body's UTF-8 bytes
    /// (the bytes WA1 hashed: Wa1.Sha256Hex); no "Expect: 100-continue"; redirects followed up to HTTPRequest's
    /// max_redirects (8); TLS certificates checked by the platform, never turned off; only http:// and https:// URLs
    /// (Godot's HTTPRequest takes no other). The call's time limit is HttpReq.TimeoutS (server_api.gd HTTP_TIMEOUT_S,
    /// 8 s; 0 none), counted on the frames' time Process is given, as HTTPRequest's timer counts its frames.
    /// How a call ends is Godot's HTTPRequest.Result: RESULT_SUCCESS (0) whenever the server answered, whatever the
    /// HTTP status (Godot's request_completed gives the code and the body: a 401, 409 or 503 is an answer), else
    /// RESULT_TIMEOUT (13), RESULT_CANT_CONNECT (2), RESULT_CANT_RESOLVE (3), RESULT_CONNECTION_ERROR (4),
    /// RESULT_TLS_HANDSHAKE_ERROR (5), RESULT_BODY_DECOMPRESS_FAILED (8: an answer whose body could not be read),
    /// RESULT_REDIRECT_LIMIT_REACHED (12), with code 0 and no body. A call that cannot start (a URL that is not http://
    /// or https://, a request the stack refuses) ends RESULT_CANT_CONNECT, as server_api.gd answers a request() that
    /// fails (done.call_deferred(0, "")). So does every call of a test-world build that is not for its own world, and
    /// that build follows no redirect (ServerConfig.MayOpen, MayRedirect; the port's own).
    /// THE MAIN THREAD (PLAN 2.2): `done` runs once, from Process (App's Pump, every frame, before the scenes'
    /// scripts), on the thread that runs it; never from inside Send, as Godot's request_completed comes in a later
    /// frame. A call sent from a done waits for the next Process. Per frame Process allocates nothing.
    /// </summary>
    public sealed class UnityHttp : IHttp
    {
        // Godot's HTTPRequest.Result (scene/main/http_request.h, Godot 4.7.2)
        public const int RESULT_SUCCESS = 0;
        public const int RESULT_CANT_CONNECT = 2;
        public const int RESULT_CANT_RESOLVE = 3;
        public const int RESULT_CONNECTION_ERROR = 4;
        public const int RESULT_TLS_HANDSHAKE_ERROR = 5;
        public const int RESULT_BODY_DECOMPRESS_FAILED = 8;
        public const int RESULT_REDIRECT_LIMIT_REACHED = 12;
        public const int RESULT_TIMEOUT = 13;

        /// <summary>HTTPRequest.max_redirects' default (server_api.gd keeps it).</summary>
        public const int MAX_REDIRECTS = 8;

        /// <summary>
        /// UnityWebRequest's own time limit comes this much after the call's (whole seconds): it ends a call only when
        /// frames stop coming (Process not called), and then also as RESULT_TIMEOUT.
        /// </summary>
        public const int BACKSTOP_S = 1;

        /// <summary>The bytes of a body: UTF-8 without a byte order mark, as Wa1 hashes them.</summary>
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        static readonly string[] NoLines = new string[0];

        /// <summary>One call out.</summary>
        sealed class Call
        {
            public UnityWebRequest Request;   // null: the call could not start (it ends RESULT_CANT_CONNECT)
            public Action<HttpResp> Done;
            public double Left;               // seconds to the call's time limit (PositiveInfinity: none)
        }

        readonly List<Call> calls = new List<Call>();

        /// <summary>Calls out, not answered yet.</summary>
        public int Pending => calls.Count;

        public void Send(HttpReq req, Action<HttpResp> done)
        {
            double limit = req != null && req.TimeoutS > 0.0 ? req.TimeoutS : double.PositiveInfinity;
            calls.Add(new Call { Request = req != null ? Start(req) : null, Done = done, Left = limit });
        }

        /// <summary>
        /// Every frame (App's Pump): the calls that ended since the last frame go to their done, in the order they were
        /// sent; the others count this frame's time against their limit (past it: dropped, RESULT_TIMEOUT).
        /// </summary>
        public void Process(double delta)
        {
            int n = calls.Count;              // (a call sent from a done below waits for the next frame)
            int i = 0;
            while (i < n && i < calls.Count)  // (a done may AbortAll)
            {
                Call call = calls[i];
                HttpResp resp = Ended(call, delta);
                if (resp == null)
                {
                    i++;
                    continue;
                }
                calls.RemoveAt(i);
                n--;
                call.Done?.Invoke(resp);
            }
        }

        /// <summary>Drops every call out, with no done (as freeing Godot's HTTPRequest nodes).</summary>
        public void AbortAll()
        {
            foreach (Call call in calls)
            {
                if (call.Request != null)
                {
                    call.Request.Abort();
                    call.Request.Dispose();
                }
            }
            calls.Clear();
        }

        /// <summary>
        /// UnityWebRequest's result and error text as Godot's HTTPRequest.Result: an answer (Success, or a 4xx / 5xx
        /// ProtocolError) is RESULT_SUCCESS; a body that could not be read RESULT_BODY_DECOMPRESS_FAILED; no answer by
        /// UnityWebRequest's words for why (its time limit, the name, the connection, TLS, redirects), anything else
        /// RESULT_CONNECTION_ERROR.
        /// </summary>
        public static int ResultOf(UnityWebRequest.Result result, string error)
        {
            if (result == UnityWebRequest.Result.Success || result == UnityWebRequest.Result.ProtocolError)
                return RESULT_SUCCESS;
            if (result == UnityWebRequest.Result.DataProcessingError)
                return RESULT_BODY_DECOMPRESS_FAILED;
            string e = error ?? "";
            if (e == "Request timeout")
                return RESULT_TIMEOUT;
            if (e == "Cannot resolve destination host" || e == "Cannot resolve proxy")
                return RESULT_CANT_RESOLVE;
            if (e == "Cannot connect to destination host")
                return RESULT_CANT_CONNECT;
            if (e.IndexOf("SSL", StringComparison.Ordinal) >= 0 || e.IndexOf("TLS", StringComparison.Ordinal) >= 0)
                return RESULT_TLS_HANDSHAKE_ERROR;
            if (e == "Redirect limit exceeded")
                return RESULT_REDIRECT_LIMIT_REACHED;
            return RESULT_CONNECTION_ERROR;
        }

        /// <summary>A call's request, sent; null when it cannot start.</summary>
        static UnityWebRequest Start(HttpReq req)
        {
            string url = req.Url ?? "";
            if (!url.StartsWith("http://", StringComparison.Ordinal) && !url.StartsWith("https://", StringComparison.Ordinal))
                return null;      // (HTTPRequest: "Invalid URL scheme": request() fails, nothing is sent)
            if (!ServerConfig.MayOpen(url))
                return null;      // (a test-world build opens its own world's addresses only: TestWorldBuild)
            FrameMarks.Set(FrameMarks.Server);
            UnityWebRequest r = null;
            try
            {
                r = new UnityWebRequest(url, req.Method == "POST" ? UnityWebRequest.kHttpVerbPOST : UnityWebRequest.kHttpVerbGET);
                r.downloadHandler = new DownloadHandlerBuffer();
                string body = req.Body ?? "";
                if (body.Length > 0)
                    r.uploadHandler = new UploadHandlerRaw(Utf8.GetBytes(body));
                r.redirectLimit = ServerConfig.MayRedirect ? MAX_REDIRECTS : 0;
                r.useHttpContinue = false;
                r.timeout = req.TimeoutS > 0.0 ? (int)Math.Ceiling(req.TimeoutS) + BACKSTOP_S : 0;
                foreach (string line in req.Headers ?? NoLines)
                {
                    int colon = line == null ? -1 : line.IndexOf(':');
                    if (colon <= 0)
                        throw new ArgumentException("a header line is not \"Name: value\"");
                    r.SetRequestHeader(line.Substring(0, colon).Trim(), line.Substring(colon + 1).Trim());
                }
                r.SendWebRequest();
                return r;
            }
            catch (Exception e)
            {
                // (a request UnityWebRequest refuses: never thrown at the caller, whose queue waits for done)
                Debug.LogWarning("WolfArena: http: a " + (req.Method == "POST" ? "POST" : "GET") + " could not start: "
                    + e.GetType().Name + ": " + e.Message);
                r?.Dispose();
                return null;
            }
        }

        /// <summary>How the call ended, or null while it goes on (its limit counts this frame's time).</summary>
        static HttpResp Ended(Call call, double delta)
        {
            UnityWebRequest r = call.Request;
            if (r == null)
                return new HttpResp { Result = RESULT_CANT_CONNECT };
            if (r.isDone)
            {
                HttpResp resp = Read(r);
                r.Dispose();
                return resp;
            }
            call.Left -= delta;
            if (call.Left > 0.0)
                return null;
            r.Abort();            // (HTTPRequest's _timeout: cancel_request, then RESULT_TIMEOUT)
            r.Dispose();
            return new HttpResp { Result = RESULT_TIMEOUT };
        }

        /// <summary>A finished request as request_completed gives it: the result, the code, the headers, the body.</summary>
        static HttpResp Read(UnityWebRequest r)
        {
            int result = ResultOf(r.result, r.error);
            if (result != RESULT_SUCCESS)
                return new HttpResp { Result = result };
            Dictionary<string, string> headers = r.GetResponseHeaders();
            var lines = new string[headers != null ? headers.Count : 0];
            if (headers != null)
            {
                int i = 0;
                foreach (KeyValuePair<string, string> h in headers)
                    lines[i++] = h.Key + ": " + h.Value;
            }
            byte[] body = r.downloadHandler != null ? r.downloadHandler.data : null;
            return new HttpResp { Result = RESULT_SUCCESS, Code = (int)r.responseCode, Headers = lines, Body = body ?? new byte[0] };
        }
    }
}
