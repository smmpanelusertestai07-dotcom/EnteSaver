// World lane: scripts/shader_warmup.gd at the pin 19eeff1 (lanes/world.txt STEP 3: the boot's shader warm-up, URP's
// variants compiled during LOADING). Goldens/World/warmup_dump.json, Godot's own warm-up read back frame by frame
// (Goldens/World/make_warmup_dump.gd), is what Tests/Game/World/ShaderWarmupTests.cs checks.
// '"Builds the arena (MapBuilder: its floor, walls, props, lights and environment, and a fighter) once in a tiny
// off-screen viewport of its own world while the boot screen is up (Loading), draws it for a few frames from a player's
// spawn and from above, then frees it (an outlined enemy too, and the legendary outfit's skins). The renderer
// (Compatibility) compiles a material's shaders the first time it is drawn: on a phone's first match that froze the
// arena's first frames for seconds. The materials stay referenced (`kept`), so their compiled shaders are still there
// when the real arena builds the same ones. Automated runs skip it (Loading); the unit tests call finish() at once
// (tests/bundle_unit.gd)."'
// URP is the same: a shader variant becomes a GPU program (on Vulkan, a pipeline for each target it draws to) the first
// time something draws it. THE UNITY OF IT:
//  - a world of its own: Godot's SubViewport has one (own_world_3d), a Unity scene has one world for all, so the stage
//    is kept out of the others' way. It is built under "Stage", STAGE below the origin, beyond every camera's far plane
//    (the game's farthest is Godot's default, 4 km: the player's camera sees 600 m) and every shadow distance; its lights
//    (the map's Sun and Fill) are on only while it draws, and RenderSettings.sun is its Sun only then (a directional
//    light lights every camera's view); its colliders are off before the stage is first active, so none of it ever
//    reaches the physics world (the game's raycasts, the bots) or a navigation mesh (its own is never baked).
//  - drawn by request: Godot's viewport draws each frame (UPDATE_ALWAYS); the camera here is off (the screen's frames
//    do not draw it) and is drawn once a frame after the frame's Update (LateUpdate: Draw, RenderPipeline's
//    SubmitRenderRequest) into a 160 x 90 target of the formats the game's cameras draw with (URP's LDR colour, the
//    device's depth-stencil, QualitySettings.antiAliasing samples: URP sets it from the level's pipeline asset), so the
//    pipelines it makes on Vulkan are the arena's. Godot draws the frame its _ready runs in and each frame _process counts
//    until finish() at the twelfth count (that frame is not drawn): Start is _ready (Ready), Update is _process (Process;
//    not in Start's frame), LateUpdate draws.
//  - the look: MapBuilder.Build turns the map's look on (MapLook, Godot's WorldEnvironment of the viewport's world) until
//    the stage is freed; the camera shows the map's sky (its Skybox, which the scene's own skybox cannot replace once the
//    boot screen's scene has gone), and its draws keep URP's fog off as the arena does (MapLook), whatever the scene of
//    the moment has, so the variants it compiles are the arena's. The look is shared, and the warm-up can outlive the
//    boot screen (loading.gd cuts to the next scene STATUS_S, 0.3 s, after starting it, and the warm-up's frames are the
//    slow ones on a phone): a map built in the next scene meanwhile still gets its sky and fog there (MapLook.BindScene).
//  - one error, then gone: a stage that cannot be built (a world shader missing from the build) logs one error and the
//    warm-up removes itself, so the boot goes on.
//  - kept: Kept holds the materials Godot's `kept` holds, and with them their shaders and textures (Godot's too). Godot's
//    _keep_materials reads a GeometryInstance3D's override and overlay and a MeshInstance3D's surface materials, so a prop
//    set (a MultiMeshInstance3D, its materials on its mesh: MapBuilder.Props here) keeps none of its own: 22 of the map's
//    46 materials (the golden's map_not_kept: the crates', barrels', pallets', containers' paint, the wall panels'...) are
//    freed with the stage. A Godot bug ported as it is (the doc says every drawn material stays); here it costs no second
//    compile, since the world shaders stay loaded for the session (MapMaterials' and MapLook's static shaders).
// The fighters (the wardrobe lane's ShaderWarmup.Fighters.cs, BuildFighters / ReleaseFighters): the player's fighter
// (outfit and gun) in front of the spawn camera, an outlined enemy beside it, NIGHT ALPHA and BLAZE RUNNER (WARM_OPEN_BODY)
// on two more each, the second outlined, unless the player wears it; finish()'s release of the skins' textures has no
// counterpart (the chars lane ported no skins: the fighters' bodies are let go instead; tests/bundle_unit.gd _warmup).
// Who starts it: loading.gd _finish_boot, unless hold_for_test, an autotest or a headless run, under the root (it
// outlives the boot screen): the ui lane's Loading.FinishBoot, ShaderWarmup.Create() when ShaderWarmup.CanRun. Unity has
// a ShaderWarmup of its own (UnityEngine.Experimental.Rendering: its experimental prewarm API), so a file that imports
// that namespace names this one in full (WolfArena.Game.World.ShaderWarmup) or by an alias.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    public sealed partial class ShaderWarmup : MonoBehaviour
    {
        /// Frames drawn from each camera.
        public const int FRAMES = 4;
        /// The SubViewport's size.
        public static readonly Vector2Int SIZE = new Vector2Int(160, 90);
        /// The Camera3D's fov (vertical: KEEP_HEIGHT, as Unity's fieldOfView), and its near and far planes (Godot's
        /// defaults).
        public const float FOV = 75f;
        public const float NEAR = 0.05f;
        public const float FAR = 4000f;
        /// Where the stage is (Unity space): 10 km below the origin, beyond every camera's far plane.
        public static readonly Vector3 STAGE = new Vector3(0f, -10000f, 0f);

        /// `kept`: the warmed materials (their shaders stay compiled), for the session.
        public static readonly List<Material> Kept = new List<Material>();

        /// Time.get_ticks_msec (tests set it).
        public static Func<long> TicksMsec = () => (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
        /// Game.mark: GameState's once-per-run "[LoneWolf] <what>" line (tests set it).
        public static Action<string> Mark = DefaultMark;
        /// One frame of the viewport: the camera drawn into the target (tests set it: their Editor draws nothing).
        public static Action<Camera, RenderTexture> Render = DefaultRender;

        static RenderPipeline.StandardRequest request;

        MapBuilder map;
        Transform stage;
        Camera cam;
        Light[] lights = Array.Empty<Light>();
        RenderTexture target;
        int frames;
        long t0;
        int readyFrame = -1;
        bool ready, finished;

        /// The map it draws (null before Ready and once the stage is freed).
        public MapBuilder Map => map;
        /// The camera (`_cam`), drawn only by Draw.
        public Camera Camera => cam;
        /// The viewport: what the camera draws into.
        public RenderTexture Target => target;
        /// The stage: the map and the camera, STAGE below the origin.
        public Transform Stage => stage;
        /// `_frames`: the frames Process has counted.
        public int Frames => frames;
        /// Whether finish() has run (the stage freed; the GameObject goes at the end of the frame).
        public bool Finished => finished;

        /// loading.gd's DisplayServer.get_name() != "headless": a run that draws (batch mode with -nographics has the Null
        /// device, which draws nothing).
        public static bool CanRun => SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        /// root.add_child.call_deferred(ShaderWarmup.new()): the warm-up at the root, so it outlives the boot screen's
        /// scene; Start builds it, as Godot's _ready.
        public static ShaderWarmup Create()
        {
            var go = new GameObject("ShaderWarmup");
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            return go.AddComponent<ShaderWarmup>();
        }

        void Start() => Ready();

        void Update()
        {
            if (Time.frameCount != readyFrame)
                Process();
        }

        void LateUpdate() => Draw();

        /// Destroyed before it finished (the app quits): the stage goes, nothing is kept.
        void OnDestroy() => Free();

        /// _ready: the stage (the map built inactive, its colliders and lights off, the camera with its target), then the
        /// camera at spawn A, 1.6 m up, looking at 1 m above the zone's centre. A stage that cannot be built (a world
        /// shader missing from the build) must not break the boot: one error, what was built freed, the warm-up gone
        /// (nothing kept, no mark).
        public void Ready()
        {
            if (ready)
                return;
            ready = true;
            readyFrame = Time.frameCount;
            try
            {
                BuildStage();
            }
            catch (Exception e)
            {
                Debug.LogError("WolfArena: the shader warm-up could not build its stage: " + e);
                Free();
                enabled = false;
                Kill(gameObject);
            }
        }

        void BuildStage()
        {
            t0 = TicksMsec();
            var stageGo = new GameObject("Stage");
            stageGo.SetActive(false);
            stage = stageGo.transform;
            stage.SetParent(transform, false);
            stage.position = STAGE;
            map = new MapBuilder();
            map.Build(stage);
            BuildFighters();                       // (the fighters: ShaderWarmup.Fighters.cs)
            foreach (Collider c in stage.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            lights = stage.GetComponentsInChildren<Light>(true);
            foreach (Light l in lights)
                l.enabled = false;
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(stage, false);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = FOV;
            cam.nearClipPlane = NEAR;
            cam.farClipPlane = FAR;
            cam.cullingMask = ~0;                  // cull_mask 0xFFFFF: every one of Godot's 20 visual layers
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<Skybox>().material = MapLook.SkyMaterial;
            target = MakeTarget();
            cam.targetTexture = target;
            stageGo.SetActive(true);
            Look(map.SpawnA);
        }

        /// _process: the frames counted; spawn B's view at FRAMES, the view from 30 m above the centre at 2 x FRAMES,
        /// finish() at 3 x FRAMES.
        public void Process()
        {
            if (!ready || finished)
                return;
            frames++;
            if (frames == FRAMES)
                Look(map.SpawnB);
            else if (frames == FRAMES * 2)
                Place(new GodotXform(GodotBasis.FromAxisAngle(new Vector3(1f, 0f, 0f), -Math.PI * 0.5),
                    new Vector3(0f, 30f, 0f)));
            else if (frames >= FRAMES * 3)
                Finish();
        }

        /// The viewport's frame: the camera drawn with the stage's lights on, its Sun as URP's main light and URP's fog
        /// off, then the scene's own put back.
        public void Draw()
        {
            if (!ready || finished)
                return;
            Light sun = RenderSettings.sun;
            bool fog = RenderSettings.fog;
            foreach (Light l in lights)
                if (l != null)
                    l.enabled = true;
            RenderSettings.sun = map.Sun;
            RenderSettings.fog = false;
            try
            {
                Render(cam, target);
            }
            finally
            {
                RenderSettings.sun = sun;
                RenderSettings.fog = fog;
                foreach (Light l in lights)
                    if (l != null)
                        l.enabled = false;
            }
        }

        /// finish(): every material drawn kept (Kept: their shaders stay compiled), the stage freed, the mark
        /// "shader warm-up: <n> materials in <s> s", and the warm-up itself gone (set_process(false), queue_free()).
        public void Finish()
        {
            if (!ready || finished)
                return;
            KeepMaterials(stage, map.Props);
            long now = TicksMsec();
            Free();
            enabled = false;
            Kill(gameObject);
            Mark(GStr.Format("shader warm-up: %d materials in %.1f s", (long)Kept.Count, (now - t0) / 1000.0));
        }

        /// The stage freed (the map's meshes and the materials not kept, its look, the camera, the target); nothing
        /// is kept here (finish() keeps first).
        public void Free()
        {
            if (finished)
                return;
            finished = true;
            if (cam != null)
                cam.targetTexture = null;
            Kill(target);
            target = null;
            map?.Dispose(Kept);
            map = null;
            ReleaseFighters();
            Kill(stage != null ? stage.gameObject : null);
            stage = null;
            cam = null;
            lights = Array.Empty<Light>();
        }

        /// _keep_materials: the materials of every renderer under `root` that is a MeshInstance3D in Godot, added once each
        /// to Kept; a prop set's renderers (`sets`, Godot's MultiMeshInstance3D) are skipped (the header says why).
        static void KeepMaterials(Transform root, IReadOnlyDictionary<string, MeshRenderer[]> sets)
        {
            var multiMeshes = new HashSet<Renderer>();
            foreach (MeshRenderer[] parts in sets.Values)
                foreach (MeshRenderer mr in parts)
                    multiMeshes.Add(mr);
            var materials = new List<Material>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (multiMeshes.Contains(r))
                    continue;
                r.GetSharedMaterials(materials);
                foreach (Material m in materials)
                    if (m != null && !Kept.Contains(m))
                        Kept.Add(m);
            }
        }

        /// The camera at `spawn` (Unity space, the map's) 1.6 m up, looking at 1 m above the zone's centre: Godot's
        /// global_position and look_at(target, Vector3.UP), in Godot space.
        void Look(Vector3 spawn)
        {
            Vector3 eye = GodotVec.ToGodot(spawn) + new Vector3(0f, 1.6f, 0f);
            Vector3 at = GodotVec.ToGodot(map.ZoneCenter) + new Vector3(0f, 1f, 0f);
            Place(new GodotXform(GodotBasis.LookingAt(at - eye, new Vector3(0f, 1f, 0f)), eye));
        }

        /// The camera's global_transform, in the map's Godot space (the map's Root is the stage's origin).
        void Place(GodotXform xf) =>
            cam.transform.SetLocalPositionAndRotation(GodotVec.ToUnity(xf.Origin), xf.Basis.ToUnity());

        /// The viewport's target: SIZE, in the formats and with the samples a camera of the game draws with (URP's
        /// colour target without HDR, the device's depth-stencil, the level's MSAA).
        static RenderTexture MakeTarget()
        {
            GraphicsFormat color = SystemInfo.GetGraphicsFormat(DefaultFormat.LDR);
            if (color == GraphicsFormat.None)
                color = QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.R8G8B8A8_SRGB
                    : GraphicsFormat.R8G8B8A8_UNorm;
            GraphicsFormat depth = SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            if (depth == GraphicsFormat.None)
                depth = GraphicsFormat.D24_UNorm_S8_UInt;
            var desc = new RenderTextureDescriptor(SIZE.x, SIZE.y)
            {
                graphicsFormat = color,
                depthStencilFormat = depth,
                msaaSamples = Mathf.Max(1, QualitySettings.antiAliasing),
            };
            return new RenderTexture(desc) { name = "ShaderWarmup" };
        }

        static void DefaultRender(Camera camera, RenderTexture rt)
        {
            if (request == null)
                request = new RenderPipeline.StandardRequest();
            request.destination = rt;
            if (RenderPipeline.SupportsRenderRequest(camera, request))
            {
                RenderPipeline.SubmitRenderRequest(camera, request);
            }
            else
            {
                camera.targetTexture = rt;
                camera.Render();
            }
            request.destination = null;
        }

        static void DefaultMark(string what)
        {
            if (Services.TryGet<GameState>(out GameState game))
                game.Mark(what);
            else if (!Guard.MarksLogged())
                return;                 // (as GameState.Mark: the markers only in the builds that log them)
            else if (Services.TryGet<ILog>(out ILog log))
                log.Print("[LoneWolf] " + what);
            else
                Debug.Log("[LoneWolf] " + what);
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null)
                return;
            if (Application.isPlaying)
                Destroy(o);
            else
                DestroyImmediate(o);
        }
    }
}
