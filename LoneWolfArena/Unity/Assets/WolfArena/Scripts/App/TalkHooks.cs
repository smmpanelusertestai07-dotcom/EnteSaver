// sp-talk lane (Unity only): the match talk room's place in the app. The talk of a match on the match server
// (Game/Online/OnlineTalk.cs) reads its room from Services (IMatchTalkRoom); this registers the game's Cloud as that room
// (Game/Online/CloudTalkRoom.cs: Game.cloud, made on first use by the room's Enter), before the first scene loads, as
// the other lanes set their seams (IntegrationHooks), so AppRoot.cs stays as it is.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net;

namespace WolfArena.App
{
    public static class TalkHooks
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// <summary>The match talk room (a test that reset the services sets it again with this).</summary>
        public static void Install() => Services.Register<IMatchTalkRoom>(new CloudTalkRoom(() => NetHost.Cloud, NetHost.CloudService));
    }
}
