// COACH SHED as a scene (map 2; its boxes and rules: Core.Rules.Map.CoachShed, what every map of data has: DataMap). Its
// picture is CoachShedArt's: models made on exactly these boxes, so what hides somebody in the picture stops a bullet too.
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Game.World
{
    public sealed class CoachShedBuilder : DataMap
    {
        public CoachShedBuilder() : base(CoachShed.Data) { }

        /// The hall's models (null until it is built).
        public CoachShedArt Art { get; private set; }

        protected override float StartDepth => CoachShed.AL_D;

        /// Under the start rooms' ceilings (4.6 m): the bots keep to the floor, the platform and the coaches' floors.
        protected override float NavTop => 4.4f;

        protected override bool IsGround(int index)
        {
            switch (CoachShed.Pieces[index])
            {
                case ShedPiece.Floor:
                case ShedPiece.Platform:
                case ShedPiece.CoachFloor:
                    return true;
                default:
                    return false;
            }
        }

        /// The coaches and the machines ring, the sleepers and the loads on the platform knock; the rest is concrete and brick.
        protected override string SoundOf(int index)
        {
            switch (CoachShed.Pieces[index])
            {
                case ShedPiece.CoachFloor:
                case ShedPiece.CoachRoof:
                case ShedPiece.CoachWall:
                case ShedPiece.Partition:
                case ShedPiece.Tractor:
                case ShedPiece.Cupboards:
                case ShedPiece.Trolley:
                case ShedPiece.ToolRack:
                case ShedPiece.WheelRack:
                case ShedPiece.WheelFrame:
                    return "metal";
                case ShedPiece.Sleepers:
                case ShedPiece.DeckLoad:
                    return "wood";
                default:
                    return "";
            }
        }

        /// The coaches' walls: beside them, in the coach and out of it.
        protected override IReadOnlyList<Rect> MoreCovers()
        {
            var walls = new List<Rect>();
            for (int i = 0; i < Data.Boxes.Length; i++)
            {
                ShedPiece piece = CoachShed.Pieces[i];
                MapBox b = Data.Boxes[i];
                if ((piece == ShedPiece.CoachWall && b.Hy > 1.0) || piece == ShedPiece.Partition)
                    walls.Add(new Rect((float)(b.Cx - b.Hx), (float)(b.Cz - b.Hz), (float)(b.Hx * 2.0), (float)(b.Hz * 2.0)));
            }
            return walls;
        }

        protected override void Picture(MapKit kit, Transform deco) => Art = CoachShedArt.Build(deco);

        protected override void OnQuality(int g) => Art?.ApplyQuality(g);

        protected override void OnDispose(ICollection<Material> keep)
        {
            Art?.Dispose(keep);
            Art = null;
        }
    }
}
