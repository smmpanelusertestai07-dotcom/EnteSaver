using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// What the TRAINING GROUND greybox is drawn with (unity/arena STEP 1b; PLAN 8), until the world lane's MapBuilder
    /// and the hero lane's character model replace it: Unity's built-in primitive meshes and materials of the greybox
    /// shader (Resources/ArenaGreybox.shader, beside this file: it ships in every build, URP's Lit does not).
    /// Colours are given as Godot writes them (sRGB; the project's linear colour space converts them).
    /// </summary>
    public static class Greybox
    {
        /// <summary>Resources name of the greybox shader (Scripts/Game/Arena/Resources/ArenaGreybox.shader).</summary>
        public const string ShaderResource = "ArenaGreybox";

        /// <summary>The shader's own name (its first line).</summary>
        public const string ShaderName = "WolfArena/Arena Greybox";

        // map_builder.gd _build_environment: the ambient light comes from the sky (ProceduralSkyMaterial: the top and
        // horizon colours above, the ground's horizon and bottom colours below) at ambient_light_energy 0.5. The
        // greybox folds it into one colour per hemisphere: the mean of that half's two colours, linear, times 0.5.
        static readonly Color SkyTop = new Color(0.78f, 0.8f, 0.84f);
        static readonly Color SkyHorizon = new Color(0.9f, 0.89f, 0.86f);
        static readonly Color GroundHorizon = new Color(0.62f, 0.6f, 0.57f);
        static readonly Color GroundBottom = new Color(0.5f, 0.49f, 0.47f);
        const float AmbientEnergy = 0.5f;

        // The primitives the greybox draws, each with the collider GameObject.CreatePrimitive gives it. CreatePrimitive
        // adds that collider by its engine class, and a build strips the engine classes no code names (Strip Engine
        // Code): CreatePrimitive then fails on the phone (its manual page). Naming the classes here keeps them.
        static readonly Dictionary<PrimitiveType, Type> PrimitiveColliders = new Dictionary<PrimitiveType, Type>
        {
            { PrimitiveType.Cube, typeof(BoxCollider) },
            { PrimitiveType.Capsule, typeof(CapsuleCollider) },
        };

        static readonly Dictionary<PrimitiveType, Mesh> Meshes = new Dictionary<PrimitiveType, Mesh>();
        static Shader shader;

        /// <summary>The greybox shader; it throws when the build lost it (the greybox would draw nothing).</summary>
        public static Shader Shader
        {
            get
            {
                if (shader == null)
                    shader = Resources.Load<Shader>(ShaderResource);
                if (shader == null)
                    throw new InvalidOperationException("WolfArena: the greybox shader Resources/" + ShaderResource
                        + ".shader is not in this build");
                return shader;
            }
        }

        /// <summary>The ambient light from above (linear RGB), as the greybox shader's _AmbientSky.</summary>
        public static Vector4 AmbientAbove => Mean(SkyTop, SkyHorizon) * AmbientEnergy;

        /// <summary>The ambient light from below (linear RGB), as the greybox shader's _AmbientGround.</summary>
        public static Vector4 AmbientBelow => Mean(GroundHorizon, GroundBottom) * AmbientEnergy;

        /// <summary>
        /// A material of the greybox shader: albedo `color` (sRGB), lit by the sun or only by the ambient (map_builder.gd
        /// keeps the sun off the walls: its cull mask leaves LAYER_WALLS out), and an optional self-light (sRGB, as
        /// Godot's emission colours; energy 1).
        /// </summary>
        public static Material NewMaterial(string name, Color color, bool sunLit, Color emission = default)
        {
            var material = new Material(Shader) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_SunLit", sunLit ? 1f : 0f);
            material.SetVector("_AmbientSky", AmbientAbove);
            material.SetVector("_AmbientGround", AmbientBelow);
            Color light = emission.linear;
            material.SetVector("_Emission", new Vector4(light.r, light.g, light.b, 0f));
            return material;
        }

        /// <summary>
        /// Unity's built-in mesh of a primitive the greybox draws: the cube (1 m a side) or the capsule (1 m wide and
        /// 2 m tall).
        /// </summary>
        public static Mesh PrimitiveMesh(PrimitiveType type)
        {
            if (!PrimitiveColliders.ContainsKey(type))
                throw new ArgumentException("WolfArena: the greybox draws only the cube and the capsule, not the "
                    + type.ToString(), nameof(type));
            if (!Meshes.TryGetValue(type, out var mesh) || mesh == null)
            {
                // CreatePrimitive is the one public way to the built-in meshes; its object (and the collider and default
                // material it comes with) goes at once.
                var probe = GameObject.CreatePrimitive(type);
                mesh = probe.GetComponent<MeshFilter>().sharedMesh;
                UnityEngine.Object.DestroyImmediate(probe);
                Meshes[type] = mesh;
            }
            return mesh;
        }

        static Vector4 Mean(Color a, Color b)
        {
            Color la = a.linear;
            Color lb = b.linear;
            return new Vector4((la.r + lb.r) * 0.5f, (la.g + lb.g) * 0.5f, (la.b + lb.b) * 0.5f, 0f);
        }
    }
}
