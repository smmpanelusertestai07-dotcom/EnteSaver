// WARDROBE > EMOTES (this game's own page: WardrobeEmotes.cs) on the lobby: the twelve emotes, a tap plays one on him, the
// wheel's eight places under them, a tap on a place lays the shown one there and saves it; no EQUIP; the page leaves the
// other lists as they were.
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public partial class WardrobeTests
    {
        static Vector2 Place(EmoteWheelView wheel, int field) => EmoteWheelDraw.At(new Vector2(wheel.Radius, wheel.Radius), wheel.Radius, field);

        static void TapPlace(EmoteWheelView wheel, int field)
        {
            Assert.That(wheel.Press(Place(wheel, field)), Is.True);
            wheel.Release(Place(wheel, field));
        }

        [Test]
        public void EmotesShowsAllOfThemAndATapPlaysOneOnHim()
        {
            Lobby view = Make();
            LobbyHooks.OpenWardrobe(view);
            Wardrobe w = Wardrobe.Of(view);
            Assert.That(w.Layer.Q("WardTab_emotes"), Is.Not.Null, "its tab");
            w.ShowKind("victory");
            stage.Acts.Clear();
            w.ShowKind("emotes");
            Assert.That(stage.Acts.Single(), Does.StartWith("stand@"), "from another list's pose he stands first: he makes one only then");
            Assert.That(w.Items.Select(i => i.name), Is.EqualTo(Enumerable.Range(0, Emotes.Count).Select(e => "Emote_" + Emotes.Id(e))));
            Assert.That(UiLayout.IsVisible(w.EquipButton), Is.False, "nothing to equip here");
            Assert.That(UiLayout.IsVisible(w.Layer.Q("EmotePlaces")), Is.True);
            stage.Emotes.Clear();
            w.Items[Emotes.Dhol].EmitPressed();
            Assert.That(stage.Emotes, Is.EqualTo(new[] { Emotes.Dhol }));
            Assert.That(w.ShownEmote, Is.EqualTo(Emotes.Dhol));
            Assert.That(w.Layer.Q<Label>("EmoteShown").text, Is.EqualTo("DHOL"), "its name beside the wheel");
            Assert.That(w.EmotePlaces.Marked, Is.EqualTo(5), "where it lies on the wheel");
            w.ShowKind("lobby");
            Assert.That(stage.Emotes.Last(), Is.EqualTo(Emotes.None), "he stops as another list opens");
            Assert.That(UiLayout.IsVisible(w.EquipButton), Is.True);
            Assert.That(UiLayout.IsVisible(w.Layer.Q("EmotePlaces")), Is.False);
            w.Close();
            Assert.That(stage.Emotes.Last(), Is.EqualTo(Emotes.None));
        }

        [Test]
        public void ATapOnAPlaceLaysTheShownOneThereAndKeepsIt()
        {
            Lobby view = Make();
            LobbyHooks.OpenWardrobe(view);
            Wardrobe w = Wardrobe.Of(view);
            w.ShowKind("emotes");
            w.Items[Emotes.Dhol].EmitPressed();
            TapPlace(w.EmotePlaces, 0);
            Assert.That(EmoteWheel.Write(game.EmoteWheelNow()), Is.EqualTo("dhol come clap laugh salute wave rain champion"));
            Assert.That(w.EmotePlaces.Marked, Is.EqualTo(0));
            Assert.That(w.EmotePlaces.Wheel, Is.EqualTo(game.EmoteWheelNow()));
            Assert.That(files.Files.Any(f => f.Key.EndsWith("profile.json") && System.Text.Encoding.UTF8.GetString(f.Value).Contains("dhol come")), Is.True, "saved at once");
            Assert.That(w.EmotePlaces.Press(new Vector2(w.EmotePlaces.Radius, w.EmotePlaces.Radius)), Is.False, "the middle is no place");
            Assert.That(w.EmotePlaces.Press(new Vector2(1f, 1f)), Is.False, "nor what is beside the wheel");
            w.EmotePlaces.Press(Place(w.EmotePlaces, 3));
            w.EmotePlaces.Release(Place(w.EmotePlaces, 6));
            Assert.That(game.EmoteWheelNow()[3], Is.EqualTo(Emotes.Laugh), "a finger that slid off it lays nothing");
        }

        static bool Dotted(Lobby view, Wardrobe w, int emote) => Draws(view, w.Items[emote], "draw_circle") > 0;

        static int Draws(Lobby view, UiButton b, string op)
        {
            var ci = new RecordingCanvas { Size = new Vector2(123f, 126f) };
            view.CanvasOf(b).DrawTo(ci);
            return ci.Calls.Count(c => c.Op == op);
        }

        [Test]
        public void TheTickedOneIsPlayedAfterAWin()
        {
            Lobby view = Make();
            LobbyHooks.OpenWardrobe(view);
            Wardrobe w = Wardrobe.Of(view);
            w.ShowKind("emotes");
            UiButton row = w.Layer.Q<UiButton>("EmoteAfterWin");
            bool Ticked() => Draws(view, row, "draw_polyline") > 0;
            bool Cornered(int e) => Draws(view, w.Items[e], "draw_colored_polygon") > 1;      // (the card itself is one)
            w.Items[Emotes.Dhol].EmitPressed();
            Assert.That(Ticked(), Is.False);
            Assert.That(Cornered(Emotes.Champion), Is.True, "the game's own choice");
            Assert.That(Cornered(Emotes.Dhol), Is.False);
            row.EmitPressed();
            Assert.That(game.VictoryEmoteNow(), Is.EqualTo(Emotes.Dhol));
            Assert.That(Ticked() && Cornered(Emotes.Dhol) && !Cornered(Emotes.Champion), Is.True, "one of them at a time");
            w.Items[Emotes.Champion].EmitPressed();
            Assert.That(Ticked(), Is.False, "the shown one's tick");
            w.Items[Emotes.Dhol].EmitPressed();
            row.EmitPressed();
            Assert.That(game.VictoryEmoteNow(), Is.EqualTo(Emotes.None), "the tick taken away: the cheer");
            Assert.That(Ticked() || Cornered(Emotes.Dhol) || Cornered(Emotes.Champion), Is.False);
        }

        [Test]
        public void OneThatIsNotOnTheWheelIsGivenAPlaceOnIt()
        {
            Lobby view = Make();
            LobbyHooks.OpenWardrobe(view);
            Wardrobe w = Wardrobe.Of(view);
            w.ShowKind("emotes");
            Assert.That(w.Layer.Q<Label>("EmoteHint").text, Is.EqualTo("TAP A PLACE ON THE WHEEL TO PUT IT THERE."));
            w.Items[Emotes.Sixer].EmitPressed();
            Assert.That(stage.Emotes.Last(), Is.EqualTo(Emotes.Sixer), "a tap shows it on him, on the wheel or not");
            Assert.That(w.EmotePlaces.Marked, Is.EqualTo(-1));
            Assert.That(Dotted(view, w, Emotes.Sixer), Is.False);
            Assert.That(Dotted(view, w, Emotes.Clap), Is.True);
            Assert.That(w.Layer.Q<Label>("EmoteHint").text, Is.EqualTo("PICK A PLACE FOR IT."));
            TapPlace(w.EmotePlaces, 2);
            Assert.That(EmoteWheel.Write(game.EmoteWheelNow()), Is.EqualTo("wave come sixer laugh salute dhol rain champion"));
            Assert.That(w.EmotePlaces.Marked, Is.EqualTo(2));
            Assert.That(w.Layer.Q<Label>("EmoteHint").text, Is.EqualTo("TAP A PLACE ON THE WHEEL TO PUT IT THERE."));
            Assert.That(Dotted(view, w, Emotes.Sixer), Is.True, "a dot on those that lie on it");
            Assert.That(Dotted(view, w, Emotes.Clap), Is.False, "none on the one that had to go");
        }
    }
}
