// MONSOON BAY's page before its match (ours: the Godot game has no big map). What a hall's page teaches does not hold there, no
// rounds, no ring that closes: it has a drawing of its own, the nine places from above, and its own tips, whose numbers are the
// match's (BayWater; LoadingCoverTests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.UI
{
    public sealed partial class Loading
    {
        /// <summary>The topic of MONSOON BAY's page: no key of TOPICS, a hall's match never teaches it.</summary>
        public const string BAY_TOPIC = "bay";

        public static readonly (string title, string sub) BAY_WORDS = ("THE RIVER RISES", "Nine places, and one after the other goes under");

        /// <summary>What is played there, on its card.</summary>
        public const string BAY_LINE = "LAST ONE STANDING";

        /// <summary>Its tips, the most useful one first; none longer than TIP_MOST signs.</summary>
        public static readonly ReadOnlyCollection<string> BAY_TIPS = Array.AsReadOnly(new[]
        {
            "Dry places go under. Watch the map.",
            "The map warns you 45 seconds before.",
            "No place goes under in the first 3 minutes.",
            "Deep water hurts after 3 seconds.",
        });

        /// <summary>The card of a match on the big map: everyone for himself, against bots or (`real`) against real players.</summary>
        public static GDict BayInfo(long difficulty, bool real = false) => new GDict
        {
            ["mode"] = BAY_LINE, ["badge"] = "SOLO",
            ["chips"] = real ? new List<object> { GStr.Format("UP TO %d PLAYERS", (long)BayOnline.PLACES), "9 MINUTES", "ONLINE" }
                : new List<object> { GStr.Format("%d PLAYERS", (long)BayTown.MEN), "9 MINUTES", "BOT: " + Level(difficulty) },
            ["desc"] = "Everyone for himself. The last one who stands wins.",
        };

        static int bayTurn;                     // the next card's tip

        // the whole page: nothing of a hall's holds there
        static Page BayPage(GDict match, long difficulty) => new Page
        {
            Match = match, Bay = true, Topic = BAY_TOPIC, Tip = BAY_TIPS[bayTurn++ % BAY_TIPS.Count], Arena = LobbyRules.BAY_WAY.text,
            Info = BayInfo(difficulty, BayOnline.Is(match)), Desc = GV.Str(BayInfo(difficulty)["desc"]),
            Share = CoverAll || BayOnline.Is(match) ? CARD_SHARE : 1.0,
        };

        public static partial class TeachCard
        {
            /// <summary>The nine places on the drawing, row by row from the upper left: what has gone under, and what is next.</summary>
            public static readonly ReadOnlyCollection<int> UNDER = Array.AsReadOnly(new[] { 1, 2, 5 });
            public const int NEXT = 8;

            /// <summary>The canals between the places, a dry place, and the sign of the next one (the big map's own: BayMapPage).</summary>
            public static readonly Color CANAL = new Color32(0x3C, 0x38, 0x28, 0xFF), DRY = new Color32(0x4E, 0x5E, 0x50, 0xFF), WARNED = UiKit.GOLD;

            // houses of a dry place, in shares of it
            static readonly Rect[] Houses = { new Rect(0.14f, 0.16f, 0.3f, 0.22f), new Rect(0.58f, 0.2f, 0.24f, 0.34f), new Rect(0.2f, 0.6f, 0.44f, 0.2f) };

            /// <summary>Where place `i` lies on a card of `r`.</summary>
            public static Rect PlaceOf(Rect r, int i)
            {
                float s = Mathf.Min(r.width, r.height) * 0.84f, gap = s * 0.055f, side = (s - gap * 2f) / 3f;
                Vector2 at = r.center - new Vector2(s * 0.5f, s * 0.5f);
                return new Rect(at.x + (i % 3) * (side + gap), at.y + (i / 3) * (side + gap), side, side);
            }

            static void Places(ICanvas2D ci, Rect r)
            {
                Rect first = PlaceOf(r, 0), last = PlaceOf(r, 8);
                ci.DrawRect(Rect.MinMaxRect(first.x, first.y, last.xMax, last.yMax), CANAL);
                for (int i = 0; i < 9; i++)
                {
                    Rect p = PlaceOf(r, i);
                    bool under = UNDER.Contains(i);
                    ci.DrawRect(p, under ? WATER : DRY);
                    foreach (Rect h in Houses)
                        ci.DrawRect(new Rect(p.x + h.x * p.width, p.y + h.y * p.height, h.width * p.width, h.height * p.height),
                            UiColor.WithAlpha(Blocks[(i + 1) % Blocks.Length].c, under ? 0.35f : 1f));
                    for (int k = 0; under && k < 4; k++)
                    {
                        UiKit.WavePoints(wave, p.x, p.xMax, p.y + p.height * (k + 0.5f) / 4f, 2.5, p.width * 0.5f, (i + k) * 0.37);
                        ci.DrawPolyline(wave, UiColor.WithAlpha(UiKit.TEXT, 0.3f), 1.5f, true);
                    }
                }
                ci.DrawRect(PlaceOf(r, NEXT), WARNED, false, 4f);
                Rect gone = PlaceOf(r, 2), dry = PlaceOf(r, 3), next = PlaceOf(r, NEXT);
                Callout(ci, new Vector2(gone.x + gone.width * 0.8f, gone.y + gone.height * 0.45f), new Vector2(r.xMax + 30f, r.y + r.height * 0.18f), "UNDER WATER");
                Callout(ci, new Vector2(dry.x + dry.width * 0.5f, dry.y + dry.height * 0.48f), new Vector2(r.x - 30f, r.y + r.height * 0.55f), "DRY GROUND");
                Callout(ci, new Vector2(next.xMax - 2f, next.y + next.height * 0.5f), new Vector2(r.xMax + 30f, r.y + r.height * 0.84f), "THE NEXT ONE");
            }
        }
    }
}
