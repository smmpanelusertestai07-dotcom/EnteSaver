using System;
using UnityEngine;

namespace WolfArena.Game
{
    /// <summary>
    /// The levels of detail of a character GLB's meshes, as BodyLods makes them at import ("hero_75_far.detail" beside
    /// hero_75.glb): for each surface its simpler triangle lists, finest first, on the mesh's own vertices, and how far each
    /// is off the mesh. CharacterModel.Detail.cs makes a far fighter's meshes of them.
    /// </summary>
    public sealed class CharacterDetail : ScriptableObject
    {
        [Serializable]
        public sealed class Level
        {
            /// <summary>How far it is off the mesh (metres): the engine's edge length.</summary>
            public float Edge;
            public ushort[] Indices;
        }

        [Serializable]
        public sealed class Surface
        {
            /// <summary>The mesh's node in the GLB, and which of its submeshes.</summary>
            public string Mesh;
            public int Submesh;
            public Level[] Levels;
        }

        public Surface[] Surfaces = Array.Empty<Surface>();

        /// <summary>A surface's levels (none: the mesh is drawn as it is).</summary>
        public Level[] Of(string mesh, int submesh)
        {
            foreach (Surface s in Surfaces)
                if (s.Submesh == submesh && s.Mesh == mesh)
                    return s.Levels;
            return Array.Empty<Level>();
        }
    }
}
