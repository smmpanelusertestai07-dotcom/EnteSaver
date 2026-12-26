// What the led first round (Game/Arena/Arena.Lesson.cs) shows over its match, in a document of the match's own scene: SKIP from the
// first second (when PLAY led here the lobby then goes on with the match he had asked for), and once the bot is beaten VICTORY with
// the three ways on: PLAY A REAL PLAYER (the lobby searches at once), 4 VS 4 WITH BOTS (a first team fight on this phone, the bots on
// EASY) and LATER. Android back goes to the lobby. The steps themselves are
// the HUD's (UI.Hud/HUD.Lesson.cs).
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed class LessonScene
    {
        public const string SKIP_TEXT = "SKIP", WON_TEXT = "VICTORY", READY_TEXT = "YOU ARE READY", PLAY_TEXT = "PLAY A REAL PLAYER", SQUAD_TEXT = "4 VS 4 WITH BOTS", LATER_TEXT = "LATER";
        /// The bot falls, the player cheers: the last page comes after this (s).
        public const double WON_S = 1.5;
        /// SKIP's size, and its gap to the gun's panel and to the top edge (canvas pixels, 720 high).
        public static readonly Vector2 SKIP = new Vector2(114f, 48f);
        const float GAP = 12f;
        /// Over the match's own documents (as WarmUpScene).
        public const float SORTING_ORDER = 5f;

        readonly Component entry;
        readonly Arena arena;
        readonly MatchScreens screens;
        UIDocument document;
        VisualElement root, won;
        UiButton skip;
        Vector2 placedFor;
        GDict placedOn;
        bool left;

        LessonScene(Component entry, Arena arena, MatchScreens screens)
        {
            this.entry = entry;
            this.arena = arena;
            this.screens = screens;
            arena.LessonBack = () => Leave(LessonAfter.Nothing);
        }

        /// What the led round `arena` shows over it (null: the match is none).
        public static LessonScene Over(Component entry, Arena arena, MatchScreens screens) =>
            arena.Lesson ? new LessonScene(entry, arena, screens) : null;

        public UiButton Skip => skip;
        public VisualElement Won => won;

        static Vector2 Canvas() => UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));

        VisualElement Root()
        {
            if (document == null)
            {
                document = UiRoot.Create(entry, null, "Lesson");
                document.sortingOrder = SORTING_ORDER;
                root = document.rootVisualElement;
                root.pickingMode = PickingMode.Ignore;           // (the match under it takes the fingers)
                skip = UiKit.Button(SKIP_TEXT, 24, "light", SKIP);
                skip.name = "LessonSkip";
                skip.style.position = Position.Absolute;
                skip.Pressed += () => Leave(LessonStart.ByPlay ? LessonAfter.Play : LessonAfter.Nothing);
                root.Add(skip);
            }
            return root;
        }

        /// Every frame. Allocates nothing once the page stands.
        public void Process()
        {
            Root();
            if (won != null || left)
                return;
            if (arena.LessonStep == LessonStep.Won && arena.EndTime >= WON_S)
            {
                ShowWon();
                return;
            }
            UiLayout.SetVisible(skip, arena.LessonStep != LessonStep.Won && !screens.PauseOpen);
            Place();
        }

        // SKIP at the top right, beside the gun's panel wherever the player keeps it.
        void Place()
        {
            Vector2 vs = Canvas();
            GDict saved = Services.TryGet<GameState>(out var game) ? game.HudLayout : null;
            if (vs == placedFor && ReferenceEquals(saved, placedOn))
                return;
            placedFor = vs;
            placedOn = saved;
            Rect r = SkipRect(vs, HudLayout.Current(saved ?? new GDict()));
            skip.style.left = r.x;
            skip.style.top = r.y;
        }

        /// Where SKIP stands on a canvas of `vs` with the button layout `layout`.
        public static Rect SkipRect(Vector2 vs, GDict layout)
        {
            float right = vs.x - (float)HudLayout.Inset.y - GAP;
            if (layout.Get("weapons") is GDict w)
            {
                GRect2 gun = HudLayout.WeaponMain(w, new GVec2(vs.x, vs.y));
                if (gun.position.x > vs.x * 0.5f && gun.position.y < SKIP.y + GAP * 2f)
                    right = Mathf.Min(right, gun.position.x - GAP);
            }
            return new Rect(right - SKIP.x, GAP, SKIP.x, SKIP.y);
        }

        void ShowWon()
        {
            UiLayout.SetVisible(skip, false);
            if (arena.Hud != null)
                PauseMenu.ShowHud?.Invoke(arena.Hud, false);
            won = WonPage(() => Leave(LessonAfter.RealPlayer), () => Leave(LessonAfter.Squad), () => Leave(LessonAfter.Nothing));
            root.Add(won);
        }

        /// VICTORY over the darkened hall, and the three ways on.
        public static VisualElement WonPage(Action play, Action squad, Action later)
        {
            var page = new VisualElement { name = "LessonWon" };
            UiKit.FullRect(page);
            page.pickingMode = PickingMode.Position;            // (every finger ends here)
            var shade = new UiColorRect { Color = UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.62f), pickingMode = PickingMode.Ignore };
            UiKit.FullRect(shade);
            page.Add(shade);
            var col = new UiBox(true) { name = "LessonWonColumn", pickingMode = PickingMode.Ignore };
            col.Alignment = UiBox.AlignmentMode.Center;
            col.Separation = 4;
            UiKit.FullRect(col);
            page.Add(col);
            col.AddChild(Centred(UiKit.Shadowed(UiKit.Label(WON_TEXT, 112, UiKit.TEXT, "title")), "LessonWonTitle"));
            col.AddChild(Centred(UiKit.Shadowed(UiKit.Label(READY_TEXT, 28, UiKit.TEXT, "heavy")), "LessonWonReady"));
            col.AddChild(UiKit.Spacer(34f));
            col.AddChild(Way(UiKit.HeroButton(PLAY_TEXT, 34, new Vector2(440f, 84f)), "LessonPlay", play));
            col.AddChild(UiKit.Spacer(0f));                    // (with the column's own gaps: 8)
            UiButton team = UiKit.Button(SQUAD_TEXT, 28, "dark", new Vector2(440f, 72f));
            foreach ((string state, Color plate) in new[] { ("normal", UiKit.INK), ("hover", UiColor.Lightened(UiKit.INK, 0.08f)),
                ("pressed", UiColor.Darkened(UiKit.INK, 0.25f)), ("hover_pressed", UiColor.Darkened(UiKit.INK, 0.25f)) })
                team.AddThemeStyleboxOverride(state, UiKit.Chamfer(plate, 11, 2, UiColor.WithAlpha(UiKit.LINE, 0.34f), 12f));
            col.AddChild(Way(team, "LessonSquad", squad));
            col.AddChild(UiKit.Spacer(0f));
            col.AddChild(Way(UiKit.Button(LATER_TEXT, 20, "dark", new Vector2(180f, 52f)), "LessonLater", later));
            return page;
        }

        static UiButton Way(UiButton b, string name, Action go)
        {
            b.name = name;
            UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_SHRINK_CENTER);
            b.Pressed += go;
            return b;
        }

        static Label Centred(Label l, string name)
        {
            l.name = name;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            return l;
        }

        // To the lobby, once; `then`: what it does by itself.
        void Leave(LessonAfter then)
        {
            if (left)
                return;
            left = true;
            arena.LessonIsOver();
            LessonStart.Next(then);
            arena.StandStill();
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }
    }
}
