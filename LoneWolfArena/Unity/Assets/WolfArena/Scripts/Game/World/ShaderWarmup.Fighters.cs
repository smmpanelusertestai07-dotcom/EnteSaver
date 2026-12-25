// Wardrobe lane (STEP 2): scripts/shader_warmup.gd on main (63d87e2), its fighters (ShaderWarmup.cs's "NOT HERE YET"
// note is this file): '"A fighter (outfit and gun) in front of that camera, as a match shows one at once. ... and an enemy
// beside it with the ENEMY OUTLINE (its stencil variants and the hull's shader). Looks with shaders of their own on a
// teammate and an enemy each, unless the player wears them already: the legendary outfit (its body, BundleBody; its
// skins, glowing or not, when bodies are off) and a body with open sheets (double-sided: BLAZE RUNNER's, the same shader
// as VOID PHANTOM's and GOLD STRIKE's), which bots wear too."' Then finish()'s part: the bodies' maps let go.
// THE UNITY OF IT:
//  - the fighters are the chars lane's CharacterModel (Create: setup(bundle) with the gun shown), under the stage as
//    Godot's are under the map's root, built with the map (BuildStage's call line, while the stage is still inactive and
//    before its colliders and lights are switched off: a model has neither), at Godot's places in the map's Godot space:
//    FIGHTER_AHEAD m from spawn A towards the zone's centre, the enemy FIGHTER_GAP m to the spawn camera's right, the
//    others FIGHTER_GAP m apart to its left (the camera's basis at spawn A as Look places it), unturned (Godot's -Z, the
//    model's front, is Unity's +Z).
//  - only with a GameState (Services): Godot's Game.profile is always there (an autoload); here the profile is the data
//    lane's GameState, which the game registers (AppRoot) before the boot screen starts the warm-up. Without one (the
//    world lane's tests of the stage alone, Tests/Game/World/ShaderWarmupTests.cs: the golden's map_keys) it builds none.
//  - the skins: not ported (the chars lane's CharacterModel.Look: NIGHT ALPHA's skins are only worn when its body
//    cannot load, which the game never lets happen), so finish()'s skins' textures have nothing to let go.
//  - a body's maps: Godot's drop_maps lets a body's maps go and its drawn materials stay in `kept` (the body's material
//    in its GLB, never drawn, leaves it: Unity's Kept never holds it, KeepMaterials reads only what renderers draw). The
//    chars lane's bodies are a weak cache: the last model wearing a body takes its materials and maps with it
//    (TakeOffBody), so the fighters' body materials leave Kept (it would hold destroyed ones) and the models take their
//    bodies off (ReleaseGraph, which a model's OnDestroy also runs: in the editor only this one does) when the stage is
//    freed. What the warm-up is for stays: a variant compiled is its shader's (Character.shader, loaded for the session),
//    not a material's. The enemy outline's material is the chars lane's one for every model: kept.
//  - Free's call line releases them, so they go whichever way the stage goes (finish() keeps first, then frees; a stage
//    that failed or a warm-up destroyed early frees without keeping).
// The fighters' tests: Tests/Game/World/ShaderWarmupFightersTests.cs.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    public sealed partial class ShaderWarmup
    {
        /// WARM_OPEN_BODY: the outfit whose body warms the double-sided bodies' shader (bundle_body.gd).
        public const string WARM_OPEN_BODY = "blaze";
        /// ROOKIE's: an outfit made of character.glb's pieces, some of them cut out (MapMaterials.SetCutOut).
        public const string WARM_PIECES = "default";
        /// How far the player's fighter stands in front of spawn A, towards the zone's centre (m).
        public const float FIGHTER_AHEAD = 3f;
        /// The gap between two fighters side by side, along the spawn camera's right (m).
        public const float FIGHTER_GAP = 0.8f;

        readonly List<CharacterModel> models = new List<CharacterModel>();
        static readonly List<Material> bodyMaterials = new List<Material>();

        /// `_models`: every fighter it built, in order (none without a GameState, and none once the stage is freed).
        public IReadOnlyList<CharacterModel> Models => models;

        /// The outfits of the fighters _ready builds for a profile wearing `bundle`, in order, and whether each has the
        /// enemy outline: the player's outfit twice (the second outlined), then LEGENDARY_ID and WARM_OPEN_BODY twice each
        /// (the second outlined) but the one the player wears (bundle_info(bundle).id: an unknown id is ROOKIE's). A player in
        /// a body of its own: WARM_PIECES twice more, for the program of the brows and lashes, which no body has and every
        /// match does (Godot's one shader for all needed no such pair).
        public static List<(string bundle, bool outlined)> FighterLooks(string bundle)
        {
            bundle = bundle ?? "";
            var looks = new List<(string, bool)> { (bundle, false), (bundle, true) };
            string own = CharacterBundles.Id(bundle);
            foreach (string id in new[] { CharacterBundles.LEGENDARY_ID, WARM_OPEN_BODY })
            {
                if (string.Equals(id, own, System.StringComparison.Ordinal))
                    continue;
                for (int i = 0; i < 2; i++)
                    looks.Add((id, i == 1));
            }
            if (CharacterBundles.Body(own).Length > 0)
                for (int i = 0; i < 2; i++)
                    looks.Add((WARM_PIECES, i == 1));
            return looks;
        }

        /// Where the fighters stand (the map's Godot space), in FighterLooks' order: the player's fighter FIGHTER_AHEAD m
        /// from spawn A towards the zone's centre; the enemy FIGHTER_GAP m to the right of it as the camera at spawn A sees
        /// it (its basis' x); the k-th of the others (FIGHTER_GAP + FIGHTER_GAP x k) m to its left.
        public static Vector3[] FighterPlaces(Vector3 spawnA, Vector3 zoneCenter, int count)
        {
            Vector3 eye = spawnA + new Vector3(0f, 1.6f, 0f);
            Vector3 at = zoneCenter + new Vector3(0f, 1f, 0f);
            Vector3 right = GodotBasis.LookingAt(at - eye, new Vector3(0f, 1f, 0f)).X;
            Vector3 front = spawnA + (zoneCenter - spawnA).normalized * FIGHTER_AHEAD;
            var places = new Vector3[count];
            for (int i = 0; i < count; i++)
                places[i] = i == 0 ? front : i == 1 ? front + right * FIGHTER_GAP : front - right * (FIGHTER_GAP + FIGHTER_GAP * (i - 2));
            return places;
        }

        // _ready's fighters: the profile's outfit (Game.profile.get("bundle", "default")) with the gun, outlined or not, at
        // their places; a model that cannot be made (no character GLB) is left out, the others keep their places
        void BuildFighters()
        {
            PlanFighters();
            for (int i = 0; i < looks.Count; i++)
                BuildFighter(i);
        }

        // who is to be built, and where they stand
        List<(string bundle, bool outlined)> looks;
        Vector3[] places;

        void PlanFighters()
        {
            looks = Services.TryGet<GameState>(out GameState game) ? FighterLooks(GV.Str(game.Profile.Get("bundle", "default")))
                : new List<(string bundle, bool outlined)>();
            places = FighterPlaces(GodotVec.ToGodot(map.SpawnA), GodotVec.ToGodot(map.ZoneCenter), looks.Count);
        }

        void BuildFighter(int i)
        {
            CharacterModel m = CharacterModel.Create(stage, looks[i].bundle, true);
            if (m == null)
                return;
            m.SetOutline(looks[i].outlined);
            if (looks[i].outlined)
                m.KeepLine();               // (the setting may be off now: its program is ready when it is switched on)
            m.transform.localPosition = GodotVec.ToUnity(places[i]);
            models.Add(m);
        }

        // the last frame of the first view: the player's fighter as he is with a wall at his back, pixels of him left out
        // (CharacterModel.Thin.cs), in the outfit and with the gun he plays in, so that the first wall costs nothing
        void ThinFrame(bool on)
        {
            if (models.Count > 0 && models[0] != null && models[0].IsThinned != on)
                models[0].SetThinned(Thinning.At(on ? Thinning.FULL_M : Thinning.REST_M));
        }

        // finish()'s fighters, as the stage is freed: no frame of them after it, a body's materials out of Kept (but the
        // enemy outline's), its maps let go with the body taken off, the graph stopped
        void ReleaseFighters()
        {
            foreach (CharacterModel m in models)
            {
                if (m == null)
                    continue;
                m.enabled = false;
                if (m.BodyKey.Length > 0 && m.BodyRenderer != null)
                {
                    Material outline = m.Outlined ? CharacterModel.OutlineMaterial() : null;
                    m.BodyRenderer.GetSharedMaterials(bodyMaterials);
                    foreach (Material mat in bodyMaterials)
                        if (mat != null && mat != outline)
                            Kept.Remove(mat);
                    bodyMaterials.Clear();
                }
                m.ReleaseGraph();
            }
            models.Clear();
        }
    }
}
