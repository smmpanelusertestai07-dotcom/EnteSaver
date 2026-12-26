using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The combat lane's EditMode scene (as FighterCombatTests'): the greybox's counted match (the bot's HP drops), its
    /// sounds recorded, the fighters' clock held, the effects' runners and the grenades released after each test.
    /// </summary>
    public abstract class ArenaFightFixture
    {
        protected GameObject parent;
        protected Camera camera;
        protected GreyboxMap map;
        protected Arena arena;
        protected SoundLog audio;
        Func<double> keepClock;
        float scale3D;
        protected double now;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();          // no GameState: a new install's settings
            scale3D = GraphicsLevels.Scale3D;
            audio = new SoundLog();
            Services.Register<IAudio>(audio);
            keepClock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject(GetType().Name);
            camera = new GameObject(GetType().Name + " camera", typeof(Camera)).GetComponent<Camera>();
            map = new GreyboxMap();
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera, null, false);
            arena.OnWeaponPicked(Core.Rules.Combat.Weapons.DEFAULT_PICK);   // round 1's pick landed (ArenaPickTests)
            audio.Calls.Clear();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (Grenade g in Object.FindObjectsByType<Grenade>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Object.DestroyImmediate(g.gameObject);
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                if (r.sharedMaterial != null && r.sharedMaterial != ShieldWall.GhostMaterial())
                    Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            FighterBase.Clock = keepClock;
            GraphicsLevels.Scale3D = scale3D;
            Services.Reset();
        }

        /// <summary>The bot `metres` ahead of the player at spawn A (who faces +X), facing the player.</summary>
        protected Bot BotAhead(float metres)
        {
            Bot b = arena.Bot;
            b.Place(map.SpawnA + Vector3.right * metres);
            b.AimYaw = Math.PI * 0.5;
            Physics.SyncTransforms();
            return b;
        }

        /// <summary>
        /// autotest.gd _aim_at(p, target): the aim that puts the camera's crosshair (with the recoil on it) on `target`
        /// (Unity space), from where the camera is now; the aim's hold forgotten. The camera moves with the aim (it hangs
        /// off the shoulder), so a test aims a few times with a tick between.
        /// </summary>
        protected static void AimAt(Player p, Vector3 target)
        {
            p.Rig.CameraRay(out Vector3 camera, out _);
            Vector3 d = (target - camera).normalized;
            p.AimYaw = Math.Atan2(-d.x, d.z) - p.Recoil.Yaw * Math.PI / 180.0;
            p.AimPitch = Math.Asin(Math.Max(-1f, Math.Min(1f, d.y))) - p.Recoil.Pitch * Math.PI / 180.0;
            p.ForgetAimHold();
        }

        /// <summary>AimAt three times with a tick between (autotest.gd's way), the last aim not yet ticked.</summary>
        protected static void SettleAimAt(Player p, Func<Vector3> target)
        {
            for (int k = 0; k < 3; k++)
            {
                AimAt(p, target());
                p.Tick();
            }
            AimAt(p, target());
        }

        protected readonly struct Hit
        {
            public readonly IFighterView Target;
            public readonly float Amount;
            public readonly bool Head, Killed;

            public Hit(IFighterView target, float amount, bool head, bool killed)
            {
                Target = target;
                Amount = amount;
                Head = head;
                Killed = killed;
            }
        }

        protected List<Hit> RecordHits()
        {
            var hits = new List<Hit>();
            arena.Player.HitLanded += (target, amount, head, pos, killed) => hits.Add(new Hit(target, amount, head, killed));
            return hits;
        }

        protected static void Near(Vector3 actual, Vector3 expected, float within, string what)
        {
            Assert.That((actual - expected).magnitude, Is.LessThanOrEqualTo(within),
                what + ": " + actual.ToString("F5") + ", expected " + expected.ToString("F5"));
        }

        /// <summary>
        /// autoload/audio.gd as the fighters call it: each call as "Name sound volume_db", the placed ones' places (Godot
        /// space) and reach too.
        /// </summary>
        protected sealed class SoundLog : IAudio
        {
            public readonly List<string> Calls = new List<string>();
            public readonly List<(string Name, GVec3 At, double Reach)> Placed = new List<(string, GVec3, double)>();

            static string Db(double db) => db.ToString(CultureInfo.InvariantCulture);

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Calls.Add("Play " + soundName + " " + Db(volumeDb));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0)
            {
                Calls.Add("PlayAt " + soundName + " " + Db(volumeDb));
                Placed.Add((soundName, godotPos, maxDistance));
            }

            public void PlayMusic(string soundName, double volumeDb = -3.0) => Calls.Add("PlayMusic " + soundName);
            public void StopMusic() => Calls.Add("StopMusic");
            public void DuckMusic(double db) => Calls.Add("DuckMusic " + Db(db));
            public void PlayAmbience(string soundName, double volumeDb = -10.0) => Calls.Add("PlayAmbience " + soundName);
            public void StopAmbience() => Calls.Add("StopAmbience");
        }
    }
}
