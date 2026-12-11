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

        /// <summary>
        /// _show_results: draws the results over the match; set by the results screen (unity/flow STEP 2). Without one the
        /// match goes on to the lobby.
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
                if (Services.TryGet<ISceneFlow>(out var flow)) flow.GotoLobby();
            });
        }

        public void ClosePause() => menu?.Close();

        public void Back() => menu?.GoBack();

        public void ShowResults(GDict result, Arena arena)
        {
            if (Results != null)
            {
                Results(result, arena, Root(), Canvas());
                return;
            }
            Debug.Log("WolfArena: the match is decided; the results screen comes with unity/flow STEP 2: on to the lobby");
            if (Services.TryGet<ISceneFlow>(out var flow)) flow.GotoLobby();
        }

        /// <summary>Each frame, the screens' timers.</summary>
        public void Process(double delta) => menu?.Process(delta);
    }
}
