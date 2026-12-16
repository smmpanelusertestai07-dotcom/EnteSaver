using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    /// <summary>
    /// A fighter drawn as the capsule of its stance until the hero lane's character model (unity/arena STEPS 1c and 1f:
    /// the player and the target dummy): fighter.gd set_stance's capsule (radius 0.32 prone, else 0.36; the stance's
    /// height) as Unity's built-in capsule (1 m wide, 2 m tall) scaled to it, its centre half the height above the feet,
    /// casting the sun's shadow, drawn on the actors' layer. Drawn only, with no collider: FighterMotion moves the body
    /// through the map's boxes as data.
    /// </summary>
    static class FighterCapsule
    {
        /// <summary>A capsule named "Body" under `parent`, of a new greybox material `materialName` in `color` (sRGB).</summary>
        public static Transform Add(Transform parent, string materialName, Color color)
        {
            var go = new GameObject("Body", typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layers.Actors };
            var t = go.transform;
            t.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = Greybox.PrimitiveMesh(PrimitiveType.Capsule);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Greybox.NewMaterial(materialName, color, true);
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return t;
        }

        /// <summary>Sizes `body` to the capsule of `stance` and stands it on its parent's place (the feet).</summary>
        public static void Shape(Transform body, MotionStance stance)
        {
            float r = (float)FighterMotion.StanceRadius(stance);
            float h = (float)FighterMotion.StanceHeight(stance);
            body.localScale = new Vector3(r * 2f, h * 0.5f, r * 2f);
            body.localPosition = new Vector3(0f, h * 0.5f, 0f);
        }
    }
}
