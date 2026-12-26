// Combat lane STEP 2: scripts/player.gd's items on main (041233d; the file's last commit 0e16f73): use_shield,
// quick_wall, use_grenade, _take_item, put_away_item, _item_count, _use_ready_item, wall_distance, grenade_arc (the
// HUD's arc: Player.GrenadeArc, ArcNormal) and _update_item_preview (the wall's ghost), with add_shake and arena.gd
// shake_camera's part for the player (a grenade's blast). The wall and the throw themselves are fighter.gd's
// (FighterBase: deploy_shield, throw_grenade, grenade_launch, _release_grenade); FIRE's hold and release of an item in
// hand is set_firing's (Player.cs).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        bool itemHeld;                  // _item_held: FIRE is down with an item in hand (it goes on the release)
        GameObject wallGhost;           // _wall_ghost: where the wall in hand would stand
        MeshRenderer ghostRenderer;
        readonly List<Vector3> arc = new List<Vector3>(GrenadeRules.ARC_STEPS + 2);

        /// <summary>arc_normal: the surface the last GrenadeArc() ends on (Unity space; up when it lands nowhere).</summary>
        public Vector3 ArcNormal { get; private set; } = Vector3.up;

        /// <summary>_item_held: FIRE is down with an item in hand (the wall goes down, the grenade leaves on the release).</summary>
        public bool ItemHeld => itemHeld;

        /// <summary>The wall's preview (null until a wall was first taken in hand).</summary>
        public GameObject WallGhost => wallGhost;

        /// <summary>
        /// player.gd use_shield(): the WALL button. With QUICK WALL on (the setting wall_quick, the default) one tap puts
        /// the wall down at once where the ghost would show it (QuickWall) and the gun stays in hand; off, the tap takes
        /// it in hand (FIRE puts it down, the same button again puts it away).
        /// </summary>
        public void UseShield()
        {
            if (Setting("wall_quick", 1.0) != 0.0 && ReadyItem != "wall")
            {
                QuickWall();
                return;
            }
            TakeItem("wall");
        }

        /// <summary>There is no room for the shield wall that was asked for (the HUD's NO ROOM).</summary>
        public event System.Action WallRefused;

        /// <summary>
        /// player.gd quick_wall(): a wall now (one charge) ahead along the aim (wall_distance()), the body to the
        /// crosshair and the toss; false when it could not (none left, eliminated, in the prep, knocked, reviving, no
        /// room).
        /// </summary>
        public bool QuickWall()
        {
            if (!motion.Alive || HoldFire || motion.Knocked || motion.Reviving || Shields <= 0)
                return false;
            if (ReadyItem != "")
                PutAwayItem();
            if (motion.Healing)
                CancelHeal();
            Vector3 f = AimForward();
            if (!DeployShield(new Vector3(f.x, 0f, f.z), (float)WallDistance()))
            {
                WallRefused?.Invoke();
                return false;
            }
            FaceAim();                      // (the toss goes where the wall stands, ahead along the aim)
            sinceAim = 0.0;
            PlayThrow();                    // the toss; the foam sets at once
            return true;
        }

        /// <summary>player.gd use_grenade(): the FRAG button takes the grenade in hand (again: puts it away).</summary>
        public void UseGrenade() => TakeItem("grenade");

        // _take_item(item): the item in hand (the preview shows where it goes; FIRE uses it), or away when it is in hand.
        void TakeItem(string item)
        {
            if (ReadyItem == item)
            {
                PutAwayItem();
                return;
            }
            if (!motion.Alive || HoldFire || motion.Knocked || motion.Reviving || ItemCount(item) <= 0 || (item == "grenade" && Throwing))
                return;
            if (motion.Healing)
                CancelHeal();
            ReadyItem = item;
            FaceAim();
            itemHeld = false;
            firing = false;
            shotWait = -1.0;
            scopeHold = false;
            motion.Ads = false;
            stay.Drop();
            motion.Sprinting = false;
            Play("ui_select", -10.0);
        }

        /// <summary>player.gd put_away_item(): the item in hand goes away (a held FIRE with it, the wall's preview hides).</summary>
        public void PutAwayItem()
        {
            ReadyItem = "";
            itemHeld = false;
            EndStay();
            if (ghostRenderer != null)
                ghostRenderer.enabled = false;
        }

        /// <summary>_item_count(item): the walls ("wall") or the grenades the fighter has.</summary>
        public int ItemCount(string item) => item == "wall" ? Shields : Grenades;

        // _use_ready_item(): FIRE let go with an item in hand: the wall goes down ahead along the aim (the toss), the
        // grenade is thrown (throw_grenade: it leaves the hand THROW_RELEASE s later).
        void UseReadyItem()
        {
            string item = ReadyItem;
            PutAwayItem();
            if (!motion.Alive)
                return;
            if (item == "wall")
            {
                Vector3 f = AimForward();
                if (DeployShield(new Vector3(f.x, 0f, f.z), (float)WallDistance()))
                    PlayThrow();            // the toss; the foam sets at once
                else
                    WallRefused?.Invoke();
            }
            else if (item == "grenade")
            {
                ThrowGrenade();
            }
        }

        /// <summary>player.gd wall_distance(): how far ahead the wall in hand goes: nearer looking down, farther looking up.</summary>
        public double WallDistance() => GrenadeRules.WallDistance(AimPitch);

        /// <summary>
        /// player.gd grenade_arc(): the path a grenade thrown now would fly until it first lands (the HUD's arc; Unity
        /// space): from grenade_launch() in steps of 1/30 s (Godot's free flight: GrenadeRules.ArcStep), each step's line
        /// against the map and the walls; the last point is where it lands (ArcNormal its surface), or where 3 s of flight
        /// end. The list is the player's own, refilled by each call.
        /// </summary>
        public IReadOnlyList<Vector3> GrenadeArc()
        {
            arc.Clear();
            GrenadeLaunch(out Vector3 start, out Vector3 velocity);
            GVec3 p = GodotSpace.ToGodot(start);
            GVec3 v = GodotSpace.ToGodot(velocity);
            arc.Add(start);
            ArcNormal = Vector3.up;
            for (int i = 0; i < GrenadeRules.ARC_STEPS; i++)
            {
                v = GrenadeRules.ArcStep(v, GrenadeRules.ARC_DT);
                GVec3 step = v * (float)GrenadeRules.ARC_DT;
                Vector3 from = GodotSpace.ToUnity(p);
                if (Physics.Linecast(from, GodotSpace.ToUnity(p + step), out RaycastHit res, SightMask, QueryTriggerInteraction.Ignore))
                {
                    arc.Add(res.point);
                    ArcNormal = res.normal;
                    break;
                }
                p += step;
                arc.Add(GodotSpace.ToUnity(p));
            }
            return arc;
        }

        // _update_item_preview(), each frame (Draw): an item in hand goes away when it can no longer be used (eliminated,
        // the prep, none left); a wall in hand shows its ghost where it would stand (shield_spot ahead along the aim):
        // the wall's mesh in the see-through ghost material, no shadow, on the actors' layer.
        void UpdateItemPreview()
        {
            if (ReadyItem != "" && (!motion.Alive || HoldFire || ItemCount(ReadyItem) <= 0))
                PutAwayItem();
            bool wantGhost = ReadyItem == "wall";
            if (wantGhost && wallGhost == null)
            {
                wallGhost = new GameObject("WallGhost") { layer = Layers.Actors };
                wallGhost.transform.SetParent(transform, false);
                wallGhost.AddComponent<MeshFilter>().sharedMesh = ShieldWallMesh.Shared;
                ghostRenderer = wallGhost.AddComponent<MeshRenderer>();
                ghostRenderer.sharedMaterial = ShieldWall.GhostMaterial();
                ghostRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (wallGhost == null)
                return;
            Vector3 pos = Vector3.zero, fwd = Vector3.forward;
            bool spot = wantGhost && ShieldSpot(AimForward(), (float)WallDistance(), out pos, out fwd);
            if (ghostRenderer.enabled != spot)
                ghostRenderer.enabled = spot;
            if (spot)
                wallGhost.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));     // (Basis.looking_at(fwd, UP))
        }

        /// <summary>
        /// arena.gd shake_camera(pos, amount) for this player: alive, the view shakes by `amount`, less with the distance
        /// from `pos` (none from SHAKE_RANGE m on).
        /// </summary>
        public void ShakeFrom(Vector3 pos, double amount)
        {
            if (!motion.Alive)
                return;
            double d = Vector3.Distance(transform.position, pos);
            AddShake(amount * GMath.Clampf(1.0 - d / GrenadeRules.SHAKE_RANGE, 0.0, 1.0));
        }

        /// <summary>player.gd add_shake(amount): the view's shake, at most 1.5.</summary>
        public void AddShake(double amount) => recoil.Shake = Math.Min(recoil.Shake + amount, 1.5);
    }
}
