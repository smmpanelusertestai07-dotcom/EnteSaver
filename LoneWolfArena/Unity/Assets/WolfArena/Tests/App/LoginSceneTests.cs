// tests only: Assets/WolfArena/Tests/App/LoginSceneTests.cs (WolfArena.App.Tests).
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the real Login scene on a phone the game was just put on, as the loading opens it (LoginEntry): nothing has
    /// made the game's Cloud yet, as on every first start. PLAY AS GUEST makes it, and the name page has the player ID a moment
    /// later. No link is opened and no server is asked (nothing starts the lobby).
    /// </summary>
    public class LoginSceneTests
    {
        UiFonts fonts;

        [SetUp]
        public void WhatTheAppsStartRegisters()
        {
            Reset();
            UiServices.Register();
            fonts = new UiFonts();
            Services.Register<ISceneFlow>(new SceneFlow());
            var log = new NetarenaHooksTests.LinesLog();
            var clock = new NetarenaHooksTests.StillClock();
            var files = new NetarenaHooksTests.MemoryStore();
            var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.LoadAll();
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            Services.Register<GameState>(game);
            Services.Register<IServerLink>(new NoServer());
            NetHost.Register(Pump.Add);
            Pump.Ensure();
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            yield return OwnScene.Only("LoginSceneTests.Empty");
            fonts.Dispose();
            Reset();
        }

        static void Reset()
        {
            NetHost.ResetForTests();
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        /// <summary>The game's server, which has not answered.</summary>
        sealed class NoServer : IServerLink
        {
            public bool HelloOk => false;
            public bool Closed => false;
            public bool AccountBlocked => false;
            public bool Full => false;
            public long ServerOffset => 0;
            public void Hello() { }
        }

        [UnityTest]
        public IEnumerator ANewPlayersIdComesOnTheNamePage()
        {
            yield return OwnScene.Only("LoginSceneTests.Before");
            SceneManager.LoadScene(SceneNames.Login, LoadSceneMode.Single);
            Login page = null;
            yield return Until(() => (page = Object.FindAnyObjectByType<LoginEntry>()?.View)?.GuestButton != null, "the login is there");
            Assert.That(NetHost.Cloud, Is.Null, "a first start: nothing has made the game's Cloud before the login");

            page.GuestButton.EmitPressed();
            Label id = page.ProfileBox.Q<Label>("PlayerId");
            Assert.That(id.text, Does.StartWith("CREATING"));
            yield return Until(() => !id.text.StartsWith("CREATING", StringComparison.Ordinal), "the player ID");
            Assert.That(id.text, Is.EqualTo(Cloud.FriendCode(NetHost.Cloud.MyId)), "his own");
            Assert.That(NetHost.Cloud.Status, Is.Not.EqualTo("connecting").And.Not.EqualTo("online"), "made on the phone, without going online");
        }

        static IEnumerator Until(Func<bool> done, string what)
        {
            float until = Time.realtimeSinceStartup + 30f;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what);
                yield return null;
            }
        }
    }
}
