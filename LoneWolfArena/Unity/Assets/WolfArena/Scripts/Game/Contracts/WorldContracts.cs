// CONTRACT: Assets/WolfArena/Scripts/Game/Contracts/WorldContracts.cs
// Owner: the world lane. Completed in v1 from design/INTERFACES.txt "Map" (lines 359-373) and
// character_model.gd's public functions at the Godot pin 19eeff1 by the mirror rule (snake_case ->
// PascalCase, the same parameters and defaults). character_model.gd is being rewritten by the Godot hero lane
// today (PLAN 0.2 DEFERRED): its new members are added when the pin moves past the hero merge. The owner may
// ADD members; changing one another lane calls goes through the integrator.
// Assembly WolfArena.Game (engine-facing): the seams between the world, arena and hud lanes.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// Godot (right-handed, -Z forward, radians) <-> Unity (left-handed, +Z forward, degrees). Engine-free code and
    /// the wire keep Godot's numbers; convert only where a Transform is read or written.
    public static class GodotSpace
    {
        public static Vector3 ToUnity(GVec3 p) => new Vector3(p.x, p.y, -p.z);
        public static GVec3 ToGodot(Vector3 p) => new GVec3(p.x, p.y, -p.z);
        public static float YawToUnityDeg(float godotYawRad) => -godotYawRad * Mathf.Rad2Deg;
        public static float YawToGodotRad(float unityYawDeg) => -unityYawDeg * Mathf.Deg2Rad;
        public static float PitchToUnityDeg(float godotPitchRad) => -godotPitchRad * Mathf.Rad2Deg;
        public static float PitchToGodotRad(float unityPitchDeg) => -unityPitchDeg * Mathf.Deg2Rad;

        /// A GLB model as glTFast imports it (Resources/Art/props, Resources/Art/character) is the model Godot shows,
        /// turned half a turn about +Y. Godot imports glTF as it is (both right-handed, +Y up, metres, scale 1);
        /// glTFast mirrors glTF's X (x -> -x) and GodotSpace mirrors Godot's Z (z -> -z), and the two mirrors make
        /// this turn. So where Godot puts a GLB under a node, Unity puts the imported model under that node's
        /// GodotSpace-converted transform with this rotation in between: a point p of the imported model shows at
        /// ToGodot(GlbTurn * p) in Godot's model space (a gun's muzzle stays at Godot's -Z, its front). Proven
        /// against Godot's own import of every prop GLB by Tests/Game/World/GlbImportTests.cs.
        public static readonly Quaternion GlbTurn = new Quaternion(0f, 1f, 0f, 0f);
    }

    /// map_builder.gd as arena.gd uses it (INTERFACES.txt "Map"). Positions in Unity space.
    public interface IMapBuilder
    {
        void Build(Transform parent);
        GameObject Root { get; }                     // the built map; on it the navigation region, World.MapNavMesh: the arena bakes it after Build
        Light Sun { get; }                           // map_builder.gd `sun` (the environment is set in Build)
        string MapName { get; }
        Rect MapRect { get; }                        // Godot X / Z footprint
        Vector3 SpawnA { get; }
        float SpawnAYaw { get; }                     // Godot radians, as map_builder.gd gives it
        Vector3 SpawnB { get; }
        float SpawnBYaw { get; }
        Vector3 ZoneCenter { get; }
        float ZoneStartRadius { get; }
        IReadOnlyList<Rect> Obstacles { get; }       // Godot X / Z footprints for the minimap and the bots
        IReadOnlyList<Vector3> CoverPoints { get; }
        void SetBarriers(bool on);
        IReadOnlyList<Collider> BarrierBodies();
        void ApplyQuality(int g);                    // 0 LOW .. 3 EXTREME
    }

    /// character_model.gd's public API (setup, outfits, locomotion, actions, sockets).
    public interface ICharacterModel
    {
        GameObject Root { get; }
        void Setup(string bundleId, bool withWeapon = true);
        void ApplyBundle(string bundleId);
        void SetOutline(bool on);
        void SetGlow(bool on);
        void UpdateLocomotion(Vector2 v, int stance, bool onFloor, float delta);
        bool GunUp();
        void RaiseGun();
        bool StandingUp();
        float LandDip();
        void SetAim(float pitch, Vector3 aimDir);
        void OnFire();
        void OnPunch();
        void OnJump();
        void PlayReload(float seconds);
        /// With rounds left in the magazine: done at this share of the seconds (the new one is in, nobody pulls the bolt).
        void PlayReload(float seconds, float over) => PlayReload(seconds);
        /// The reload is given up with nothing else in the hands (a knock-down). PlayHeal and PlaySwap end it themselves.
        void StopReload() { }
        void PlayHeal(bool on);
        void PlaySwap(string modelName, float seconds);
        void PlayHit();
        void PlayThrow();
        void PlayDeath();
        void Revive();
        void PlayVictory(string clip = "victory");
        void PlayLobby(bool cheer = false);
        /// An emote (Core.Rules.Character.Emotes) over all he does, a picture and nothing else; false: he does something else, or
        /// there is no such one. Whatever he does next ends it; Emote is the one he makes, -1 for none.
        bool PlayEmote(int emote) => false;
        void EndEmote() { }
        int Emote => -1;
        Vector3 HeadUp();
        void EmptyHands();
        void EquipWeapon(string modelName);
        Vector3 MuzzlePosition();
        bool ArmsUp();
        void PlaceGun();
        Vector3 BonePosition(string role);
    }
}
