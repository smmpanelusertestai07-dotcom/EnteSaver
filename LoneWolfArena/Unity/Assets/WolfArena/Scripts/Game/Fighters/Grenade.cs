// Combat lane: scripts/grenade.gd on main (041233d; the file's last commit 65f9cbc): the thrown frag. Its numbers are
// Core.Rules' GrenadeRules; its flight is checked against Godot's in Goldens/Combat/grenade.json (GrenadeTests).
// ContinuousVelocity is the continuous collision detection of a rigid body in the Godot Engine 4.7.2
// (GodotBodyPair3D::_test_ccd, servers/physics_3d/godot_body_pair_3d.cpp), for the ball against Unity's colliders.
// Ported from the Godot Engine; altered from the original: C#, a ball's one cast from its leading point.
// Godot Engine: Copyright (c) 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan
// Linietsky, Ariel Manzur. MIT licence (Expat): the copyright lines and the licence text go with the game
// (Assets/WolfArena/Licences.txt).
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game
{
    /// <summary>
    /// grenade.gd: a thrown frag grenade with a fuse (FUSE s) that damages the fighters within RADIUS it can see
    /// (blast_at, a body hit through the vest, cause "frag") and wears the shield walls within RADIUS down by 250. A
    /// RigidBody3D on Godot's layer 16 (Layers.Grenade: it meets the map and the walls only), a 0.07 m ball of mass 0.45,
    /// bounce 0.35 and friction 0.8 (Godot's combine: the sum of the bounces, the map's 0, and the smaller friction, the
    /// map's 1.0; so Maximum for both against Unity's default 0 and 0.6), spun at random (randf_range(-8, 8) rad/s an
    /// axis). A Unity Rigidbody has no damping, Godot's has the world's default (0.1, linear and angular), taken off the
    /// velocity before the step adds the gravity: PhysicsTick takes it off before Unity's step (Layers.cs), so the free
    /// flight is Godot's. Its continuous collision detection (continuous_cd) is Godot's too, on the velocity before
    /// Unity's step (ContinuousVelocity; PhysX's own stays off): it stops the ball just within the floor where Godot's
    /// stops, and the contact of the next step bounces it (PhysX's, its points on the ball's surface as Godot's:
    /// GodotContacts). The first contact plays "land"; the fuse counts down in the physics ticks (_physics_process) and
    /// runs out on the tick Godot's does (doubles: FighterMotion.Dt, not Time.fixedDeltaTime). Its model is the game's
    /// (Resources Art/props/grenade, as glTFast imports it, turned by GodotSpace.GlbTurn), else grenade.gd's fallback
    /// ball. A cosmetic one (an online copy of the other phone's grenade) hurts no fighter here. Places are Unity space.
    /// </summary>
    public sealed class Grenade : MonoBehaviour
    {
        /// <summary>grenade.gd's MODEL, as Resources.Load names it.</summary>
        public const string ModelPath = "Art/props/grenade";

        /// <summary>grenade.gd's fallback ball: Color(0.25, 0.3, 0.2).</summary>
        public static readonly Color FallbackColor = new Color(0.25f, 0.3f, 0.2f, 1f);

        /// <summary>Fighter.MASK_SIGHT: what blocks the blast (the map and the walls).</summary>
        public const int SightMask = (1 << Layers.World) | (1 << Layers.Shield);

        static PhysicsMaterial ballMaterial;
        static Material fallbackMaterial;

        /// <summary>thrower: who threw it (its stats and hit reports get the blast's damage).</summary>
        public FighterBase Thrower;

        /// <summary>cosmetic: an online copy of the other phone's grenade: it hurts no fighter here.</summary>
        public bool Cosmetic;

        /// <summary>_fuse: s left.</summary>
        public double Fuse { get; private set; } = GrenadeRules.FUSE;

        /// <summary>_bounced: it has touched the map or a wall (the "land" sound played).</summary>
        public bool Bounced { get; private set; }

        /// <summary>Whether it has gone off (set_physics_process(false), queue_free).</summary>
        public bool Exploded { get; private set; }

        /// <summary>The body (Godot's RigidBody3D).</summary>
        public Rigidbody Body { get; private set; }

        /// <summary>
        /// Grenade.new() under `parent` (fighter.gd: the current scene, the arena) at `position` with `velocity` (Unity
        /// space): _ready (the layer, the body, the ball, the model, the spin), then global_position and linear_velocity.
        /// </summary>
        public static Grenade Spawn(Transform parent, FighterBase thrower, Vector3 position, Vector3 velocity, bool cosmetic = false)
        {
            var go = new GameObject("Grenade") { layer = Layers.Grenade };
            if (parent != null)
                go.transform.SetParent(parent, false);
            go.transform.position = position;
            var g = go.AddComponent<Grenade>();
            g.Thrower = thrower;
            g.Cosmetic = cosmetic;
            g.Ready();
            g.Body.position = position;
            g.Body.linearVelocity = velocity;
            return g;
        }

        void Ready()
        {
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = GrenadeRules.MASS;
            Body.linearDamping = 0f;                 // (Godot's damping: PhysicsTick)
            Body.angularDamping = 0f;
            Body.maxAngularVelocity = 100f;          // (PhysX's 7 rad/s would cut grenade.gd's spin)
            Body.useGravity = true;
            Body.collisionDetectionMode = CollisionDetectionMode.Discrete;      // (Godot's CCD: ContinuousVelocity)
            var ball = gameObject.AddComponent<SphereCollider>();
            ball.radius = GrenadeRules.BALL_RADIUS;
            ball.sharedMaterial = BallMaterial();
            ball.hasModifiableContacts = true;      // (GodotContacts)
            ballId = ball.GetInstanceID();
            balls.Add(ballId);
            if (!contactsHooked)
            {
                Physics.ContactModifyEvent += GodotContacts;
                contactsHooked = true;
            }
            AddModel();
            var spin = new GVec3((float)Pcg32.Global.RandfRange(-GrenadeRules.SPIN, GrenadeRules.SPIN),
                (float)Pcg32.Global.RandfRange(-GrenadeRules.SPIN, GrenadeRules.SPIN),
                (float)Pcg32.Global.RandfRange(-GrenadeRules.SPIN, GrenadeRules.SPIN));
            // (an axial vector: the mirror of Godot's z turns it the other way round; the spin is random anyway)
            Body.angularVelocity = -GodotSpace.ToUnity(spin);
        }

        /// <summary>The ball's PhysicsMaterial: bounce 0.35, friction 0.8, Godot's combine against the map's (see the class).</summary>
        public static PhysicsMaterial BallMaterial()
        {
            if (ballMaterial == null)
            {
                ballMaterial = new PhysicsMaterial("Grenade")
                {
                    bounciness = GrenadeRules.BOUNCE,
                    dynamicFriction = GrenadeRules.FRICTION,
                    staticFriction = GrenadeRules.FRICTION,
                    bounceCombine = PhysicsMaterialCombine.Maximum,
                    frictionCombine = PhysicsMaterialCombine.Maximum,
                };
            }
            return ballMaterial;
        }

        // The game's model (no collider: the ball is the body's), else the fallback ball; Godot's visual layer 1 (World).
        void AddModel()
        {
            FrameMarks.Set(FrameMarks.Asset);
            GameObject model = Resources.Load<GameObject>(ModelPath);
            if (model != null)
            {
                GameObject m = Instantiate(model, transform, false);
                m.name = "Model";
                m.transform.localPosition = Vector3.zero;
                m.transform.localRotation = GodotSpace.GlbTurn;
                m.transform.localScale = Vector3.one;
                foreach (Transform part in m.GetComponentsInChildren<Transform>(true))
                    part.gameObject.layer = Layers.World;
                foreach (Collider c in m.GetComponentsInChildren<Collider>(true))
                    DestroyImmediate(c);
                foreach (Renderer r in m.GetComponentsInChildren<Renderer>(true))
                    CharacterModel.OwnMaterials(r);
                return;
            }
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Model";
            ball.layer = Layers.World;
            Object.DestroyImmediate(ball.GetComponent<Collider>());
            ball.transform.SetParent(transform, false);
            ball.transform.localScale = Vector3.one * (GrenadeRules.BALL_RADIUS * 2f);       // (Unity's sphere is 1 m wide)
            if (fallbackMaterial == null)
                fallbackMaterial = Greybox.NewMaterial("Grenade fallback", FallbackColor, true);
            ball.GetComponent<MeshRenderer>().sharedMaterial = fallbackMaterial;
        }

        void FixedUpdate()
        {
            PhysicsTick(FighterMotion.Dt);
        }

        /// <summary>
        /// One physics tick before the engine's step: the world's default damping (Godot's integrate_forces takes it off
        /// before it adds the gravity, which Unity's step then adds) and Godot's continuous collision detection
        /// (ContinuousVelocity), then grenade.gd's _physics_process: the fuse runs down and at 0 it goes off.
        /// </summary>
        public void PhysicsTick(double delta)
        {
            if (Exploded)
                return;
            Vector3 v = Body.linearVelocity * (float)GrenadeRules.DampFactor(delta, GrenadeRules.LINEAR_DAMP);
            Body.linearVelocity = ContinuousVelocity(v, (float)delta);
            Body.angularVelocity *= (float)GrenadeRules.DampFactor(delta, GrenadeRules.ANGULAR_DAMP);
            Fuse -= delta;
            if (Fuse <= 0.0)
                Explode();
        }

        static readonly RaycastHit[] ccdHits = new RaycastHit[8];
        static readonly Collider[] touching = new Collider[8];

        /// <summary>
        /// GodotBodyPair3D::_test_ccd for the ball, on `v` (the damped velocity; Unity's step adds the gravity after, so
        /// the step's motion counts it in): a motion longer than CCD_FAST of the ball's size casts from its leading
        /// point (the ball's centre + the motion's direction x its radius), backed up CCD_BACK of the motion, to the
        /// motion's end; the nearest of the map and the walls it meets there that the ball does not touch yet (Godot
        /// tests only the pairs not in contact) sets the step's velocity to GrenadeRules.CcdVelocity (the gravity taken
        /// back out for Unity's step to add). Returns the velocity to hand Unity's step.
        /// </summary>
        Vector3 ContinuousVelocity(Vector3 v, float dt)
        {
            Vector3 gravity = Body.useGravity ? Physics.gravity : Vector3.zero;
            Vector3 motion = (v + gravity * dt) * dt;
            float length = motion.magnitude;
            if (!GrenadeRules.CcdFast(length))
                return v;
            Vector3 dir = motion / length;
            Vector3 centre = Body.position;
            Vector3 lead = centre + dir * GrenadeRules.BALL_RADIUS;
            Vector3 from = lead - motion * (float)GrenadeRules.CCD_BACK;
            int n = Physics.RaycastNonAlloc(from, dir, ccdHits, length * (1f + (float)GrenadeRules.CCD_BACK), SightMask,
                QueryTriggerInteraction.Ignore);
            if (n == 0)
                return v;
            int touched = Physics.OverlapSphereNonAlloc(centre, GrenadeRules.BALL_RADIUS, touching, SightMask,
                QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            Vector3 hit = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                if (ccdHits[i].distance >= nearest || Touches(ccdHits[i].collider, touched))
                    continue;
                nearest = ccdHits[i].distance;
                hit = ccdHits[i].point;
            }
            if (nearest == float.MaxValue)
                return v;
            Vector3 stepV = GodotSpace.ToUnity(GrenadeRules.CcdVelocity(GodotSpace.ToGodot(dir), Vector3.Distance(hit, lead), dt));
            return stepV - gravity * dt;
        }

        static bool Touches(Collider c, int count)
        {
            for (int i = 0; i < count; i++)
                if (touching[i] == c)
                    return true;
            return false;
        }

        void OnCollisionEnter(Collision collision)
        {
            Touched();
        }

        /// <summary>body_entered: the first touch of the map or a wall plays "land" (-14 dB, pitch 1.6).</summary>
        public void Touched()
        {
            if (Bounced)
                return;
            Bounced = true;
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayAt("land", GodotSpace.ToGodot(transform.position), -14.0, 1.6);
        }

        /// <summary>
        /// _explode(): 0.25 m over the ball the explosion's effect and sound, the camera's shake (the arena's
        /// shake_camera: the player's, less with the distance), then every live fighter whose chest is within RADIUS and
        /// in sight of the blast takes blast_at(its distance) as a body hit ("frag") from the thrower, whose stats and
        /// hit report count what it took (and the kill, in the 1 vs 1); the walls within RADIUS take 250; then it is gone.
        /// </summary>
        public void Explode()
        {
            if (Exploded)
                return;
            Exploded = true;
            Vector3 pos = transform.position + Vector3.up * GrenadeRules.BLAST_LIFT;
            Effects.Explosion(this, pos);
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayAt("explosion", GodotSpace.ToGodot(pos), 4.0, 1.0, 140.0);
            var fighters = new List<FighterBase>(FighterBase.InPlay);
            foreach (FighterBase f in fighters)
                if (f is Player p)
                    p.ShakeFrom(pos, GrenadeRules.SHAKE);
            foreach (FighterBase f in fighters)
            {
                if (f == null || !f.IsAlive || Cosmetic)
                    continue;
                Vector3 target = f.ChestPosition();
                float d = Vector3.Distance(pos, target);
                if (d > GrenadeRules.RADIUS)
                    continue;
                if (Physics.Linecast(pos, target, SightMask, QueryTriggerInteraction.Ignore))
                    continue;
                double dealt = f.TakeDamage(GrenadeRules.BlastAt(d) * ShopRules.BlastMult(f.VestStops), "body", Thrower, pos, "frag");
                if (Thrower != null && f != Thrower && dealt > 0.0)
                {
                    Thrower.Stats.Damage += dealt;
                    Thrower.ReportHit(f, dealt, false, target, !f.IsAlive);
                    if (!f.IsAlive && (Thrower is IFighterView v ? v.Team : -1) < 0)    // (team modes: the referee counts them)
                        Thrower.Stats.Kills++;
                }
            }
            foreach (ShieldWall w in new List<ShieldWall>(ShieldWall.InPlay))
                if (w != null && Vector3.Distance(w.transform.position, pos) < GrenadeRules.RADIUS)
                    w.TakeExplosion(GrenadeRules.WALL_DAMAGE);
            balls.Remove(ballId);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        void OnDestroy() => balls.Remove(ballId);

        // The balls' colliders (instance ids) whose contacts GodotContacts puts where Godot's are; read by the physics
        // step's contact callback, changed outside it (main thread).
        static readonly HashSet<int> balls = new HashSet<int>();
        static bool contactsHooked;
        int ballId;

        /// <summary>
        /// The ball's contacts as GodotPhysics3D makes them: at the ball's own surface along the contact's normal (its
        /// support point), where PhysX puts them on the other shape's nearest point. A ball Godot's CCD left deep in the
        /// floor (its lower side 3 cm in, see ContinuousVelocity) would otherwise turn about a lever half as long, its
        /// friction spinning it up to twice the turn and taking off twice the speed: Godot's bounce rolls on at 6.5 m/s
        /// where it would at 3.9. (Physics.ContactModifyEvent: no Unity calls in here.)
        /// </summary>
        static void GodotContacts(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
        {
            for (int i = 0; i < pairs.Length; i++)
            {
                ModifiableContactPair pair = pairs[i];
                Vector3 centre;
                if (balls.Contains(pair.colliderInstanceID))
                    centre = pair.position;
                else if (balls.Contains(pair.otherColliderInstanceID))
                    centre = pair.otherPosition;
                else
                    continue;
                for (int j = 0; j < pair.contactCount; j++)
                {
                    Vector3 n = pair.GetNormal(j);
                    float side = Vector3.Dot(pair.GetPoint(j) - centre, n) >= 0f ? 1f : -1f;
                    pair.SetPoint(j, centre + n * (side * GrenadeRules.BALL_RADIUS));
                }
            }
        }
    }
}
