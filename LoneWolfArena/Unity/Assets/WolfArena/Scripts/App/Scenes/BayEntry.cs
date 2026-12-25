// The big map in the Arena scene: ArenaEntry makes it in its own place when the mode page asked for MONSOON BAY (BayStart).
using UnityEngine;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    public sealed class BayEntry : MonoBehaviour
    {
        public BayMatch Match { get; private set; }
        public BayMapPage Map { get; private set; }
        HUD hud;

        void Start()
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            IHud view = ArenaEntry.NewHud?.Invoke(transform);
            hud = view as HUD;
            Match = BayMatch.Create(transform, camera, view);
            Map = BayMapPage.Attach(hud, Match);
            Debug.Log("WolfArena: the walk on " + Match.MapName + ", " + Match.World.Pieces + " pieces, " + Match.World.Triangles + " triangles");
        }

        void Update()
        {
            if (Map == null && hud != null)
                Map = BayMapPage.Attach(hud, Match);            // (its small map comes with its canvas)
        }
    }
}
