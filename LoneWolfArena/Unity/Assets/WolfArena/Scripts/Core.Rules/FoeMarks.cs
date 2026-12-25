// The team's marks on enemies. Who marks an enemy sends two things that both exist already: the mark where the enemy stands and the
// phrase ENEMY HERE. A phone that gets both from one player within a second shows an enemy's mark: for a few seconds, where he WAS. One
// of them alone stays what it always was: the mark of a place, or a line of the chat. The HUD draws them (UI.Hud/HudNet.Calls.cs).
using System;
using System.Collections.Generic;

namespace WolfArena.Core.Rules
{
    public sealed class FoeMarks
    {
        /// The two belong together so far apart (s); the mark of an enemy is whole so long and gone after (s).
        public const double PAIR_S = 1.0, WHOLE_S = 5.0, GONE_S = 8.0;

        const double NEVER = -1000.0;

        struct Row
        {
            public string Id;
            public double Said, Marked, X, Y, Z;
            public bool Foe;
        }

        readonly List<Row> rows = new List<Row>(8);

        int At(string id)
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Id == id)
                    return i;
            rows.Add(new Row { Id = id, Said = NEVER, Marked = 2.0 * NEVER, X = double.NaN });
            return rows.Count - 1;
        }

        /// Player `id` said ENEMY HERE.
        public void Said(string id, double now)
        {
            int i = At(id);
            Row r = rows[i];
            r.Said = now;
            r.Foe |= now - r.Marked <= PAIR_S;
            rows[i] = r;
        }

        /// The live mark of player `id` stands at x, y, z (asked in every frame; another place, if only a little higher, is a new mark).
        public void Stands(string id, double x, double y, double z, double now)
        {
            int i = At(id);
            Row r = rows[i];
            if (r.X == x && r.Y == y && r.Z == z)
                return;
            r.X = x;
            r.Y = y;
            r.Z = z;
            r.Marked = now;
            r.Foe = now - r.Said <= PAIR_S;
            rows[i] = r;
        }

        /// How solid the mark of player `id` is as an enemy's (0: gone); -1: it is the mark of a place.
        public double Solid(string id, double now)
        {
            Row r = rows[At(id)];
            return r.Foe ? Math.Min(Math.Max((GONE_S - (now - r.Marked)) / (GONE_S - WHOLE_S), 0.0), 1.0) : -1.0;
        }
    }
}
