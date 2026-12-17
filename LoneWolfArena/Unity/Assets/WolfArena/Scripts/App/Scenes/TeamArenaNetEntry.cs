using UnityEngine;
using WolfArena.Core;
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
    /// team_arena_net.gd played it over the Cloud relay: the world lane's CARGO CAGE (MapBuilder, the map every room of
    /// protocol 1 plays), an OnlineMatch (Game/Online: the seat from wa-api through the game's ServerApi, then the match
    /// on it, MatchSession's capsules) of the mode game.gd's team_match asks for (size 2 DUO, 4 SQUAD: OnlineMatch.ModeFor),
    /// the player's controls (OnlineControls, until the HUD's), and the third-person camera behind the player's own
    /// fighter at the arena camera's numbers (PlayerCamera: the eyes' height, the shoulder, the distance, the hip FOV;
    /// without its sweeps against the map), over the map's sky. The map's spawn barriers stand while the room's round is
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
        MapBuilder map;
        bool barriers = true;
        bool over;                  // the match is over: the scene goes back at backAt
        float backAt;
        OnlineArenaView arena;      // the match's view (NetarenaHooks.Attach's)
        float viewYaw;              // the camera's turn as last placed (held while the victory pose plays)
        double viewPitch;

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
            view.fieldOfView = PlayerCamera.FOV_HIP;
            map = new MapBuilder();
            map.Build(transform);
            map.SetBarriers(true);
            PlaceView(GodotSpace.ToGodot(map.SpawnA), map.SpawnAYaw, 0.0);

            if (!Services.TryGet(out ServerApi api) || !Services.TryGet(out INetFactory net))
            {
                Debug.LogWarning("WolfArena: TeamArenaNet: no ServerApi or INetFactory registered: no online match");
                return;
            }
            if (api.Cloud == null)
                NetHost.CloudService();                     // the Cloud signs ServerApi's calls (the lobby makes it too)
            Services.TryGet(out GameState game);
            var go = new GameObject("Online match");
            go.transform.SetParent(transform, false);
            Match = go.AddComponent<OnlineMatch>();
            Match.Done += OnDone;
            GDict teamMatch = game?.TeamMatch;
            if (OnlineMatch.ResumeAsked(teamMatch))
                Resume(net, teamMatch);                             // the lobby's REJOINING MATCH...: never a new search
            else if (!Match.BeginSeated(Searches.TakeSeated(), net))     // matchmake: the seat the lobby's search found, if any
                Match.Begin(api, net, Searches.ModeFor(teamMatch));
            Controls = go.AddComponent<OnlineControls>();
            Controls.Session = Match.Session;
            arena = NetarenaHooks.Attach(this, Match, Controls, view, map);     // netarena: the HUD's controls, the match's view, the pause
        }

        // sp-net: the match a closed app was in, as the lobby found it again (NetarenaRejoin: the seated search and the saved
        // seat, OnlineMatch.OpenResume): played (BeginResumed); without them (the scene opened again later: PLAY AGAIN
        // never asks a rejoin) the rejoin is lost, CONNECTION LOST and a counted match LEFT (ResumeLost), as cloud.gd's
        // rejoin ends when its session ends before its arena. game.gd's team_match keeps its mode, not the rejoin: the
        // results' PLAY AGAIN searches anew.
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

        void LateUpdate()
        {
            MatchClient client = Match != null ? Match.Session.Client : null;
            if (client == null || !client.Own.Has)
                return;
            // player.gd victory_cam: the view stays as it was (the rig goes with the body, its turn holds)
            if (arena == null || !arena.VictoryCam)
            {
                MatchInputSample wish = Match.Session.Wish;
                viewYaw = (float)wish.Yaw;
                viewPitch = wish.Pitch;
            }
            PlaceView(new GVec3((float)client.Own.X, (float)client.Own.Y, (float)client.Own.Z), viewYaw, viewPitch);
        }

        // the camera behind feet (Godot space) looking along yaw and pitch (Godot radians): PlayerCamera's rig
        void PlaceView(GVec3 feet, float yaw, double pitch)
        {
            Quaternion turn = Quaternion.Euler(-(float)(pitch * Mathf.Rad2Deg), GodotSpace.YawToUnityDeg(yaw), 0f);
            Vector3 pivot = GodotSpace.ToUnity(feet) + Vector3.up * (PlayerCamera.CAM_HEIGHT + PlayerCamera.CAM_RAISE)
                + turn * Vector3.right * PlayerCamera.CAM_SHOULDER;
            view.transform.SetPositionAndRotation(pivot - turn * Vector3.forward * PlayerCamera.CAM_DIST, turn);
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
