// How each gun model is loaded: its magazine and its moving part in the model (Resources/Art/weapons; the boxes hold whole
// parts of its mesh: GunParts.cs takes them out while he loads), where shells and clips go in, and which bolts are worked by
// hand. Engine-free. Tests/Game/Fighters/ReloadTests.cs checks every box against the models.
using System;

namespace WolfArena.Core.Rules.Character
{
    /// <summary>The guns' ways of loading, by model.</summary>
    public static class GunLoads
    {
        static GVec3 V(float x, float y, float z) => new GVec3(x, y, z);

        static readonly GVec3 AlongBarrel = new GVec3(0f, 0f, 1f), ToTheRight = new GVec3(1f, 0f, 0f);

        public static readonly GunLoad[] All =
        {
            new GunLoad
            {
                Model = "weapon_ar", Way = LoadWay.Magazine, MagMin = V(-0.0155f, -0.125f, 0.083f), MagMax = V(0.0155f, 0.0625f, 0.202f),
                Hand = V(-0.014f, -0.072f, 0.142f),
                Knob = V(-0.021f, 0.066f, 0.070f),                                      // (the bolt's catch on the left: a slap)
            },
            new GunLoad
            {
                Model = "weapon_ak", Way = LoadWay.Magazine, MagMin = V(-0.0145f, -0.14f, 0.080f), MagMax = V(0.0145f, 0.058f, 0.241f),
                Hand = V(-0.014f, -0.080f, 0.168f),
                PartMin = V(0.0145f, 0.085f, 0.126f), PartMax = V(0.031f, 0.099f, 0.141f), Slide = V(0f, 0f, -0.065f), Knob = V(0.024f, 0.094f, 0.134f),
            },
            new GunLoad
            {
                Model = "weapon_smg", Way = LoadWay.Magazine, MagMin = V(-0.0145f, -0.215f, 0.096f), MagMax = V(0.0145f, 0.0045f, 0.140f),
                Hand = V(-0.013f, -0.120f, 0.118f),
                PartMin = V(-0.042f, 0.084f, 0.132f), PartMax = V(-0.0155f, 0.103f, 0.148f), Slide = V(0f, 0f, -0.085f), Knob = V(-0.037f, 0.095f, 0.140f),
            },
            new GunLoad
            {
                Model = "weapon_bizon", Way = LoadWay.Magazine, MagMin = V(-0.033f, -0.003f, 0.077f), MagMax = V(0.033f, 0.0625f, 0.313f),
                Hand = V(0f, -0.004f, 0.200f), FromBelow = true,
                PartMin = V(0.0135f, 0.085f, 0.103f), PartMax = V(0.030f, 0.098f, 0.117f), Slide = V(0f, 0f, -0.060f), Knob = V(0.023f, 0.093f, 0.110f),
            },
            new GunLoad
            {
                Model = "weapon_groza", Way = LoadWay.BehindGrip, MagMin = V(-0.0145f, -0.135f, -0.121f), MagMax = V(0.0145f, 0.028f, -0.020f),
                Hand = V(0f, -0.136f, -0.058f), FromBelow = true,
                PartMin = V(0.0195f, 0.077f, -0.021f), PartMax = V(0.035f, 0.091f, -0.007f), Slide = V(0f, 0f, -0.045f), Knob = V(0.029f, 0.086f, -0.014f),
            },
            new GunLoad
            {
                Model = "weapon_sg", Way = LoadWay.Shells, Rounds = 6, LastIn = 0.74f, Port = V(0f, 0.030f, 0.115f),
                HeldAt = V(0f, 0.046f, 0.120f), HeldSize = V(0.018f, 0.018f, 0.062f),
                PartMin = V(0.0185f, 0.066f, 0.142f), PartMax = V(0.043f, 0.083f, 0.158f), Slide = V(0f, 0f, -0.075f), Knob = V(0.038f, 0.075f, 0.150f),
            },
            new GunLoad
            {
                Model = "weapon_lever", Way = LoadWay.Shells, Rounds = 2, LastIn = 0.565f, Port = V(0f, 0.112f, 0.100f),
                HeldAt = V(0f, 0.100f, 0.105f), HeldSize = V(0.018f, 0.018f, 0.062f),
                PartMin = V(-0.0065f, -0.059f, 0.0165f), PartMax = V(0.0065f, 0.0225f, 0.170f), Axis = ToTheRight, Pivot = V(0f, 0.012f, 0.130f), Turn = -42f,
                Knob = V(0f, -0.030f, 0.040f),
            },
            new GunLoad
            {
                Model = "weapon_kar98k", Way = LoadWay.Bolt, WorkedByHand = true, Port = V(0f, 0.105f, 0.075f),
                HeldAt = V(0f, 0.100f, 0.075f), HeldSize = V(0.010f, 0.052f, 0.056f),
                PartMin = V(0.0085f, 0.045f, -0.050f), PartMax = V(0.059f, 0.091f, -0.025f), Axis = AlongBarrel, Pivot = V(0f, 0.082f, 0f), Turn = 62f,
                Slide = V(0f, 0f, -0.085f), Knob = V(0.047f, 0.057f, -0.040f),
            },
            new GunLoad
            {
                Model = "weapon_sks", Way = LoadWay.Bolt, Port = V(0f, 0.105f, 0.085f), HeldAt = V(0f, 0.100f, 0.085f), HeldSize = V(0.010f, 0.052f, 0.070f),
                PartMin = V(0.0135f, 0.079f, 0.039f), PartMax = V(0.031f, 0.098f, 0.131f), Slide = V(0f, 0f, -0.070f), Knob = V(0.026f, 0.089f, 0.124f),
            },
            new GunLoad
            {
                Model = "weapon_sniper", Way = LoadWay.Bolt, WorkedByHand = true, MagMin = V(-0.0175f, -0.049f, 0.097f), MagMax = V(0.0175f, 0.051f, 0.163f),
                Hand = V(0f, -0.050f, 0.130f), FromBelow = true,
                PartMin = V(0.0095f, 0.055f, -0.028f), PartMax = V(0.078f, 0.102f, 0.006f), Axis = AlongBarrel, Pivot = V(0f, 0.092f, 0f), Turn = 60f,
                Slide = V(0f, 0f, -0.085f), Knob = V(0.065f, 0.070f, -0.014f),
            },
            new GunLoad
            {
                Model = "weapon_pistol", Way = LoadWay.Handgun, MagMin = V(-0.0175f, -0.076f, -0.051f), MagMax = V(0.0175f, -0.0635f, 0.007f),
                Hand = V(0f, -0.077f, -0.022f), FromBelow = true,
                HeldAt = V(0f, -0.018f, -0.019f), HeldSize = V(0.022f, 0.095f, 0.030f),
                PartMin = V(-0.0165f, 0.0675f, -0.053f), PartMax = V(0.0165f, 0.116f, 0.1225f), Slide = V(0f, 0f, -0.038f), Knob = V(0f, 0.110f, -0.022f),
            },
            new GunLoad
            {
                Model = "weapon_m1917", Way = LoadWay.Handgun, Port = V(-0.028f, 0.053f, 0.012f), HeldAt = V(-0.028f, 0.053f, 0.026f), HeldSize = V(0.024f, 0.024f, 0.032f),
                PartMin = V(-0.0215f, 0.0455f, 0.0325f), PartMax = V(0.0215f, 0.0865f, 0.0955f), Axis = AlongBarrel, Pivot = V(-0.006f, 0.042f, 0f), Turn = 78f,
                Knob = V(-0.021f, 0.066f, 0.064f),
            },
            new GunLoad
            {
                Model = "weapon_sidearm", Way = LoadWay.Handgun, MagMin = V(-0.0155f, -0.056f, -0.043f), MagMax = V(0.0155f, -0.0435f, 0.009f),
                Hand = V(0f, -0.057f, -0.017f), FromBelow = true,
                HeldAt = V(0f, -0.006f, -0.017f), HeldSize = V(0.018f, 0.078f, 0.026f),
                PartMin = V(-0.0125f, 0.0575f, -0.037f), PartMax = V(0.0125f, 0.0945f, 0.1475f), Slide = V(0f, 0f, -0.032f), Knob = V(0f, 0.090f, -0.018f),
            },
        };

        /// <summary>How a gun model is loaded (a model not listed as the first, whose model it borrows); null for none.</summary>
        public static GunLoad Of(string model)
        {
            if (string.IsNullOrEmpty(model))
                return null;
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i].Model, model, StringComparison.Ordinal))
                    return All[i];
            return All[0];
        }
    }
}
