// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net/Voice/VoiceAppEvents.cs, assembly WolfArena.Net. net_voice.gd's
// _notification and _exit_tree for the game's NetVoice (NetHost.VoiceService), from Unity's messages to the voice's
// object: the app paused and resumed (NOTIFICATION_APPLICATION_PAUSED / _RESUMED, which Godot sends on Android and iOS
// only: the Editor and a desktop build lose the focus instead), the app's focus lost and back
// (NOTIFICATION_APPLICATION_FOCUS_OUT / _IN: the permission's question, a call, the notification shade), and the object
// destroyed (the hub leaving the tree: the microphone stops).
using UnityEngine;
using WolfArena.Net.Protocol;

namespace WolfArena.Net
{
    /// <summary>What the app's pause, focus and end tell the game's NetVoice.</summary>
    public sealed class VoiceAppEvents : MonoBehaviour
    {
        /// <summary>The NetVoice it speaks for (NetHost.VoiceService sets it).</summary>
        public NetVoice Voice { get; internal set; }

        /// <summary>The engine half it plays through (NetHost.VoiceService sets it).</summary>
        public UnityVoiceIo Io { get; internal set; }

        public void OnApplicationPause(bool paused)
        {
            if (Application.isMobilePlatform)
                Voice?.Notification(paused ? NetVoice.AppEvent.Paused : NetVoice.AppEvent.Resumed);
        }

        public void OnApplicationFocus(bool focused) =>
            Voice?.Notification(focused ? NetVoice.AppEvent.FocusIn : NetVoice.AppEvent.FocusOut);

        void OnDestroy()
        {
            Voice?.ExitTree();
            Io?.MicStop();
        }
    }
}
