// One's own mark on the map of MONSOON BAY: a spot he tapped on the map page (UI.Hud/BayMapPage.cs). It is his alone; it goes when
// he stands there, or with a tap on it.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        const float MARK_HIGH = 1.6f, THERE_M = 4f;

        /// <summary>One's own mark, over the ground of its spot (this object's space), or null.</summary>
        public Vector3? Mark { get; private set; }
        public float MarkMetres { get; private set; }

        /// <summary>The mark goes to a spot of the map (`x` east, `z` south).</summary>
        public void SetMark(float x, float z)
        {
            const float edge = BayMap.HALF - 1f;
            x = Mathf.Clamp(x, -edge, edge);
            z = Mathf.Clamp(z, -edge, edge);
            float y = Water.Level(BayPlaces.RIVER);
            if (Physics.Raycast(transform.TransformPoint(new Vector3(x, 60f, -z)), Vector3.down, out RaycastHit hit, 80f, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                y = Mathf.Max(y, transform.InverseTransformPoint(hit.point).y);
            Mark = new Vector3(x, y + MARK_HIGH, -z);
            MarkTick();
        }

        public void TakeMark() => Mark = null;

        void MarkTick()
        {
            if (!Mark.HasValue)
                return;
            Vector3 way = Mark.Value - You.transform.localPosition;
            way.y = 0f;
            MarkMetres = way.magnitude;
            if (MarkMetres < THERE_M && !InBoats)
                Mark = null;
        }
    }
}
