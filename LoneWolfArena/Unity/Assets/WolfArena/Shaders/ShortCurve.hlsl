// The way back from an sRGB number to linear light, for a target that turns linear light into sRGB numbers again as it stores
// them: one fraction in place of the curve's power of 2.4 (three of them a pixel), within 0.4 of a byte of it everywhere, so each
// of the 256 numbers comes out as itself. The whole screen goes through it once a frame, twice where the interface is laid on
// (Glow.shader's Finish, UiComposite.shader). WorldShort.Linear is the C# twin (keep the two the same: WorldShortTests).
// A file of its own, with nothing included: the one shader is written with URP's library, the other with Unity's old one.
// (half(0.5) and not half(0.5), here and wherever a phone's short way is written: Unity's shader compiler takes half(0.5) for a full number,
// and one full number makes a whole sum a full one, which costs a phone's graphics chip up to twice as much.)
#ifndef WOLFARENA_SHORT_CURVE_INCLUDED
#define WOLFARENA_SHORT_CURVE_INCLUDED

half3 WorldShortLinear(half3 c)
{
    return (c * (c * (c * half(1.88127) + half(0.353982)) + half(0.0602043)) + half(0.000119394)) / (c * half(1.30365) + half(1.0));
}

#endif
