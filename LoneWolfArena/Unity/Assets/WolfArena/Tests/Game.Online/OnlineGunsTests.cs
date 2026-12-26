// netarena lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineGunsTests.cs (PlayMode, WolfArena.Game.Online.Tests).
// OnlineGuns, the rows of weapons.gd's DEFS an online match's phone shows, against weapons.gd on main (NUMBERS_V 2): one
// row per protocol weapon index, in MatchProtocol.WeaponIds' order (PICKABLE, then the sidearm and the fists); each row's
// name, class, icon, shot sound and pitch ("pitch" when weapons.gd gives one, else 1.0), magazine, reserve, reload,
// pellets, the four spreads, the recoil's kick and ramp, the scope and the sight's field of view as weapons.gd has them;
// the fists the melee row with no magazine (infinite); the kit's hands to protocol indexes (the gun, the sidearm 12, the
// fists 13); Pickable() the pick panel's twelve, a new array each time; nothing for an index or an id the table does not
// know; the sights as player.gd sight_of names them (a red dot with SCOPE 2X among its attachments is "2x"); each row's
// model in the hands ("" the fists) and equip time, the puppets' (OnlineFighters).
using NUnit.Framework;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineGunsTests
    {
        // weapons.gd DEFS on main, field by field: id, name, class, icon, sound, pitch, mag, reserve, reload, pellets,
        // spread_hip, spread_ads, spread_move, spread_air, recoil_v, recoil_ramp, scope, ads_fov, reload_short
        static readonly object[][] WeaponsGd =
        {
            new object[] { "ar", "M4A1", "AR", "weapon_ar", "ar_shot", 1.0, 30, 120, 1.6, 1, 0.35, 0.25, 0.35, 0.4, 0.0, 0.0, "reddot", 50.0, 1.216 },
            new object[] { "smg", "MP40", "SMG", "weapon_smg", "smg_shot", 1.0, 28, 160, 1.6, 1, 0.7, 0.504, 0.3, 0.4, 0.0, 0.0, "reddot", 56.0, 1.216 },
            new object[] { "lever", "M1887", "SG", "weapon_lever", "lever_shot", 1.0, 2, 24, 1.7, 8, 2.8, 2.2, 1.0, 1.4, 2.2, 0.0, "none", 58.0, 1.7 },
            new object[] { "sg", "M1014", "SG", "weapon_sg", "sg_shot", 1.0, 6, 30, 2.4, 8, 2.8, 2.2, 0.9, 1.4, 1.8, 0.0, "none", 58.0, 2.4 },
            new object[] { "pistol", "BRUTE .50", "PISTOL", "weapon_pistol", "pistol_shot", 1.0, 7, 35, 1.43, 1, 0.5, 0.368, 0.35, 0.4, 0.0, 0.0, "reddot", 58.0, 1.0868 },
            new object[] { "sniper", "FALCON SR", "SNIPER", "weapon_sniper", "sniper_shot", 1.0, 7, 21, 2.7, 1, 6.0, 0.0, 3.0, 8.0, 3.0, 0.0, "sniper", 14.0, 2.052 },
            new object[] { "ak", "AK47", "AR", "weapon_ak", "ak_shot", 1.0, 30, 120, 1.8, 1, 0.4, 0.299, 0.4, 0.5, 0.0, 0.0, "reddot", 50.0, 1.368 },
            new object[] { "groza", "GROZA", "AR", "weapon_groza", "groza_shot", 1.0, 30, 120, 1.6, 1, 0.35, 0.08, 0.4, 0.5, 0.6, 0.0, "reddot", 37.27, 1.216 },
            new object[] { "bizon", "BIZON", "SMG", "weapon_bizon", "bizon_shot", 1.0, 25, 150, 1.8, 1, 0.6, 0.302, 0.3, 0.4, 0.0, 0.0, "reddot", 56.0, 1.368 },
            new object[] { "m1917", "M1917", "PISTOL", "weapon_m1917", "m1917_shot", 1.0, 12, 60, 2.25, 1, 0.55, 0.431, 0.35, 0.4, 0.9, 0.0, "reddot", 58.0, 2.25 },
            new object[] { "sks", "SKS", "DMR", "weapon_sks", "sks_shot", 1.0, 10, 40, 2.15, 1, 0.5, 0.014, 0.5, 0.8, 0.0, 0.0, "reddot", 37.27, 2.15 },
            new object[] { "kar98k", "KAR98K", "SNIPER", "weapon_kar98k", "kar98k_shot", 1.0, 5, 20, 3.0, 1, 5.5, 0.0, 3.0, 8.0, 2.6, 0.0, "sniper", 14.0, 3.0 },
            new object[] { "sidearm", "WREN 9", "PISTOL", "weapon_sidearm", "sidearm_shot", 1.0, 17, 34, 1.15, 1, 0.5, 0.385, 0.3, 0.4, 0.8, 0.0, "reddot", 58.0, 0.874 },
            new object[] { "fists", "FISTS", "MELEE", "v_fist", "hit_body", 1.0, -1, -1, 0.0, 1, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, "none", 68.0, 0.0 },
        };

        [Test]
        public void EveryProtocolWeaponIsItsWeaponsGdRowInTheProtocolsOrder()
        {
            Assert.That(OnlineGuns.Count, Is.EqualTo(MatchProtocol.WeaponIds.Count), "the protocol's 14 weapons");
            Assert.That(OnlineGuns.Count, Is.EqualTo(WeaponsGd.Length));
            for (int i = 0; i < OnlineGuns.Count; i++)
            {
                OnlineGun g = OnlineGuns.Of(i);
                object[] w = WeaponsGd[i];
                string id = (string)w[0];
                Assert.That(g, Is.Not.Null, "index " + i);
                Assert.That(g.Id, Is.EqualTo(MatchProtocol.WeaponIds[i]), "the protocol's weapon " + i);
                Assert.That(g.Id, Is.EqualTo(id));
                Assert.That(g.Name, Is.EqualTo((string)w[1]), id + " name");
                Assert.That(g.Class, Is.EqualTo((string)w[2]), id + " class");
                Assert.That(g.Icon, Is.EqualTo((string)w[3]), id + " icon");
                Assert.That(g.Sound, Is.EqualTo((string)w[4]), id + " sound");
                Assert.That(g.Pitch, Is.EqualTo((double)w[5]), id + " pitch");
                Assert.That(g.Mag, Is.EqualTo((int)w[6]), id + " mag");
                Assert.That(g.Reserve, Is.EqualTo((int)w[7]), id + " reserve");
                Assert.That(g.Reload, Is.EqualTo((double)w[8]), id + " reload");
                Assert.That(g.Pellets, Is.EqualTo((int)w[9]), id + " pellets");
                Assert.That(g.SpreadHip, Is.EqualTo((double)w[10]), id + " spread_hip");
                Assert.That(g.SpreadAds, Is.EqualTo((double)w[11]), id + " spread_ads");
                Assert.That(g.SpreadMove, Is.EqualTo((double)w[12]), id + " spread_move");
                Assert.That(g.SpreadAir, Is.EqualTo((double)w[13]), id + " spread_air");
                Assert.That(g.RecoilV, Is.EqualTo((double)w[14]), id + " recoil_v");
                Assert.That(g.RecoilRamp, Is.EqualTo((double)w[15]), id + " recoil_ramp");
                Assert.That(g.Scope, Is.EqualTo((string)w[16]), id + " scope");
                Assert.That(g.AdsFov, Is.EqualTo((double)w[17]), id + " ads_fov");
                Assert.That(g.ReloadShort, Is.EqualTo((double)w[18]), id + " reload_short");
                Assert.That(g.ReloadOver(false), Is.EqualTo(1f), id + ", an empty magazine");
                Assert.That(g.ReloadOver(true), Is.EqualTo(g.Infinite ? 1f : (float)(g.ReloadShort / g.Reload)), id + ", rounds left");
                Assert.That(OnlineGuns.IndexOf(id), Is.EqualTo(i));
                Assert.That(OnlineGuns.Of(id), Is.SameAs(g));
                Assert.That(g.Melee, Is.EqualTo(id == "fists"), id + " melee");
                Assert.That(g.Infinite, Is.EqualTo(id == "fists"), id + " infinite (no magazine)");
            }
        }

        [Test]
        public void TheFistsAndTheSidearmSitAtTheProtocolsIndexes()
        {
            Assert.That(OnlineGuns.SidearmIndex, Is.EqualTo((int)MatchProtocol.WeaponSidearm));
            Assert.That(OnlineGuns.FistsIndex, Is.EqualTo((int)MatchProtocol.WeaponFists));
            Assert.That(OnlineGuns.Of(OnlineGuns.FistsIndex).Melee, Is.True);
            Assert.That(OnlineGuns.Of(OnlineGuns.FistsIndex).Sight, Is.EqualTo("none"));
            Assert.That(OnlineGuns.Of(OnlineGuns.SidearmIndex).Id, Is.EqualTo("sidearm"));
            // the kit's hands (MatchKit: the gun, the fists, the sidearm)
            Assert.That(OnlineGuns.GUN, Is.EqualTo((int)MatchKit.Gun));
            Assert.That(OnlineGuns.FISTS, Is.EqualTo((int)MatchKit.Fists));
            Assert.That(OnlineGuns.SIDE, Is.EqualTo((int)MatchKit.Side));
            Assert.That(OnlineGuns.IndexOfHand(OnlineGuns.GUN, 5), Is.EqualTo(5), "the gun in hand is the kit's gun");
            Assert.That(OnlineGuns.IndexOfHand(OnlineGuns.GUN, MatchProtocol.None), Is.EqualTo((int)MatchProtocol.None), "no gun yet");
            Assert.That(OnlineGuns.IndexOfHand(OnlineGuns.FISTS, 5), Is.EqualTo(OnlineGuns.FistsIndex));
            Assert.That(OnlineGuns.IndexOfHand(OnlineGuns.SIDE, 5), Is.EqualTo(OnlineGuns.SidearmIndex));
        }

        [Test]
        public void PickableIsThePanelsTwelveANewArrayEachTime()
        {
            string[] a = OnlineGuns.Pickable();
            Assert.That(a.Length, Is.EqualTo(MatchProtocol.PickableCount));
            for (int i = 0; i < a.Length; i++)
                Assert.That(a[i], Is.EqualTo(MatchProtocol.WeaponIds[i]), "weapons.gd PICKABLE's order");
            Assert.That(a, Has.No.Member("sidearm"));
            Assert.That(a, Has.No.Member("fists"));
            a[0] = "changed";
            Assert.That(OnlineGuns.Pickable()[0], Is.EqualTo("ar"), "a copy: the table is not changed through it");
            Assert.That(OnlineGuns.DEFAULT_PICK, Is.EqualTo("ar"), "weapons.gd DEFAULT_PICK");
            Assert.That(OnlineGuns.IndexOf(OnlineGuns.DEFAULT_PICK), Is.EqualTo(0));
        }

        [Test]
        public void NothingForAnIndexOrAnIdTheTableDoesNotKnow()
        {
            Assert.That(OnlineGuns.Of(-1), Is.Null);
            Assert.That(OnlineGuns.Of(OnlineGuns.Count), Is.Null);
            Assert.That(OnlineGuns.Of((int)MatchProtocol.None), Is.Null, "255: none");
            Assert.That(OnlineGuns.Of((int)MatchProtocol.DownByFrag), Is.Null, "a DOWN's cause is no weapon");
            Assert.That(OnlineGuns.Of("rpg"), Is.Null);
            Assert.That(OnlineGuns.Of((string)null), Is.Null);
            Assert.That(OnlineGuns.IndexOf("AR"), Is.EqualTo(-1), "ids are matched exactly (ordinal)");
            Assert.That(OnlineGuns.IndexOf(null), Is.EqualTo(-1));
        }

        [Test]
        public void TheSightsArePlayerGdsSightOf()
        {
            Assert.That(OnlineGuns.Of("sniper").Sight, Is.EqualTo("sniper"));
            Assert.That(OnlineGuns.Of("kar98k").Sight, Is.EqualTo("sniper"));
            Assert.That(OnlineGuns.Of("groza").Sight, Is.EqualTo("2x"), "a red dot with SCOPE 2X");
            Assert.That(OnlineGuns.Of("sks").Sight, Is.EqualTo("2x"));
            Assert.That(OnlineGuns.Of("ar").Sight, Is.EqualTo("reddot"));
            Assert.That(OnlineGuns.Of("lever").Sight, Is.EqualTo("none"));
            Assert.That(OnlineGuns.Of("sg").Sight, Is.EqualTo("none"));
        }

        // weapons.gd DEFS on main: id, model, equip (seconds), in the protocol's order
        static readonly object[][] ModelsGd =
        {
            new object[] { "ar", "weapon_ar", 0.45 },
            new object[] { "smg", "weapon_smg", 0.38 },
            new object[] { "lever", "weapon_lever", 0.45 },
            new object[] { "sg", "weapon_sg", 0.45 },
            new object[] { "pistol", "weapon_pistol", 0.3 },
            new object[] { "sniper", "weapon_sniper", 0.6 },
            new object[] { "ak", "weapon_ak", 0.45 },
            new object[] { "groza", "weapon_groza", 0.45 },
            new object[] { "bizon", "weapon_bizon", 0.38 },
            new object[] { "m1917", "weapon_m1917", 0.3 },
            new object[] { "sks", "weapon_sks", 0.5 },
            new object[] { "kar98k", "weapon_kar98k", 0.6 },
            new object[] { "sidearm", "weapon_sidearm", 0.3 },
            new object[] { "fists", "", 0.2 },
        };

        [Test]
        public void EachWeaponsModelAndEquipTimeAreWeaponsGds()
        {
            Assert.That(ModelsGd.Length, Is.EqualTo(OnlineGuns.Count));
            for (int i = 0; i < ModelsGd.Length; i++)
            {
                OnlineGun g = OnlineGuns.Of(i);
                Assert.That(g.Id, Is.EqualTo(ModelsGd[i][0]));
                Assert.That(g.Model, Is.EqualTo(ModelsGd[i][1]), g.Id + ": the model in the hands");
                Assert.That(g.Equip, Is.EqualTo(ModelsGd[i][2]), g.Id + ": the swap's time");
            }
            Assert.That(OnlineGuns.Of(OnlineGuns.FistsIndex).Model, Is.Empty, "the fists: no model (empty_hands)");
        }
    }
}
