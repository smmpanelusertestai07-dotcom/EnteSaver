using System;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
using UnityEngine.Android;
#endif
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The hooks the online and social lanes give the room screens (null: this build has none: the screens say so).</summary>
    public static class RoomsHooks
    {
        public static IRoomsLink Link;
        public static IRoomsServer Server;

        /// <summary>
        /// THE ONE TICKET HOOK. The online lane's ticket client starts a paid room's match here (the room's t-&lt;tid&gt; ticket) and answers
        /// "" when the match starts, else why it cannot (CANNOT START). This lane builds no second ticket client.
        /// </summary>
        public static Func<string> TicketStart;

        /// <summary>
        /// What IRoomsLink.RoomStart's implementation calls for a room match: a PAID room (`paid`) whose ticket the online client asked
        /// for is settled by the match server, so the phone sends no vote of its own (design/MATCH_SERVER.txt: RefereeResult);
        /// PhoneVotes comes back at once when the start fails, or when the match is over (EndMatch). G1 (the paid guard): the
        /// referee only when the server's paid challenge is this room's (ServerApi.PaidAlive with the room's tid); a start that
        /// failed can be tried again (the room page's START comes back), and the match that then starts is the challenge's
        /// (ServerApi.MatchStarting binds it).
        /// </summary>
        public static string StartMatch(ServerApi api, bool paid)
        {
            if (TicketStart == null)
                return "THE ONLINE MATCH IS NOT READY IN THIS BUILD";
            if (paid && OwnRoomsChallenge(api))                                                     // REFEREE
                api.PaidResult = new RefereeResult();                                               // REFEREE
            string why = TicketStart();
            if (!string.IsNullOrEmpty(why) && api != null)
                api.PaidResult = new PhoneVotes();                                                  // REFEREE
            return why ?? "";
        }

        /// <summary>The match is over (back in the lobby), or its ticket ended without it: Godot's way again for the next paid
        /// match, and (G1) no match bound to the paid challenge any more (ServerApi.UnbindPaid: no /beat, no result; first, while it
        /// is known who decides it).</summary>
        public static void EndMatch(ServerApi api)
        {
            if (api == null)
                return;
            api.UnbindPaid();                                                                       // REFEREE
            api.PaidResult = new PhoneVotes();                                                      // REFEREE
        }

        /// <summary>
        /// G1 where the paid rooms run, each time a lobby gets ready (App's RoomsIntegration on LobbyHooks.BackInLobby: every match
        /// starts from a lobby and ends back in one): the match is over (EndMatch: the phones' votes again for the next paid match,
        /// no match bound to the paid challenge), and `api` asks `localMatch` (game.gd local_match: LanHooks.LocalMatch) whether the
        /// match on now is PLAY WITHOUT INTERNET's, which is never a paid challenge's (ServerApi.LocalMatch, PaidMatchNow); a check
        /// set before is kept. No server: nothing.
        /// </summary>
        public static void BackInLobby(ServerApi api, Func<bool> localMatch)
        {
            if (api == null)
                return;
            EndMatch(api);
            if (api.LocalMatch == null)
                api.LocalMatch = localMatch;
            api.InstalledCode = InstalledCode();
        }

        /// <summary>The versionCode this app is installed with (the phone's PackageManager; 0 anywhere else or when it does not say),
        /// which the server's min_version_code is compared with (ServerApi.UpdateNeeded). Asked of the phone once.</summary>
        static long InstalledCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (installed < 0)
            {
                installed = 0;
                try
                {
                    AndroidJavaObject context = AndroidApplication.currentContext;     // (Unity's own: never disposed here)
                    using (AndroidJavaObject packages = context.Call<AndroidJavaObject>("getPackageManager"))
                    using (AndroidJavaObject info = packages.Call<AndroidJavaObject>("getPackageInfo", context.Call<string>("getPackageName"), 0))
                        installed = info.Get<int>("versionCode");
                }
                catch (Exception)
                {
                    // (not known: ServerApi.InstalledCode is this game's own number then)
                }
            }
            return installed;
#else
            return 0;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static long installed = -1;
#endif

        /// <summary>
        /// W03 (the owner's rule, Unity only: a money part switched off is hidden, not greyed): whether the paid rooms show, for the
        /// game's server `api` (RoomTexts.PaidShown: its paid switch, ServerApi.Feature("paid"), and whether this build may make the
        /// paid calls to it, RoomTexts.PaidCallsOn of ServerApi.BaseUrl(), as the server's queue asks: a player build's live server
        /// gets none while LiveWrites is off). No server: hidden. Asked when a page is built or followed, never every frame (the
        /// switch's look-up allocates).
        /// </summary>
        public static bool PaidShown(ServerApi api) =>
            api != null && RoomTexts.PaidShown(api.Feature("paid"), RoomTexts.PaidCallsOn(ServerApi.BaseUrl()));

        /// <summary>G1: the server's paid challenge belongs to the room this phone is in (its host's room tid, or the room it
        /// joined), not to another room or to none.</summary>
        static bool OwnRoomsChallenge(ServerApi api)
        {
            ICloudLink cloud = api?.Cloud;                                                          // REFEREE
            return cloud != null && ServerApi.PaidAlive(api.Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState);   // REFEREE
        }

        public static void ResetForTests()
        {
            Link = null;
            Server = null;
            TicketStart = null;
        }
    }
}
