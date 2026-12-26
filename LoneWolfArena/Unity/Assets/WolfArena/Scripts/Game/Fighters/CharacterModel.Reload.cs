// The fighter loads his gun, on the drawn bones: the gun before his chest, turned so that the left hand reaches it, that hand
// at the magazine, the belt, the opening or the bolt as the reload's clock (GunLoading) has it, the magazine and the moving
// part of the gun's own mesh going along (GunParts). Not from the Godot game, whose gun hung from the hand of one reload clip
// for every gun, half in the chest (Tools/ported_from/body.txt). World space, nothing allocated in a frame.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        // Where the gun is while he loads it, as GunHold's places (a long gun's butt off the right shoulder joint, a handgun's
        // grip off the middle between the shoulders): the magazine turned to the left hand; behind the grip: the muzzle up; the
        // opening under the gun; the opening on top; a handgun before the chest. Lying (Lying...): off its place at the shoulder,
        // on its side, clear of the floor.
        static readonly GunPlace LoadMagazine = new GunPlace(-0.075f, -0.135f, 0.105f, 38f, -14f, -26f);
        static readonly GunPlace LoadBehind = new GunPlace(-0.020f, -0.120f, 0.150f, 46f, -26f, -30f);
        static readonly GunPlace LoadUnder = new GunPlace(-0.075f, -0.150f, 0.100f, 42f, -4f, -52f);
        static readonly GunPlace LoadTop = new GunPlace(-0.080f, -0.150f, 0.100f, 40f, -2f, 12f);
        static readonly GunPlace LoadHand = new GunPlace(-0.010f, -0.130f, 0.330f, 26f, -24f, -22f);
        static readonly GunPlace LyingLong = new GunPlace(-0.010f, -0.010f, -0.010f, 13f, -3f, -64f);
        static readonly GunPlace LyingTop = new GunPlace(0f, -0.010f, 0f, 8f, -3f, -16f);
        static readonly GunPlace LyingHand = new GunPlace(-0.020f, 0.010f, -0.060f, 14f, -16f, -58f);

        static readonly Vector3 LyingElbow = new Vector3(-0.97f, 0.22f, 0f), LyingRound = new Vector3(-0.08f, 0f, 0f), CrouchedElbow = new Vector3(-0.90f, -0.10f, -0.42f);
        // (crouched: a magazine goes over the thigh; a shell or a clip nearly round the shoulder, out to the left)
        static readonly Vector3 CrouchedOver = new Vector3(-0.03f, 0.12f, 0f), CrouchedAside = new Vector3(-0.10f, 0.05f, 0f);
        const float CrouchedArc = 0.85f;

        const double LooksAtGun = 0.16;            // rad: how far the head turns down to the gun
        const float PartTurns = 0.35f;            // of its way open a bolt turns first, then it slides

        // a hand's place in the world, and which way its elbow goes (as he faces)
        struct HandPlace
        {
            public Vector3 Wrist, Elbow;
            public Quaternion Turn;
        }

        GunParts gunParts;                        // the mesh of the gun in the hands, taken apart (null: it stays whole)
        MeshFilter gunMesh;
        Mesh gunWhole;
        Transform magazine, movingPart;           // drawn in the gun's frame while a hand is at work
        bool partsOut;
        int handsAt;                              // what the hands did at the last picture: 0 hold it, 1 load it, 2 its bolt

        /// <summary>The magazine (a clip, a shell) while it is drawn by itself, and the gun's moving part; null: none.</summary>
        public Transform Magazine => partsOut && magazine != null && magazine.gameObject.activeSelf ? magazine : null;
        public Transform MovingPart => partsOut ? movingPart : null;

        static GunPlace Add(in GunPlace a, in GunPlace b) => new GunPlace(a.X + b.X, a.Y + b.Y, a.Z + b.Z, a.Left + b.Left, a.Down + b.Down, a.Roll + b.Roll);

        // the gun's loading place: `body` the chest's frame, `from` what the place is measured from, `butt` the butt plate
        void LoadingPlace(GunLoading loading, Quaternion body, Quaternion aimed, Vector3 from, Vector3 butt, out Vector3 pos, out Quaternion rot)
        {
            GunLoad load = loading.Load;
            bool top = load.Port.y > shape.BoreY;
            GunPlace moves = loading.Moves(Now());
            GunPlace p = Add(load.Way == LoadWay.Handgun ? LoadHand : load.Way == LoadWay.BehindGrip ? LoadBehind
                : top ? LoadTop : load.Way == LoadWay.Shells ? LoadUnder : LoadMagazine, moves);
            Vector3 at = from + body * At(p);
            rot = body * Turned(p);
            float prone = (float)Locomotion.ProneAmount;
            if (prone > 0f)
            {
                p = Add(load.Way == LoadWay.Handgun ? LyingHand : top ? LyingTop : LyingLong, moves);
                Vector3 up = from + aimed * (shape.Stock
                    ? new Vector3(GunHold.ShoulderX, GunHold.ShoulderY, GunHold.ShoulderZ)
                    : new Vector3(GunHold.HandX, GunHold.HandY, GunHold.HandZ));
                at = Vector3.Lerp(at, up + aimed * At(p), prone);
                rot = Quaternion.Slerp(rot, aimed * Turned(p), prone);
            }
            pos = at - rot * butt;
        }

        // the moving part `open` of its way, in the gun's frame: where a point of it goes
        static void PartAt(GunLoad load, float open, out Vector3 pos, out Quaternion rot)
        {
            bool slides = load.Slide.x != 0f || load.Slide.y != 0f || load.Slide.z != 0f;
            float turn = load.Turn == 0f ? 0f : slides ? Mathf.Clamp01(open / PartTurns) : open;
            float slide = load.Turn == 0f ? open : slides ? Mathf.Clamp01((open - PartTurns) / (1f - PartTurns)) : 0f;
            rot = turn > 0f ? Quaternion.AngleAxis(load.Turn * turn, V(load.Axis)) : Quaternion.identity;
            Vector3 pivot = V(load.Pivot);
            pos = pivot - rot * pivot + V(load.Slide) * slide;
        }

        // the support hand at what the reload needs of it, as far as it is `free` for it (a throw leaves the gun to it alone);
        // false: it holds the gun
        bool LoadLeft(Vector3 gp, Quaternion gr, float free, ref Vector3 wrist, ref Quaternion hand, ref Vector3 pole)
        {
            GunLoading loading = Locomotion.Loading;
            HandMove m = loading.Left(Now());
            if (m.Home || free <= 0f)
                return false;
            var home = new HandPlace { Wrist = wrist, Turn = hand, Elbow = pole };
            HandPlace a = LeftAt(m.From, V(m.FromOff), loading.Load, gp, gr, home), b = LeftAt(m.To, V(m.ToOff), loading.Load, gp, gr, home);
            // (lying the hand goes to his side round the shoulder, not through it, and the elbow stays out to the left all the time;
            // crouched what it holds goes over the thigh, and the elbow is out over it at the pouch, which is near under his
            // shoulder there: a hand that goes straight up past it, close by, throws the elbow round)
            float prone = (float)Locomotion.ProneAmount, crouch = (float)Locomotion.CrouchAmount;
            if (m.From == LoadSpot.Belt)
                a.Elbow = Vector3.Lerp(a.Elbow, CrouchedElbow, crouch);
            if (m.To == LoadSpot.Belt)
                b.Elbow = Vector3.Lerp(b.Elbow, CrouchedElbow, crouch);
            a.Elbow = Vector3.Lerp(a.Elbow, m.From == LoadSpot.Gun ? home.Elbow : LyingElbow, prone);
            b.Elbow = Vector3.Lerp(b.Elbow, m.To == LoadSpot.Gun ? home.Elbow : LyingElbow, prone);
            Vector3 way = Vector3.Lerp(a.Wrist, b.Wrist, m.Share);
            if (m.From != m.To && (m.From == LoadSpot.Belt || m.To == LoadSpot.Belt))
            {
                bool bare = !loading.Load.HasMagazine;
                if (bare && crouch > 0f)
                    way = Vector3.Lerp(way, Round(roleBone[RUpperL].position, a.Wrist, b.Wrist, m.Share), CrouchedArc * crouch);
                way += rootScene.rotation * (LyingRound * prone + (bare ? CrouchedAside : CrouchedOver) * crouch) * (4f * m.Share * (1f - m.Share));
            }
            wrist = Vector3.Lerp(home.Wrist, way, free);
            // (it turns away from him, not in the pouch: what is in it would go through his hip)
            float turned = m.To == LoadSpot.Belt ? 1f - (1f - m.Share) * (1f - m.Share) : m.From == LoadSpot.Belt ? m.Share * m.Share : m.Share;
            hand = Quaternion.Slerp(home.Turn, Quaternion.Slerp(a.Turn, b.Turn, turned), free);
            pole = Vector3.Lerp(home.Elbow, Vector3.Lerp(a.Elbow, b.Elbow, m.Share), free);
            return true;
        }

        // the way from a to b round `about`, as far from it as they are
        static Vector3 Round(Vector3 about, Vector3 a, Vector3 b, float share)
        {
            Vector3 from = a - about, to = b - about;
            Quaternion turn = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(from, to), share);
            return about + turn * from.normalized * Mathf.Lerp(from.magnitude, to.magnitude, share);
        }

        HandPlace LeftAt(LoadSpot spot, Vector3 off, GunLoad load, Vector3 gp, Quaternion gr, in HandPlace home)
        {
            var h = home;
            Vector3 mark;
            switch (spot)
            {
                case LoadSpot.Magazine:
                    h.Turn = gr * (load.FromBelow
                        ? HandTurned(true, load.Way == LoadWay.BehindGrip ? new Vector3(0.80f, 0.05f, -0.45f) : new Vector3(0.62f, 0.10f, 0.76f), new Vector3(0.05f, 1f, -0.1f))
                        : HandTurned(true, new Vector3(0.30f, 0.20f, 0.92f), new Vector3(0.93f, 0f, -0.28f)));
                    mark = gp + gr * (V(load.Hand) + off);
                    h.Wrist = mark - h.Turn * PalmSurface();
                    h.Elbow = new Vector3(-0.55f, -0.80f, -0.15f);
                    return h;
                case LoadSpot.Belt:
                    BeltAt(load.FromBelow, out mark, out h.Turn);
                    h.Wrist = mark - h.Turn * lKnuckles;
                    h.Elbow = new Vector3(-0.62f, -0.35f, -0.70f);
                    return h;
                case LoadSpot.Port:
                {
                    bool top = load.Port.y > shape.BoreY, behind = load.Way == LoadWay.Handgun;
                    Vector3 palm = behind ? new Vector3(0.80f, 0.35f, 0.45f) : top ? new Vector3(-0.1f, -0.98f, 0.15f) : new Vector3(0.05f, 0.97f, -0.22f);
                    h.Turn = gr * HandTurned(true, behind ? new Vector3(0.40f, 0.20f, 0.90f) : top ? new Vector3(0.82f, -0.20f, 0.52f) : new Vector3(0.35f, 0.18f, 0.92f), palm);
                    mark = gp + gr * (V(load.Port) + off);
                    h.Wrist = mark - h.Turn * (lKnuckles * 1.35f + lPalm.normalized * 0.018f);
                    h.Elbow = top ? new Vector3(-0.85f, -0.45f, 0f) : new Vector3(-0.55f, -0.80f, -0.15f);
                    return h;
                }
                case LoadSpot.Part:
                {
                    bool side = !load.HasPart, wheel = load.Way == LoadWay.Handgun && !load.HasMagazine;
                    h.Turn = gr * (side ? HandTurned(true, new Vector3(0.15f, 0.30f, 0.94f), new Vector3(1f, 0f, -0.1f))
                        : wheel ? HandTurned(true, new Vector3(0.30f, 0.45f, 0.84f), new Vector3(0.90f, 0.20f, -0.35f))
                        : load.Way == LoadWay.Handgun ? HandTurned(true, new Vector3(0.93f, -0.30f, 0.10f), new Vector3(-0.2f, -0.95f, -0.1f))
                        : HandTurned(true, new Vector3(0.86f, -0.22f, 0.45f), new Vector3(-0.15f, -0.80f, -0.58f)));
                    PartAt(load, off.x, out Vector3 pos, out Quaternion rot);
                    mark = gp + gr * (pos + rot * V(load.Knob) + new Vector3(0f, off.y, off.z));
                    h.Wrist = side || wheel ? mark - h.Turn * PalmSurface() : mark - h.Turn * (lKnuckles * 1.25f + lPalm.normalized * 0.015f);
                    h.Elbow = side || wheel ? new Vector3(-0.55f, -0.80f, -0.15f) : new Vector3(-0.88f, -0.42f, 0.05f);
                    return h;
                }
                default:
                    return h;
            }
        }

        // the pouch on his left hip (crouched: beside the thigh; lying: beside the chest), and a hand in it: over the foot of a
        // magazine that the palm goes under at the gun
        void BeltAt(bool over, out Vector3 at, out Quaternion turn)
        {
            Transform hips = roleBone[RPelvis];
            Quaternion part = hips != null ? hips.rotation * Quaternion.Inverse(pelvisRest) : transform.rotation;
            at = (hips != null ? hips.position : transform.position + Vector3.up)
                + part * Vector3.Lerp(new Vector3(over ? -0.265f : -0.235f, over ? 0f : -0.050f, 0.075f), new Vector3(-0.300f, 0.125f, 0.040f), (float)Locomotion.CrouchAmount);
            turn = part * (over ? HandTurned(true, new Vector3(0.20f, -0.30f, 0.93f), new Vector3(0.06f, -0.96f, -0.28f))
                : HandTurned(true, new Vector3(0.22f, -0.92f, 0.30f), new Vector3(0.95f, 0.2f, -0.1f)));
            float prone = (float)Locomotion.ProneAmount;
            if (prone <= 0f)
                return;
            Quaternion body = rootScene.rotation;
            Vector3 beside = RolePosOr(RUpperL) + body * new Vector3(-0.160f, -0.100f, 0.040f);
            beside.y = Mathf.Max(beside.y, rootScene.position.y + 0.07f);
            at = Vector3.Lerp(at, beside, prone);
            turn = Quaternion.Slerp(turn, body * HandTurned(true, new Vector3(0.35f, -0.15f, -0.92f), new Vector3(0.90f, -0.25f, 0.35f)), prone);
        }

        // the firing hand at the bolt or the lever; false: on the grip
        bool LoadRight(Vector3 gp, Quaternion gr, ref Vector3 wrist, ref Quaternion hand, ref Vector3 pole)
        {
            GunLoading loading = Locomotion.Loading;
            int does = loading.On ? 1 : loading.Cycling(Now()) ? 2 : 0;
            if (does != handsAt)
            {
                handsAt = does;                   // (given up in its middle: both hands go back from where they are)
                overR.New = overL.New = true;
            }
            if (loading.On && loading.Load.Way == LoadWay.BehindGrip)
                pole = Vector3.Lerp(pole, new Vector3(0.95f, -0.10f, -0.30f), (float)loading.Placed);        // (the elbow out: the left hand goes under it)
            if (does == 0)
                return false;
            HandMove m = loading.Right(Now());
            if (m.Home)
                return false;
            var home = new HandPlace { Wrist = wrist, Turn = hand, Elbow = pole };
            HandPlace a = RightAt(m.From, m.FromOff.x, loading.Load, gp, gr, home), b = RightAt(m.To, m.ToOff.x, loading.Load, gp, gr, home);
            wrist = Vector3.Lerp(a.Wrist, b.Wrist, m.Share);
            hand = Quaternion.Slerp(a.Turn, b.Turn, m.Share);
            pole = Vector3.Lerp(a.Elbow, b.Elbow, m.Share);
            return true;
        }

        HandPlace RightAt(LoadSpot spot, float open, GunLoad load, Vector3 gp, Quaternion gr, in HandPlace home)
        {
            var h = home;
            if (spot != LoadSpot.Part)
                return h;
            PartAt(load, open, out Vector3 pos, out Quaternion rot);
            if (load.Way == LoadWay.Shells && load.Turn != 0f)
            {
                // (the lever: the hand keeps its grip and goes with it)
                Quaternion go = gr * rot * Quaternion.Inverse(gr);
                h.Wrist = gp + gr * pos + go * (home.Wrist - gp);
                h.Turn = go * home.Turn;
                return h;
            }
            Quaternion half = Quaternion.Slerp(Quaternion.identity, rot, 0.6f);
            h.Turn = gr * half * HandTurned(false, new Vector3(-0.30f, 0.38f, 0.87f), new Vector3(-0.90f, -0.35f, -0.15f));
            Vector3 mark = gp + gr * (pos + rot * V(load.Knob));
            h.Wrist = mark - h.Turn * (rKnuckles * 1.05f + HandPalm(false) * 0.022f);
            h.Elbow = new Vector3(0.80f, -0.60f, -0.25f);
            return h;
        }

        // the way a palm faces in its hand bone's space
        Vector3 HandPalm(bool left) => Quaternion.Inverse(left ? axesL : axesR) * Vector3.up;

        // ------------------------------------------------------------------ the gun's parts

        // equip_weapon: the drawn gun's parts, made ready (nothing is drawn by itself before a hand works at it)
        void SetParts(Transform inst)
        {
            gunParts = null;
            gunMesh = null;
            magazine = movingPart = null;
            partsOut = false;
            GunLoad load = GunLoads.Of(shape.Model);
            MeshFilter mesh = inst != null ? inst.GetComponentInChildren<MeshFilter>(true) : null;
            if (load == null || mesh == null || mesh.sharedMesh == null)
                return;
            gunMesh = mesh;
            gunWhole = mesh.sharedMesh;
            gunParts = GunParts.Of(gunWhole, weapon.worldToLocalMatrix * mesh.transform.localToWorldMatrix, load);
            if (gunParts == null)
                return;
            var look = mesh.GetComponent<MeshRenderer>();
            magazine = PartObject("Magazine", gunParts.Magazine, look);
            movingPart = PartObject("MovingPart", gunParts.Part, look);
        }

        Transform PartObject(string partName, Mesh mesh, MeshRenderer look)
        {
            if (mesh == null || look == null)
                return null;
            var go = new GameObject(partName) { layer = Layers.Actors };
            go.transform.SetParent(weapon, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
            go.SetActive(false);
            return go.transform;
        }

        // the parts where the hands have them; the gun in one piece again when they are done
        void PlaceParts()
        {
            GunLoading loading = Locomotion.Loading;
            double now = Now();
            bool work = gunParts != null && weapon != null && handsAt != 0 && weaponShown && !gunFalls && LegsNear();
            bool thrown = Locomotion.Work.Throwing > 0.0;
            if (work != partsOut && gunParts != null && gunMesh != null)
            {
                partsOut = work;
                gunMesh.sharedMesh = work && gunParts.Rest != null ? gunParts.Rest : gunWhole;
                Show(movingPart, work);
                if (!work)
                    Show(magazine, false);
            }
            if (!work)
                return;
            GunLoad load = loading.Load;
            if (movingPart != null)
            {
                PartAt(load, loading.Open(now), out Vector3 pos, out Quaternion rot);
                movingPart.localPosition = pos;
                movingPart.localRotation = rot;
            }
            if (magazine == null)
                return;
            bool inHand = loading.InHand(now) && !thrown && roleBone[RHandL] != null;
            Show(magazine, inHand || load.HasMagazine);
            if (!inHand)
            {
                magazine.localPosition = Vector3.zero;
                magazine.localRotation = Quaternion.identity;
                return;
            }
            // (in the hand it stays as the hand took it, or as the hand puts it in)
            HandPlace at = LeftAt(load.HasMagazine ? LoadSpot.Magazine : LoadSpot.Port, Vector3.zero, load, Vector3.zero, Quaternion.identity, default);
            Transform hand = roleBone[RHandL];
            Quaternion turn = hand.rotation * Quaternion.Inverse(at.Turn);
            magazine.SetPositionAndRotation(hand.position - turn * at.Wrist, turn);
        }
    }
}
