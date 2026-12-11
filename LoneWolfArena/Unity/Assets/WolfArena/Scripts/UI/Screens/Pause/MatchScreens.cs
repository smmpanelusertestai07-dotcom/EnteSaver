using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;

namespace WolfArena.UI
{
    /// <summary>
    /// arena.gd's pause_layer as the UI draws it: the screens over a match (IMatchScreens). It owns one UI document of the
    /// scene (made on first use), opens the PauseMenu in it and runs it each frame (Process, unscaled time). QUIT MATCH goes
    /// to the lobby through ISceneFlow. The results screen comes in through the Results hook.
    /// </summary>
    public sealed class MatchScreens : IMatchScreens
    {
        readonly Component entry;
        UIDocument document;
        PauseMenu menu;
        Action menuClosed;

        ResultsScreen results;

        /// <summary>The results screen over the match (null before it opens).</summary>
        public ResultsScreen ResultsView => results;

        /// <summary>
        /// A stand-in for the results screen (tests, other screens): draws the results over the match. Without one the
        /// ResultsScreen opens.
        /// </summary>
        public Action<GDict, Arena, VisualElement, Vector2> Results;

        public MatchScreens(Component entry)
        {
            this.entry = entry;
        }

        public UIDocument Document => document;
        public PauseMenu Menu => menu;
        public bool PauseOpen => menu != null && !menu.IsClosing;

        VisualElement Root()
        {
            if (document == null)
                document = UiRoot.Create(entry, null, "MatchScreens");
            return document.rootVisualElement;
        }

        static Vector2 Canvas() => UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));

        public void OpenPause(Arena arena, Action closed)
        {
            if (PauseOpen) return;
            menuClosed = closed;
            var m = new PauseMenu();
            m.Closed += () =>
            {
                if (menu == m) menu = null;
                var c = menuClosed;
                menuClosed = null;
                c?.Invoke();
            };
            menu = m;
            Root().Add(m);
            m.Ready(Canvas(), arena, () =>
            {
                arena.HoldForLeave();        // (the scene loads over a few frames: nobody fights meanwhile)
                if (Services.TryGet<ISceneFlow>(out var flow)) flow.GotoLobby();
            });
        }

        public void ClosePause() => menu?.Close();

        /// <summary>The app goes to the background: the match's settings save at once (settings_panel.gd).</summary>
        public void AppPaused() => menu?.Settings?.AppPaused();

        public void Back()
        {
            if (results != null) results.GoBack();
            else menu?.GoBack();
        }

        public void ShowResults(GDict result, Arena arena)
        {
            if (Results != null)
            {
                Results(result, arena, Root(), Canvas());
                return;
            }
            if (results != null) return;
            results = new ResultsScreen();
            Root().Add(results);
            results.Setup(result, arena, Canvas());
        }

        /// <summary>Each frame, the screens' timers.</summary>
        public void Process(double delta)
        {
            menu?.Process(delta);
            results?.Process(delta);
        }
    }
}
