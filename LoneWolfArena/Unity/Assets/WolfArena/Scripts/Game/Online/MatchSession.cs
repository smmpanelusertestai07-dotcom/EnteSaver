// unet lane: Assets/WolfArena/Scripts/Game/Online/MatchSession.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// One online match on the engine's side (STEP 3b; design/MATCH_SERVER.txt at lane/matchsrv 82a7b5c, Tools/ported_from/
// unet.txt): a MonoBehaviour that runs the engine-free MatchClient (Scripts/Net.Protocol/Match/MatchClient.cs: the socket
// with its HELLO and ticket, WELCOME, ROSTER, ROUND, READY in the LOBBY, the 60 Hz input clock, the INPUTs, the own fighter
// and the others drawn in the past) once a frame in the engine's loop, and draws what it holds.
//
// HOW IT IS USED (the match's scene, through the seams of STEP 4c; the tests):
//   Begin(net, url, ticket)   a match: url and ticket as wa-api gave them (TICKETS), net the INetFactory its sockets
//                             come from (the game's, Services', given by the scene: no service is looked up here)
//   Wish                      the player's input now (the stick, the look, the held buttons, hand and stance): the
//                             controls write it; a new round's spawn resets it (THE FRAME), and RoundReset says so
//   Press(buttons)            a press (JUMP, RELOAD, HEAL, THROW, WALL) or a FIRE tap
//   Ready(true)               the player is in: READY goes in the LOBBY phase
//   Client                    the match as the phone knows it (Client.View: the events, the round, YOUR STATE, RESULT)
//   Leave()                   leaving for good (LEAVE: in a match it counts as a quit)
// Destroying it (the scene ends) closes the socket here: no LEAVE, so the slot waits 30 s for a reconnect (RECONNECT;
// the reconnect itself and the kicks' dialogs are STEP 3c).
//
// THE FRAME (Update): Wish into the client and the client's frame at the phone's clock (Clock, real time unless a test gives
// its own), which reads what the room sent; then a new round's reset, read in this very frame (MatchClient.TakeRoundReset,
// when the room moved the fighter to its spawn), into Wish as fighter.gd reset_for_round resets the fighter (MatchClient.
// ResetForRound: the look to the side's spawn yaw with pitch 0, nothing held, standing, the gun in hand; the stick stays),
// and RoundReset tells the controls, which drop their own toggles (ADS, sprint, crouch, prone) and the held FIRE until a new
// press, as Godot's reset does; then the drawing. In this order the first picture of a round looks where the round begins:
// the capsules, the models and the camera (OnlineFighters, OnlineCamera: later in the frame) all draw Wish's look. (What
// goes to the room is right in every order: the client resets its own input as it reads the move.) The phone's clock is
// real time, never Unity's scaled time: the input clock keeps time with the room's (TIMING).
//
// THE DRAWING, capsules: the bodies' fallback. OnlineFighters draws the character models (character_model.gd) over
// them, every fighter's and the player's own, and hides each capsule under a model; without the models' GLBs the
// capsules stay the bodies. They are made as arena's Player draws its own (Greybox's capsule mesh and material, the
// Actors layer, no collider: colliders are the camera's and the effects', and the room decides every hit): fighter.gd's
// body for each stance, as the design's MOVEMENT gives it (a vertical capsule, feet at the position: standing 0.36 /
// 1.8, crouching 0.36 / 1.25, prone 0.32 / 0.7), turned to its yaw; the phone's own fighter at MatchOwnFighter's place
// and stance (YOUR STATE predicted ahead through the inputs the room has not stepped yet, smoothed: Predict) facing the
// player's look (YOUR STATE has no yaw: the look is the phone's), the others at MatchOthers' (interp_ticks behind the
// newest snapshot; an enemy the room does not send is not drawn). Who is who by
// colour, the map's own (map_builder.gd): the player DEEP_BLUE (Player.cs's), teammates LIGHT_BLUE, enemies RUST. A
// fighter that is dead is not drawn. The bodies' numbers are checked against Goldens/Match/motion_vectors.json's
// body.stances (MatchSessionTests).
// Each frag in the air is grenade.gd's: its MODEL (assets/props/grenade.glb, Resources Art/props/grenade as glTFast
// imports it, turned by GodotSpace.GlbTurn) at the frag's place, the GLB's origin at the ball's centre as Godot's
// add_child puts it; without the model, grenade.gd's fallback, a 0.07 m ball (SphereMesh radius 0.07) of
// Color(0.25, 0.3, 0.2). On the World layer: Godot draws it on visual layer 1 (Layers.cs: a renderer goes on the
// layer of its Godot visual layer), with no collider. It is drawn upright here: the room sends no turn of a frag, and
// grenade.gd's random spin (angular_velocity) is the look of one throw on one phone (OnlineFragSounds.Turn).
//
// Godot space to Unity space by GodotSpace (z mirrored, yaw negated). Nothing is allocated per frame: the capsules and
// the frags are made the first time their slot or frag id is drawn and kept, hidden when not drawn.
using System;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// One online match on the engine's side (see the file's head).
    public sealed class MatchSession : MonoBehaviour
    {
        // fighter.gd's bodies (CATCH-UP guns: the guns lane keeps these numbers), as the design's MOVEMENT gives them and
        // motion_vectors.json's body.stances holds them (MatchSessionTests reads them there)
        public const float StandRadius = 0.36f, StandHeight = 1.8f;
        public const float CrouchRadius = 0.36f, CrouchHeight = 1.25f;
        public const float ProneRadius = 0.32f, ProneHeight = 0.7f;
        /// grenade.gd's MODEL, as Resources.Load names it.
        public const string FragModel = "Art/props/grenade";
        /// grenade.gd's ball (its SphereShape3D, and its fallback SphereMesh when the model is missing; the design's
        /// COMBAT: "a 0.07 m ball").
        public const float FragRadius = 0.07f;

        // map_builder.gd's colours (Player.cs draws the player's capsule DEEP_BLUE)
        static readonly Color MeColor = new Color32(0x2c, 0x5a, 0xa6, 0xff);        // DEEP_BLUE
        static readonly Color MateColor = new Color32(0x67, 0xb2, 0xe6, 0xff);      // LIGHT_BLUE
        static readonly Color EnemyColor = new Color32(0xa6, 0x3f, 0x2c, 0xff);     // RUST
        /// grenade.gd's fallback ball: Color(0.25, 0.3, 0.2).
        public static readonly Color FragFallbackColor = new Color(0.25f, 0.3f, 0.2f, 1f);

        static Mesh sphere;                     // Unity's built-in sphere (1 m wide), for the fallback ball

        const int Ids = 256;                    // slots and frag ids are one byte

        MatchClient client;
        INetFactory clientNet;
        bool allowLocalWs;

        Transform me;
        readonly Transform[] others = new Transform[Ids];
        readonly MeshRenderer[] otherRenderers = new MeshRenderer[Ids];
        readonly bool[] otherMate = new bool[Ids];
        readonly int[] otherDrawn = new int[Ids];
        readonly Transform[] frags = new Transform[Ids];
        readonly int[] fragDrawn = new int[Ids];
        int stamp;
        Material meMaterial, mateMaterial, enemyMaterial, fragMaterial;

        /// The player's input now (Godot's units and radians): the controls write it each frame. A new round resets it
        /// when the room moves the fighter to its spawn (MatchClient.ResetForRound: the look to the side's spawn yaw,
        /// pitch 0, nothing held, standing, the gun; the stick stays), and RoundReset follows.
        public MatchInputSample Wish;

        /// Told once a new round's reset went into Wish (the file's head): the controls drop their toggles and holds.
        public event Action RoundReset;

        /// Where grenade.gd's model is looked up (Resources.Load); a test names a missing one to see the fallback ball.
        public string FragModelPath = FragModel;

        /// The phone's clock in ms for the match (MatchClock's): real time unless a test gives its own.
        public Func<double> Clock;

        /// The match as the phone knows it (null before the first Begin).
        public MatchClient Client => client;

        /// The player's own fighter is predicted (MatchPrediction on the match's map: MatchOwnFighter's STEP 2a), as in
        /// the game; a test whose room moves the fighter by rules of its own (the loopback room's stand-in run) turns it
        /// off before its first Begin, and YOUR STATE is then drawn as it is.
        public bool Predict = true;

        /// Makes that prediction (null: the one on the halls' maps, MatchPrediction.OnMap); set before the first Begin. The big map
        /// has its own (Game/Online/OnlineBayView.cs).
        public Func<MatchPrediction> Prediction;

        /// ws:// to 127.0.0.1 allowed (the tests' rooms, the local match stack): OnlineMatch sets it only when the game's
        /// server is a test server on this machine (LW_SERVER_URL, read in the Editor only); never in a phone's build.
        public bool AllowLocalWs
        {
            get => allowLocalWs;
            set
            {
                allowLocalWs = value;
                if (client != null) client.AllowLocalWs = value;
            }
        }

        /// What is drawn: the phone's own fighter, the other fighter in a slot, a frag by its id (the frag's place, its
        /// model or ball under it; null: never drawn yet; inactive: not drawn now).
        public Transform Me => me;
        public Transform OtherOf(int slot) => (uint)slot < Ids ? others[slot] : null;
        public Transform FragOf(int id) => (uint)id < Ids ? frags[id] : null;

        /// Frames run (Update or Step).
        public long Frames { get; private set; }

        // ------------------------------------------------------------------------------------- a match

        /// A new match (see the file's head): its sockets come from `net`. Ok: connecting; otherwise why nothing was made
        /// (MatchSocket.Connect). Whatever the match before drew is hidden until this one's room says where things are.
        public MatchConnect Begin(INetFactory net, string url, string ticket)
        {
            if (net == null) throw new ArgumentNullException(nameof(net));
            if (client == null || !ReferenceEquals(net, clientNet))
            {
                client?.Close();
                // the own fighter predicted on the match's map (MatchPrediction: CARGO CAGE's boxes, the room's step)
                client = new MatchClient(net, !Predict ? null : Prediction != null ? Prediction() : MatchPrediction.OnMap()) { AllowLocalWs = allowLocalWs };
                clientNet = net;
            }
            Wish = default;
            HideAll();
            return client.Begin(url, ticket, Now());
        }

        /// The player is in (true) or not (false) for the start of the match: READY goes in the LOBBY phase.
        public void Ready(bool on) => client?.Ready(on);

        /// The player pressed these (JUMP, RELOAD, HEAL, THROW, WALL, or a FIRE tap): each goes on the next input tick.
        public void Press(ushort buttons) => client?.Press(buttons);

        /// Leaving for good: LEAVE, then the socket closes.
        public void Leave() => client?.Leave();

        // ------------------------------------------------------------------------------------- the frame

        void Awake()
        {
            meMaterial = Greybox.NewMaterial("Online player", MeColor, true);
            mateMaterial = Greybox.NewMaterial("Online teammate", MateColor, true);
            enemyMaterial = Greybox.NewMaterial("Online enemy", EnemyColor, true);
            fragMaterial = Greybox.NewMaterial("Online frag", FragFallbackColor, true);
        }

        void Update() => Step(Now());

        /// One frame at the phone's nowMs (Update's; the tests may call it): Wish into the client, its frame, a new round's
        /// reset read in it into Wish (and RoundReset), then the drawing.
        public void Step(double nowMs)
        {
            if (client == null) return;
            Frames++;
            client.Input = Wish;
            client.Frame(nowMs);
            if (client.TakeRoundReset(out double yaw))
            {
                MatchClient.ResetForRound(ref Wish, yaw);
                RoundReset?.Invoke();
            }
            Draw();
        }

        /// The drawing of what the client holds now (Step's last part).
        public void Draw()
        {
            if (client == null) return;
            stamp++;
            MatchView view = client.View;
            MatchOwnFighter own = client.Own;
            if (own.Has && own.Me.Alive)
            {
                if (me == null) me = NewBody("Me", meMaterial);
                Place(me, own.X, own.Y, own.Z, Wish.Yaw, own.Stance);
            }
            else if (me != null && me.gameObject.activeSelf) me.gameObject.SetActive(false);

            MatchOthers drawn = client.Others;
            for (int i = 0; i < drawn.Count; i++)
            {
                ref readonly MatchShownFighter f = ref drawn[i];
                if (f.Dead) continue;
                int slot = f.Slot;
                bool mate = view.IsMate(slot);
                Transform t = others[slot];
                if (t == null)
                {
                    t = others[slot] = NewBody("Other " + slot.ToString(System.Globalization.CultureInfo.InvariantCulture), mate ? mateMaterial : enemyMaterial);
                    otherRenderers[slot] = t.GetComponent<MeshRenderer>();
                    otherMate[slot] = mate;
                }
                else if (otherMate[slot] != mate)
                {
                    otherRenderers[slot].sharedMaterial = mate ? mateMaterial : enemyMaterial;
                    otherMate[slot] = mate;
                }
                otherDrawn[slot] = stamp;
                Place(t, f.X, f.Y, f.Z, f.Yaw, f.Stance);
            }
            for (int s = 0; s < Ids; s++)
            {
                Transform t = others[s];
                if (t != null && otherDrawn[s] != stamp && t.gameObject.activeSelf) t.gameObject.SetActive(false);
            }

            for (int i = 0; i < drawn.FragCount; i++)
            {
                ref readonly MatchShownFrag g = ref drawn.Frag(i);
                Transform t = frags[g.Id];
                if (t == null) t = frags[g.Id] = NewFrag("Frag " + g.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                fragDrawn[g.Id] = stamp;
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                t.position = GodotSpace.ToUnity(new GVec3((float)g.X, (float)g.Y, (float)g.Z));
            }
            for (int s = 0; s < Ids; s++)
            {
                Transform t = frags[s];
                if (t != null && fragDrawn[s] != stamp && t.gameObject.activeSelf) t.gameObject.SetActive(false);
            }
        }

        void OnDestroy()
        {
            client?.Close();
            Destroy(meMaterial);
            Destroy(mateMaterial);
            Destroy(enemyMaterial);
            Destroy(fragMaterial);
        }

        double Now() => Clock != null ? Clock() : Time.realtimeSinceStartupAsDouble * 1000.0;

        // ------------------------------------------------------------------------------------- the capsules

        /// The body's radius and height in a stance (fighter.gd's capsule for it).
        public static void Body(MatchStance stance, out float radius, out float height)
        {
            switch (stance)
            {
                case MatchStance.Crouch:
                    radius = CrouchRadius;
                    height = CrouchHeight;
                    break;
                case MatchStance.Prone:
                    radius = ProneRadius;
                    height = ProneHeight;
                    break;
                default:
                    radius = StandRadius;
                    height = StandHeight;
                    break;
            }
        }

        // A fighter's body at its feet (Godot space), turned to its yaw (Godot radians), the capsule of its stance: the
        // built-in capsule (1 m wide, 2 m tall) scaled to it, its centre at half its height.
        static void Place(Transform t, double x, double y, double z, double yaw, MatchStance stance)
        {
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            Body(stance, out float radius, out float height);
            Vector3 feet = GodotSpace.ToUnity(new GVec3((float)x, (float)y, (float)z));
            t.SetPositionAndRotation(feet + new Vector3(0f, height * 0.5f, 0f),
                Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)yaw), 0f));
            t.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        }

        Transform NewBody(string name, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layers.Actors };
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = Greybox.PrimitiveMesh(PrimitiveType.Capsule);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return go.transform;
        }

        // grenade.gd's frag at its place: its model under it (the GLB's root where Godot's add_child puts it, turned by
        // GlbTurn), else its fallback ball
        Transform NewFrag(string name)
        {
            var place = new GameObject(name) { layer = Layers.World };
            place.transform.SetParent(transform, false);
            GameObject model = string.IsNullOrEmpty(FragModelPath) ? null : Resources.Load<GameObject>(FragModelPath);
            if (model != null)
            {
                GameObject frag = Instantiate(model, place.transform, false);
                frag.name = "Model";
                frag.transform.localPosition = Vector3.zero;
                frag.transform.localRotation = GodotSpace.GlbTurn;
                frag.transform.localScale = Vector3.one;
                foreach (Transform part in frag.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layers.World;
                foreach (Collider c in frag.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (Renderer r in frag.GetComponentsInChildren<Renderer>(true)) CharacterModel.OwnMaterials(r);
            }
            else
            {
                var ball = new GameObject("Ball", typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layers.World };
                ball.transform.SetParent(place.transform, false);
                ball.transform.localScale = Vector3.one * (FragRadius * 2f);       // (the built-in sphere is 1 m wide)
                ball.GetComponent<MeshFilter>().sharedMesh = SphereMesh();
                var renderer = ball.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = fragMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }
            return place.transform;
        }

        // Unity's built-in sphere mesh (Greybox.PrimitiveMesh draws only the cube and the capsule): CreatePrimitive is the
        // one public way to it, its object goes at once
        static Mesh SphereMesh()
        {
            if (sphere == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere = probe.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(probe);
            }
            return sphere;
        }

        void HideAll()
        {
            if (me != null) me.gameObject.SetActive(false);
            for (int s = 0; s < Ids; s++)
            {
                if (others[s] != null) others[s].gameObject.SetActive(false);
                if (frags[s] != null) frags[s].gameObject.SetActive(false);
            }
        }
    }
}
