// The result page after a cup's match, new in Unity (no Godot source; design/CUPS.txt): where PLAY AGAIN stands after another
// match, BACK TO CUP leads to the cup's page (the lobby opens it by itself: CupsHooks.Back). A cup has no second match to ask for.
using UnityEngine;

namespace WolfArena.UI
{
    public sealed partial class ResultsScreen
    {
        // PLAY AGAIN and REMATCH while a cup of his starts soon or runs: the first tap says so over the button, the next one plays
        bool CupFirst()
        {
            string ask = CupsHooks.FirstTap();
            if (ask.Length == 0)
                return false;
            if (status == null)
                MakeStatus();
            Say(ask, UiKit.ACCENT);
            return true;
        }

        void BuildBackToCup()
        {
            UiButton b = UiKit.HeroButton("BACK TO CUP", 30, new Vector2(0f, 46f));
            b.name = "BackToCup";
            Place(b, 0.661f, 0.819f);
            b.Pressed += ToLobby;
            Add(b);
            again = b;
        }
    }
}
