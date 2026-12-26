// What a bullet meets in the big map (Effects.GroundOf): one body holds a hundred walls, roofs and lawns, so each body keeps a byte for
// each of its boxes, what it is made of; which box a triangle belongs to is a division, for a box is always the same twelve of them.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.Game.Bay
{
    public sealed class BayGround
    {
        /// <summary>The triangles of one box of a body (BayWorld.Box without its picture).</summary>
        public const int TRIANGLES = 12;

        // by the pictures' layers (BayWorld.TILE): plaster, brick, plank, iron, tile, concrete, earth, grass, road, thatch, stone, crate, leaves, bark,
        // sack, panel, stairs, bags
        static readonly Ground[] LAYER =
        {
            Ground.Concrete, Ground.Concrete, Ground.Wood, Ground.Metal, Ground.Concrete, Ground.Concrete, Ground.Earth, Ground.Earth, Ground.Concrete,
            Ground.Earth, Ground.Concrete, Ground.Wood, Ground.Earth, Ground.Wood, Ground.Earth, Ground.Metal, Ground.Concrete, Ground.Earth
        };

        // a finished thing's body has no picture of its own: what the thing is made of, by its name (all else is stone)
        static readonly Dictionary<string, Ground> THING = new Dictionary<string, Ground>
        {
            ["tank"] = Ground.Metal, ["signal"] = Ground.Metal, ["bus"] = Ground.Metal, ["pump"] = Ground.Metal, ["rickshaw"] = Ground.Metal,
            ["trailer"] = Ground.Metal, ["tractor"] = Ground.Metal, ["water_pump"] = Ground.Metal, ["hand_pump"] = Ground.Metal, ["clay_mixer"] = Ground.Metal,
            ["barrel_group"] = Ground.Metal, ["teashed"] = Ground.Wood, ["rack"] = Ground.Wood, ["banyan"] = Ground.Wood, ["crate"] = Ground.Wood,
            ["boat"] = Ground.Wood, ["tea_stall"] = Ground.Wood, ["market_stall"] = Ground.Wood, ["hand_cart"] = Ground.Wood, ["trolley_wood"] = Ground.Wood,
            ["chilli"] = Ground.Earth, ["sacks"] = Ground.Earth, ["nets"] = Ground.Earth, ["sack_wall"] = Ground.Earth, ["jute_heap"] = Ground.Earth
        };

        readonly Dictionary<Collider, Ground[]> bodies = new Dictionary<Collider, Ground[]>();
        readonly BayProps props;

        public BayGround(BayProps props) => this.props = props;

        /// <summary>A body and what each of its boxes is made of, in the order they were laid.</summary>
        public void Add(Collider body, Ground[] boxes) => bodies[body] = boxes;

        /// <summary>What this triangle of it is made of. Allocates nothing.</summary>
        public Ground Of(Collider body, int triangle)
        {
            int i = triangle / TRIANGLES;
            return body != null && bodies.TryGetValue(body, out Ground[] boxes) && (uint)i < (uint)boxes.Length ? boxes[i] : Ground.Concrete;
        }

        /// <summary>What a shape of the map is made of.</summary>
        public Ground Of(in BayShape s)
        {
            if (!BayStands.IsBody(s))
                return s.Layer < LAYER.Length ? LAYER[s.Layer] : Ground.Concrete;
            BayStand[] all = props != null ? props.Stands.All : System.Array.Empty<BayStand>();
            float best = 60f;                                    // (no thing is wider: about eight metres to its middle)
            string name = "";
            foreach (BayStand t in all)
            {
                BayThing thing = props.List.Things[t.Thing];
                float dx = t.X - s.Cx, dz = t.Z - s.Cz, d = dx * dx + dz * dz;
                if (d >= best || thing.Boxes.Length == 0)
                    continue;
                best = d;
                name = thing.Name;
            }
            return THING.TryGetValue(name, out Ground g) ? g : Ground.Concrete;
        }
    }
}
