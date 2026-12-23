// lane gap_camera: Assets/WolfArena/Scripts/Game/Online/OnlineWallGhost.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). THE SEE-THROUGH WALL ONLINE (scripts/player.gd _update_item_preview; offline
// Game/Fighters/Player.Items.cs UpdateItemPreview): with a shield wall in hand (QUICK WALL off) its ghost stands where the
// wall would go: the wall's own mesh in the ghost material, no shadow, on the actors' layer; none when there is no room.
// Where it goes the ROOM decides (server/match combat.js ghostSpot): MatchWallSpot is that rule, on the own fighter as the
// phone shows it, the aim it sends, the map's and the walls' colliders and the other fighters as they are drawn.
// MatchControls shows it in every frame. Allocates nothing once it was shown.
using System;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// The ghost of the wall in hand in an online match (see the file's head).
    public sealed class OnlineWallGhost
    {
        readonly MatchWallSpot spot = new MatchWallSpot();
        GameObject ghost;
        MeshRenderer drawn;

        /// The ghost stands somewhere now, and its place.
        public bool Shown => drawn != null && drawn.enabled;
        public Transform Place => ghost != null ? ghost.transform : null;

        /// One frame: `want`: a wall is in the hand of `client`'s own fighter, which aims along `yaw` and `pitch` (Godot
        /// radians). The ghost is made under `parent` the first time.
        public void Show(bool want, MatchClient client, double yaw, double pitch, Transform parent)
        {
            Vector3 at = Vector3.zero;
            bool on = want && client != null && client.Own.Has && client.Own.Me.Alive && Find(client, yaw, pitch, out at);
            if (on && ghost == null)
            {
                ghost = new GameObject("WallGhost") { layer = Layers.Actors };
                ghost.transform.SetParent(parent, false);
                ghost.AddComponent<MeshFilter>().sharedMesh = ShieldWallMesh.Shared;
                drawn = ghost.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = ShieldWall.GhostMaterial();
                drawn.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (ghost == null)
                return;
            if (drawn.enabled != on)
                drawn.enabled = on;
            if (on)
                ghost.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Ahead(yaw), Vector3.up));    // (Basis.looking_at(fwd, UP))
        }

        static Vector3 Ahead(double yaw) => GodotSpace.ToUnity(new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw)));

        // where the room would put it (Unity space)
        bool Find(MatchClient client, double yaw, double pitch, out Vector3 at)
        {
            MatchOwnFighter own = client.Own;
            spot.Clear();
            MatchOthers others = client.Others;
            for (int i = 0; i < others.Count; i++)
            {
                ref readonly MatchShownFighter f = ref others[i];
                if (!f.Dead)
                    spot.Other(f.X, f.Y, f.Z, f.Stance, f.Yaw);
            }
            var feet = new GVec3((float)own.X, (float)own.Y, (float)own.Z);
            Vector3 from = GodotSpace.ToUnity(feet) + Vector3.up * (float)MatchWallSpot.RayUp;
            double open = Physics.Raycast(from, Ahead(yaw), out RaycastHit hit, (float)MatchWallSpot.Reach, FighterBase.SightMask,
                QueryTriggerInteraction.Ignore) ? hit.distance : MatchWallSpot.Reach;
            bool room = spot.Of(feet, own.Stance, own.Predicted ? own.Prediction.BodyYaw : yaw, yaw, pitch, open, out GVec3 where);
            at = GodotSpace.ToUnity(where);
            return room;
        }
    }
}
