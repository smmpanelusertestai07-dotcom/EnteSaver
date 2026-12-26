// tests only: Assets/WolfArena/Tests/UI/GodotWindow.cs (EditMode, WolfArena.UI.Tests).
// A live panel as big as Godot's window, for the checks that read what UI Toolkit laid out.
using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// A scene's UI document (UiRoot.Create) on the app's own panel settings, drawing into a texture of w x h pixels: the
    /// canvas is that big with one screen pixel per canvas pixel, so a laid-out size reads as Godot's whatever screen the
    /// batch run has (HudEditorTests.Host says why). LayOut lays it out as a frame does before it is drawn.
    /// </summary>
    sealed class GodotWindow : IDisposable
    {
        public readonly VisualElement Root;
        readonly GameObject host = new GameObject("GodotWindow");
        readonly RenderTexture screen;
        readonly PanelSettings settings;

        public GodotWindow(IUiFonts fonts, int w = UiRoot.VIEWPORT_WIDTH, int h = UiRoot.VIEWPORT_HEIGHT)
        {
            var doc = UiRoot.Create(host.transform, fonts);
            screen = UiCompositor.MakeTarget(w, h);
            Assert.That(screen, Is.Not.Null, "a " + w + " x " + h + " texture for the window");
            settings = UiRoot.MakePanelSettings();
            settings.targetTexture = screen;
            doc.panelSettings = settings;
            Root = doc.rootVisualElement;
        }

        /// <summary>`e` over the whole window, laid out.</summary>
        public T Show<T>(T e) where T : VisualElement
        {
            UiKit.FullRect(e);
            Root.Add(e);
            LayOut();
            Assert.That(Root.scaledPixelsPerPoint, Is.EqualTo(1f), "one screen pixel per canvas pixel");
            return e;
        }

        public void LayOut() => ScreenTree.LayOut(Root);

        public void Dispose()
        {
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(settings);
            screen.Release();
            UnityEngine.Object.DestroyImmediate(screen);
        }
    }
}
