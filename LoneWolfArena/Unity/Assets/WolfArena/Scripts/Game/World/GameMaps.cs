// The mapslot lane: the maps of the game as a scene builds them, one switch by the map's number (Core.Rules.Map.Maps).
// Everything that makes a map comes here (the arena's scenes, the warm-up of the shaders), and what a match needs of the
// map it is on it asks that map: its boxes as data (Arena.WorldFor, the online prediction), its hall (the last circle), its
// spawns, barriers, zone, minimap and navigation mesh (IMapBuilder).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    /// A map of the game: what it looks like and what it is as data.
    public interface IGameMap : IMapBuilder, IDisposable
    {
        /// The map's number, its hall and the boxes its fighters move through (Core.Rules.Map.Maps).
        MapData Data { get; }

        /// The boxes it stands in for the engine's rays and the flood's ground, once it is built.
        IReadOnlyList<BoxCollider> Colliders { get; }

        /// The small things drawn many times, by their set's name: each part's renderer.
        IReadOnlyDictionary<string, MeshRenderer[]> Props { get; }

        /// Dispose, but the materials in `keep` stay (the shader warm-up's).
        void Dispose(ICollection<Material> keep);
    }

    /// The one switch from a map's number to the map.
    public static class GameMaps
    {
        // (the tests' own maps: WithForTests)
        static Dictionary<int, Func<IGameMap>> others;
        // the map whose row of the look Style turned on last
        static int styled = Maps.First;

        /// Map `id`, not built yet, and its row of the look (MapStyle) for what is made from now on; the first arena when this
        /// game has not got it.
        public static IGameMap Create(int id)
        {
            Style(id);
            if (others != null && others.TryGetValue(id, out Func<IGameMap> make))
                return make();
            switch (id)
            {
                case Maps.CoachShed: return new CoachShedBuilder();
                default: return new MapBuilder();
            }
        }

        /// Map `id`'s row of the look for what is made from now on (the first arena's when this game has not got it). The big map,
        /// which is no hall, asks for the first's: else it would wear the last match's.
        public static void Style(int id)
        {
            int row = Maps.Has(id) ? id : Maps.First;
            if (!ReferenceEquals(MapStyle.Current, MapStyle.Of(styled)))     // (another row than the last map's was set on purpose: it stays)
                return;
            MapStyle.Current = MapStyle.Of(row);
            styled = row;
        }

        /// The data of the map `map` is; null for one of no number (the greybox, a test's own).
        public static MapData DataOf(IMapBuilder map) => (map as IGameMap)?.Data;

        /// The hall TRAINING GROUND is played in: the player's pick, else the first.
        public static int OfPractice(GameState game) => game != null && Maps.Has(game.TrainingMap) ? game.TrainingMap : Maps.First;

        /// The hall the next match on this phone is played in, as its scene builds it and its card names it: TRAINING GROUND's
        /// (alone or with a team of bots) the player's pick, any other match's the one it names (`match`: GameState.TeamMatch,
        /// {} for a 1 vs 1 on this phone; Maps.OfMatch). With another phone near by, and with no `game` (a scene of its own),
        /// the first.
        public static int ToPlay(GameState game, GDict match)
        {
            if (match == null || match.IsEmpty())
                return game == null || game.Online ? Maps.First : OfPractice(game);
            bool training = GV.Str(match.Get("mode_id", "")) == "training" && !GV.Truthy(match.Get("online", false));
            return training ? OfPractice(game) : Maps.OfMatch(match);
        }

        /// Tests: the game has `map` too, which `make` makes, until the result is disposed.
        public static IDisposable WithForTests(MapData map, Func<IGameMap> make)
        {
            IDisposable data = Maps.WithForTests(map);
            Dictionary<int, Func<IGameMap>> before = others;
            others = before != null ? new Dictionary<int, Func<IGameMap>>(before) : new Dictionary<int, Func<IGameMap>>();
            others[map.Id] = make;
            return new Back(data, before);
        }

        sealed class Back : IDisposable
        {
            readonly IDisposable data;
            readonly Dictionary<int, Func<IGameMap>> before;

            public Back(IDisposable data, Dictionary<int, Func<IGameMap>> before)
            {
                this.data = data;
                this.before = before;
            }

            public void Dispose()
            {
                data.Dispose();
                others = before;
            }
        }
    }
}
