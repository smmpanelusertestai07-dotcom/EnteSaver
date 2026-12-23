using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Game;
using GodotVec = WolfArena.Game.World.GodotVec;
using GraphicsLevels = WolfArena.Game.World.GraphicsLevels;

namespace WolfArena.UI
{
    /// <summary>
    /// results_screen.gd _build_hero_view: the player's own character in a small 3D world of its own on page 1. The results
    /// screen only knows this interface (ResultsScreen.HeroFactory: ModelHeroView, the character model).
    /// </summary>
    public interface IHeroView : IDisposable
    {
        /// <summary>Shows the hero in `box` (transparent over the stage) wearing `bundle`: for a win its victory pose
        /// `victoryClip` (ResultsScreen.VictoryClip), else the calm lobby stand.</summary>
        void Show(VisualElement box, bool victory, string bundle, string victoryClip);
        /// <summary>UPDATE_WHEN_VISIBLE: the hero is filmed only while page 1 shows.</summary>
        void SetActive(bool on);
    }

    /// <summary>
    /// The place the results' hero stands in, in the game's own look (Tools/ported_from/look.txt, THE RESULTS' PLACE): a goods
    /// hall open to the flooded yard under slate clouds, one low warm sun behind it (Art/Look/results_place, painted by
    /// Tools/look/monsoon_hall.py from the hero's own camera: its horizon is at his chest, its floor under his feet). It lies on
    /// the page right behind the hero's box, over the page's plain backdrop, a dark veil over its roof and its nearest floor,
    /// where the page's words are. The floor is wet: a soft shadow under the hero and his picture upside down, faint, hold
    /// him on it.
    /// </summary>
    public sealed class HeroPlace
    {
        public const string NODE = "HeroPlace", GROUND = "HeroGround", VEIL = "HeroVeil", CORNER = "HeroCorner", SHADOW = "HeroShadow", MIRROR = "HeroMirror";

        /// <summary>The picture (Resources).</summary>
        public const string PICTURE = "Art/Look/results_place";

        /// <summary>How much of his picture the wet floor gives back.</summary>
        public const float MIRROR_ALPHA = 0.16f;

        /// <summary>The shadow under his feet, shares of his picture's height: its width and height.</summary>
        public const float SHADOW_W = 0.62f, SHADOW_H = 0.085f;

        /// <summary>He stands this much (of his picture's height) lower than in the middle of his box: what he holds up ends under
        /// the title's words.</summary>
        public const float SINK = 0.035f;

        /// <summary>And this much (m) lower before his camera than results_screen.gd has him: all of the gun he raises is in his
        /// picture.</summary>
        public const float STEP_DOWN = 0.04f;

        /// <summary>The veil: how much of the page's ink lies over the picture at a share of the page's height from the top.</summary>
        public static readonly (float at, float ink)[] VEIL_STOPS = { (0f, 0.46f), (0.15f, 0.34f), (0.30f, 0f), (0.74f, 0f), (0.88f, 0.40f), (1f, 0.58f) };

        /// <summary>And in the upper left corner, under the match's own name: a quarter of an oval, its size in shares of the page, and
        /// how much ink lies there from the corner (0) to its edge (1).</summary>
        public const float CORNER_W = 0.36f, CORNER_H = 0.40f;
        public static readonly (float at, float ink)[] CORNER_STOPS = { (0f, 0.66f), (0.55f, 0.60f), (1f, 0f) };

        static readonly Color DARK = new Color(0.03f, 0.07f, 0.08f, 0.62f);

        readonly VisualElement box, ground, mirror;
        readonly UiTextureRect shadow;

        /// <summary>Shows `film`, the hero's camera picture (null: none is made), in his `box` and builds the place behind it on
        /// the box's own page. Without the place's picture the page's own backdrop stays.</summary>
        public static void Build(VisualElement box, RenderTexture film)
        {
            if (film != null)
                Film(box, film);
            var picture = box.parent != null ? Resources.Load<Texture2D>(PICTURE) : null;
            if (picture != null)
                new HeroPlace(box, film, picture).Lay();
        }

