using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>Godot's Color methods ui.gd uses (core/math/color.cpp, float maths as Godot's), on Unity colours:
    /// both engines give UI colours in sRGB, so the same numbers draw the same colour.</summary>
    public static class UiColor
    {
        /// <summary>Color.lightened: each channel moved `amount` of the way to 1; alpha kept.</summary>
        public static Color Lightened(Color c, float amount)
        {
            return new Color(c.r + (1f - c.r) * amount, c.g + (1f - c.g) * amount, c.b + (1f - c.b) * amount, c.a);
        }

        /// <summary>Color.darkened: each channel scaled by 1 - amount; alpha kept.</summary>
        public static Color Darkened(Color c, float amount)
        {
            return new Color(c.r * (1f - amount), c.g * (1f - amount), c.b * (1f - amount), c.a);
        }

        /// <summary>Color.lerp (every channel, alpha too; the weight is not clamped).</summary>
        public static Color Lerp(Color from, Color to, float weight)
        {
            return new Color(from.r + (to.r - from.r) * weight, from.g + (to.g - from.g) * weight,
                from.b + (to.b - from.b) * weight, from.a + (to.a - from.a) * weight);
        }

        /// <summary>Color(c, alpha): the colour with another alpha.</summary>
        public static Color WithAlpha(Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);
    }

    /// <summary>Godot's Time.get_ticks_msec for the UI: the registered IClock (the data lane's; a FakeClock in
    /// tests), else Unity's time since the app started.</summary>
    public static class UiTime
    {
        public static long TicksMs
        {
            get
            {
                if (Services.TryGet<IClock>(out var clock)) return clock.TicksMs;
                return (long)(Time.realtimeSinceStartupAsDouble * 1000.0);
            }
        }
    }
}
