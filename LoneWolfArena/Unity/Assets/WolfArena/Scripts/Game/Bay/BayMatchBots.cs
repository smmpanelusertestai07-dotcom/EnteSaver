// The nineteen of MONSOON BAY: who they are, the boats they come in, and how much of a body each has now. The match's head
// (BayTown) thinks for all; the few nearest to the player walk, look and shoot with their whole bodies as in the hall; whoever
// stands farther off is moved along his way and fights by numbers, and beyond FAR_M nobody is drawn.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        public const float FAR_M = 120f;                // nobody is drawn beyond it
        const float NEAR_M = 95f, STEPS_M = 26f, SHOTS_M = 110f;
        const double MODES_S = 0.25, LIES_S = 7.0;

        static readonly string[] MORE_NAMES = { "VEER", "DIYA", "KABIR", "TARA", "ROHAN", "LEELA", "ISHAN", "MEERA", "SURI" };

        enum Near : byte { Whole, Drawn, Far }

        /// <summary>One man's body as the match's head asks it.</summary>
        sealed class Body : IBayBody
        {
            public BayMatch Match;
            public BayMan Man;
            public FighterBase F;
            public Bot Bot;                             // null: the player
            public Near Near = Near.Whole;
            public Animator Animator;
            public double NearSince, GoneIn = -1.0;
            public float Distance;
            double hitAt = -99.0;

            public void Read(BayMan m)
            {
                if (m.Real)
                {
                    m.At = GodotSpace.ToGodot(F.transform.localPosition);
                    m.Yaw = Bot != null ? Bot.AimYaw : ((Player)F).AimYaw;
                }
                m.Hp = F.HpValue;
                if (Bot != null && F.LastAttackedTime != hitAt)
                {
                    hitAt = F.LastAttackedTime;         // (a shot found him: he knows from whom)
                    if (hitAt > -90.0)
                        Match.Town.WasHit(m, F.LastAttacker != null ? F.LastAttacker.Man : null);
                }
                m.Medkits = F.Medkits;
                m.Walls = F.Shields;
                m.Grenades = F.Grenades;
                WeaponState a = F.BaySlot(Weapons.GUN), b = F.BaySlot(Weapons.SIDE);
                m.GunA = BayLoot.GunWorth(a.Id) > 0 ? a.Id : "";
                m.GunB = BayLoot.GunWorth(b.Id) > 0 ? b.Id : "";
                m.Fed = a.Ammo + a.Reserve + b.Ammo + b.Reserve > 0;
                m.Full = (m.GunA == "" || a.Reserve >= a.Def.Reserve) && (m.GunB == "" || b.Reserve >= b.Def.Reserve);
            }

            public void Hurt(BayMan m, double amount, BayMan by, bool head)
            {
                FighterBase from = by != null ? Match.bodies[by.Index].F : null;
                if (from != null)
                    F.TakeDamage(amount, head ? "head" : "body", from, from.transform.position);
                else
                    F.TakeDamage(amount, "zone", null, F.transform.position, "zone");
            }

            public void Take(BayMan m, int thing) => Match.Take(this, thing);

            public void Clip(BayMan m)
            {
                WeaponState w = F.BaySlot(m.BestGun == m.GunA ? Weapons.GUN : Weapons.SIDE);
                w.Reserve += w.Def.Mag;
            }

            public void Heal(BayMan m)
            {
                if (!m.Real)
                    F.BayHeal();                        // (a whole body plays it: Bot.BayThink)
            }
        }

        readonly Body[] bodies = new Body[BayTown.MEN];
        readonly List<Body> nearest = new List<Body>(BayTown.MEN);
        double modesIn;
        /// <summary>How often a man got or lost his whole body.</summary>
        public int Changed { get; private set; }
        int whole;                                      // whole bodies at once, by the picture's level

        public BayTown Town { get; private set; }
        /// <summary>The man of the match who plays on this phone.</summary>
        public BayMan Me => Town.Men[0];
        public bool InBoats => Many && Town.Clock < BayTown.BOATS_S;

        // everybody of the match, each at his landing; after each man how much is done (0..1)
        IEnumerable<float> MakeMen(ulong seed, int bots, int level)
        {
            Town = new BayTown(World.Map, seed, Water, Motion) { LeaveGun = GunOf };
            Town.Clear = (a, b) => !Motion.RayHits(a, b, MotionWorld.LayerWorld | MotionWorld.LayerShield);
            Town.Out += WentOut;
            Town.FarShot += FarShot;
            Town.Only(bots + 1);
            Town.Land();
            AliveCount = Town.Alive;
            int graphics = (int)GV.Int(Arena.Setting("graphics"));
            level = level >= 0 ? level : (int)GMath.Clampi(GV.Int(Arena.Setting("difficulty")), 0, 2);
            whole = graphics < 1 ? 4 : graphics < 2 ? 5 : 6;
            string[] looks = CharacterBundles.BotBundlesFor(graphics);
            int wear = Math.Min(looks.Length, graphics < 1 ? 4 : 6), from = (int)(Town.Rng.Randi() % (uint)looks.Length);
            var names = new List<string>(Arena.BOT_NAMES);
            names.AddRange(MORE_NAMES);
            Town.Rng.Shuffle(names);
            var all = new List<IFighterView>(BayTown.MEN);
            for (int i = 0; i < BayTown.MEN; i++)
            {
                BayMan m = Town.Men[i];
                FighterBase f = You;
                Bot b = null;
                if (i > 0)
                {
                    if (i > bots)
                        break;
                    f = b = Game.Bot.Create(transform, Motion, looks[(from + i % wear) % looks.Length], "");
                    b.name = b.DisplayName = "BOT " + names[(i - 1) % names.Count];
                    b.Configure(level, You);
                    b.Head = Lead;
                    b.ResetForRound(GodotSpace.ToUnity(m.At), m.Yaw);
                }
                var body = new Body { Match = this, Man = m, F = f, Bot = b, Animator = b != null ? b.GetComponentInChildren<Animator>() : null };
                bodies[i] = body;
                m.Body = body;
                m.Level = level;
                m.You = m.Real = i == 0;
                m.Beginner = i == 0 && level == 0;
                m.Name = f is IFighterView v ? v.DisplayName : "";
                f.Man = m;
                if (bots > 0)
                    f.BayBare();
                f.Died += Died;
                f.Gunshot += Shot;
                f.Footstep += Step;
                all.Add((IFighterView)f);
                if (b != null)
                    nearest.Add(body);
                yield return 0.9f * (i + 1) / (bots + 1);
            }
            fighters = all.ToArray();
            if (bots == 0)
            {
                Me.At = GodotSpace.ToGodot(You.transform.localPosition);
                yield break;
            }
            lootView = new BayLootView(Town.Loot, transform, graphics < 1);
            yield return 0.95f;
            You.ResetForRound(GodotSpace.ToUnity(Me.At), Me.Yaw);
            You.BayBare();
            Modes();
            for (int i = 0; i < nearest.Count; i++)
                nearest[i].Bot.Frozen = true;
            You.Frozen = true;
            Boats();
        }

        // a whole body's tick: the head knows whom he sees (Bot.Brain.cs BrainTick)
        void Lead(Bot b, double delta)
        {
            BayMan foe = b.Man.Foe;
            b.BayThink(Town, foe != null && foe.Alive ? bodies[foe.Index].F : null, delta);
        }

        void MenTick(double dt)
        {
            bodies[0].Read(Me);
            if (Choosing)
            {
                ChoiceTick(dt);
                return;
            }
            Town.Step(dt);
            if (InBoats)
            {
                Boats();
                return;
            }
            if (You.Frozen && Ended == BayEnd.None)
                Ashore();
            modesIn -= dt;
            if (modesIn <= 0.0)
            {
                modesIn = MODES_S;
                Modes();
            }
            for (int i = 1; i < bodies.Length; i++)
            {
                Body b = bodies[i];
                if (b == null)
                    continue;
                if (b.GoneIn > 0.0 && (b.GoneIn -= dt) <= 0.0)
                    Show(b, Near.Far);
                if (!b.Man.Alive)
                    continue;
                if (b.Near == Near.Whole)
                {
                    if (b.Bot.BayTries > 4 && b.Man.Walking && !InView(b))
                        b.Bot.BayFree(OnGround(Town.Map.Ways[b.Man.Path[b.Man.PathI]]));
                    continue;
                }
                if (b.Near == Near.Drawn)
                    Slide(b, dt);
                else if (b.Man.NextThink <= Town.Clock + dt)
                    b.F.transform.localPosition = GodotSpace.ToUnity(b.Man.At);
            }
        }

        // the player could see him now: in front of the camera, nothing between
        bool InView(Body b)
        {
            Vector3 at = b.F.transform.position + Vector3.up, d = at - eye.position;
            if (d.sqrMagnitude < 100f)
                return true;
            return d.sqrMagnitude < 70f * 70f && Vector3.Dot(eye.forward, d.normalized) > 0.35f
                && Town.Clear(GodotSpace.ToGodot(transform.InverseTransformPoint(eye.position)), GodotSpace.ToGodot(transform.InverseTransformPoint(at)));
        }

        // drawn, without a body of his own: along his way in every tick, his legs with him
        void Slide(Body b, double dt)
        {
            BayMan m = b.Man;
            GVec3 was = m.At;
            bool walks = m.Do == BayDo.Walk || m.Goes;
            if (walks)
                Town.Glide(m, dt);
            GVec3 v = (m.At - was) * (float)(1.0 / dt);
            b.Bot.BayStand(Afloat(m.At), m.Yaw, v, dt);
        }

        // ------------------------------------------------------------------ how much of a body each has

        /// <summary>The nearest `whole` men, those who fight the player first, get their whole bodies; the rest are moved.</summary>
        void Modes()
        {
            Vector3 eye = Watched.transform.localPosition;
            for (int i = 0; i < nearest.Count; i++)
            {
                Body b = nearest[i];
                float d = Vector3.Distance(b.F.transform.localPosition, eye);
                BayMan m = b.Man;
                bool his = m.Foe == Me || m == Seen || (m.Last == Me && Town.Clock - m.HurtAt < 6.0);
                b.Distance = !m.Alive ? 9999f : d - (his ? 1000f : 0f) - (b.Near == Near.Whole ? 8f : 0f) - (Shooting(b) ? 20f : 0f);
            }
            for (int i = 1; i < nearest.Count; i++)     // (a few of them change places: sorted by hand, nothing made)
            {
                Body b = nearest[i];
                int k = i - 1;
                for (; k >= 0 && nearest[k].Distance > b.Distance; k--)
                    nearest[k + 1] = nearest[k];
                nearest[k + 1] = b;
            }
            for (int i = 0; i < nearest.Count; i++)
            {
                Body b = nearest[i];
                if (!b.Man.Alive)
                    continue;
                float far = b.Distance + (b.Near == Near.Whole ? 8f : 0f);
                Show(b, !InBoats && Town.Clock > 0.0 && i < whole && far < NEAR_M ? Near.Whole
                    : far < FAR_M + (b.Near == Near.Far ? 0f : 6f) ? Near.Drawn : Near.Far);
            }
        }

        static bool Shooting(Body b) => b.Man.Do == BayDo.Fight;

        void Show(Body b, Near to)
        {
            if (b.Near == to && b.NearSince > 0.0)
                return;
            b.Near = to;
            Changed++;
            b.NearSince = Town.Clock + 0.001;
            BayMan m = b.Man;
            bool draw = to != Near.Far;
            if (b.Bot.Model != null)
            {
                b.Bot.Model.SetVisible(draw);
                b.Bot.Model.enabled = draw;
                if (b.Animator != null)
                    b.Animator.enabled = draw;
            }
            if (!m.Alive)
            {
                if (!draw)
                    b.Bot.enabled = false;          // (he lay there long enough)
                return;
            }
            m.Real = to == Near.Whole;
            m.Drawn = to == Near.Drawn;
            if (m.Real)
                b.Bot.BayWake(m, Afloat(OnGround(m.At)));
            b.Bot.enabled = m.Real;
        }

        // in deep water he swims, wherever its ground is
        GVec3 Afloat(GVec3 at)
        {
            at.y = Mathf.Max(at.y, Water.Level(Water.Region(at.x, at.z)) - (float)BayWater.SWIM);
            return at;
        }

        // what is under a man who was moved without a body
        GVec3 OnGround(GVec3 at)
        {
            Vector3 from = transform.TransformPoint(GodotSpace.ToUnity(at + new GVec3(0f, 1.1f, 0f)));
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 3.2f, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                at.y = transform.InverseTransformPoint(hit.point).y + 0.02f;
            return at;
        }

        // ------------------------------------------------------------------ what happens to them

        void Shot(FighterBase f)
        {
            BayMan m = f.Man;
            Town.Heard(m, GodotSpace.ToGodot(f.transform.localPosition));
            if (f == You || Hud == null || !(f is IFighterView v) || Vector3.Distance(f.transform.position, You.transform.position) > SHOTS_M)
                return;
            Hud.Reveal(v, 2.5f);
            Hud.ShotHeard(v);
        }

        void Step(FighterBase f)
        {
            Town.Heard(f.Man, GodotSpace.ToGodot(f.transform.localPosition), 0.4);
            if (f == You || Hud == null || !(f is IFighterView v) || Vector3.Distance(f.transform.position, You.transform.position) > STEPS_M)
                return;
            Hud.Reveal(v, 1f);
            Hud.Footstep(v);
        }

        double shotIn;

        // two who are far away fight: heard from where they are, no more than ten shots a second in all
        void FarShot(BayMan m, BayMan foe)
        {
            FighterBase f = bodies[m.Index].F;
            double rounds = BayTown.FAR_THINKS_S * 0.7 / f.Weapon().Def.Interval;
            f.BaySpend((int)(rounds + Town.Rng.Randf()));
            float d = Vector3.Distance(GodotSpace.ToUnity(m.At), You.transform.localPosition);
            if (d > 160f || Clock < shotIn || !m.Fed || m.BestGun == "")
                return;
            shotIn = Clock + 0.1;
            f.BayShot(bodies[foe.Index].F, 0.0);
            if (d < SHOTS_M && Hud != null)
                Hud.ShotHeard((IFighterView)f);
        }

        // his body fell: the head hears of it
        void Died(FighterBase victim, FighterBase killer, bool head)
        {
            headshot = head;
            if (victim.Man.Alive)
                Town.Fall(victim.Man, killer != null && killer != victim ? killer.Man : null, killer == victim ? "self" : victim.LastHitCause);
            Body b = bodies[victim.Man.Index];
            if (b.Bot != null)
                b.GoneIn = LIES_S;
        }

        bool headshot;

        void WentOut(BayMan m, BayMan by, string cause)
        {
            AliveCount = Town.Alive;
            Feed(m, by, cause);
            End(m);
        }

        void Feed(BayMan m, BayMan by, string cause)
        {
            if (Hud == null)
                return;
            if (by == null)
            {
                Hud.AddKillFeed(m.Name, "", "", "", false, m.You, cause == "zone" ? "WENT UNDER" : "ELIMINATED");
                return;
            }
            bool frag = cause == "frag";
            FighterBase f = bodies[by.Index].F;
            WeaponDef d = f.IsAlive && by.Real ? f.Weapon().Def : Weapons.DEFS.TryGetValue(by.BestGun, out WeaponDef g) ? g : Weapons.DEFS["fists"];
            if (m.You)
                outGun = d.Id;
            Hud.AddKillFeed(by.Name, m.Name, frag ? "FRAG" : d.Name, frag ? "item_grenade" : d.Icon, headshot, by.You || m.You);
            if (!by.You)
                return;
            Hud.KillBanner(m.Name, headshot);
            Hud.ConfirmKill(bodies[m.Index].F.transform.position);
        }

        /// <summary>Whom the camera follows: the player, or the man he watches when he is out.</summary>
        public FighterBase Watched => You.SpectatingNow() is FighterBase f ? f : You;

        // a man's gun with its rounds, as it lies on the ground
        BayItem GunOf(BayMan m, int slot)
        {
            WeaponState w = bodies[m.Index].F.BaySlot(slot == 0 ? Weapons.GUN : Weapons.SIDE);
            return new BayItem { Kind = BayKind.Gun, Gun = w.Id, Ammo = (int)w.Ammo, Reserve = (int)w.Reserve, Count = 1 };
        }
    }
}
