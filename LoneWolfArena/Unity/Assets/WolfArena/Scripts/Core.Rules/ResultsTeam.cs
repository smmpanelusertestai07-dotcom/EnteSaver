using System.Collections.Generic;

namespace WolfArena.Core.Rules
{
    /// <summary>
    /// Who stands on the page after a DUO or a SQUAD (not in the Godot game, which shows the player alone; Tools/ported_from/ui3.txt):
    /// he himself in front, his mates beside him and a step back, the best of them first. Who left the match is not there.
    /// </summary>
    public static class ResultsTeam
    {
        /// <summary>A mate stands so far (m) beside the one before him, and so far behind the player.</summary>
        public const float BESIDE = 0.75f, BACK = 0.4f;

        /// <summary>How many stand there: the whole team; on the lowest graphics and on a phone with less memory than this (MB), two.</summary>
        public const int ALL = 4, FEW = 2, FEW_MB = 5000;

        public sealed class One
        {
            public string Bundle = "default", Name = "";
            public bool Me, Best;
            /// <summary>His place (m): to the right of the player, and behind him.</summary>
            public float X, Back;
        }

        public static int Most(int graphics, int memoryMb) => graphics <= 0 || (memoryMb > 0 && memoryMb < FEW_MB) ? FEW : ALL;

        /// <summary>The player and his mates out of the match's rows (`best`: the row of his side's best, -1 for none), `most` at most. One
        /// alone: nobody of his team is there any more.</summary>
        public static List<One> Of(IReadOnlyList<GDict> rows, int best, string ownBundle, int most)
        {
            var me = new One { Me = true, Best = true, Bundle = Worn(ownBundle) };
            var team = new List<One> { me };
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; rows != null && i < rows.Count; i++)
                {
                    GDict d = rows[i];
                    bool own = GV.Truthy(d.Get("me", false));
                    if (own && pass == 0)
                    {
                        me.Name = GV.Str(d.Get("name", ""));
                        me.Best = best < 0 || best == i;
                    }
                    if (own || (i == best) != (pass == 0) || team.Count >= most || !GV.Truthy(d.Get("ally", false)) || GV.Str(d.Get("status", "")) == "left")
                        continue;
                    int n = team.Count;             // 1 to his left, 2 to his right, 3 to the left of 1
                    team.Add(new One
                    {
                        Name = GV.Str(d.Get("name", "PLAYER")), Bundle = Worn(GV.Str(d.Get("bundle", ""))), Best = i == best,
                        X = n == 2 ? BESIDE : -BESIDE * (n + 1) / 2, Back = BACK,
                    });
                }
            }
            // (the best one is not among those who are shown: the player has the pose himself)
            if (!team.Exists(o => o.Best))
                me.Best = true;
            return team;
        }

        static string Worn(string bundle) => string.IsNullOrEmpty(bundle) ? "default" : bundle;
    }
}
