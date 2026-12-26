// sp-lineup lane: lobby.gd's group line-up on the stage, its 3D half: _build_lineup (LineUp: the round platforms
// Platform_0 .. 3 with their disc, ring band, top ring and pool, the ring art made in memory as GradientTexture2D),
// group_view (GroupMembers) with _build_member_lights (MemberLight_1 .. 3) and _sync_member_lights, show_group_members'
// models (_add_member: GroupModel_<n> on its spot, its idle from a place of its own, scaled in; _drop_member:
// GroupModelGone scaled out; an outfit changed in place; _share_looks' "cast no shadow"), _sync_lineup (the hex podium
// out, the hero down onto his platform, the aura's line-up wolf, the key and fill lights for the row, each platform
// scaled in or out) and _main_view's frame for the row (CAM_GROUP_*). The 2D lobby drives it
// (UI/Screens/Lobby/Lobby.Lineup.cs, ILineupStage); the decisions and numbers are Core.Rules' LineupRules.
// A member's light lights him alone: Godot puts his meshes on render layer MEMBER_LIGHT_BIT << slot and the light's
// cull mask on that layer only; here his renderers go on Unity layer MEMBER_LAYER + slot and the light's culling mask is
// that layer (URP's per-object lights honour it, as the maps' lights that skip LAYER_WALLS).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage : ILineupStage
    {
        /// <summary>The Unity layer of the first member's meshes (MEMBER_LIGHT_BIT is Godot's 1 &lt;&lt; 16); the others
        /// follow (16, 17, 18: unnamed and unused in the project's TagManager).</summary>
        public const int MEMBER_LAYER = 16;

        /// <summary>A member's model under its holder wearing a bundle (the chars lane's CharacterModel:
        /// IntegrationHooks.InstallHero); null: the capsule stand-in, as the hero's.</summary>
        public static Func<Transform, string, ICharacterModel> NewMember { get; set; }

        /// <summary>_lineup: "LineUp", the round platforms (hidden until the row stands).</summary>
        public GameObject LineUp { get; private set; }

        /// <summary>group_view: "GroupMembers", the members' models and their lights (hidden while WARDROBE is open).</summary>
        public GameObject GroupView { get; private set; }

        /// <summary>MemberLight_1 .. 3 (_build_member_lights).</summary>
        public Light[] MemberLights { get; } = new Light[LineupRules.SPOTS];

        /// <summary>_lineup_on: the row stands (members and no WARDROBE).</summary>
        public bool LineupOn => lineupOn;

        /// <summary>_member_models.size(): the members standing (not the ones scaling out).</summary>
        public int MemberCount => members.Count;

        /// <summary>The graphics level the stage was last set to (SetQuality): the members' lights and glow follow it.</summary>
        public int GraphicsLevel => graphicsLevel;

        sealed class Member
        {
            public string Id = "";
            public int Slot;
            public string Bundle = "";
            public Transform Holder;
            public ICharacterModel Model;
            public LineupTween Scale;
            public float Greets;        // he waves in so many seconds (0: he has; LobbyStage.Acts.cs)
        }

        readonly Dictionary<string, Member> members = new Dictionary<string, Member>(StringComparer.Ordinal);
        readonly List<Member> leaving = new List<Member>();         // GroupModelGone: scaling out, then destroyed
        readonly Transform[] platforms = new Transform[LineupRules.SPOTS + 1];
        readonly bool[] platShown = new bool[LineupRules.SPOTS + 1];       // _plat_shown
        readonly LineupTween[] platTween = new LineupTween[LineupRules.SPOTS + 1];   // _plat_tweens
        readonly bool[] platHide = new bool[LineupRules.SPOTS + 1];        // the running tween hides it at its end
        readonly bool[] slotTaken = new bool[LineupRules.SPOTS + 1];       // (scratch: 0 the hero, n member spot n)
        bool lineupOn;
        int graphicsLevel = 1;
        GameObject hexPodium;
        Material plateMat;          // _plate_mat: the podium's diamond plate, which tops the round platforms too

        // ---------------------------------------------------------------- building (lobby.gd _build_lineup)

        /// <summary>
        /// _build_lineup: LineUp (hidden) with Platform_0 under the hero (PLATFORM_R, HERO_RING) and Platform_1 .. 3 on
        /// the member spots (PLATFORM_R_MEMBER, MEMBER_COLORS): each a low disc of the podium's plate (LINEUP_TOP high,
        /// 6 % wider at its foot, no shadow), a band round its side (the band gradient, added), a thin ring of light on its
        /// top (the ring gradient) and a pool of light on the floor (glow.png, 3.4 x its radius), in its colour. Built once;
        /// nothing runs per frame. Calmer than lobby.gd's (Tools/ported_from/look.txt, THE LOBBY'S YARD): one line round its
        /// upper edge, one thin ring, little light on the ground.
        /// </summary>
        void BuildLineup()
        {
            LineUp = new GameObject("LineUp");
            LineUp.transform.SetParent(Root.transform, false);
            hexPodium = Root.transform.Find("HexPodium")?.gameObject;
            Texture2D band = Gradient("LineupBand", 4, 64, false, BAND_OFFSETS, BAND_COLORS);
            Texture2D ring = Gradient("LineupRing", 128, 128, true, RING_OFFSETS, RING_COLORS);
            Texture2D glow = Tex("glow");
            for (int i = 0; i <= LineupRules.SPOTS; i++)
            {
                bool hero = i == 0;
                float r = hero ? LineupRules.PLATFORM_R : LineupRules.PLATFORM_R_MEMBER;
                Color col = ToColor(hero ? LineupRules.HERO_RING : LineupRules.MEMBER_COLORS[i - 1]);
                GVec3 spot = hero ? GVec3.ZERO : LineupRules.MEMBER_SPOTS[i - 1];
                var p = new GameObject("Platform_" + i);
                p.transform.SetParent(LineUp.transform, false);
                p.transform.localPosition = GodotSpace.ToUnity(new GVec3(spot.x, 0f, spot.z));
                platforms[i] = p.transform;
                float h = LineupRules.LINEUP_TOP;
                Part("Disc", p.transform, Cylinder("LineupDisc" + i, r, r * 1.06f, h, true, true), plateMat,
                    new Vector3(0f, h * 0.5f, 0f), Vector3.one);
                Part("Ring", p.transform, Cylinder("LineupRing" + i, r + 0.012f, r * 1.06f + 0.012f, h, false, false),
                    Unshaded("LineupRing" + i, col, true, band), new Vector3(0f, h * 0.5f, 0f), Vector3.one);
                Part("TopRing", p.transform, Quad("LineupTopRing" + i, new Vector2(r * 2f, r * 2f), true),
                    Unshaded("LineupTopRing" + i, WithAlpha(col, RING_ALPHA), true, ring), new Vector3(0f, h + 0.004f, 0f), Vector3.one);
                if (glow != null)
                    Part("Pool", p.transform, Quad("LineupPool" + i, new Vector2(r * 3.4f, r * 3.4f), true),
                        Unshaded("LineupPool" + i, WithAlpha(col, POOL_ALPHA), true, glow), new Vector3(0f, 0.012f, 0f), Vector3.one);
                p.SetActive(false);
            }
            LineUp.SetActive(false);
        }

        /// <summary>How strong a platform's ring and its light on the ground are.</summary>
        public const float RING_ALPHA = 0.7f, POOL_ALPHA = 0.26f;

        // the band round a platform's side, top to foot (GradientTexture2D 4 x 64, fill_from (0, 0) to (0, 1))
        static readonly float[] BAND_OFFSETS = { 0f, 0.16f, 0.24f, 1f };
        static readonly Color[] BAND_COLORS =
        {
            new Color(0.85f, 0.85f, 0.85f, 0.85f), new Color(0.8f, 0.8f, 0.8f, 0.8f), new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f),
        };
        // the ring on a platform's top, from its middle out (GradientTexture2D 128 x 128, FILL_RADIAL)
        static readonly float[] RING_OFFSETS = { 0f, 0.8f, 0.85f, 0.89f, 0.94f, 1f };
        static readonly Color[] RING_COLORS =
        {
            new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f), Color.white, Color.white, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f),
        };

        /// <summary>
        /// lobby.gd _gradient as a GradientTexture2D made in memory: `w` x `h` pixels (sRGB, as Godot's albedo textures),
        /// each the gradient (linear between its stops) at the pixel's middle: down the texture from its top
        /// (fill_from (0, 0) to (0, 1)), or `radial`: out from its middle to the middle of its right edge (FILL_RADIAL,
        /// fill_from (0.5, 0.5) to (1, 0.5)). Unity's rows count from the bottom: the top row is the gradient's start, so
        /// a mesh's v of 1 (Unity) reads what Godot's v of 0 does.
        /// </summary>
        Texture2D Gradient(string name, int w, int h, bool radial, float[] offsets, Color[] colors)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float gy = (h - 1 - y + 0.5f) / h;     // (Godot's y down from the top, the pixel's middle)
                for (int x = 0; x < w; x++)
                {
                    float gx = (x + 0.5f) / w;
                    float t = radial ? Mathf.Sqrt((gx - 0.5f) * (gx - 0.5f) + (gy - 0.5f) * (gy - 0.5f)) / 0.5f : gy;
                    px[y * w + x] = GradientAt(offsets, colors, t);
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            made.Add(tex);
            return tex;
        }

        /// <summary>Gradient.sample(t): linear between the stops, the first and last colours outside them.</summary>
        static Color GradientAt(float[] offsets, Color[] colors, float t)
        {
            if (t <= offsets[0])
                return colors[0];
            for (int i = 1; i < offsets.Length; i++)
            {
                if (t <= offsets[i])
                {
                    float k = (t - offsets[i - 1]) / Mathf.Max(offsets[i] - offsets[i - 1], 1e-6f);
                    return Color.LerpUnclamped(colors[i - 1], colors[i], k);
                }
            }
            return colors[colors.Length - 1];
        }

        /// <summary>
        /// A CylinderMesh (40 radial segments, one ring) about its middle: `top` and `bottom` radii, `height` tall, smooth
        /// sides; `caps`: its top (its foot stands on the floor, never seen). `plate`: the diamond plate's UVs (the side
        /// by its length round and its height, the top from above, PLATE_UV a metre: the plate's triplanar look on its
        /// faces), else the band's (u round it, Unity's v 1 at the top to 0 at the foot: Godot's side v 0 .. 0.5 with
        /// uv1_scale (1, 2, 1)).
        /// </summary>
        Mesh Cylinder(string name, float top, float bottom, float height, bool caps, bool plate)
        {
            const int SEG = 40;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var t = new List<int>();
            float hh = height * 0.5f;
            for (int i = 0; i <= SEG; i++)
            {
                float a = i * Mathf.PI * 2f / SEG;
                float s = Mathf.Sin(a), c = Mathf.Cos(a);
                Vector3 normal = new Vector3(s * height, bottom - top, c * height).normalized;
                v.Add(new Vector3(s * top, hh, c * top));
                v.Add(new Vector3(s * bottom, -hh, c * bottom));
                n.Add(normal);
                n.Add(normal);
                if (plate)
                {
                    uv.Add(new Vector2(a * top, height) * PLATE_UV);
                    uv.Add(new Vector2(a * bottom, 0f) * PLATE_UV);
                }
                else
                {
                    uv.Add(new Vector2((float)i / SEG, 1f));
                    uv.Add(new Vector2((float)i / SEG, 0f));
                }
            }
            for (int i = 0; i < SEG; i++)
            {
                int k = i * 2;
                // (top i, bottom i, bottom i + 1, top i + 1): wound to face out
                AddTri(t, v, k, k + 1, k + 3, n[k]);
                AddTri(t, v, k, k + 3, k + 2, n[k]);
            }
            if (caps)
            {
                int c0 = v.Count;
                v.Add(new Vector3(0f, hh, 0f));
                n.Add(Vector3.up);
                uv.Add(Vector2.zero);
                for (int i = 0; i <= SEG; i++)
                {
                    float a = i * Mathf.PI * 2f / SEG;
                    var p = new Vector3(Mathf.Sin(a) * top, hh, Mathf.Cos(a) * top);
                    v.Add(p);
                    n.Add(Vector3.up);
                    uv.Add(new Vector2(p.x, p.z) * PLATE_UV);
                }
                for (int i = 0; i < SEG; i++)
                    AddTri(t, v, c0, c0 + 1 + i, c0 + 2 + i, Vector3.up);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            made.Add(mesh);
            return mesh;
        }

        /// <summary>One triangle wound to face `normal` (Unity's front faces: (b - a) x (c - a) points out).</summary>
        static void AddTri(List<int> t, List<Vector3> v, int a, int b, int c, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), normal) >= 0f)
            {
                t.Add(a); t.Add(b); t.Add(c);
            }
            else
            {
                t.Add(a); t.Add(c); t.Add(b);
            }
        }

        static Color ToColor(GColor c) => new Color(c.r, c.g, c.b, c.a);

        static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        /// <summary>
        /// group_view ("GroupMembers") and _build_member_lights: "The members' lights (MemberLight_&lt;n&gt; under
        /// GroupMembers, MEMBER_LIGHT), built once and hidden until their places are taken": each outside its spot
        /// (MemberLightAt), looking at the member's middle, in its spot's colour, lighting that member alone (MEMBER_LAYER +
        /// its slot).
        /// </summary>
        void BuildGroupView()
        {
            GroupView = new GameObject("GroupMembers");
            GroupView.transform.SetParent(Root.transform, false);
            for (int i = 0; i < LineupRules.SPOTS; i++)
            {
                GVec3 at = LineupRules.MemberLightAt(i);
                GVec3 aim = LineupRules.MemberLightAim(i);
                Light l = Spot("MemberLight_" + (i + 1), new Vector3(at.x, at.y, at.z), new Vector3(aim.x, aim.y, aim.z),
                    LineupRules.MEMBER_LIGHT_ENERGY, LineupRules.MEMBER_LIGHT_RANGE, LineupRules.MEMBER_LIGHT_ANGLE,
                    ToColor(LineupRules.MEMBER_COLORS[i]));
                l.transform.SetParent(GroupView.transform, true);
                l.cullingMask = 1 << (MEMBER_LAYER + i);
                l.gameObject.SetActive(false);
                MemberLights[i] = l;
            }
        }

        // ---------------------------------------------------------------- the members (show_group_members' 3D part)

        /// <summary>
        /// show_group_members' models: a member gone from `others` scales out (_drop_member), a new one is added on his
        /// spot (_add_member), one whose outfit changed wears it (apply_bundle); then _sync_member_lights. `others`:
        /// (id, slot, bundle) of each member standing now (LineupRules.Others, MemberSlots).
        /// </summary>
        public void ShowMembers(IReadOnlyList<(string id, int slot, string bundle)> others)
        {
            List<string> gone = null;
            foreach (var kv in members)
            {
                bool still = false;
                for (int i = 0; i < others.Count; i++)
                    still |= string.Equals(others[i].id, kv.Key, StringComparison.Ordinal);
                if (!still)
                    (gone ??= new List<string>()).Add(kv.Key);
            }
            if (gone != null)
                foreach (string id in gone)
                    DropMember(id);
            for (int i = 0; i < others.Count; i++)
            {
                var (id, slot, bundle) = others[i];
                if (!members.TryGetValue(id, out Member m) || m.Holder == null)
                    AddMember(id, slot, bundle);
                else if (!string.Equals(m.Bundle, bundle, StringComparison.Ordinal))
                    DressMember(m, bundle);
            }
            SyncMemberLights();
        }

        /// <summary>
        /// _add_member: GroupModel_&lt;slot + 1&gt; on MEMBER_SPOTS[slot] turned MEMBER_YAWS[slot], set up in `bundle` with no
        /// gun, its lobby idle (play_lobby) "from a place of its own in the idle: members who join together never sway in
        /// step", sharing the stage's looks (no shadow), on his light's layer, its outfit's glow as the graphics level
        /// has it, scaled in from 0.01 to MEMBER_SCALE (0.3 s, TRANS_BACK out).
        /// </summary>
        void AddMember(string id, int slot, string bundle)
        {
            var holder = new GameObject("GroupModel_" + (slot + 1));
            holder.transform.SetParent(GroupView.transform, false);
            holder.transform.localPosition = GodotSpace.ToUnity(LineupRules.MEMBER_SPOTS[slot]);
            holder.transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg(LineupRules.MEMBER_YAWS[slot]), 0f);
            ICharacterModel model = NewMember?.Invoke(holder.transform, bundle) ?? new CapsuleHero(holder.transform,
                Std("MemberStandIn" + slot, new Color(0.86f, 0.86f, 0.9f), 0.7f, 0f), Std("MemberVisor" + slot, new Color(0.1f, 0.1f, 0.12f), 0.4f, 0f));
            model.Setup(bundle ?? "", false);
            if (model is CharacterModel man)
                man.PoseChoice = PoseIn(CharacterClips.EASY, bundle);       // (as the player's own man; Godot's stand in lobby_idle)
            model.PlayLobby(false);
            if (model is CharacterModel cm && cm.Playback.Current >= 0)
                cm.Playback.Seek(Pcg32.Global.Randf() * cm.Playback.ClipLength(cm.Playback.Current));
            model.SetGlow(graphicsLevel >= 1);
            var m = new Member { Id = id, Slot = slot, Bundle = bundle ?? "", Holder = holder.transform, Model = model };
            ShareLooks(m);
            holder.transform.localScale = Vector3.one * LineupRules.GONE_SCALE;
            m.Scale.Start(LineupRules.GONE_SCALE, LineupRules.MEMBER_SCALE, LineupRules.MEMBER_IN_S, false);
            members[id] = m;
            Greet(m);
        }

        /// <summary>apply_bundle on a member whose outfit changed; his meshes go back on his layer, without a shadow.</summary>
        void DressMember(Member m, string bundle)
        {
            m.Bundle = bundle ?? "";
            m.Model?.ApplyBundle(m.Bundle);
            ShareLooks(m);
        }

        /// <summary>_share_looks' part Unity needs (the models share the imported materials already): a member's meshes
        /// cast no shadow ("the phone's budget"); and _add_member's layer bit: every part on MEMBER_LAYER + his slot.</summary>
        void ShareLooks(Member m)
        {
            if (m.Holder == null)
                return;
            int layer = MEMBER_LAYER + m.Slot;
            foreach (Transform t in m.Holder.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
            foreach (Renderer r in m.Holder.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>_drop_member: out of the row at once (MemberCount), the model renamed GroupModelGone and scaled to 0.01
        /// (0.2 s, TRANS_BACK in), then freed.</summary>
        void DropMember(string id)
        {
            if (!members.TryGetValue(id, out Member m))
                return;
            members.Remove(id);
            if (m.Holder == null)
                return;
            m.Holder.name = "GroupModelGone";
            m.Scale.Start(m.Holder.localScale.x, LineupRules.GONE_SCALE, LineupRules.MEMBER_OUT_S, true);
            leaving.Add(m);
        }

        /// <summary>_sync_member_lights: "Each member's light on while his place is taken, from MEDIUM up (on LOW the row
        /// keeps its platforms' colours only). Called on a group change and a graphics change, never per frame."</summary>
        public void SyncMemberLights()
        {
            bool lit = graphicsLevel >= 1;
            for (int i = 0; i < LineupRules.SPOTS; i++)
            {
                bool taken = false;
                foreach (var kv in members)
                    taken |= kv.Value.Slot == i;
                if (MemberLights[i] != null)
                    MemberLights[i].gameObject.SetActive(lit && taken);
            }
        }

        /// <summary>_apply_quality's part for the row: the level kept, each member's outfit glow (set_glow(g >= 1)), the
        /// members' lights (_sync_member_lights).</summary>
        void SetLineupQuality(int graphics)
        {
            graphicsLevel = graphics;
            foreach (var kv in members)
                kv.Value.Model?.SetGlow(graphics >= 1);
            SyncMemberLights();
        }

        // ---------------------------------------------------------------- the row (lobby.gd _sync_lineup)

        /// <summary>
        /// _sync_lineup's stage for `on` (the row stands: members and no WARDROBE): "the hexagonal podium gives way to the
        /// round platforms (the hero steps down onto his, LINEUP_TOP; each taken spot's scales in, a spot left scales out),
        /// the aura's wolf draws in beside the hero (LobbyAura.set_lineup), the key and fill lights take the whole row
        /// (KEY_ANGLE, FILL_POS)"; alone, the podium is back (the yard has no emblem here). Acts only on a change, or `force` (the spots may have changed), and then only on the
        /// platforms whose state changed.
        /// </summary>
        public void SyncLineup(bool on, bool force)
        {
            if (on == lineupOn && !force)
                return;
            lineupOn = on;
            if (hexPodium != null)
                hexPodium.SetActive(!on);
            if (heroHolder != null)
                heroHolder.localPosition = new Vector3(0f, on ? LineupRules.LINEUP_TOP : PODIUM_TOP, 0f);
            Aura?.SetLineup(on);
            int k = on ? 1 : 0;
            Light key = LightNamed("KeyLight");
            if (key != null)
                key.spotAngle = LineupRules.KEY_ANGLE[k] * 2f;
            Light fill = LightNamed("FillLight");
            if (fill != null)
            {
                GVec3 fp = LineupRules.FILL_POS[k];
                var godotPos = new Vector3(fp.x, fp.y, fp.z);
                fill.transform.localPosition = GodotVec.ToUnity(godotPos);
                fill.range = LineupRules.FILL_RANGE[k];
            }
            if (LineUp == null)
                return;
            LineUp.SetActive(on);
            Array.Clear(slotTaken, 0, slotTaken.Length);
            slotTaken[0] = true;
            foreach (var kv in members)
                slotTaken[kv.Value.Slot + 1] = true;
            for (int i = 0; i < platforms.Length; i++)
            {
                Transform p = platforms[i];
                bool want = on && slotTaken[i];
                if (p == null || want == platShown[i])
                    continue;
                platShown[i] = want;
                platTween[i].Running = false;
                if (want)
                {
                    p.gameObject.SetActive(true);
                    p.localScale = new Vector3(LineupRules.GONE_SCALE, 1f, LineupRules.GONE_SCALE);
                    platTween[i].Start(LineupRules.GONE_SCALE, 1f, LineupRules.PLATFORM_IN_S, false);
                    platHide[i] = false;
                }
                else if (on)
                {
                    // its member left (the model scales out the same way, _drop_member)
                    platTween[i].Start(p.localScale.x, LineupRules.GONE_SCALE, LineupRules.PLATFORM_OUT_S, true);
                    platHide[i] = true;
                }
                else
                    p.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// One frame of the row (`delta` s): group_view shown unless WARDROBE is open (`groupShown`: "the wardrobe's view is
        /// the hero's alone"), the members' and the platforms' scale tweens, a member scaled out freed. Allocates nothing.
        /// </summary>
        public void StepLineup(double delta, bool groupShown)
        {
            if (GroupView != null && GroupView.activeSelf != groupShown)
                GroupView.SetActive(groupShown);
            ShowPlaces(groupShown && members.Count == 0);       // (not in Godot)
            ShowNear(groupShown && members.Count == 0);         // (nor this)
            foreach (var kv in members)
            {
                Member m = kv.Value;
                if (!m.Scale.Running || m.Holder == null)
                    continue;
                float s = m.Scale.Step(delta);
                m.Holder.localScale = new Vector3(s, s, s);
            }
            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                Member m = leaving[i];
                if (m.Holder == null)
                {
                    leaving.RemoveAt(i);
                    continue;
                }
                float s = m.Scale.Step(delta);
                m.Holder.localScale = new Vector3(s, s, s);
                if (!m.Scale.Running)
                {
                    FreeMember(m.Holder.gameObject);
                    leaving.RemoveAt(i);
                }
            }
            for (int i = 0; i < platforms.Length; i++)
            {
                if (!platTween[i].Running || platforms[i] == null)
                    continue;
                float s = platTween[i].Step(delta);
                platforms[i].localScale = new Vector3(s, 1f, s);
                if (!platTween[i].Running && platHide[i])
                    platforms[i].gameObject.SetActive(false);
            }
        }

        // tw.tween_callback(cm.queue_free): freed at the frame's end (at once outside play mode: an edit-mode test's stage)
        static void FreeMember(GameObject go)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(go);
            else
                UnityEngine.Object.DestroyImmediate(go);
        }

        Light LightNamed(string name)
        {
            if (Lights == null)
                return null;
            foreach (Light l in Lights)
                if (l != null && string.Equals(l.name, name, StringComparison.Ordinal))
                    return l;
            return null;
        }

        /// <summary>The members standing: their ids (tests, the plates).</summary>
        public IEnumerable<string> MemberIds => members.Keys;

        /// <summary>A member's model (null: none by that id).</summary>
        public ICharacterModel MemberModel(string id) => members.TryGetValue(id, out Member m) ? m.Model : null;

        /// <summary>A member's holder (GroupModel_&lt;n&gt;; null: none by that id).</summary>
        public Transform MemberHolder(string id) => members.TryGetValue(id, out Member m) ? m.Holder : null;

        /// <summary>A member's spot (-1: none by that id).</summary>
        public int MemberSlot(string id) => members.TryGetValue(id, out Member m) ? m.Slot : -1;

        /// <summary>The bundle a member was last dressed in ("" none).</summary>
        public string MemberBundle(string id) => members.TryGetValue(id, out Member m) ? m.Bundle : "";

        /// <summary>Platform_&lt;i&gt; (0 the hero's).</summary>
        public Transform Platform(int i) => platforms[i];

        /// <summary>How many members are still scaling out (GroupModelGone).</summary>
        public int LeavingCount => leaving.Count;

        // ---------------------------------------------------------------- the camera (_main_view for the row)

        /// <summary>
        /// on_group_changed's frame: "the camera frames the row while members stand in it (back on the hero alone when
        /// alone again)": to _main_view over 0.45 s when its place changed (the lobby asks only with WARDROBE closed).
        /// </summary>
        public void FrameMainView()
        {
            var (pos, _) = MainView(Aspect(), members.Count > 0);
            Vector3 to = GodotSpace.ToUnity(pos);
            if (Camera != null && !CameraOnWardrobe && (to - camToPos).sqrMagnitude > 1e-8f)
                MoveCamera(false);
        }

        // ---------------------------------------------------------------- the plates' anchors (lobby_plate.gd place)

        /// <summary>
        /// Where a plate's character is on the lobby's panel (`panel`): `id` null for the hero, else a member's.
        /// `lifted`: its feet + LIFT (what an alone plate centres on), `feet` and `rim`: its feet and its feet + (0, 0, r)
        /// in Godot's space (the platform's front rim). False without a camera, without that character, with it hidden
        /// (is_visible_in_tree) or with the lifted point behind the camera (is_position_behind: nearer than the near plane).
        /// </summary>
        public bool PlatePoints(string id, float r, IPanel panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim)
        {
            lifted = feet = rim = default;
            Transform t = id == null ? heroHolder : (members.TryGetValue(id, out Member m) ? m.Holder : null);
            Camera cam = Camera;
            if (t == null || cam == null || panel == null || !t.gameObject.activeInHierarchy)
                return false;
            Vector3 f = t.position;
            Vector3 p = f + new Vector3(0f, LineupRules.LIFT, 0f);
            if (cam.WorldToViewportPoint(p).z < cam.nearClipPlane)
                return false;
            lifted = RuntimePanelUtils.CameraTransformWorldToPanel(panel, p, cam);
            feet = RuntimePanelUtils.CameraTransformWorldToPanel(panel, f, cam);
            Vector3 front = Root != null ? Root.transform.TransformDirection(GodotVec.ToUnity(new Vector3(0f, 0f, r))) : GodotVec.ToUnity(new Vector3(0f, 0f, r));
            rim = RuntimePanelUtils.CameraTransformWorldToPanel(panel, f + front, cam);
            return true;
        }
    }
}
