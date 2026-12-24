// The qa lane (STEP 3): tests/thumb.gd (pin 0f78631) on the Unity player: the thumb model (ThumbCore, Godot's numbers
// to the bit: ThumbGoldenTests) playing its presses into the player's input API one physics tick at a time, as the HUD
// does on a phone: Player.SetFiring, AddLook (a drag on FIRE: from the fire button; one on the free screen: the look
// area's), LookBegin and LookEnd. Its view height is the player's view's (AutoTour.ViewSize: the canvas; Godot's
// headless one is 1280 x 1280), what it sees the camera as drawn (its kick included) and the target's chest, in Godot's
// axes (GodotSpace). The gun's numbers and the aim assist come with the combat lane (LabGaps, TourGaps).
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;

namespace WolfArena.Tour.Tests
{
    public sealed class Thumb : ThumbCore
    {
        readonly Player p;

        /// <summary>The fighter the thumb aims at (start's `who`).</summary>
        public IFighterView Target { get; private set; }

        /// <summary>Thumb.new(player, numbers): the thumb draws from `numbers` (the lab seeds it press by press).</summary>
        public Thumb(Player player, Pcg32 numbers) : base(numbers, AutoTour.ViewSize().y)
        {
            p = player;
        }

        /// <summary>start(press, who): plays `press` at `who`.</summary>
        public void Start(ThumbPress press, IFighterView who)
        {
            Target = who;
            Start(press);
        }

        /// <summary>The target (head: its head's middle; else its chest) in Godot's axes, as View() gives the camera.</summary>
        GVec3 TargetPoint(bool head) => GodotSpace.ToGodot(head ? TourGaps.HeadPosition(Target) : TourGaps.ChestPosition(Target));

        protected override void SetFiring(bool on) => p.SetFiring(on);

        protected override void AddLook(GVec2 rel, bool fromFire) => p.AddLook(new Vector2(rel.x, rel.y), fromFire, (float)Vh);

        protected override void LookBegin() => p.LookBegin();

        protected override void LookEnd() => p.LookEnd();

        protected override double LookDegPerPx() => p.LookDegPerPx((float)Vh);

        protected override double SensFire() => Player.Setting("sens_fire", Player.SENS_FIRE_DEFAULT);

        protected override double LookTravel(double d) => LookTurn.TravelOld(d);

        protected override bool AxesAlone => !Feel.OldLook;

        protected override double AxisTravel(bool upDown, double d) => upDown ? LookTurn.Height(d) : LookTurn.Side(d);

        protected override double DragStart => Feel.OldLook ? 0.0 : LookTurn.UP_STILL;

        protected override string ScopeType() => p.ScopeType();

        protected override bool HoldFireScope() => Player.Setting("hold_fire_scope", 1.0) != 0.0;

        protected override bool GunAuto() => LabGaps.GunAuto(p);

        protected override double GunInterval() => LabGaps.GunInterval(p);

        protected override bool AssistActive() => LabGaps.AssistActive(p);

        protected override double AssistStrength() => LabGaps.AssistStrength(p);

        protected override GVec2 AimAnglesFor(bool head)
        {
            Vector2 angles = TourGaps.AimAnglesFor(p, head ? TourGaps.HeadPosition(Target) : TourGaps.ChestPosition(Target));
            return new GVec2(angles.x, angles.y);
        }

        protected override bool TargetGone() => Target == null || (Target is Object o && o == null);

        protected override void View(out GVec3 origin, out GVec3 basisX, out GVec3 basisY, out GVec3 basisZ)
        {
            Transform cam = p.Camera.transform;
            origin = GodotSpace.ToGodot(cam.position);
            basisX = GodotSpace.ToGodot(cam.right);
            basisY = GodotSpace.ToGodot(cam.up);
            basisZ = -GodotSpace.ToGodot(cam.forward);       // (a Godot camera looks down its -Z)
        }

        protected override GVec3 TargetChest() => TargetPoint(false);
    }
}
