// What an outfit of this game's own does in the lobby and the WARDROBE (no Godot source: Tools/ported_from/people.txt): the
// light in his clothes (Core.Rules LookGlow; Character.shader), the plate under him in the look's colour, the light behind him,
// and at most LookFrame.PIECES small pictures round him, in one entrance of ENTRANCE_S and then a quiet rest. What each look
// does is a LookShow (LookFx<name>.cs); which look has which stands in the table Looks (LookInfo.Effect).
// LobbyStage.DressStage starts it: a look that was not on him before plays its entrance once, the same look again does not; the
// first lobby after the start of the app plays it too, a lobby come back to does not. Leaving the WARDROBE cuts an entrance
// that still plays there, a tap or a drag does too (Cut).
// Cheap: one mesh with every piece in it and one shadow, so two draws at the most, 24 pieces, no picture larger than 3 % of
// the screen; no entrance and no rest, no work at all (the component sleeps). On LOW, or with VISUAL EFFECTS off, the
// entrance is there without the pieces: the light in his clothes, the plate and the light behind him. While a group's row
// stands beside him there are no pieces either. Nothing is allocated in a frame.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game.World
{
    /// <summary>What LookFx asks the stage (App/Scenes/LobbyStage).</summary>
    public interface ILookStage
    {
        Camera Camera { get; }
        /// <summary>Whether a group's row stands beside the hero.</summary>
        bool LineupOn { get; }
        /// <summary>Whether the WARDROBE is open.</summary>
        bool CameraOnWardrobe { get; }
        /// <summary>Whether the hero is shown as the others see him in a match (WARDROBE's eye, LobbyStage.InMatch.cs).</summary>
        bool InMatchOn { get; }
    }

    public sealed class LookFx : MonoBehaviour
    {
        /// <summary>How long an entrance is (s).</summary>
        public const float ENTRANCE_S = 2.4f;

        /// <summary>Where the rest begins that no entrance came before (s after a start): what an entrance leaves behind, a feather
        /// on the plate, is gone by then.</summary>
        public const float REST_S = 4f;

        /// <summary>How fast an entrance that is cut goes over into the rest, and how softly a rest's pieces come (s).</summary>
        public const float CUT_S = 0.15f, COME_S = 0.4f;

        /// <summary>How softly all but his clothes' light goes, and comes back, when he is shown as in a match (s).</summary>
        public const float AWAY_S = 0.3f;

        /// <summary>The longest step of one frame (s): a long frame (the lobby's first) skips nothing of an entrance.</summary>
        public const float STEP_MAX_S = 0.05f;

        /// <summary>The sheet of the small pictures (Tools/art/look_sheet.py) and the shader that draws it.</summary>
        public const string SHEET = LobbyAura.ArtPath + "look_sheet";
        public const string ShaderName = "LookFx";

        /// <summary>The light pool's alpha while a look's colour is in it.</summary>
        public const float POOL_ALPHA = 0.42f;

        static readonly int SheetId = Shader.PropertyToID("_Sheet");
        static readonly int ZTestId = Shader.PropertyToID("_ZTest");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int GlowMapId = Shader.PropertyToID("_EmissionMap");
        static readonly int EnergyId = Shader.PropertyToID("_EmissionEnergy");
        static readonly int TintId = Shader.PropertyToID("_EmissionTint");
        static readonly int BandId = Shader.PropertyToID("_EmissionBand");
        static readonly int WayId = Shader.PropertyToID("_EmissionWay");

        static readonly int HeadRole = CharacterModel.RoleIndex("head"), HandLRole = CharacterModel.RoleIndex("hand_l"),
            HandRRole = CharacterModel.RoleIndex("hand_r"), HipsRole = CharacterModel.RoleIndex("pelvis");

        static readonly Dictionary<string, LookShow> SHOWS = new Dictionary<string, LookShow>(StringComparer.Ordinal)
        {
            [Looks.KITE] = new LookFxKite(),
            [Looks.PUMP] = new LookFxPump(),
            [Looks.RADIO] = new LookFxRadio(),
            [Looks.LAMPS] = new LookFxLamps(),
        };

        /// <summary>The show of an effect's name (LookInfo.Effect), null when it is none of these.</summary>
        public static LookShow ShowOf(string effect) =>
            effect != null && SHOWS.TryGetValue(effect, out LookShow s) ? s : null;

        readonly LookFrame frame = new LookFrame();
        readonly LookFrame.Corner[] shadowCorners = new LookFrame.Corner[4];

        ILookStage stage;
        Transform hero;
        CharacterModel model;
        MeshRenderer edge, pool;
        Color edgeOwn, poolOwn, backOwn;
        Light back;
        float backStrength;

        Mesh mesh, shadowMesh;
        MeshRenderer pieces, shadow;
        Material material, shadowMaterial;
        MaterialPropertyBlock block;
        Renderer lit;                   // the body that has the block

        LookInfo look;
        LookShow show;
        float at;                       // seconds since the start
        float cutting = -1f;            // seconds since the cut, under 0 while none
        float rested;                   // seconds the rest has gone on (its pieces come softly)
        float away;                     // 1: as in a match, only his clothes' light, and that as dim as there; 0: all of it
        bool entrance, fromWardrobe, pictured = true;

        /// <summary>The show of the outfit he wears, null when it has none.</summary>
        public LookShow Show => show;

        /// <summary>Whether the entrance plays.</summary>
        public bool Playing => show != null && entrance;

        /// <summary>Seconds since the entrance began (from REST_S on at a rest without one).</summary>
        public float At => at;

        /// <summary>The frame drawn last.</summary>
        public LookFrame Frame => frame;

        /// <summary>The two draws: the pieces, and the shadow that crosses him.</summary>
        public MeshRenderer Pieces => pieces;
        public MeshRenderer Shadow => shadow;

        /// <summary>On the stage `parent` (its root), for the hero `hero` (`model`: null while something else stands in for him),
        /// with the plate's edge and pool and the warm light behind him, as they are now: each look gives them back.</summary>
        public static LookFx Create(ILookStage stage, Transform parent, Transform hero, CharacterModel model, MeshRenderer edge,
            MeshRenderer pool, Light back)
        {
            var go = new GameObject("LookFx");
            go.transform.SetParent(parent, false);
            var fx = go.AddComponent<LookFx>();
            fx.stage = stage;
            fx.hero = hero;
            fx.model = model;
            fx.edge = edge;
            fx.pool = pool;
            fx.back = back;
            fx.edgeOwn = Colour(edge);
            fx.poolOwn = Colour(pool);
            if (back != null)
            {
                fx.backOwn = back.color;
                fx.backStrength = back.intensity;
            }
            fx.Build();
            fx.enabled = false;
            return fx;
        }

        void Build()
        {
            Shader shader = MapMaterials.LoadShader(ShaderName);
            var sheet = Resources.Load<Texture2D>(SHEET);
            block = new MaterialPropertyBlock();
            mesh = NewMesh("LookPieces", LookFrame.CORNERS, LookFrame.Triangles());
            shadowMesh = NewMesh("LookShadow", 4, new ushort[] { 0, 1, 2, 0, 2, 3 });
            pieces = NewDraw("LookPieces", mesh, material = new Material(shader) { name = "LookPieces" }, sheet);
            shadow = NewDraw("LookShadow", shadowMesh, shadowMaterial = new Material(shader) { name = "LookShadow" }, sheet);
            shadowMaterial.SetFloat(ZTestId, (float)CompareFunction.Greater);
            shadowMaterial.renderQueue = material.renderQueue - 1;      // (the feathers and sparks are before it)
        }

        static Mesh NewMesh(string name, int corners, ushort[] triangles)
        {
            var m = new Mesh { name = name };
            m.MarkDynamic();
            m.SetVertexBufferParams(corners, LookFrame.LAYOUT);
            m.SetIndexBufferParams(triangles.Length, IndexFormat.UInt16);
            m.SetIndexBufferData(triangles, 0, 0, triangles.Length);
            m.SetSubMesh(0, new SubMeshDescriptor(0, triangles.Length), MeshUpdateFlags.DontRecalculateBounds);
            m.bounds = new Bounds(new Vector3(0f, 1.2f, 0f), new Vector3(5f, 4f, 5f));
            return m;
        }

        MeshRenderer NewDraw(string name, Mesh m, Material mat, Texture2D sheet)
        {
            mat.SetTexture(SheetId, sheet);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = m;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.enabled = false;
            return r;
        }

        // ---------------------------------------------------------------- the look

        /// <summary>He wears `worn` now (null: nobody stands there): its show, from its entrance or from its rest; a look without
        /// one gives the stage its own light back.</summary>
        public void Wear(LookInfo worn, bool plays) => Wear(worn, worn != null ? ShowOf(worn.Effect) : null, plays);

        /// <summary>The same with a show of the caller's.</summary>
        public void Wear(LookInfo worn, LookShow its, bool plays)
        {
            if (lit != null)
                lit.SetPropertyBlock(null);
            lit = null;
            if (show != null && its == null)
                GiveBack();
            look = worn;
            show = its;
            entrance = its != null && plays;
            fromWardrobe = stage != null && stage.CameraOnWardrobe;
            cutting = -1f;
            rested = away = 0f;
            at = plays ? 0f : REST_S;
            enabled = its != null;
            if (its != null)
            {
                Light();
                Step(0f);
            }
        }

        // his clothes' own light: the look's picture in the renderer's block (the model has it from MEDIUM up only; here it is lit
        // on every level, as far as the show says)
        void Light()
        {
            LookGlow g = look?.Glow;
            Texture2D picture = g != null && model != null ? Resources.Load<Texture2D>(CharacterModel.GlowPath(look.Body)) : null;
            lit = picture != null ? model.BodyRenderer : null;
            block.Clear();
            if (lit == null)
                return;
            block.SetTexture(GlowMapId, picture);
            block.SetVector(TintId, new Vector4(g.Color.r, g.Color.g, g.Color.b, 1f));
            block.SetVector(BandId, new Vector4(g.Bands, g.Speed, g.Depth, 0f));
        }

        /// <summary>A tap or a drag: an entrance that plays goes over into the rest at once.</summary>
        public void Cut()
        {
            if (entrance && cutting < 0f)
                cutting = 0f;
        }

        /// <summary>The settings' graphics level (0 LOW) and VISUAL EFFECTS: the small pictures only from MEDIUM up and with the
        /// effects on.</summary>
        public void SetQuality(int graphics, bool effects)
        {
            pictured = graphics >= 1 && effects;
            if (show == null)
                return;
            if (lit != null)
                lit.SetPropertyBlock(null);
            Light();                    // (the model has let its picture go, or loaded it)
            Step(0f);
        }

        // ---------------------------------------------------------------- the frame

        void Update()
        {
            if (stage?.Camera != null && !stage.Camera.enabled)
                return;                 // (a page lies over the stage: nobody sees it, so the time stands)
            Step(Time.unscaledDeltaTime);
        }

        /// <summary>`delta` seconds further. Allocates nothing.</summary>
        public void Step(float delta)
        {
            if (show == null || hero == null)
                return;
            delta = Mathf.Clamp(delta, 0f, STEP_MAX_S);
            if (entrance && fromWardrobe && stage != null && !stage.CameraOnWardrobe)
                Cut();                  // (he takes off what was only looked at: LobbyStage.DressStage)
            bool inMatch = stage != null && stage.InMatchOn;
            if (inMatch)
                Cut();
            away = Mathf.MoveTowards(away, inMatch ? 1f : 0f, delta / AWAY_S);
            at += delta;
            if (entrance && cutting < 0f && at >= ENTRANCE_S)
                entrance = false;
            if (cutting >= 0f && (cutting += delta) >= CUT_S)
            {
                cutting = -1f;
                entrance = false;
                rested = 0f;
                at = REST_S;
            }
            if (!entrance)
                rested += delta;
            Look();
            float gone = cutting >= 0f ? Mathf.Clamp01(cutting / CUT_S) : 0f;
            float glow = 1f, plate = 1f, behind = 1f, hall = 1f, from = 0f, reach = 1000f, soft = 1f;
            if (gone > 0f)
            {
                show.Draw(frame, REST_S);           // (where the light is going to)
                glow = frame.Glow; plate = frame.Plate; behind = frame.Back; hall = frame.Hall;
                from = frame.GlowFrom; reach = frame.GlowReach; soft = frame.GlowSoft;
                Look();
            }
            bool small = pictured && (stage == null || !stage.LineupOn);
            frame.Fade = !small ? 0f : gone > 0f ? 1f - gone : at >= REST_S ? Mathf.Clamp01(rested / COME_S) : 1f;
            frame.Fade *= 1f - away;
            show.Draw(frame, at);
            if (gone > 0f)
            {
                frame.Glow = Mathf.Lerp(frame.Glow, glow, gone);
                frame.Plate = Mathf.Lerp(frame.Plate, plate, gone);
                frame.Back = Mathf.Lerp(frame.Back, behind, gone);
                frame.Hall = Mathf.Lerp(frame.Hall, hall, gone);
                if (gone > 0.5f)
                {
                    frame.GlowFrom = from;
                    frame.GlowReach = reach;
                    frame.GlowSoft = soft;
                }
            }
            if (away > 0f)
            {
                frame.Glow = Mathf.Lerp(frame.Glow, CharacterModel.MATCH_GLOW, away);
                frame.Plate *= 1f - away;
                frame.Hall = Mathf.Lerp(frame.Hall, 1f, away);
            }
            frame.End();
            Write();
        }

        // where the camera and his body are now (no camera, as in a test without a stage: straight before him)
        void Look()
        {
            Vector3 feet = hero.position;
            transform.SetPositionAndRotation(feet, Quaternion.identity);
            Camera camera = stage?.Camera;
            Vector3 toward = Vector3.forward, across = Vector3.left, up = Vector3.up;
            if (camera != null)
            {
                Transform c = camera.transform;
                toward = c.position - feet;
                toward.y = 0f;
                toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector3.forward;
                across = c.right;
                up = c.up;
            }
            Vector3 right = Vector3.Cross(toward, Vector3.up);
            frame.Begin(across, up, right, toward);
            frame.Facing = Vector3.Dot(hero.forward, toward);
            if (model == null || !model.HasPose)
            {
                frame.Head = new Vector3(0f, 1.62f, 0f);
                frame.HandLeft = new Vector3(-0.3f, 0.85f, 0.05f);
                frame.HandRight = new Vector3(0.3f, 0.85f, 0.05f);
                frame.Hips = new Vector3(0f, 0.95f, 0f);
                return;
            }
            Vector3 Of(int role)
            {
                Vector3 d = model.BonePosition(role) - feet;
                return new Vector3(Vector3.Dot(d, right), d.y, Vector3.Dot(d, toward));
            }
            frame.Head = Of(HeadRole) + new Vector3(0f, 0.09f, 0f);     // (the bone is the neck's end)
            Vector3 l = Of(HandLRole), r = Of(HandRRole);
            frame.HandLeft = l.x < r.x ? l : r;
            frame.HandRight = l.x < r.x ? r : l;
            frame.Hips = Of(HipsRole);
        }

        void Write()
        {
            float bright = 1f / Mathf.Max(frame.Hall, 0.1f);            // (the hall's dark is the picture's: his own light stays)
            bool any = frame.Count > 0;
            if (any)
                mesh.SetVertexBufferData(frame.Corners, 0, 0, LookFrame.CORNERS, 0,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            pieces.enabled = any;
            bool dark = frame.Shadow * frame.Fade > 0.004f;
            if (dark)
            {
                frame.Shade(shadowCorners);
                shadowMesh.SetVertexBufferData(shadowCorners, 0, 0, 4, 0,
                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
            shadow.enabled = dark;
            if (lit != null)
            {
                block.SetFloat(EnergyId, look.Glow.Energy * frame.Glow * bright);
                block.SetVector(WayId, new Vector4(hero.position.y + frame.GlowFrom, frame.GlowReach, 1f / Mathf.Max(frame.GlowSoft, 0.01f), 0f));
                lit.SetPropertyBlock(block);
            }
            Color c = show.Plate;
            Tint(edge, Color.LerpUnclamped(edgeOwn, c, Mathf.Min(frame.Plate, 1f)), Mathf.Max(frame.Plate, 1f) * bright, edgeOwn.a);
            Tint(pool, Color.LerpUnclamped(poolOwn, c, Mathf.Min(frame.Plate, 1f)), bright, Mathf.Clamp01(Mathf.LerpUnclamped(poolOwn.a, POOL_ALPHA, frame.Plate)));
            if (back != null)
            {
                back.color = Color.LerpUnclamped(backOwn, c, 0.6f * Mathf.Min(frame.Plate, 1f));
                if (away <= 0f)
                    back.intensity = backStrength * frame.Back;     // (as in a match: the stage dims its lamps itself)
            }
            LobbyLook.SetHall(frame.Hall);
        }

        // albedo_color as written (sRGB: MapMaterials.Standard's _BaseColor)
        static Color Colour(MeshRenderer r) =>
            r != null && r.sharedMaterial != null ? (Color)r.sharedMaterial.GetVector(BaseColorId) : Color.white;

        static void Tint(MeshRenderer r, Color c, float shine, float alpha)
        {
            if (r != null && r.sharedMaterial != null)
                r.sharedMaterial.SetVector(BaseColorId, new Vector4(c.r * shine, c.g * shine, c.b * shine, alpha));
        }

        // the stage's own light again (LobbyStage.DressStage colours the plate for a look without a show)
        void GiveBack()
        {
            pieces.enabled = shadow.enabled = false;
            Tint(edge, edgeOwn, 1f, edgeOwn.a);
            Tint(pool, poolOwn, 1f, poolOwn.a);
            if (back != null)
            {
                back.color = backOwn;
                back.intensity = backStrength;
            }
            LobbyLook.SetHall(1f);
        }

        /// <summary>Its meshes and materials go with it (OnDestroy; an edit-mode caller calls it before DestroyImmediate).</summary>
        public void Release()
        {
            if (lit != null)
                lit.SetPropertyBlock(null);
            lit = null;
            show = null;
            enabled = false;
            LobbyLook.SetHall(1f);
            Drop(ref mesh);
            Drop(ref shadowMesh);
            Drop(ref material);
            Drop(ref shadowMaterial);
        }

        static void Drop<T>(ref T o) where T : UnityEngine.Object
        {
            if (o != null)
            {
                if (Application.isPlaying)
                    Destroy(o);
                else
                    DestroyImmediate(o);
            }
            o = null;
        }

        void OnDestroy() => Release();
    }
}
