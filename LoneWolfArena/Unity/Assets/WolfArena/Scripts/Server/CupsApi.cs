// CUPS' calls, new in Unity (no Godot source; design/CUPS.txt, server/src/cups.js): GET /v1/cups (the list), GET /v1/cup/<cid>
// (one cup's page) and POST /v1/cup/<cid>/join | leave | check | ready | stop, each answered with that page; signed and through the one
// queue like every call. Whether there is anything to show at all is the server's setting `cups` (GET /v1/status), off unless it
// says otherwise. The match itself comes through the match server's door (POST /v1/match/ticket with the match's id).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// An answer about the cups: the list, or one cup's page; else why not.
    public sealed class CupsAnswer
    {
        public bool Ok;
        /// The cups are switched off (or this server has none).
        public bool Off;
        /// The server's word ("net": no answer), and the whole answer.
        public string Err = "";
        public GDict Data = new GDict();
        public List<CupCard> List;
        public CupView View;
    }

    public sealed partial class ServerApi
    {
        /// Whether the owner has the cups on (the server's setting `cups`; false until it says so), in a build that may ask for them.
        public bool CupsOn() => !ServerConfig.LiveTest && Cfg.Get("cups") is bool on && on;

        /// The cups that are coming, running and just over: done(answer) with its List.
        public void FetchCups(Action<CupsAnswer> done) => Request("GET", CupsRules.PATH, null, r =>
        {
            CupsAnswer a = AnswerOf(r);
            a.List = a.Ok ? CupsData.ListOf(r.Data, s => Names().CleanName(s)) : null;
            done?.Invoke(a);
        });

        /// One cup's page: done(answer) with its View.
        public void FetchCup(string cid, Action<CupsAnswer> done) => Cup("GET", cid, "", null, done);

        /// A step of this player in a cup (CupsRules.JOIN, LEAVE, CHECK_IN, READY, STOP). `entry`: the entry the page showed him; `team`:
        /// the code of the friend's team he comes to ("" none: in a cup of teams he makes one).
        public void CupStep(string cid, string what, int entry, string team, Action<CupsAnswer> done)
        {
            var body = new GDict();
            if (what == CupsRules.JOIN)
            {
                body["entry"] = (long)entry;
                if (!string.IsNullOrEmpty(team))
                    body["team"] = team;
            }
            Cup("POST", cid, "/" + what, body, done);
        }

        void Cup(string method, string cid, string step, GDict body, Action<CupsAnswer> done)
        {
            if (!CupsData.IsId(cid))
            {
                done?.Invoke(new CupsAnswer { Err = "none" });
                return;
            }
            Request(method, CupsRules.CUP_PATH + cid + step, body, r =>
            {
                CupsAnswer a = AnswerOf(r);
                if (a.Ok && (a.View = CupsData.ViewOf(r.Data, s => Names().CleanName(s))) == null)
                {
                    a.Ok = false;
                    a.Err = "answer";
                }
                done?.Invoke(a);
            });
        }

        static CupsAnswer AnswerOf(ServerReply r) => new CupsAnswer
        {
            Ok = r.Ok, Err = r.Err ?? "", Data = r.Data ?? new GDict(), Off = !r.Ok && NotesRules.IsOff(r.Err, r.Code),
        };
    }
}