        HeroPlace(VisualElement box, RenderTexture film, Texture2D picture)
        {
            this.box = box;
            VisualElement page = box.parent;
            UiTextureRect place = UiKit.Cover(picture);
            place.name = NODE;
            page.Insert(page.IndexOf(box), place);
            ground = new VisualElement { name = GROUND, pickingMode = PickingMode.Ignore };
            UiKit.FullRect(ground);
            ground.style.overflow = Overflow.Hidden;
            page.Insert(page.IndexOf(box), ground);
            UiTextureRect veil = UiKit.GradientRect(Array.ConvertAll(VEIL_STOPS, s => (s.at, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, s.ink))));
            veil.name = VEIL;
            UiKit.FullRect(veil);
            ground.Add(veil);
            var corner = new UiTextureRect { name = CORNER, pickingMode = PickingMode.Ignore, StretchMode = UiTextureRect.STRETCH_SCALE };
            corner.Gradient = new GradientTexture2D(Array.ConvertAll(CORNER_STOPS, s => s.at),
                Array.ConvertAll(CORNER_STOPS, s => UiColor.WithAlpha(UiKit.PAGE_BOTTOM, s.ink)), 64, 64, Vector2.zero, new Vector2(1f, 0f), radial: true);
            UiKit.Anchor(corner, 0f, 0f, CORNER_W, CORNER_H);
            ground.Add(corner);
            shadow = new UiTextureRect { name = SHADOW, pickingMode = PickingMode.Ignore, StretchMode = UiTextureRect.STRETCH_SCALE };
            shadow.Gradient = new GradientTexture2D(new[] { 0f, 0.45f, 1f }, new[] { DARK, UiColor.WithAlpha(DARK, 0.36f), UiColor.WithAlpha(DARK, 0f) },
                64, 64, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), radial: true);
            shadow.style.position = Position.Absolute;
            ground.Add(shadow);
            if (film != null)
            {
                mirror = new VisualElement { name = MIRROR, pickingMode = PickingMode.Ignore };
                mirror.style.position = Position.Absolute;
                mirror.style.unityBackgroundImageTintColor = new Color(0.8f, 0.9f, 0.9f, MIRROR_ALPHA);
                Film(mirror, film);
                ground.Add(mirror);
            }
            box.RegisterCallback<GeometryChangedEvent>(_ => Lay());
        }

        /// <summary>Where the ground under the hero is in his camera's picture, a share of its height from the top.</summary>
        public static float GroundLine() => LineOf(-STEP_DOWN);

        /// <summary>Where what is `high` m up at the hero's place, and `nearer` m before it, is in his camera's picture, a share of its
        /// height from the top (the camera CapsuleHeroView.CAMERA at LOOK with FOV); his feet are at -STEP_DOWN.</summary>
        public static float LineOf(float high, float nearer = 0f)
        {
            Vector3 eye = CapsuleHeroView.CAMERA, look = CapsuleHeroView.LOOK - eye;
            float down = Mathf.Atan2(eye.y - high, eye.z - nearer) - Mathf.Atan2(-look.y, -look.z);
            return 0.5f + 0.5f * Mathf.Tan(down) / Mathf.Tan(CapsuleHeroView.FOV * 0.5f * Mathf.Deg2Rad);
        }

        /// <summary>His camera's whole picture in the rectangle `at` of his box as it is drawn (as big as fits, in the middle).</summary>
        public static Rect FilmIn(Rect at)
        {
            float h = Mathf.Min(at.height, at.width * CapsuleHeroView.FILM_H / CapsuleHeroView.FILM_W);
            float w = h * CapsuleHeroView.FILM_W / CapsuleHeroView.FILM_H;
            return new Rect(at.center.x - w * 0.5f, at.center.y - h * 0.5f, w, h);
        }

        // His box a little lower (SINK), the shadow and the mirrored picture where his feet are, whatever the window's shape.
        void Lay()
        {
            Rect at = box.layout;
            if (float.IsNaN(at.width) || at.width <= 0f || at.height <= 0f)
                return;
            Rect film = FilmIn(at);
            float lower = film.height * SINK;
            box.style.translate = new Translate(0f, lower);
            film.y += lower;
            float feet = film.y + film.height * GroundLine();
            float w = film.height * SHADOW_W, h = film.height * SHADOW_H;
            Put(shadow, new Rect(film.center.x - w * 0.5f, feet - h * 0.45f, w, h));
            if (mirror == null)
                return;
            // the same rectangle turned over the line of his feet
            Put(mirror, new Rect(film.x, feet - (film.yMax - feet), film.width, film.height));
            mirror.style.scale = new Scale(new Vector3(1f, -1f, 1f));
        }

        static void Put(VisualElement e, Rect r)
        {
            e.style.left = r.x;
            e.style.top = r.y;
            e.style.width = r.width;
            e.style.height = r.height;
        }

        static void Film(VisualElement e, RenderTexture film)
        {
            e.style.backgroundImage = Background.FromRenderTexture(film);
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
        }
    }

    /// <summary>
    /// results_screen.gd _build_hero_view's world (sp-fixnow): the player's CharacterModel ("HeroModel": the profile's
    /// outfit, turned PI - 0.15 to face the camera a little turned), in its victory pose for a win (play_victory(clip)) or
    /// standing calm otherwise, filmed by the camera at fov 36 from (0, 1.0, 3.9) at (0, 0.92, 0) into a RenderTexture with a
    /// clear background, shown in the box. Godot's numbers, placed through GodotSpace / GodotVec as LobbyStage places its hero.
    /// Not as Godot (Tools/ported_from/look.txt, THE RESULTS' PLACE): he stands in the monsoon hall (HeroPlace) and not on a
    /// glowing disc, with a gun: a pistol raised in the hand of the victory pose, else his rifle held low as he stands in a
    /// match; the low sun of the picture is the warm light behind his right, the sky the cool one behind his left.
    /// Godot's SubViewport has a world of its own; here the stage stands far from the arena
    /// (HOME), its lights are spot and point lights whose range ends long before the arena (Godot's key is a
    /// DirectionalLight3D: a spot here, matched at the hero; the rims' OmniLight3D matched at the hero's middle), and the
    /// arena's sun, which shines everywhere, leaves him out (KeepTheSunsOff): white cloth keeps its folds. The
    /// environment's ambient colour is the scene's (Unity has one per scene).
    /// Without the character's GLB the capsule stands in (CapsuleHeroView's body); without a graphics device nothing but the
    /// place is made.
    /// </summary>
    public sealed class ModelHeroView : IHeroView
    {
        /// <summary>model.rotation.y = PI - 0.15 ("faces the camera, a little turned"), Godot's radians.</summary>
        public const float MODEL_YAW = Mathf.PI - 0.15f;
        /// <summary>The key light: colour (1.0, 0.93, 0.84), from (2, 3, 3) toward (0, 1, 0); less energy than Godot's 1.25,
        /// under which white cloth is one flat patch.</summary>
        public const float KEY_ENERGY = 0.85f;
        public static readonly Color KEY_COLOR = new Color(1.0f, 0.93f, 0.84f);
        public static readonly Vector3 KEY_FROM = new Vector3(2f, 3f, 3f), KEY_AT = new Vector3(0f, 1f, 0f);
        /// <summary>The rims: OmniLight3D at energy 3, range 6; the slate sky at his left, the low sun at his right.</summary>
        public static readonly Vector3 RIM_SKY = new Vector3(-2.2f, 2.4f, -1.6f), RIM_SUN = new Vector3(2.4f, 2.2f, -1.6f);
        public static readonly Color RIM_SKY_COLOR = new Color(0.62f, 0.80f, 0.84f), RIM_SUN_COLOR = new Color(1.0f, 0.70f, 0.42f);
        public const float RIM_ENERGY = 3f, RIM_RANGE = 6f;
        /// <summary>The gun in his hands as he stands, and the short one he raises in a victory: all of it is in the picture
        /// (models of Resources/Art/weapons).</summary>
        public const string GUN = "weapon_ar", GUN_RAISED = "weapon_pistol";
        /// <summary>The muzzle in the raised hand: up and a little outward, a direction of the model's own space.</summary>
        public static readonly Vector3 GUN_UP = new Vector3(0.16f, 1f, 0.08f);

        /// <summary>His own Unity layer (the lobby's members have 16 to 19): the arena's sun does not light it.</summary>
        public const int LAYER = 20;

        GameObject root;
        RenderTexture target;
        Camera camera;
        readonly List<Light> suns = new List<Light>();

        public GameObject Root => root;
        public RenderTexture Target => target;
        /// <summary>The character (null when the capsule stands in or nothing was made).</summary>
        public CharacterModel Model { get; private set; }

        public void Show(VisualElement box, bool victory, string bundle, string victoryClip)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying)
            {
                HeroPlace.Build(box, null);
                return;
            }
            root = new GameObject("HeroView") { hideFlags = HideFlags.DontSave };
            root.transform.position = CapsuleHeroView.HOME;
            var holder = new GameObject("HeroModel");
            holder.transform.SetParent(root.transform, false);
            holder.transform.localPosition = new Vector3(0f, -HeroPlace.STEP_DOWN, 0f);
            holder.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(MODEL_YAW), 0f);
            Model = CharacterModel.Create(holder.transform, bundle ?? "default");
            if (Model != null)
                Pose(Model, victory, victoryClip);
            else
                CapsuleHeroView.Part(root, PrimitiveType.Capsule, "HeroStandIn", new Vector3(0f, 0.9f - HeroPlace.STEP_DOWN, 0f),
                    new Vector3(0.55f, 0.9f, 0.55f), CapsuleHeroView.BodyColor(bundle));
            // the key (a DirectionalLight3D in Godot's own world): a spot from its place, matched at the hero
            Vector3 keyFrom = GodotVec.ToUnity(KEY_FROM), keyAt = GodotVec.ToUnity(KEY_AT);
            Light key = StageLight("KeyLight", keyFrom, LightType.Spot, KEY_COLOR, 12f);
            key.transform.localRotation = Quaternion.LookRotation(keyAt - keyFrom);
            key.spotAngle = 60f;
            key.innerSpotAngle = 40f;
            key.intensity = KEY_ENERGY * (keyAt - keyFrom).sqrMagnitude;
            Vector3 middle = new Vector3(0f, CapsuleHeroView.LOOK.y, 0f);
            foreach (var (at, color, name) in new[] { (RIM_SKY, RIM_SKY_COLOR, "RimSky"), (RIM_SUN, RIM_SUN_COLOR, "RimSun") })
            {
                Light rim = StageLight(name, GodotVec.ToUnity(at), LightType.Point, color, RIM_RANGE);
                // Godot's 1 / d as URP's 1 / d^2, the same at the hero's middle
                rim.intensity = RIM_ENERGY * Vector3.Distance(GodotVec.ToUnity(at), middle);
            }
            KeepTheSunsOff(root, suns);
            camera = CapsuleHeroView.Film(root, out target);
            HeroPlace.Build(box, target);
        }

        /// <summary>Puts everything under `stage` on the hero's own layer (LAYER) and takes that layer out of the scene's
        /// directional lights; those that had it go into `suns`.</summary>
        public static void KeepTheSunsOff(GameObject stage, List<Light> suns)
        {
            foreach (Transform part in stage.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = LAYER;
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && (l.cullingMask & 1 << LAYER) != 0)
                {
                    l.cullingMask &= ~(1 << LAYER);
                    suns.Add(l);
                }
        }

        /// <summary>Gives the lights of KeepTheSunsOff that layer back.</summary>
        public static void LetTheSunsIn(List<Light> suns)
        {
            foreach (Light l in suns)
                if (l != null)
                    l.cullingMask |= 1 << LAYER;
            suns.Clear();
        }

        /// <summary>How the hero stands, a gun in his hand: a win's pose with it raised, else calm on his feet with it held
        /// low.</summary>
        public static void Pose(CharacterModel model, bool victory, string victoryClip)
        {
            if (victory)
            {
                model.PlayVictory(string.IsNullOrEmpty(victoryClip) ? "victory_pose" : victoryClip);
                model.Locomotion.ShowWeapon = true;             // (play_victory puts the gun away)
                model.SetAim(0f, model.transform.TransformDirection(GUN_UP.normalized));
            }
            model.EquipWeapon(victory ? GUN_RAISED : GUN);
            if (!victory)
                model.gameObject.AddComponent<HeroStand>().Model = model;
        }

        Light StageLight(string name, Vector3 local, LightType type, Color color, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = color;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        public void SetActive(bool on)
        {
            if (camera != null) camera.enabled = on;
        }

        public void Dispose()
        {
            Model = null;
            LetTheSunsIn(suns);
            CapsuleHeroView.Free(ref root, ref target);
        }
    }

    /// <summary>Keeps the results' calm hero on his feet, the gun held low, as a fighter who stands still in a match: the model's
    /// own per-tick call. Allocates nothing.</summary>
    sealed class HeroStand : MonoBehaviour
    {
        public CharacterModel Model;

        void FixedUpdate()
        {
            if (Model != null)
                Model.UpdateLocomotion(Vector2.zero, 0, true, Time.fixedDeltaTime);
        }
    }

    /// <summary>
    /// The stand-in without the character model: a capsule in its own corner of the world, filmed
    /// into a RenderTexture (camera: fov 36 from Godot's (0, 1.0, 3.9) at (0, 0.92, 0), the capsule turned PI - 0.15 about y as
    /// Godot turns the model), in the same place (HeroPlace). Nothing but the place is made without a graphics device.
    /// </summary>
    public sealed class CapsuleHeroView : IHeroView
    {
        public const float FOV = 36f;
        public static readonly Vector3 CAMERA = new Vector3(0f, 1.0f, 3.9f);
        public static readonly Vector3 LOOK = new Vector3(0f, 0.92f, 0f);
        public static readonly Vector3 HOME = new Vector3(0f, 6000f, 0f);
        /// <summary>The camera's picture (pixels): more than the page shows of it, so his outline is smooth.</summary>
        public const int FILM_W = 768, FILM_H = 960;

        GameObject root;
        RenderTexture target;
        Camera camera;

        public GameObject Root => root;
        public RenderTexture Target => target;

        public void Show(VisualElement box, bool victory, string bundle, string victoryClip)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying)
            {
                HeroPlace.Build(box, null);
                return;
            }
            root = new GameObject("HeroView") { hideFlags = HideFlags.DontSave };
            root.transform.position = HOME;
            var body = Part(root, PrimitiveType.Capsule, "HeroModel", new Vector3(0f, 0.9f - HeroPlace.STEP_DOWN, 0f), new Vector3(0.55f, 0.9f, 0.55f), BodyColor(bundle));
            body.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(ModelHeroView.MODEL_YAW), 0f);
            camera = Film(root, out target);
            HeroPlace.Build(box, target);
        }

        public void SetActive(bool on)
        {
            if (camera != null) camera.enabled = on;
        }

        /// <summary>The stage's camera (fov FOV from Godot's CAMERA at LOOK, a clear background) filming into a FILM_W x FILM_H
        /// target. Godot's camera stands on its +Z, the side a model turned PI faces: Unity's -Z (GodotVec).</summary>
        internal static Camera Film(GameObject root, out RenderTexture target)
        {
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = GodotVec.ToUnity(CAMERA);
            camGo.transform.LookAt(root.transform.position + LOOK);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = FOV;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            target = new RenderTexture(FILM_W, FILM_H, 24, RenderTextureFormat.ARGB32) { name = "HeroView" };
            cam.targetTexture = target;
            GraphicsLevels.DrawsAtItsOwnSize(cam);
            return cam;
        }

        internal static GameObject Part(GameObject root, PrimitiveType kind, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(kind);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            go.GetComponent<Renderer>().SetPropertyBlock(block);
            return go;
        }

        internal static Color BodyColor(string bundle)
        {
            switch (bundle)
            {
                case "desert": return new Color(0.78f, 0.62f, 0.38f);
                case "neon": return new Color(0.2f, 0.9f, 0.7f);
                case "royal": return new Color(0.55f, 0.3f, 0.8f);
                case "shadow": return new Color(0.25f, 0.25f, 0.3f);
                case "wolf": return new Color(0.6f, 0.62f, 0.66f);
                default: return new Color(0.85f, 0.45f, 0.15f);
            }
        }

        public void Dispose() => Free(ref root, ref target);

        /// <summary>The stage and its target go (Destroy in play, DestroyImmediate in the Editor's edit mode).</summary>
        internal static void Free(ref GameObject root, ref RenderTexture target)
        {
            if (root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(root);
                else UnityEngine.Object.DestroyImmediate(root);
                root = null;
            }
            if (target != null)
            {
                target.Release();
                if (Application.isPlaying) UnityEngine.Object.Destroy(target);
                else UnityEngine.Object.DestroyImmediate(target);
                target = null;
            }
        }
    }
}
