// Combat lane: WolfArena.Core.Rules.Combat (Weapons, WeaponState, FighterRules, PlayerRecoil) against
// Goldens/Combat/combat.json, which Goldens/Combat/make_combat.gd wrote with the Godot game's own scripts on main
// (041233d, Godot 4.7.2): every DEFS entry and table, weapons.gd's functions over a grid of their inputs, fighter.gd's
// hit_points and armor_mult, spread_dir drawn from one seeded generator, a WeaponState of every weapon through one
// program of shots, ticks and reloads, current_spread() of a bot and of the player, and the player's recoil through a
// burst of every gun and back. The pure arithmetic is checked to the double the golden wrote (within the ulp GodotJson
// may read it off by); what goes through exp, sin and cos within a few units of the last place (another C library
// may round those differently). The recoil's burst is player.gd's own, which the game keeps behind Feel.OldKick.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using static WolfArena.Core.Rules.Tests.CombatGolden;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class WeaponsGoldenTests
    {
        const double FRAME = 1.0 / 60.0;
        /// exp(), sin() and cos() of another C library: a few units of the last place of a double ...
        const double LIBM = 1e-12;
        /// ... and of a float32 direction made from them.
        const double LIBM_F = 1e-6;
        /// A weapon's times (s) after a run of ticks: Godot reads a literal such as 0.167 or 0.05 (weapons.gd, the
        /// program) up to an ulp off the closest double, and a run of subtractions keeps that difference.
        const double TIME = 1e-12;

        static readonly string[] Sections =
        {
            "main", "godot", "seed", "space", "sources", "constants", "def_order", "defs", "rows", "spread_dir",
            "weapon_state", "skeleton", "spread", "recoil",
        };

        static readonly string[] RowSections =
        {
            "damage_at", "zone_mult", "pen_mult", "after_armor", "blast_mult", "hit_points", "armor_mult", "hit_cap",
            "hit_rate", "min_interval", "stat_bars", "stats_of", "curve", "magazine_text", "attach_effect", "move_mult",
            "gun_ids", "models", "icons",
        };

        /// GodotJson reads a number as Godot's JSON parser does: up to an ulp off the double written. "Exact" is within
        /// that of the golden's.
        const int GOLDEN_ULPS = 2;

        static EqualConstraint Gd(object golden) => Is.EqualTo(D(golden)).Within(GOLDEN_ULPS).Ulps;

        GodotGuard guard;

        [SetUp]
        public void SetUp()
        {
            guard = new GodotGuard { MaskState = 0x6A09E667, Salt = 0x3C6EF372FE94F82B };
            Services.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            Services.Reset();
            Feel.All(false);
        }

        static GDict Rows => Section("rows");

        static List<object> RowsOf(string name)
        {
            var rows = List(Rows[name]);
            Assert.That(rows.Count, Is.GreaterThan(0), name);
            return rows;
        }

        [Test]
        public void EverySectionIsChecked()
        {
            // The skeleton is the Game tests' (Tests/Game/Fighters), the rest this file's.
            Assert.That(Load().Keys(), Is.EqualTo(Sections));
            Assert.That(Rows.Keys(), Is.EqualTo(RowSections));
            Assert.That(Strings(Load()["sources"]), Does.Contain("scripts/weapons.gd"));
        }

        [Test]
        public void WeaponsTables()
        {
            var c = Section("constants");
            Assert.That(I(c["NUMBERS_V"]), Is.EqualTo(Weapons.NUMBERS_V));
            Assert.That(Strings(c["PICKABLE"]), Is.EqualTo(Weapons.PICKABLE));
            Assert.That(S(c["DEFAULT_PICK"]), Is.EqualTo(Weapons.DEFAULT_PICK));
            Assert.That(I(c["GUN"]), Is.EqualTo(Weapons.GUN));
            Assert.That(I(c["FISTS"]), Is.EqualTo(Weapons.FISTS));
            Assert.That(I(c["SIDE"]), Is.EqualTo(Weapons.SIDE));
            Assert.That(S(c["SIDEARM"]), Is.EqualTo(Weapons.SIDEARM));
            var cycle = new List<int>();
            foreach (object o in List(c["CYCLE"]))
                cycle.Add(I(o));
            Assert.That(cycle, Is.EqualTo(Weapons.CYCLE));
            var classMove = Obj(c["CLASS_MOVE"]);
            Assert.That(classMove.Keys(), Is.EquivalentTo(Weapons.CLASS_MOVE.Keys));
            foreach (var kv in classMove)
                Assert.That(Weapons.CLASS_MOVE[kv.Key], Gd(kv.Value), kv.Key);
            Assert.That(Weapons.GUN_MOVE_MAX, Gd(c["GUN_MOVE_MAX"]));
            Assert.That(Weapons.HELMET_REDUCTION, Gd(c["HELMET_REDUCTION"]));
            Assert.That(Weapons.VEST_REDUCTION, Gd(c["VEST_REDUCTION"]));
            Assert.That(Weapons.VEST_EXPLOSION, Gd(c["VEST_EXPLOSION"]));
            var attach = Obj(c["ATTACH_EFFECT"]);
            Assert.That(attach.Keys(), Is.EqualTo(Weapons.ATTACH_ORDER));
            foreach (var kv in attach)
            {
                var e = Obj(kv.Value);
                Assert.That(Weapons.ATTACH_EFFECT[kv.Key].Text, Is.EqualTo(S(e["text"])), kv.Key);
                Assert.That(Weapons.ATTACH_EFFECT[kv.Key].Moves, Is.EqualTo(Strings(e["moves"])), kv.Key);
            }
            Assert.That(Strings(c["STATS"]), Is.EqualTo(Weapons.STATS));
            CurveIs(c["DAMAGE_CURVE"], Weapons.DAMAGE_CURVE, "DAMAGE_CURVE");
            CurveIs(c["RATE_CURVE"], Weapons.RATE_CURVE, "RATE_CURVE");
        }

        static void CurveIs(object golden, float[,] points, string what)
        {
            var rows = List(golden);
            Assert.That(points.GetLength(0), Is.EqualTo(rows.Count), what);
            for (int i = 0; i < rows.Count; i++)
            {
                var p = List(rows[i]);
                Assert.That(points[i, 0], Is.EqualTo(F(p[0])), what);
                Assert.That(points[i, 1], Is.EqualTo(F(p[1])), what);
            }
        }

        [Test]
        public void FighterAndPlayerConstants()
        {
            var f = Obj(Section("constants")["fighter"]);
            Assert.That(FighterRules.MAX_HP, Gd(f["MAX_HP"]));
            Assert.That(FighterRules.MELEE_RANGE, Gd(f["MELEE_RANGE"]));
            Assert.That(FighterRules.THROW_RELEASE, Gd(f["THROW_RELEASE"]));
            Assert.That(I(f["START_MEDKITS"]), Is.EqualTo(FighterRules.START_MEDKITS));
            Assert.That(I(f["START_SHIELDS"]), Is.EqualTo(FighterRules.START_SHIELDS));
            Assert.That(I(f["START_GRENADES"]), Is.EqualTo(FighterRules.START_GRENADES));
            Assert.That(FighterRules.HEAL_WINDUP, Gd(f["HEAL_WINDUP"]));
            Assert.That(FighterRules.HEAL_RATE, Gd(f["HEAL_RATE"]));
            Assert.That(FighterRules.HEAL_AMOUNT, Gd(f["HEAL_AMOUNT"]));
            Assert.That(FighterRules.HEAL_TIME, Gd(f["HEAL_TIME"]));
            Assert.That(FighterRules.HEAD_RADIUS, Gd(f["HEAD_RADIUS"]));
            Assert.That(FighterRules.HEAD_LIFT, Gd(f["HEAD_LIFT"]));
            var boxes = Obj(f["HITBOX_DEFS"]);
            Assert.That(boxes.Count, Is.EqualTo(FighterRules.HITBOX_DEFS.Count));
            int i = 0;
            foreach (var kv in boxes)
            {
                HitboxDef h = FighterRules.HITBOX_DEFS[i++];
                var l = List(kv.Value);
                Assert.That(h.Key, Is.EqualTo(kv.Key));
                Assert.That(h.Zone, Is.EqualTo(S(l[0])), h.Key);
                Assert.That(h.BoneA, Is.EqualTo(S(l[1])), h.Key);
                Assert.That(h.BoneB, Is.EqualTo(S(l[2])), h.Key);
                Assert.That(h.Radius, Gd(l[3]), h.Key);
                Assert.That(h.Extend, Gd(l[4]), h.Key);
                Assert.That(h.Sphere, Is.EqualTo(S(l[2]) == ""), h.Key);
            }
            var p = Obj(Section("constants")["player"]);
            Assert.That(PlayerRecoil.PUNCH_RECOVER, Gd(p["PUNCH_RECOVER"]));
            Assert.That(PlayerRecoil.CLIMB_SHARE_OLD, Gd(p["CLIMB_SHARE"]));
            Assert.That(PlayerRecoil.CLIMB_EASE_OLD, Gd(p["CLIMB_EASE"]));
            Assert.That(PlayerRecoil.CLIMB_RECOVER_OLD, Gd(p["CLIMB_RECOVER"]));
            Assert.That(PlayerRecoil.CLIMB_GAP_OLD, Gd(p["CLIMB_GAP"]));
            Assert.That(PlayerRecoil.SHOW_TOP_F, Gd(p["SHOW_TOP_F"]));
            Assert.That(PlayerRecoil.SHOW_HEAD, Gd(p["SHOW_HEAD"]));
            Assert.That(PlayerRecoil.RECOIL_KEEP_OLD, Gd(p["RECOIL_KEEP"]));
            Assert.That(PlayerRecoil.PITCH_MIN, Gd(p["PITCH_MIN"]));
            Assert.That(PlayerRecoil.PITCH_MAX, Gd(p["PITCH_MAX"]));
            var assist = Obj(p["ASSIST"]);
            Assert.That(PlayerRecoil.RECOIL_SHOW, Gd(assist["recoil_show"]));
            Assert.That(PlayerRecoil.ON_TARGET_SPREAD, Gd(assist["on_target_spread"]));
        }

        [Test]
        public void EveryDefsEntry()
        {
            Assert.That(Strings(Load()["def_order"]), Is.EqualTo(Weapons.DEF_ORDER));
            var defs = Section("defs");
            Assert.That(defs.Keys(), Is.EqualTo(Weapons.DEF_ORDER));
            foreach (var kv in defs)
            {
                WeaponDef d = Weapons.Def(kv.Key);
                Assert.That(d.Id, Is.EqualTo(kv.Key));
                var entry = Obj(kv.Value);
                foreach (var field in entry)
                    FieldIs(d, field.Key, field.Value);
                // The keys an entry may leave out read as their .get() defaults.
                if (!entry.Has("pitch"))
                    Assert.That(d.Pitch, Is.EqualTo(1.0), kv.Key + " pitch");
                if (!entry.Has("mag_base"))
                    Assert.That(d.MagBase, Is.Null, kv.Key + " mag_base");
                if (!entry.Has("move"))
                    Assert.That(d.Move, Is.Null, kv.Key + " move");
                if (!entry.Has("melee"))
                    Assert.That(d.Melee, Is.False, kv.Key + " melee");
            }
        }

        /// The guns whose shot is their own in Unity (Tools/ported_from/unity_only.txt); Godot plays them with another gun's at a pitch.
        static readonly Dictionary<string, string> OWN_SHOTS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ak", "ak_shot" }, { "groza", "groza_shot" }, { "bizon", "bizon_shot" }, { "lever", "lever_shot" }, { "m1917", "m1917_shot" },
            { "sidearm", "sidearm_shot" }, { "kar98k", "kar98k_shot" }, { "sks", "sks_shot" },
        };

        static void FieldIs(WeaponDef d, string key, object want)
        {
            string what = d.Id + " " + key;
            if (OWN_SHOTS.TryGetValue(d.Id, out string shot) && (key == "sound" || key == "pitch"))
            {
                Assert.That(d.Sound, Is.EqualTo(shot), what);
                Assert.That(d.Pitch, Is.EqualTo(1.0), what);
                return;
            }
            switch (key)
            {
                case "name": Assert.That(d.Name, Is.EqualTo(S(want)), what); return;
                case "class": Assert.That(d.Class, Is.EqualTo(S(want)), what); return;
                case "icon": Assert.That(d.Icon, Is.EqualTo(S(want)), what); return;
                case "model": Assert.That(d.Model, Is.EqualTo(S(want)), what); return;
                case "sound": Assert.That(d.Sound, Is.EqualTo(S(want)), what); return;
                case "scope": Assert.That(d.Scope, Is.EqualTo(S(want)), what); return;
                case "crosshair": Assert.That(d.Crosshair, Is.EqualTo(S(want)), what); return;
                case "auto": Assert.That(d.Auto, Is.EqualTo(B(want)), what); return;
                case "melee": Assert.That(d.Melee, Is.EqualTo(B(want)), what); return;
                case "attach": Assert.That(d.Attach, Is.EqualTo(Strings(want)), what); return;
                case "mag": Assert.That((double)d.Mag, Gd(want), what); return;
                case "mag_base": Assert.That(d.MagBase.HasValue ? (double)d.MagBase.Value : double.NaN, Gd(want), what); return;
                case "reserve": Assert.That((double)d.Reserve, Gd(want), what); return;
                case "pellets": Assert.That((double)d.Pellets, Gd(want), what); return;
                case "move": Assert.That(d.Move.HasValue ? d.Move.Value : double.NaN, Gd(want), what); return;
            }
            Assert.That(NumberOf(d, key), Gd(want), what);
        }

        static double NumberOf(WeaponDef d, string key)
        {
            switch (key)
            {
                case "pitch": return d.Pitch;
                case "damage": return d.Damage;
                case "min_damage": return d.MinDamage;
                case "falloff_start": return d.FalloffStart;
                case "range": return d.Range;
                case "head_mult": return d.HeadMult;
                case "head_far_mult": return d.HeadFarMult;
                case "limb_mult": return d.LimbMult;
                case "pen": return d.Pen;
                case "interval": return d.Interval;
                case "reload": return d.Reload;
                case "reload_short": return d.ReloadShort;
                case "spread_hip": return d.SpreadHip;
                case "spread_ads": return d.SpreadAds;
                case "spread_move": return d.SpreadMove;
                case "spread_air": return d.SpreadAir;
                case "spread_per_shot": return d.SpreadPerShot;
                case "spread_max": return d.SpreadMax;
                case "spread_free": return d.SpreadFree;
                case "spread_recover": return d.SpreadRecover;
                case "recoil_v": return d.RecoilV;
                case "recoil_h": return d.RecoilH;
                case "recoil_ramp": return d.RecoilRamp;
                case "ads_fov": return d.AdsFov;
                case "fire_move": return d.FireMove;
                case "equip": return d.Equip;
                case "assist": return d.Assist;
            }
            Assert.Fail("a DEFS key the port does not have: " + key);
            return 0.0;
        }

        [Test]
        public void DamageAt()
        {
            foreach (object o in RowsOf("damage_at"))
            {
                var r = List(o);
                Assert.That(Weapons.DamageAt(Weapons.Def(S(r[0])), D(r[1]), D(r[2])), Gd(r[3]), GV.Str(r));
            }
        }

        [Test]
        public void ZoneMult()
        {
            foreach (object o in RowsOf("zone_mult"))
            {
                var r = List(o);
                WeaponDef d = Weapons.Def(S(r[0]));
                // dist -1: zone_mult(def, zone) with the default distance
                double got = D(r[2]) < 0.0 ? Weapons.ZoneMult(d, S(r[1])) : Weapons.ZoneMult(d, S(r[1]), D(r[2]));
                Assert.That(got, Gd(r[3]), GV.Str(r));
            }
        }

        [Test]
        public void PenMult()
        {
            foreach (object o in RowsOf("pen_mult"))
            {
                var r = List(o);
                Assert.That(Weapons.PenMult(Weapons.Def(S(r[0])), S(r[1])), Gd(r[2]), GV.Str(r));
            }
        }

        [Test]
        public void AfterArmorAndBlast()
        {
            foreach (object o in RowsOf("after_armor"))
            {
                var r = List(o);
                Assert.That(Weapons.AfterArmor(D(r[0]), S(r[1]), D(r[2]), D(r[3])), Gd(r[4]), GV.Str(r));
            }
            Assert.That(Weapons.BlastMult(), Gd(Rows["blast_mult"]));
        }

        [Test]
        public void HitPointsAndArmorMult()
        {
            foreach (object o in RowsOf("hit_points"))
            {
                var r = List(o);
                Assert.That(FighterRules.HitPoints(D(r[0]), S(r[1])), Gd(r[2]), GV.Str(r));
            }
            foreach (object o in RowsOf("armor_mult"))
            {
                var r = List(o);
                Assert.That(FighterRules.ArmorMult(S(r[0])), Gd(r[1]), GV.Str(r));
            }
        }

        static List<WeaponDef> DefsOf(object ids)
        {
            var defs = new List<WeaponDef>();
            foreach (string id in Strings(ids))
                defs.Add(Weapons.Def(id));
            return defs;
        }

        [Test]
        public void HitCapRateAndInterval()
        {
            foreach (object o in RowsOf("hit_cap"))
            {
                var r = List(o);
                Assert.That(Weapons.HitCap(DefsOf(r[0]), S(r[1])), Gd(r[2]), GV.Str(r));
            }
            foreach (object o in RowsOf("hit_rate"))
            {
                var r = List(o);
                GVec2 got = Weapons.HitRate(DefsOf(r[0]));
                var want = List(r[1]);
                Assert.That(got.x, Is.EqualTo(F(want[0])), GV.Str(r));
                Assert.That(got.y, Is.EqualTo(F(want[1])), GV.Str(r));
            }
            foreach (object o in RowsOf("min_interval"))
            {
                var r = List(o);
                Assert.That(Weapons.MinInterval(DefsOf(r[0])), Gd(r[1]), GV.Str(r));
            }
        }

        static void BarsAre(GDict got, object golden, string what)
        {
            var want = Obj(golden);
            Assert.That(got.Keys(), Is.EqualTo(want.Keys()), what);
            Assert.That(got.Keys(), Is.EqualTo(Weapons.STATS), what);
            foreach (var kv in want)
            {
                object g = got[kv.Key];
                if (kv.Key == "MAGAZINE")
                    Assert.That(g, Is.TypeOf<long>(), what + " MAGAZINE is an int");
                Assert.That(Convert.ToDouble(g, CultureInfo.InvariantCulture), Gd(kv.Value), what + " " + kv.Key);
            }
        }

        [Test]
        public void StatBarsAndStatsOf()
        {
            foreach (object o in RowsOf("stat_bars"))
            {
                var r = List(o);
                BarsAre(Weapons.StatBars(S(r[0])), r[1], S(r[0]));
            }
            foreach (object o in RowsOf("stats_of"))
            {
                var r = List(o);
                BarsAre(Weapons.StatsOf(Changed(S(r[0]), Obj(r[1]))), r[2], GV.Str(r[1]));
            }
        }

        /// A copy of DEFS[id] with `changes` (the golden's odd numbers).
        static WeaponDef Changed(string id, GDict changes)
        {
            WeaponDef d = Weapons.Def(id).Copy();
            foreach (var kv in changes)
            {
                switch (kv.Key)
                {
                    case "pellets": d.Pellets = I(kv.Value); break;
                    case "interval": d.Interval = D(kv.Value); break;
                    case "reload": d.Reload = D(kv.Value); break;
                    case "pen": d.Pen = D(kv.Value); break;
                    case "move": d.Move = D(kv.Value); break;
                    case "spread_per_shot": d.SpreadPerShot = D(kv.Value); break;
                    case "spread_free": d.SpreadFree = I(kv.Value); break;
                    case "melee": d.Melee = B(kv.Value); break;
                    default: Assert.Fail("a change the test does not know: " + kv.Key); break;
                }
            }
            Assert.That(d, Is.Not.SameAs(Weapons.Def(id)), "DEFS stay as they are");
            return d;
        }

        [Test]
        public void CurvesTextsAndMoves()
        {
            foreach (object o in RowsOf("curve"))
            {
                var r = List(o);
                float[,] points = S(r[0]) == "DAMAGE_CURVE" ? Weapons.DAMAGE_CURVE : Weapons.RATE_CURVE;
                Assert.That(Weapons.Curve(D(r[1]), points), Gd(r[2]), GV.Str(r));
            }
            foreach (object o in RowsOf("magazine_text"))
            {
                var r = List(o);
                Assert.That(Weapons.MagazineText(S(r[0])), Is.EqualTo(S(r[1])), GV.Str(r));
            }
            foreach (object o in RowsOf("attach_effect"))
            {
                var r = List(o);
                Assert.That(Weapons.AttachEffect(S(r[0]), S(r[1])), Is.EqualTo(S(r[2])), GV.Str(r));
            }
            foreach (object o in RowsOf("move_mult"))
            {
                var r = List(o);
                string id = S(r[0]);
                WeaponDef d = id == "ar+move2" ? Changed("ar", new GDict { { "move", 2.0 } })
                    : id == "fists-melee" ? Changed("fists", new GDict { { "melee", false }, { "move", 0.9 } })
                    : Weapons.Def(id);
                Assert.That(Weapons.MoveMult(d), Gd(r[1]), GV.Str(r));
                Assert.That(Weapons.IsMelee(d), Is.EqualTo(B(r[2])), GV.Str(r));
            }
            Assert.That(Weapons.GunIds(), Is.EqualTo(Strings(Rows["gun_ids"])));
            Assert.That(Weapons.Models(), Is.EqualTo(Strings(Rows["models"])));
            Assert.That(Weapons.Icons(), Is.EqualTo(Strings(Rows["icons"])));
        }

        [Test]
        public void SpreadDirFromOneGenerator()
        {
            var s = Section("spread_dir");
            var rng = new Pcg32((ulong)(long)D(s["seed"]));
            foreach (object o in List(s["rows"]))
            {
                var r = List(o);
                GVec3 got = Weapons.SpreadDir(V3(r[0]), D(r[1]), rng);
                GVec3 want = V3(r[2]);
                Assert.That(got.x, Is.EqualTo(want.x).Within(LIBM_F), GV.Str(r));
                Assert.That(got.y, Is.EqualTo(want.y).Within(LIBM_F), GV.Str(r));
                Assert.That(got.z, Is.EqualTo(want.z).Within(LIBM_F), GV.Str(r));
            }
            // as many draws as Godot's: two a cone over 0.001 degrees
            Assert.That(unchecked((long)rng.State), Is.EqualTo(long.Parse(S(s["state_after"]), NumberStyles.Integer, CultureInfo.InvariantCulture)));
        }

        [Test]
        public void WeaponStateOfEveryWeaponThroughTheProgram()
        {
            var runs = Obj(Section("weapon_state")["runs"]);
            Assert.That(runs.Keys(), Is.EqualTo(Weapons.DEF_ORDER));
            foreach (var kv in runs)
            {
                var w = new WeaponState(kv.Key, guard);
                var rows = List(kv.Value);
                StateIs(w, List(rows[0]), kv.Key + " new");
                for (int i = 1; i < rows.Count; i++)
                {
                    var row = List(rows[i]);
                    var step = List(row[0]);
                    string what = kv.Key + " step " + GStr.Num(i) + " " + GV.Str(step);
                    object result = Run(w, step);
                    if (row[1] is List<object> want)
                        Assert.That(result, Is.EqualTo(want), what + " result");
                    else
                        Assert.That(result, Is.EqualTo(row[1]), what + " result");
                    StateIs(w, row, what);
                }
            }
            Assert.That(guard.Flags, Is.Empty, "the masked ammo read back as it was set");
        }

        /// make_combat.gd's steps (WS_PROGRAM).
        static object Run(WeaponState w, List<object> step)
        {
            switch (S(step[0]))
            {
                case "fire":
                {
                    bool can = w.CanFire();
                    if (can)
                        w.OnFire();
                    return can;
                }
                case "tick":
                    return w.Tick(Dt(step[1]));
                case "ticks":
                {
                    var done = new List<object>();
                    int n = I(step[1]);
                    for (int i = 0; i < n; i++)
                        if (w.Tick(Dt(step[2])))
                            done.Add((double)i);
                    return done;
                }
                case "reload":
                    return w.StartReload();
                case "cancel":
                    w.CancelReload();
                    return null;
                case "empty":
                {
                    int n = 0;
                    while (w.CanFire() && n < 80)
                    {
                        w.OnFire();
                        w.Tick(w.Def.Interval);
                        n++;
                    }
                    return (double)n;
                }
                case "reserve":
                    w.Reserve = I(step[1]);
                    return null;
                case "ammo":
                    w.Ammo = I(step[1]);
                    return null;
            }
            Assert.Fail("a step the test does not know: " + GV.Str(step));
            return null;
        }

        /// A tick of the program: one of WS_PROGRAM's times as GDScript has it (FRAME is 1.0 / 60.0), not the ulp off
        /// that GodotJson may read it as (thirty ticks would add that up).
        static double Dt(object golden)
        {
            double v = D(golden);
            foreach (double t in new[] { FRAME, 0.1, 0.05, 0.2, 0.5, 0.04 })
                if (Math.Abs(v - t) <= 1e-15)
                    return t;
            Assert.Fail("a tick the program does not have: " + GStr.Num(v));
            return v;
        }

        static void StateIs(WeaponState w, List<object> row, string what)
        {
            Assert.That((double)w.Ammo, Gd(row[2]), what + " ammo");
            Assert.That((double)w.Reserve, Gd(row[3]), what + " reserve");
            Assert.That(w.Cooldown, Is.EqualTo(D(row[4])).Within(TIME), what + " cooldown");
            Assert.That(w.Reloading, Is.EqualTo(B(row[5])), what + " reloading");
            Assert.That(w.ReloadLeft, Is.EqualTo(D(row[6])).Within(TIME), what + " reload_left");
            Assert.That(w.Bloom, Is.EqualTo(D(row[7])).Within(TIME), what + " bloom");
            Assert.That((double)w.Burst, Gd(row[8]), what + " burst");
            Assert.That(w.SinceShot, Is.EqualTo(D(row[9])).Within(TIME), what + " since_shot");
            Assert.That(w.CanFire(), Is.EqualTo(B(row[10])), what + " can_fire");
            Assert.That(w.CanReload(), Is.EqualTo(B(row[11])), what + " can_reload");
            Assert.That(w.ReloadProgress(), Is.EqualTo(D(row[12])).Within(TIME), what + " reload_progress");
            Assert.That(w.Infinite(), Is.EqualTo(B(row[13])), what + " infinite");
        }

        [Test]
        public void SpreadOfABotAndOfThePlayer()
        {
            foreach (object o in List(Section("spread")["rows"]))
            {
                var r = List(o);
                var c = List(r[1]);
                bool onFloor = B(r[2]);
                var w = new WeaponState(S(r[0]), guard) { Bloom = D(c[3]), SinceShot = D(c[4]) };
                double speed = D(c[2]);
                // make_combat.gd: Vector3(speed * 0.6, 0, -speed * 0.8) on the floor, Vector3(1, 0, 0) in the air
                GVec3 velocity = onFloor ? new GVec3((float)(speed * 0.6), 0f, (float)(-speed * 0.8)) : new GVec3((float)speed, 0f, 0f);
                double bot = FighterRules.CurrentSpread(w.Def, w.Bloom, B(c[1]), FighterRules.HorizontalSpeed(velocity), onFloor, (Stance)I(c[0]));
                Assert.That(bot, Gd(r[3]), "bot " + GV.Str(r));
                Assert.That(PlayerRecoil.PlayerSpread(bot, w, false, 0.0), Gd(r[4]), "player " + GV.Str(r));
            }
        }

        [Test]
        public void RecoilOfEveryGunThroughABurstAndBack()
        {
            Feel.OldKick = true;
            ulong seed = (ulong)(long)D(Load()["seed"]);
            var runs = List(Section("recoil")["runs"]);
            Assert.That(runs.Count, Is.EqualTo(Weapons.DEF_ORDER.Count * 4));
            foreach (object o in runs)
            {
                var run = Obj(o);
                string id = S(run["id"]);
                var stance = (Stance)I(run["stance"]);
                bool ads = B(run["ads"]);
                string name = id + " stance " + GStr.Num(I(run["stance"])) + (ads ? " aiming" : " hip");
                var w = new WeaponState(id, guard);
                var recoil = new PlayerRecoil();
                var rng = new Pcg32(seed);
                double aimPitch = 0.0;
                var rows = List(run["rows"]);
                int at = 0;
                int shots = w.Def.Auto ? 16 : 4;
                for (int i = 0; i < shots; i++)
                {
                    w.OnFire();
                    bool vibrate = recoil.Apply(w, ads, stance, rng, false, double.NaN, ref aimPitch);
                    Assert.That(vibrate, Is.EqualTo(w.Def.Pellets > 1 || w.Def.Class == "SNIPER"), name);
                    RecoilIs(List(rows[at++]), "shot", w.Burst, recoil, aimPitch, name + " shot " + GStr.Num(i));
                    for (int k = 0; k < 2; k++)
                    {
                        w.Tick(FRAME);
                        recoil.Ease(w.SinceShot, FRAME);
                        RecoilIs(List(rows[at++]), "frame", w.SinceShot, recoil, aimPitch, name + " shot " + GStr.Num(i) + " frame");
                    }
                }
                for (int k = 0; k < 50; k++)
                {
                    w.Tick(FRAME);
                    recoil.Ease(w.SinceShot, FRAME);
                    RecoilIs(List(rows[at++]), "frame", w.SinceShot, recoil, aimPitch, name + " after " + GStr.Num(k));
                }
                Assert.That(at, Is.EqualTo(rows.Count), name);
            }
        }

        static void RecoilIs(List<object> row, string what, double second, PlayerRecoil r, double aimPitch, string name)
        {
            Assert.That(S(row[0]), Is.EqualTo(what), name);
            Assert.That(second, Gd(row[1]), name + " burst / since_shot");
            Assert.That(r.Pitch, Is.EqualTo(D(row[2])).Within(LIBM), name + " recoil_pitch");
            Assert.That(r.Yaw, Is.EqualTo(D(row[3])).Within(LIBM), name + " recoil_yaw");
            Assert.That(r.Punch, Is.EqualTo(D(row[4])).Within(LIBM), name + " _punch");
            Assert.That(aimPitch, Is.EqualTo(D(row[5])).Within(LIBM), name + " aim_pitch");
            Assert.That(r.Shake, Gd(row[6]), name + " shake");
        }
    }
}
