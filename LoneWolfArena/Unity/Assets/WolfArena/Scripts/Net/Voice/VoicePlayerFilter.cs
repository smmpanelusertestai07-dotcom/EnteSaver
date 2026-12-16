// Relay lane, STEP 3d: Assets/WolfArena/Scripts/Net/Voice/VoicePlayerFilter.cs, assembly WolfArena.Net. The audio
// filter of a talker's player (UnityVoicePlayer): Unity calls OnAudioFilterRead on the audio thread for each mix of its
// AudioSource while it plays, and the player writes its voice there (Godot's mixer pulling the AudioStreamGenerator).
using UnityEngine;

namespace WolfArena.Net
{
    /// <summary>The filter on a voice player's AudioSource (UnityVoicePlayer.Fill does the work).</summary>
    public sealed class VoicePlayerFilter : MonoBehaviour
    {
        /// <summary>The player it plays (set as it is made).</summary>
        internal UnityVoicePlayer Player;

        void OnAudioFilterRead(float[] data, int channels) => Player?.Fill(data, channels);
    }
}
