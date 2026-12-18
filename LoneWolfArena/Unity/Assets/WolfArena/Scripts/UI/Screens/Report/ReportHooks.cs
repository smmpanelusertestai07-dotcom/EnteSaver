// REPORT A PLAYER's one door, new in Unity (no Godot source: OWNER CHANGE 15 Dec). Every place that reports a player
// calls ReportHooks.Open with a ReportTarget (Server/ReportRules.cs: the player's id and name, where it happened, and
// for a chat line that player's last lines): the results of an online match and a room's seats; [sp-zones] a player
// card ("card"; "history" when it came from a HISTORY row: SocialProfile) and a chat line or a friend's chat ("chat":
// SocialChat). The sheet (ReportSheet) goes over the
// layer it is given, else over ReportHooks.Layer (the screen that set it), else over the scene's UI root. A screen
// that opens it routes Android back to ReportHooks.Back first (true: the sheet took it).
// Node names: ReportSheet (its own names there).
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>What the REPORT sheet and MY REPORTS need from the game: the server's two calls, this phone's id and
    /// the game's own block (GameState). GameReportLink is the game's; tests give their own.</summary>
    public interface IReportLink
    {
        /// <summary>This phone's account id (no REPORT for it).</summary>
        string MyId { get; }
        /// <summary>ServerApi.SendReport.</summary>
        void Send(ReportTarget t, string reason, string words, Action<ReportAnswer> done);
        /// <summary>ServerApi.MyReports (null: not read).</summary>
        void Mine(Action<List<ReportRow>> done);
        /// <summary>GameState.IsBlocked.</summary>
        bool IsBlocked(string id);
        /// <summary>The card's BLOCK: [sp-zones] what goes on with them online ends first (Cloud.DropPlayer), then
        /// GameState.Block (the BLOCK every list of the game honours).</summary>
        void Block(string id, string name);
    }

    /// <summary>The game's IReportLink: Services' ServerApi, ICloudLink, Cloud and GameState (none registered: not
    /// sent, as with no network).</summary>
    public sealed class GameReportLink : IReportLink
    {
        static ServerApi Api => Services.TryGet<ServerApi>(out var s) ? s : null;
        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        public string MyId
        {
            get
            {
                if (Api?.Cloud != null)
                    return Api.Cloud.MyId ?? "";
                return Services.TryGet<ICloudLink>(out var cloud) ? cloud.MyId ?? "" : "";
            }
        }

        public void Send(ReportTarget t, string reason, string words, Action<ReportAnswer> done)
        {
            ServerApi api = Api;
            if (api == null)
                done?.Invoke(ReportRules.AnswerOf(false, new GDict(), "net", 0));
            else
                api.SendReport(t, reason, words, done);
        }

        public void Mine(Action<List<ReportRow>> done)
        {
            ServerApi api = Api;
            if (api == null)
                done?.Invoke(null);
            else
                api.MyReports(done);
        }

        public bool IsBlocked(string id) => Game != null && Game.IsBlocked(id);

        /// <summary>[sp-zones] ALSO BLOCK as the card's BLOCK (lobby_profile.gd _block; SocialProfile.Block): the online
        /// part first (Cloud.DropPlayer: a challenge either way, their seat in the room this phone hosts, the friend
        /// request sent to them, a group invite from them), then the profile (GameState.Block, with the sheet's name).
        /// Without the Cloud (no online part yet) only the profile's.</summary>
        public void Block(string id, string name)
        {
            if (Services.TryGet<Cloud>(out var cloud) && cloud != null)
                cloud.DropPlayer(id);
            Game?.Block(id, name);
        }
    }

    public static class ReportHooks
    {
        /// <summary>The layer Open(t) puts the sheet on (the screen that set it: its UI layer); null: the scene's UI
        /// root.</summary>
        public static Func<VisualElement> Layer;

        /// <summary>The game's link; tests set their own (null again: the game's).</summary>
        public static IReportLink Link;

        /// <summary>The sheet open now (null: none).</summary>
        public static ReportSheet Current { get; private set; }

        /// <summary>The link the sheets use now.</summary>
        public static IReportLink LinkNow() => Link ?? new GameReportLink();

        /// <summary>Whether a REPORT button is shown for `id`: another real player (an account id, never this
        /// phone's own).</summary>
        public static bool CanReport(string id) => ReportRules.CanReport(id, LinkNow().MyId);

        /// <summary>The REPORT sheet for `t` over Layer (else the scene's UI root). Nothing for yourself, an id that is
        /// no player's or a place the server does not know.</summary>
        public static void Open(ReportTarget t) => Open(t, Layer?.Invoke() ?? SceneRoot());

        /// <summary>The REPORT sheet for `t` over `over` (a full-screen element: the sheet is its last child, over
        /// everything on it); null, and nothing shown, when `t` cannot be reported. A sheet already open goes first.</summary>
        public static ReportSheet Open(ReportTarget t, VisualElement over)
        {
            if (t == null || over == null)
                return null;
            IReportLink link = LinkNow();
            if (!ReportRules.CanReport(t.Id, link.MyId) || !ReportRules.IsContext(t.Ctx))
                return null;
            Current?.Close();
            var sheet = new ReportSheet(t, link);
            sheet.Closed += () =>
            {
                if (Current == sheet)
                    Current = null;
            };
            Current = sheet;
            over.Add(sheet);
            return sheet;
        }

        /// <summary>Android back: the open sheet takes it (true; it closes), else false.</summary>
        public static bool Back()
        {
            if (Current == null)
                return false;
            Current.Back();
            return true;
        }

        /// <summary>The scene's UI root (a UIDocument of UiRoot.Create), null when there is none. Never the keyboard
        /// lift's own document (BanNotice's too): it outlives the scene, and its bar on the keyboard stays over the
        /// sheet's field.</summary>
        internal static VisualElement SceneRoot()
        {
            UIDocument[] docs = UnityEngine.Object.FindObjectsByType<UIDocument>(UnityEngine.FindObjectsInactive.Exclude,
                UnityEngine.FindObjectsSortMode.None);
            foreach (UIDocument doc in docs)
                if (doc != KeyboardLift.Document && doc.rootVisualElement != null)
                    return doc.rootVisualElement;
            return null;
        }

        /// <summary>Tests only: the game's link, no layer, no sheet.</summary>
        public static void ResetForTests()
        {
            Current?.Close();
            Current = null;
            Layer = null;
            Link = null;
        }
    }
}
