# the tests know the rule for 48: applied to the repository when the map goes in
import os
R = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', '..')) + '/'
def sub(path, pairs):
    s = open(R + path).read()
    for a, b in pairs: assert s.count(a) == 1, (path, s.count(a), a[:80]); s = s.replace(a, b)
    open(R + path, 'w').write(s); print(path, len(pairs))
T = 'Unity/Assets/WolfArena/Tests/'
sub(T + 'Core.Rules/Bay/BayMapTests.cs', [
 ('TheFileHoldsNinePlacesTwentyLandingsAndHousesToEnter', 'TheFileHoldsNinePlacesFortyEightLandingsAndHousesToEnter'),
 ('            Assert.AreEqual(20, m.Landings.Length);\n', '            Assert.AreEqual(48, m.Landings.Length);\n'),
 ('            Assert.GreaterOrEqual(m.Loot.Length, 200);\n', '            Assert.GreaterOrEqual(m.Loot.Length, 480);\n'),
 ('''        [Test]
        public void EachPlaceIsAFourSidedGroundOfItsOwnAndKnowsWhatLiesInIt()
''', '''        [Test]
        public void FortyEightLandEachForHimselfAndEachFindsSomethingNearHim()
        {
            BayMap m = Map();
            double Far(BaySpot a, BaySpot b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
            for (int i = 0; i < m.Landings.Length; i++)
            {
                BaySpot l = m.Landings[i];
                for (int k = 0; k < i; k++)
                    Assert.Greater(Far(l, m.Landings[k]), 14.0, "landings " + k + " and " + i + " lie together");
                Assert.IsTrue(Array.Exists(m.Loot, q => Far(q, l) < 25.0), "nothing lies near landing " + i + " at " + l.X + ", " + l.Z);
            }
            for (int i = 0; i < m.Loot.Length; i++)
                for (int k = 0; k < i; k++)
                    Assert.Greater(Far(m.Loot[i], m.Loot[k]) + Math.Abs(m.Loot[i].Y - m.Loot[k].Y), 1.5, "two places for things in one: " + k + " and " + i);
        }

        [Test]
        public void EachPlaceIsAFourSidedGroundOfItsOwnAndKnowsWhatLiesInIt()
'''),
 ('''            System.Text.StringBuilder blocked = new(), line = new();
            foreach (BaySpot l in m.Landings)                                 // straight on from the boat: the stairs, the road, the wall, and down behind it
            {
''', '''            System.Text.StringBuilder blocked = new(), line = new();
            int over48 = 0;
            for (int n = 0; n < m.Landings.Length; n++)                       // straight on from the boat: the stairs, the road, the wall, and down behind it
            {
                BaySpot l = m.Landings[n];
'''),
 ('''                line.Append(m.PlaceAt(s.Position.x, s.Position.z)).Append(' ').Append((i / 60f).ToString("0.0")).Append(" s, ");
                if (i == 60 * 16)
''', '''                over48 += i < 60 * 16 ? 1 : 0;
                line.Append(m.PlaceAt(s.Position.x, s.Position.z)).Append(' ').Append((i / 60f).ToString("0.0")).Append(" s, ");
                if (n < 20 ? i == 60 * 16 : high < 7.9f)                       // (the small landings between the twenty lead up to the ring road at least)
'''),
 ('''            Assert.AreEqual("", blocked.ToString(), "the straight ways from the boats");
''', '''            Assert.AreEqual("", blocked.ToString(), "the straight ways from the boats");
            Assert.GreaterOrEqual(over48, 32, "straight ways into a place");
'''),
 ('''            foreach (BaySpot l in m.Landings)                                 // from the boat out into the river, until he goes no farther
            {
''', '''            for (int n = 0; n < m.Landings.Length; n++)                       // from the boat out into the river, until he goes no farther
            {
                BaySpot l = m.Landings[n];
                float board = n < 20 ? 9f : 45f;                              // (one stands straight out from each of the twenty; from the small ones he reads the next)
'''),
 ('Math.Abs(q.Cx - x) + Math.Abs(q.Cz - z) < 9f), "no board tells why at " + x + ", " + z);', 'Math.Abs(q.Cx - x) + Math.Abs(q.Cz - z) < board), "no board tells why at " + x + ", " + z);'),
])
sub(T + 'App/Bay/BayWorldTests.cs', [
 ('            for (int i = 0; i < 40; i++)\n            {\n                BayPlace p = map.Places[i % map.Places.Length];\n', '            for (int i = 0; i < 20 + map.Landings.Length; i++)\n            {\n                BayPlace p = map.Places[i % map.Places.Length];\n'),
])
sub('server/match/test/bay_map.test.mjs', [('assert.equal(BAY_WORLD.landings.length, 20);', 'assert.equal(BAY_WORLD.landings.length, 48);')])
