// Wardrobe lane: lobby.gd on main (63d87e2), WARDROBE's camera: CAM_WARD_DIST / CAM_WARD_Y / CAM_WARD_LOOK_Y, _cam_x,
// _ward_view, _main_view (the hero alone; the line-up's frame is the lineup lane's), _move_camera, _process's camera
// tween and _on_viewport_resized. LobbyEntry runs the tween and follows the screen's size each frame from the lobby's
// start. STEP 2: _dress_stage (the aura of an outfit with one, lobby_aura.gd: Game/World/LobbyAura.cs, and the stage's
// colours with it) and _apply_quality's aura.set_quality (LobbyAuraQuality).
// [sp-lineup] What lobby.gd holds back while WARDROBE is open (Wardrobe.IsOpenOn(lobby)): group_view hidden, the line-up
// held off (LobbyAura.SetLineup follows _lineup_on) and no re-frame of the camera on a group change: the 2D lobby asks
// the stage for each (UI/Screens/Lobby/Lobby.Lineup.cs: StepLineup, SyncLineup, FrameMainView); _main_view frames the
// row while members stand beside the hero (MainView's `group`).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>lobby.gd CAM_WARD_DIST, CAM_WARD_Y, CAM_WARD_LOOK_Y: the wardrobe's view, a little further back and
        /// higher than the main one, the hero at WARD_X of the screen's width.</summary>
        public const float CAM_WARD_DIST = 3.75f;
        public const float CAM_WARD_Y = 1f;
        public const float CAM_WARD_LOOK_Y = 1.13f;

        /// <summary>_move_camera: "Moves the camera to a view (the wardrobe's or the main one) over the next 0.45 s"
        /// (easing out: 1 - (1 - t)^3).</summary>
        public const double CAM_MOVE_S = 0.45;

        // _cam_t, _cam_from_pos, _cam_from_look, _cam_to_pos, _cam_to_look (Unity's space): at rest on the main view
        double camT = 1.0;
        Vector3 camFromPos = GodotSpace.ToUnity(new GVec3(0f, CAM_Y, CAM_DIST));
        Vector3 camFromLook = GodotSpace.ToUnity(new GVec3(0f, CAM_LOOK_Y, 0f));
        Vector3 camToPos = GodotSpace.ToUnity(new GVec3(0f, CAM_Y, CAM_DIST));
        Vector3 camToLook = GodotSpace.ToUnity(new GVec3(0f, CAM_LOOK_Y, 0f));

        /// <summary>Whether the camera's way leads to the wardrobe's view (lobby.wardrobe open: _on_viewport_resized's
        /// choice), else to the main view.</summary>
        public bool CameraOnWardrobe { get; private set; }

        /// <summary>Whether the camera is on its way (_cam_t &lt; 1).</summary>
        public bool CameraMoving => camT < 1.0;

        /// <summary>_cam_t: how far along its way the camera is (1: there).</summary>
        public double CameraT => camT;

        /// <summary>Where the camera's way ends (_cam_to_pos, _cam_to_look), in Unity's space.</summary>
        public Vector3 CameraToPos => camToPos;
        public Vector3 CameraToLook => camToLook;

        /// <summary>_cam_x: "Camera x that puts the character (at x = 0) at `frac` of the screen width on this aspect
        /// (the camera keeps its vertical field of view, so wider screens see more to the sides)."</summary>
        public static double CamX(double frac, double dist, double aspect) =>
            -(frac - 0.5) * 2.0 * Math.Tan(CAM_FOV * 0.5 * Math.PI / 180.0) * aspect * dist;

        /// <summary>_main_view: "the hero alone (CAM_*), or the line-up's frame (CAM_GROUP_*: further back, a little
        /// higher, looking a little down, so the whole row and its plates stand clear of the bars)" while members stand
        /// beside him (`group`: LineupRules.GroupView). Alone: (x, CAM_Y, CAM_DIST) looking at (x, CAM_LOOK_Y, 0), x =
        /// _cam_x(HERO_X) (0: the hero in the middle), in Godot's space.</summary>
        public static (GVec3 pos, GVec3 look) MainView(double aspect, bool group = false)
        {
            if (group)
                return LineupRules.GroupView(aspect, CAM_FOV);
            float x = (float)CamX(Lobby.HERO_X, CAM_DIST, aspect);
            return (new GVec3(x, CAM_Y, CAM_DIST), new GVec3(x, CAM_LOOK_Y, 0f));
        }

        /// <summary>_ward_view: (x, CAM_WARD_Y, CAM_WARD_DIST) looking at (x, CAM_WARD_LOOK_Y, 0), x = _cam_x(WARD_X,
        /// CAM_WARD_DIST), in Godot's space.</summary>
        public static (GVec3 pos, GVec3 look) WardView(double aspect)
        {
            float x = (float)CamX(WardrobeRules.WARD_X, CAM_WARD_DIST, aspect);
            return (new GVec3(x, CAM_WARD_Y, CAM_WARD_DIST), new GVec3(x, CAM_WARD_LOOK_Y, 0f));
        }

        /// <summary>The screen's aspect (get_viewport().get_visible_rect().size: x / max(y, 1)): the camera's, else the
        /// screen's.</summary>
        public double Aspect()
        {
            if (Camera != null && Camera.aspect > 0f)
                return Camera.aspect;
            return Screen.width / (double)Mathf.Max(Screen.height, 1);
        }

        /// <summary>_move_camera(_ward_view()) when `wardrobe`, else _move_camera(_main_view()): "start from where the
        /// camera looks now (also mid-transition)", then over CAM_MOVE_S to the view (StepCamera).</summary>
        public void MoveCamera(bool wardrobe)
        {
            CameraOnWardrobe = wardrobe;
            var (pos, look) = wardrobe ? WardView(Aspect()) : MainView(Aspect(), MemberCount > 0);
            if (Camera != null)
            {
                var t = Camera.transform;
                camFromPos = t.position;
                camFromLook = t.position + t.forward * Vector3.Distance(t.position, camToLook);
            }
            camToPos = GodotSpace.ToUnity(pos);
            camToLook = GodotSpace.ToUnity(look);
            camT = 0.0;
        }

        /// <summary>_process's camera: `delta` seconds further along the way (k = 1 - (1 - t)^3), the camera between its
        /// start and the view, looking between where it looked and the view's point. Allocates nothing.</summary>
        public void StepCamera(double delta)
        {
            if (camT >= 1.0)
                return;
            camT = Math.Min(1.0, camT + delta / CAM_MOVE_S);
            if (Camera == null)
                return;
            float k = (float)(1.0 - Math.Pow(1.0 - camT, 3.0));
            var t = Camera.transform;
            t.position = Vector3.Lerp(camFromPos, camToPos, k);
            t.LookAt(Vector3.Lerp(camFromLook, camToLook, k));
        }

        /// <summary>_on_viewport_resized: the view the camera is on (or on its way to) for the screen's new aspect; a
        /// camera at rest goes there at once.</summary>
        public void FollowViewport()
        {
            var (pos, look) = CameraOnWardrobe ? WardView(Aspect()) : MainView(Aspect(), MemberCount > 0);
            camToPos = GodotSpace.ToUnity(pos);
            camToLook = GodotSpace.ToUnity(look);
            if (camT >= 1.0 && Camera != null)
            {
                Camera.transform.position = camToPos;
                Camera.transform.LookAt(camToLook);
            }
        }

        // ---------------------------------------------------------------- the aura (lobby.gd _dress_stage)

        /// <summary>lobby.gd aura: the aura of the outfit the hero wears (LobbyAura, on his model; made the first time
        /// one is worn, null before).</summary>
        public LobbyAura Aura { get; private set; }

        /// <summary>The podium's glowing edge and its light pool (lobby.gd podium_edge, podium_pool; null: not built).</summary>
        public MeshRenderer PodiumEdge => FindPodium() ? podiumEdge : null;
        public MeshRenderer PodiumPool => FindPodium() ? podiumPool : null;

        MeshRenderer podiumEdge, podiumPool;
        bool podiumFound;

        /// <summary>model.bundle: the outfit the hero wears (null: no hero; the capsule standing in keeps the id it was
        /// given).</summary>
        public string HeroBundle()
        {
            if (Hero == null)
                return null;
            if (Hero is CharacterModel m)
                return m != null ? m.Bundle : null;
            if (Hero is CapsuleHero c)
                return c.Bundle;
            return "";
        }

        /// <summary>
        /// lobby.gd _dress_stage (at the lobby's start after the hero's play_lobby, LobbyHooks.WearAura, and after each
        /// wear): an outfit with an aura (CharacterBundles.HasAura of the outfit the hero wears; an unknown one is
        /// ROOKIE's, without) gets it behind the hero, made once on his model with the settings' graphics level and
        /// VISUAL EFFECTS (followed from then on: LobbyAuraQuality) and the line-up's wolf, then shown or hidden; the
        /// podium's edge and light pool and the warm rim light (RimLight2) take its cyan (LobbyAura.EDGE_COLOR,
        /// POOL_COLOR, RIM_COLOR), or the stage's own amber (PODIUM_EDGE, PODIUM_POOL, RIM2_COLOR).
        /// </summary>
        public void DressStage()
        {
            string worn = HeroBundle();
            bool on = worn != null && CharacterBundles.HasAura(worn);
            if (on && Aura == null)
            {
                var model = Hero as CharacterModel;
                Aura = LobbyAura.Create(Hero.Root.transform, model != null ? model.Playback : null);
                Aura.SetQuality(AuraGraphics(), AuraEffects());
                Aura.SetLineup(lineupOn);   // (lobby._lineup_on: the wolf beside the hero while the row stands)
                LobbyAuraQuality.Follow(Aura);
            }
            if (Aura != null)
                Aura.SetShown(on);
            if (FindPodium())
            {
                Tint(podiumEdge, on ? LobbyAura.EDGE_COLOR : PODIUM_EDGE);
                Tint(podiumPool, on ? LobbyAura.POOL_COLOR : PODIUM_POOL);
            }
            var rim2 = RimLight2();
            if (rim2 != null)
                rim2.color = on ? LobbyAura.RIM_COLOR : RIM2_COLOR;
        }

        /// <summary>lobby.gd _apply_quality's g: the settings' graphics level within STAGE_QUALITY's (0 LOW .. 3).</summary>
        public static int AuraGraphics() =>
            Mathf.Clamp((int)GV.Int(Game.Arena.Setting("graphics")), 0, LobbyEntry.STAGE_SCALE_3D.Count - 1);

        /// <summary>Game.settings.visual_effects.</summary>
        public static bool AuraEffects() => GV.Truthy(Game.Arena.Setting("visual_effects"));

        /// <summary>RimLight2 (Lights' third), null before the lights are built.</summary>
        public Light RimLight2()
        {
            if (Lights == null)
                return null;
            foreach (var l in Lights)
                if (l != null && string.Equals(l.name, "RimLight2", StringComparison.Ordinal))
                    return l;
            return null;
        }

        // the podium's edge and pool (BuildPodium's "PodiumEdge" and "PodiumPool"), found once
        bool FindPodium()
        {
            if (podiumFound)
                return true;
            if (Root == null)
                return false;
            podiumFound = true;
            foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (string.Equals(r.name, "PodiumEdge", StringComparison.Ordinal))
                    podiumEdge = r;
                else if (string.Equals(r.name, "PodiumPool", StringComparison.Ordinal))
                    podiumPool = r;
            }
            return true;
        }

        // albedo_color as written (sRGB: MapMaterials.Standard's _BaseColor)
        static void Tint(MeshRenderer r, Color c)
        {
            if (r != null && r.sharedMaterial != null)
                r.sharedMaterial.SetVector("_BaseColor", new Vector4(c.r, c.g, c.b, c.a));
        }
    }

    /// <summary>
    /// lobby.gd _apply_quality's aura.set_quality(g, visual_effects) on settings_changed: the aura follows the graphics
    /// level and VISUAL EFFECTS while it lives (LobbyStage.DressStage puts it on the aura; LobbyStage.SetQuality, the
    /// lobby lane's, does the stage's other parts). Nothing per frame.
    /// </summary>
    public sealed class LobbyAuraQuality : MonoBehaviour
    {
        GameState game;
        LobbyAura aura;

        /// <summary>The aura follows the GameState's settings (none registered: it keeps the quality it was made with).</summary>
        public static void Follow(LobbyAura a)
        {
            if (a == null || !Services.TryGet<GameState>(out var g))
                return;
            var f = a.gameObject.AddComponent<LobbyAuraQuality>();
            f.aura = a;
            f.game = g;
            g.SettingsChanged += f.Apply;
        }

        void Apply()
        {
            if (aura != null)
                aura.SetQuality(LobbyStage.AuraGraphics(), LobbyStage.AuraEffects());
        }

        /// <summary>No longer follows (OnDestroy; an edit-mode caller calls it before DestroyImmediate).</summary>
        public void Stop()
        {
            if (game != null)
                game.SettingsChanged -= Apply;
            game = null;
        }

        void OnDestroy() => Stop();
    }
}
