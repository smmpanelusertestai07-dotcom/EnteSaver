using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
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
        /// <summary>The same after a DUO or a SQUAD (not in Godot): the player (`team`[0]) and his mates, each where ResultsTeam has him, in
        /// a wide `box`; for a win the best of them has the pose, the others stand calm. A mate's name stands over his head.</summary>
        void ShowTeam(VisualElement box, IReadOnlyList<ResultsTeam.One> team, bool victory, string victoryClip) =>
            Show(box, victory, team[0].Bundle, victoryClip);
        /// <summary>A win's hero cheers first; now he takes the pose that stays, `victoryClip`, and so does each mate who has one.</summary>
        void TakePose() { }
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

        /// <summary>The name over a mate's head: its size, and how high (m) it stands.</summary>
        public const float NAME_W = 150f, NAME_H = 33f, NAME_HIGH = 1.92f;

        readonly VisualElement box, ground, mirror;
        readonly UiTextureRect shadow;
        readonly float shape;                   // the film's width by its height
        readonly List<(ResultsTeam.One who, VisualElement name, VisualElement shade)> mates = new List<(ResultsTeam.One, VisualElement, VisualElement)>();

        /// <summary>Shows `film`, the hero's camera picture (null: none is made), in his `box` and builds the place behind it on
        /// the box's own page. Without the place's picture the page's own backdrop stays. With a `team` (its first one is the player)
        /// each mate has his own shadow and his name; the wet floor gives nobody back (it has one line for all their feet).</summary>
        public static void Build(VisualElement box, RenderTexture film, IReadOnlyList<ResultsTeam.One> team = null)
        {
            if (film != null)
                Film(box, film);
            var picture = box.parent != null ? Resources.Load<Texture2D>(PICTURE) : null;
            if (picture != null)
                new HeroPlace(box, film, picture, team).Lay();
        }

        HeroPlace(VisualElement box, RenderTexture film, Texture2D picture, IReadOnlyList<ResultsTeam.One> team)
        {
            this.box = box;
            shape = team == null ? (float)CapsuleHeroView.FILM_W / CapsuleHeroView.FILM_H : (float)CapsuleHeroView.TEAM_W / CapsuleHeroView.TEAM_H;
            VisualElement page = box.parent;
            UiTextureRect place = UiKit.Cover(picture);
            place.name = NODE;
            page.Insert(page.IndexOf(box), place);
            ground = new VisualElement { name = GROUND, pickingMode = PickingMode.Ignore };
            UiKit.FullRect(ground);                             // (what hangs over the page's edge ends with the screen)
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
            shadow = Shade(SHADOW);
            for (int i = 1; team != null && i < team.Count; i++)
            {
                VisualElement name = Named(team[i], i);
                page.Insert(page.IndexOf(box) + 1, name);
                mates.Add((team[i], name, Shade(SHADOW + "_" + i)));
            }
            if (film != null && team == null)
            {
                mirror = new VisualElement { name = MIRROR, pickingMode = PickingMode.Ignore };
                mirror.style.position = Position.Absolute;
                mirror.style.unityBackgroundImageTintColor = new Color(0.8f, 0.9f, 0.9f, MIRROR_ALPHA);
                Film(mirror, film);
                ground.Add(mirror);
            }
            box.RegisterCallback<GeometryChangedEvent>(_ => Lay());
        }

        UiTextureRect Shade(string node)
        {
            var on = new UiTextureRect { name = node, pickingMode = PickingMode.Ignore, StretchMode = UiTextureRect.STRETCH_SCALE };
            on.Gradient = new GradientTexture2D(new[] { 0f, 0.45f, 1f }, new[] { DARK, UiColor.WithAlpha(DARK, 0.36f), UiColor.WithAlpha(DARK, 0f) },
                64, 64, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), radial: true);
            on.style.position = Position.Absolute;
            ground.Add(on);
            return on;
        }

        // a mate's name on ink, a line under it: marigold for the best of the team
        static UiPanel Named(ResultsTeam.One who, int i)
        {
            var plate = new UiPanel { name = "MateName_" + i, Panel = UiKit.Box(UiColor.WithAlpha(UiKit.INK, 0.82f), 0, 0, Color.clear, 8f) };
            plate.pickingMode = PickingMode.Ignore;
            plate.style.position = Position.Absolute;
            var l = UiKit.Ellipsis(UiKit.Label(GStr.ToUpper(who.Name), 18, UiKit.TEXT, "bold"));
            l.name = "MateNameText";
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            plate.AddChild(l);
            var line = new UiColorRect { Color = who.Best ? UiKit.GOLD : UiKit.ACCENT, name = "MateNameLine" };
            UiKit.Anchor(line, 0f, 1f, 1f, 1f, 0f, -3f, 0f, 0f);
            plate.Add(line);
            return plate;
        }

        /// <summary>Where a point is in the picture of the hero's camera, shares of its width and height from its upper left corner: `x` m
        /// to the right of his place, `high` m up, `back` m behind it. `shape`: the picture's width by its height.</summary>
        public static Vector2 PointOf(float x, float high, float back, float shape)
        {
            Vector3 eye = CapsuleHeroView.CAMERA, ahead = (CapsuleHeroView.LOOK - eye).normalized, to = new Vector3(x, high, -back) - eye;
            float half = Vector3.Dot(to, ahead) * Mathf.Tan(CapsuleHeroView.FOV * 0.5f * Mathf.Deg2Rad);
            return new Vector2(0.5f + 0.5f * to.x / (half * shape), 0.5f - 0.5f * Vector3.Dot(to, Vector3.Cross(Vector3.right, ahead)) / half);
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
        public static Rect FilmIn(Rect at) => FilmIn(at, (float)CapsuleHeroView.FILM_W / CapsuleHeroView.FILM_H);

        /// <summary>The same for a picture that is `shape` times as wide as it is high.</summary>
        public static Rect FilmIn(Rect at, float shape)
        {
            float h = Mathf.Min(at.height, at.width / shape);
            float w = h * shape;
            return new Rect(at.center.x - w * 0.5f, at.center.y - h * 0.5f, w, h);
        }

        // His box a little lower (SINK), the shadow and the mirrored picture where his feet are, whatever the window's shape.
        void Lay()
        {
            Rect at = box.layout;
            if (float.IsNaN(at.width) || at.width <= 0f || at.height <= 0f)
                return;
            Rect film = FilmIn(at, shape);
            float lower = film.height * SINK;
            box.style.translate = new Translate(0f, lower);
            film.y += lower;
            float feet = film.y + film.height * GroundLine();
            box.style.transformOrigin = new TransformOrigin(at.width * 0.5f, feet - lower - at.y, 0f);      // (whoever makes him larger: he stays on his shadow)
            float w = film.height * SHADOW_W, h = film.height * SHADOW_H;
            Put(shadow, new Rect(film.center.x - w * 0.5f, feet - h * 0.45f, w, h));
            foreach ((ResultsTeam.One who, VisualElement name, VisualElement shade) in mates)
            {
                Vector2 on = PointOf(who.X, -STEP_DOWN, who.Back, shape), over = PointOf(who.X, NAME_HIGH, who.Back, shape);
                float less = CapsuleHeroView.CAMERA.z / (CapsuleHeroView.CAMERA.z + who.Back);
                Put(shade, new Rect(film.x + on.x * film.width - w * less * 0.5f, film.y + on.y * film.height - h * less * 0.45f, w * less, h * less));
                Put(name, new Rect(film.x + over.x * film.width - NAME_W * 0.5f, film.y + over.y * film.height - NAME_H, NAME_W, NAME_H));
            }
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

        /// <summary>What a winner does until TakePose: the cheer of the match's end, the raised gun in his hand.</summary>
        public const string CHEER = "victory";
        readonly List<(CharacterModel who, int pose)> cheering = new List<(CharacterModel, int)>(2);
        bool posed;                             // (TakePose was called: who is made later stands in his pose at once)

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
            Open();
            Model = Stand("HeroModel", bundle, 0f, 0f, MODEL_YAW, victory, victoryClip);
            Lights(60f);
            KeepTheSunsOff(root, suns);
            camera = CapsuleHeroView.Film(root, out target);
            HeroPlace.Build(box, target);
        }

        /// <summary>The player and his mates: he with the page, each mate a frame after the one before him (MatesCome), so that no stop is
        /// longer than one body's.</summary>
        public void ShowTeam(VisualElement box, IReadOnlyList<ResultsTeam.One> team, bool victory, string victoryClip)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !Application.isPlaying)
            {
                HeroPlace.Build(box, null, team);
                return;
            }
            Open();
            Model = Stand("HeroModel", team[0].Bundle, 0f, 0f, MODEL_YAW, victory && team[0].Best, victoryClip);
            Lights(84f);
            KeepTheSunsOff(root, suns);
            camera = CapsuleHeroView.Film(root, out target, CapsuleHeroView.TEAM_W, CapsuleHeroView.TEAM_H);
            HeroPlace.Build(box, target, team);
            root.AddComponent<MatesCome>().Make = i =>
            {
                if (i >= team.Count || root == null)
                    return false;
                ResultsTeam.One who = team[i];
                double from = Time.realtimeSinceStartupAsDouble;
                // (each turned a little to the camera, wherever he stands)
                CharacterModel mate = Stand("MateModel_" + i, who.Bundle, who.X, who.Back, Mathf.PI - 0.7f * who.X / (CapsuleHeroView.CAMERA.z + who.Back),
                    victory && who.Best, "");
                if (mate != null)
                {
                    Mates.Add(mate);
                    OnHisLayer(mate.transform.parent.gameObject);
                }
                LongestMs = Math.Max(LongestMs, (Time.realtimeSinceStartupAsDouble - from) * 1000.0);
                return i + 1 < team.Count;
            };
        }

        /// <summary>The mates who stand there already, and how long (ms) the slowest of them took to make.</summary>
        public readonly List<CharacterModel> Mates = new List<CharacterModel>();
        public double LongestMs { get; private set; }

        void Open()
        {
            root = new GameObject("HeroView") { hideFlags = HideFlags.DontSave };
            root.transform.position = CapsuleHeroView.HOME;
        }

        // one body, `x` m to the right and `back` m behind the hero's place (a capsule when there is no model)
        CharacterModel Stand(string node, string bundle, float x, float back, float yaw, bool victory, string clip)
        {
            var holder = new GameObject(node);
            holder.transform.SetParent(root.transform, false);
            holder.transform.localPosition = GodotVec.ToUnity(new Vector3(x, -HeroPlace.STEP_DOWN, -back));
            holder.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(yaw), 0f);
            CharacterModel body = CharacterModel.Create(holder.transform, bundle ?? "default");
            if (body != null)
            {
                int stays = CharacterClips.ClipOf(string.IsNullOrEmpty(clip) ? "victory_pose" : clip);
                bool cheers = victory && !posed && stays >= 0 && stays != CharacterClips.Victory;
                Pose(body, victory, cheers ? CHEER : clip);
                if (cheers)
                    cheering.Add((body, stays));
            }
            else
                CapsuleHeroView.Part(root, PrimitiveType.Capsule, "HeroStandIn", GodotVec.ToUnity(new Vector3(x, 0.9f - HeroPlace.STEP_DOWN, -back)),
                    new Vector3(0.55f, 0.9f, 0.55f), CapsuleHeroView.BodyColor(bundle));
            return body;
        }

        public void TakePose()
        {
            posed = true;
            foreach ((CharacterModel who, int pose) in cheering)
                if (who != null && who.Playback.Has(pose))
                    who.Playback.Play(pose, 0.25);              // (the gun stays in his hand, unlike with play_victory)
            cheering.Clear();
        }

        void Lights(float cone)
        {
            // the key (a DirectionalLight3D in Godot's own world): a spot from its place, matched at the hero
            Vector3 keyFrom = GodotVec.ToUnity(KEY_FROM), keyAt = GodotVec.ToUnity(KEY_AT);
            Light key = StageLight("KeyLight", keyFrom, LightType.Spot, KEY_COLOR, 12f);
            key.transform.localRotation = Quaternion.LookRotation(keyAt - keyFrom);
            key.spotAngle = cone;
            key.innerSpotAngle = cone - 20f;
            key.intensity = KEY_ENERGY * (keyAt - keyFrom).sqrMagnitude;
            Vector3 middle = new Vector3(0f, CapsuleHeroView.LOOK.y, 0f);
            foreach (var (at, color, name) in new[] { (RIM_SKY, RIM_SKY_COLOR, "RimSky"), (RIM_SUN, RIM_SUN_COLOR, "RimSun") })
            {
                Light rim = StageLight(name, GodotVec.ToUnity(at), LightType.Point, color, RIM_RANGE);
                // Godot's 1 / d as URP's 1 / d^2, the same at the hero's middle
                rim.intensity = RIM_ENERGY * Vector3.Distance(GodotVec.ToUnity(at), middle);
            }
        }

        /// <summary>Puts everything under `stage` on the hero's own layer (LAYER) and takes that layer out of the scene's
        /// directional lights; those that had it go into `suns`.</summary>
        public static void KeepTheSunsOff(GameObject stage, List<Light> suns)
        {
            OnHisLayer(stage);
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional && (l.cullingMask & 1 << LAYER) != 0)
                {
                    l.cullingMask &= ~(1 << LAYER);
                    suns.Add(l);
                }
        }

        static void OnHisLayer(GameObject stage)
        {
            foreach (Transform part in stage.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = LAYER;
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
            Mates.Clear();
            cheering.Clear();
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

    /// <summary>Makes the mates on the page after a team's match, one a frame, when the page's first picture is out.</summary>
    sealed class MatesCome : MonoBehaviour
    {
        /// <summary>Makes mate n (1, 2...); false: there is none after him.</summary>
        public Func<int, bool> Make;
        int next, wait = 1;

        void Update()
        {
            if (wait-- > 0)
                return;
            if (Make == null || !Make(++next))
                Destroy(this);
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
        /// <summary>The same for a whole team: wide.</summary>
        public const int TEAM_W = 1280, TEAM_H = 720;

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
        internal static Camera Film(GameObject root, out RenderTexture target, int w = FILM_W, int h = FILM_H)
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
            target = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "HeroView" };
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
