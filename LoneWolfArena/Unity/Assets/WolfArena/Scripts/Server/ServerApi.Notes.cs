// THE INBOX's two calls, new in Unity (no Godot source: OWNER CHANGE 23 Dec): GET /v1/notes and POST /v1/notes/read, signed and
// through the one queue like every call but the status. Both name this game's version, as a message of the owner can be for some
// versions only. The counts the lobby's button shows come with the lobby's own poll (PollLobby: TakeLetters), so nothing more
// is asked for them. The rules and the words are NotesRules'; the page is UI/Screens/Inbox.
using System;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// The messages this player has not read (0 to NotesRules.UNREAD_MAX); -1: the INBOX is switched off, or the server was
        /// not asked yet.
        public int InboxUnread { get; private set; } = -1;

        /// The answers of the team he has not read (as InboxUnread; -1: SUPPORT is switched off).
        public int SupportUnread { get; private set; } = -1;

        /// GET /v1/lobby's two counts. A part its answer does not have is switched off.
        void TakeLetters(GDict lobby)
        {
            InboxUnread = NotesRules.UnreadOf(lobby.Get("inbox"));
            SupportUnread = NotesRules.UnreadOf(lobby.Get("support"));
        }

        /// This game's version as a call's query says it ("v=32").
        string VersionQuery() => GStr.Format("v=%d", InstalledCode);

        /// The INBOX: done(answer) with the newest messages, or why there are none to show. The count follows it.
        public void FetchNotes(Action<NotesAnswer> done)
        {
            Request("GET", NotesRules.PATH + "?" + VersionQuery(), null, r =>
            {
                NotesAnswer a = NotesRules.AnswerOf(r.Ok, r.Data, r.Err, r.Code);
                if (a.Ok)
                    InboxUnread = NotesRules.UnreadOf(r.Data);
                else if (a.Off)
                    InboxUnread = -1;
                done?.Invoke(a);
            });
        }

        /// The messages up to `n` (his own) and up to the time `c` (to everybody) were shown (a NotesAnswer's N and C): they are
        /// read. What came since stays unread, and is what the count says then.
        public void ReadNotes(long n, long c)
        {
            Request("POST", NotesRules.READ_PATH + "?" + VersionQuery(), new GDict { ["n"] = Math.Max(n, 0L), ["c"] = Math.Max(c, 0L) }, r =>
            {
                if (r.Ok)
                    InboxUnread = NotesRules.UnreadOf(r.Data);
            });
        }
    }
}
