// SUPPORT's three calls, new in Unity (no Godot source: OWNER CHANGE 23 Dec): GET /v1/support, POST /v1/support/send and POST
// /v1/support/read, signed and through the one queue like every call but the status. The rules, the bodies and the words are
// SupportRules'; the page is UI/Screens/Inbox. The count of the answers not read (SupportUnread) comes with the lobby's poll
// (ServerApi.Notes.cs).
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// The player's own questions with their talk: done(list), or why there is none to show. The count follows it.
        public void FetchSupport(Action<SupportList> done)
        {
            Request("GET", SupportRules.PATH, null, r =>
            {
                SupportList a = SupportRules.ListOf(r.Ok, r.Data, r.Err, r.Code);
                if (a.Ok)
                {
                    int unread = 0;
                    foreach (SupportTicket t in a.Tickets)
                        unread += t.Unread ? 1 : 0;
                    SupportUnread = unread == 0 ? 0 : Math.Max(SupportUnread, unread);     // (a question may have several)
                }
                else if (a.Off)
                    SupportUnread = -1;
                done?.Invoke(a);
            });
        }

        /// Sends the player's words: in his question `id`, or as a new one (0) of a topic, about one of his own orders,
        /// withdrawals or rooms (`refId`, "" none). done(answer) with the page's line for it. Words the server would not take are
        /// answered "bad" at once and nothing goes out. The same words sent again after a lost answer make no second message (the
        /// server knows them).
        public void SendSupport(long id, string topic, string refId, string words, string device, Action<SupportSent> done)
        {
            if (!SupportRules.CanSend(id, topic, words))
            {
                done?.Invoke(SupportRules.SentOf(false, null, "bad", 0));
                return;
            }
            Request("POST", SupportRules.SEND_PATH, SupportRules.Body(id, topic, refId, words, InstalledCode, device),
                r => done?.Invoke(SupportRules.SentOf(r.Ok, r.Data, r.Err, r.Code)));
        }

        /// The answers in the question `id` up to the time `at` (SupportTicket.LastAnswer) were shown: they are read. One that
        /// came since stays unread.
        public void ReadSupport(long id, long at)
        {
            Request("POST", SupportRules.READ_PATH, new GDict { ["id"] = id, ["at"] = Math.Max(at, 0L) }, r =>
            {
                if (r.Ok)
                    SupportUnread = NotesRules.UnreadOf(r.Data);
            });
        }
    }
}
