using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.App
{
    /// <summary>
    /// The Arena scene's entry (PLAN 2.3; scenes/arena.tscn, whose root is arena.gd): it builds the scene in code when
    /// the scene loads. Today's build (PLAN 8, unity/arena STEP 1b): the TRAINING GROUND on the greybox of
    /// map_builder.gd's shell, the player's capsule at spawn A and the third-person camera behind it, through the
    /// scene's own Main Camera with map_builder.gd's background colour. The bootstrap hands over to this scene
    /// directly while no scene flow is registered.
    /// </summary>
    public sealed class ArenaEntry : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Reg() => SceneEntry.Register<ArenaEntry>(SceneNames.Arena);

        /// <summary>The match this scene plays.</summary>
        public Arena Arena { get; private set; }

        // In Start, not Awake: SceneEntry adds this component in its own Awake, when the scene's camera may not be
        // enabled yet (Camera.main would miss it); Start still runs before the scene's first frame is drawn.
        void Start()
        {
            var camera = Camera.main;
            if (camera == null)
                camera = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            // map_builder.gd _build_environment: background_mode BG_COLOR
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = GreyboxMap.Background;
            Arena = Arena.Create(transform, new GreyboxMap(), camera);
            Debug.Log("WolfArena: TRAINING GROUND on the greybox of " + Arena.Map.MapName + ", the player at spawn A");
        }
    }
}
