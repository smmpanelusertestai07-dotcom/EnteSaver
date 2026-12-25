using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.App
{
    /// <summary>
    /// The TeamArenaNet scene's entry (online lane STEP 2; game.gd arena_scene opens scenes/team_arena_net.tscn for an
    /// online team_match, SceneFlow.GotoArena this scene): it builds the scene in code when the scene loads. The Unity
    /// port's online team match is played on the match server (design/MATCH_SERVER.txt), not phone to phone as
    /// team_arena_net.gd played it over the Cloud relay: the room's map (GameMaps: the seat's, as the lobby found it; another
    /// one when the seat came later, or the room's WELCOME, says so: RoomsMap), an OnlineMatch (Game/Online: the seat from wa-api through the game's ServerApi, then the match
    /// on it, MatchSession's capsules) of the mode game.gd's team_match asks for (size 2 DUO, 4 SQUAD: OnlineMatch.ModeFor),
    /// the player's controls (OnlineControls, until the HUD's), and the player's own view (OnlineCamera: player.gd's
    /// camera on the own fighter as the phone predicts it, pulled in as the room's own is, so that a shot goes where the
    /// crosshair is), over the map's sky. The map's spawn barriers stand while the room's round is
    /// in its PREP (the room's own barriers then). BACK (Escape) is NetarenaHooks.Back: the pause menu in the match (its
    /// QUIT MATCH asks first), out of the search before it (OnlineMatch.Quit). Once the match is
    /// over (the room ended it, a KICK, the line lost, or no seat) the scene goes back after OVER_S: game.gd's
    /// team_match cleared, then the lobby when its scene is in the build, else the 1 vs 1 arena (TRAINING GROUND), through
    /// the app's ISceneFlow (none registered, as in the PlayMode tests: the scene stays). A team_match the lobby's
    /// REJOINING MATCH... opened (sp-net: OnlineMatch.OpenResume, "resume") plays the seat the lobby's search took again
    /// (OnlineMatch.BeginResumed) and never searches anew: without that seat the match is lost (cloud.gd try_resume's
    /// end: CONNECTION LOST, a counted match LEFT, back to the lobby).
    /// The services it uses are the app's: ServerApi (its Cloud made first, NetHost.CloudService, when nothing made it:
    /// the Cloud signs every call), INetFactory and GameState; without ServerApi or INetFactory nothing is asked (a log
    /// line says so).
    /// </summary>
    public sealed class TeamArenaNetEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<TeamArenaNetEntry>(SceneNames.TeamArenaNet);

        /// <summary>Seconds the scene stays once the match is over, before it goes back.</summary>
        public const float OVER_S = 3f;

        Camera view;
        OnlineCamera eye;           // the player's own view
        IGameMap map;
        bool barriers = true;
        bool over;                  // the match is over: the scene goes back at backAt
        float backAt;
        OnlineArenaView arena;      // the match's view (NetarenaHooks.Attach's)

        /// <summary>The match this scene plays (null without the services it needs).</summary>
        public OnlineMatch Match { get; private set; }

        /// <summary>The player's controls (null with no match).</summary>
        public OnlineControls Controls { get; private set; }

        /// <summary>The map built.</summary>
        public IMapBuilder Map => map;

        // In Start, as ArenaEntry: the scene's camera may not be enabled yet in SceneEntry's Awake.
        void Start()
        {
            view = Camera.main;
            if (view == null)
                view = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            view.clearFlags = CameraClearFlags.Skybox;       // map_builder.gd _build_environment: the map's sky
            eye = gameObject.AddComponent<OnlineCamera>();
            eye.ViewCamera = view;
            Services.TryGet(out GameState game);
            GDict teamMatch = game?.TeamMatch;
            Stand(Maps.OfMatch(teamMatch));                  // (a search of this scene's own: the last match's, till its seat comes)

            if (!Services.TryGet(out ServerApi api) || !Services.TryGet(out INetFactory net))
            {
                Debug.LogWarning("WolfArena: TeamArenaNet: no ServerApi or INetFactory registered: no online match");
                return;
            }
            if (api.Cloud == null)
                NetHost.CloudService();                     // the Cloud signs ServerApi's calls (the lobby makes it too)
            var go = new GameObject("Online match");
            go.transform.SetParent(transform, false);
            Match = go.AddComponent<OnlineMatch>();
            Match.Done += OnDone;
            if (OnlineMatch.ResumeAsked(teamMatch))
                Resume(net, teamMatch);                             // the lobby's REJOINING MATCH...: never a new search
            else if (!Match.BeginSeated(Searches.TakeSeated(), net))     // matchmake: the seat the lobby's search found, if any
                Match.Begin(api, net, Searches.ModeFor(teamMatch));
            Controls = go.AddComponent<OnlineControls>();
            Controls.Session = Match.Session;
            arena = NetarenaHooks.Attach(this, Match, Controls, view, map);     // netarena: the HUD's controls, the match's view, the pause
            eye.Session = Match.Session;
            eye.Arena = arena;
            eye.Controls = arena != null ? arena.Controls : null;
            FirstMoment.InMatch(this, arena?.Hud, () => (arena?.Screens as OnlineScreens)?.ResultsView);
        }

        // sp-net: the match a closed app was in, as the lobby found it again (NetarenaRejoin: the seated search and the saved
        // seat, OnlineMatch.OpenResume): played (BeginResumed); without them the rejoin is lost, CONNECTION LOST and a
        // counted match LEFT (ResumeLost), as cloud.gd's rejoin ends when its session ends before its arena. Nothing is
        // searched for here: the results' PLAY AGAIN goes to the lobby, whose search starts by itself (NetarenaAgain).
        // game.gd's team_match keeps its mode, not the rejoin.
        void Resume(INetFactory net, GDict teamMatch)
        {
            MatchSearch seated = Searches.TakeSeated();
            MatchResumeSeat seat = OnlineMatch.TakeResume();
            if (!Match.BeginResumed(seated, net, seat))
            {
                seated?.Leave();
                Services.TryGet(out IFileStore files);
                Match.ResumeLost("rejoin_late", seat ?? MatchResume.Load(files));
            }
            teamMatch.Erase(OnlineMatch.RESUME_KEY);
        }

        // map `id` built under the scene, the view at its spawn A (the player's own from his first snapshot on)
        void Stand(int id)
        {
            map = GameMaps.Create(id);
            map.Build(transform);
            map.SetBarriers(barriers);
            Physics.SyncTransforms();                        // (the map just built, for the view's sweeps)
            eye.Show(GodotSpace.ToGodot(map.SpawnA), MatchStance.Stand, map.SpawnAYaw, 0.0, 0.0, 0.0, false, null, 0f);
            eye.Cut();
        }

        // The room's map, when the scene stands on another: the seat came after the scene and names it, or the WELCOME does
        // (it has the last word). A map this game has not got changes nothing: the ask said which it has.
        void RoomsMap(MatchClient client)
        {
            int id = client != null && client.View.HasWelcome ? client.View.Welcome.Map : Match.Search?.Seat?.Map ?? map.Data.Id;
            if (id == map.Data.Id || !Maps.Has(id))
                return;
            IGameMap before = map;
            before.Root.SetActive(false);                    // (its walls out of the view's way now: Dispose's end with the frame)
            before.Dispose();
            Stand(id);
            if (arena != null)
                arena.PlayOn(map);
        }

        void OnDone(OnlineMatch match)
        {
            // BACK while still searching: no match to show the end of, back at once
            over = true;
            backAt = Time.unscaledTime + (match.Left && match.State == OnlineMatchState.Over && match.Search?.Seat == null ? 0f : OVER_S);
        }

        void Update()
        {
            if (Match == null)
                return;
            if (Input.GetKeyDown(KeyCode.Escape))
                NetarenaHooks.Back(Match, arena);       // arena.gd _notification: the pause menu (out before the match)
            MatchClient client = Match.Session.Client;
            RoomsMap(client);
            bool prep = client != null && client.View.HasRound && client.View.Phase == MatchPhase.Prep;
            if (prep != barriers)
            {
                barriers = prep;
                map.SetBarriers(prep);
            }
            if (over && Time.unscaledTime >= backAt)
            {
                over = false;
                GoBack();
            }
        }

        // game.gd: team_match cleared when a lobby opens or a 1 vs 1 starts; then the lobby, or the TRAINING GROUND while
        // the lobby's scene has no entry (never an empty scene)
        void GoBack()
        {
            if (!Services.TryGet(out ISceneFlow flow))
                return;
            if (Services.TryGet(out GameState game))
                game.TeamMatch = new GDict();
            if (SceneEntry.EntryFor(SceneNames.Lobby) != null)
                flow.GotoLobby();
            else
                flow.GotoArena();
        }

        void OnDestroy()
        {
            map?.Dispose();
        }
    }
}
