// The tours lane (STEP 2): the empty scene the MENUS tour shows the results in (tests/shots_menus.gd main 8dca1cd
// _results_scene's root "ResultsTest"): its own UI document with the key art over the whole screen, and the results
// screen on top with a stub scoreboard (the arena's scoreboard_rows(): the rows given), set up with no arena behind;
// it runs the screen each frame (the frame's real time, as the match's screens run it) and takes Android back for it.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public sealed class MenusResultsHost : MonoBehaviour
    {
        public UIDocument Document { get; private set; }

        /// <summary>The results screen (null until Show).</summary>
        public ResultsScreen View { get; private set; }

        /// <summary>The document, with `art` covering the screen (none: nothing behind).</summary>
        public void Build(Texture2D art)
        {
            Document = UiRoot.Create(this, null, "ResultsTest");
            if (art != null)
                Document.rootVisualElement.Add(UiKit.Cover(art));
        }

        /// <summary>rs.setup(r) over the art, its scoreboard `rows`.</summary>
        public ResultsScreen Show(GDict r, List<GDict> rows)
        {
            var rs = new ResultsScreen { Scoreboard = () => rows };
            Document.rootVisualElement.Add(rs);
            rs.Setup(r, null, UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height)));
            View = rs;
            return rs;
        }

        void Update()
        {
            if (View != null && Input.GetKeyDown(KeyCode.Escape))
                View.GoBack();
            View?.Process(Time.unscaledDeltaTime);
        }
    }
}
