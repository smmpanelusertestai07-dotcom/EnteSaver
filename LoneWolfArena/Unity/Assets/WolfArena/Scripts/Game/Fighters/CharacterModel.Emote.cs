// The emotes on a character's body (not in the Godot game): one of the eight moves of Core.Rules/Character/Emotes.cs over all
// 53 bones, put on after everything else that poses him. So what is under it goes on untouched: his feet hold their places, the
// gun lies in his hands as ever, and the fighter's hit zones stand on that pose (UpdateSkeleton calls Posed first): an emote
// changes nothing about where he can be hit. It comes in over EmotePlay.IN and goes out over EmotePlay.OUT; whatever else he
// does ends it at once, for every fighter alike: a step, a jump, a shot, a sight, a reload, a heal, a hit, a fall.
// A man who makes none costs one comparison a frame.
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        public const string EmotesPath = "Art/character/emotes";

        const float EMOTE_STEP = 0.3f;              // he goes somewhere (m/s): that ends one, and none begins
        const float SOUNDS_WITHIN = 0.25f;          // a longer picture than this (s) brings none: they would all come at once

        static EmoteMoves emoteMoves;               // the keys of all eight, once for everybody
        static bool emotesRead;
        static float[] emoteTurns;

        readonly EmotePlay emote = new EmotePlay();
        Transform[] emoteBones;                     // (made with his first one)
        Quaternion[] emotePose, emoteBefore;        // the pose last drawn, and the one another emote left
        Vector3 emoteHips, emoteHipsBefore;
        int emoteBegun, emoteHeard;
        bool emoteStands = true;                    // (Tick: he stands, or gets up)

        /// <summary>The emote he makes, Emotes.None without one (or once it ends).</summary>
        public int Emote => emote.Running ? emote.Emote : Emotes.None;

        /// <summary>His body has some of an emote: also on its way out.</summary>
        public bool EmoteShown => emote.Shown;

        /// <summary>The emote's share of his body, 0 to 1.</summary>
        public float EmoteWeight => (float)emote.Weight;

        /// <summary>Where in it he is (s), and how many he has begun (its sounds: EmoteSounds).</summary>
        public double EmoteTime => emote.Time;
        public int EmotesBegun => emote.Begun;

        /// <summary>The keys of the emotes (null without the file). Read with the characters' clips, not at the first one.</summary>
        public static EmoteMoves EmoteKeys()
        {
            if (emotesRead)
                return emoteMoves;
            emotesRead = true;
            var file = Resources.Load<TextAsset>(EmotesPath);
            if (file == null)
                return null;
            EmoteMoves m = EmoteMoves.Read(file.bytes);
            Resources.UnloadAsset(file);
            if (m == null || m.Count != Emotes.Count)
                return null;
            emoteTurns = new float[m.Bones.Length * 4];
            return emoteMoves = m;
        }

        /// <summary>He makes emote `e`; false (and nothing changes) for one there is not, and while he does anything else
        /// (EmoteFits).</summary>
        public bool PlayEmote(int e)
        {
            if (!Emotes.Known(e) || !EmoteFits() || EmoteKeys() == null)
                return false;
            if (emoteBones == null)
            {
                emoteBones = new Transform[emoteMoves.Bones.Length];
                for (int i = 0; i < emoteBones.Length; i++)
                    emoteBones[i] = Bone(emoteMoves.Bones[i]);
                emotePose = new Quaternion[emoteBones.Length];
                emoteBefore = new Quaternion[emoteBones.Length];
            }
            emote.Rounds = Locomotion.TreeActive ? 0 : EmotePlay.MENU_ROUNDS;
            return emote.Play(e);
        }

        /// <summary>His emote is over: the body goes back to what it does.</summary>
        public void EndEmote() => emote.End();

        /// <summary>
        /// He stands on the floor and does nothing else: no step, crouch or lie, no sight, reload, heal, gun change or throw,
        /// not down, not out, not in the victory's cheer. (Getting up from a crouch is no hindrance: an emote stands.)
        /// </summary>
        public bool EmoteFits()
        {
            CharacterLocomotion l = Locomotion;
            if (falling || l.Dead)
                return false;
            if (!l.TreeActive)                      // (in the vault he only stands: LobbyWardrobeStage.Stand)
                return onPage && (Playback.InLobby || Playback.Current == CharacterClips.LobbyStance || Playback.Current == CharacterClips.Idle);
            return emoteStands && l.OnFloor && l.Velocity.Length() < EMOTE_STEP && l.ProneAmount <= 0.0 && !l.StandingUp(Now()) && !l.Aiming && !l.Healing
                && l.Loading.Placed <= 0.0 && l.Work.Throwing <= 0.0 && !throws;
        }

        // the sounds of what he did between two pictures (EmoteSounds): from where he stands, in the menus simply heard
        void SoundTheEmote(double from, double to)
        {
            int e = emote.Emote;
            IAudio audio = null;
            for (int i = EmoteSounds.Count(e) - 1; i >= 0; i--)
            {
                EmoteSounds.Beat b = EmoteSounds.At(e, i);
                if (!EmoteSounds.Falls(b.At, from, to))
                    continue;
                if (audio == null && !Services.TryGet(out audio))
                    return;
                double pitch = b.Sound == EmoteSounds.LAUGH && Looks.Of(Bundle).Sex == Looks.WOMAN ? b.Pitch * EmoteSounds.WOMANS_LAUGH : b.Pitch;
                if (Locomotion.TreeActive)
                    audio.PlayAt(b.Sound, GodotSpace.ToGodot(transform.position + Vector3.up), EmoteSounds.DB + b.Db, pitch, EmoteSounds.REACH);
                else
                    audio.Play(b.Sound, EmoteSounds.MENU_DB + b.Db, pitch);
            }
        }

        // UpdateSkeleton(), after the pose is whole and the hit zones stand on it (on a page: before the shoulders go in)
        void DrawEmote()
        {
            if (emote.Emote == Emotes.None)
                return;
            if (emote.Running && !EmoteFits())
                emote.End();
            double before = emoteHeard == emote.Begun ? emote.Time : -1.0;
            emoteHeard = emote.Begun;
            emote.Step(poseDelta);
            if (emote.Running && poseDelta < SOUNDS_WITHIN)
                SoundTheEmote(before, emote.Time);
            if (!emote.Shown)
                return;
            if (emoteBegun != emote.Begun)
            {
                emoteBegun = emote.Begun;
                System.Array.Copy(emotePose, emoteBefore, emotePose.Length);
                emoteHipsBefore = emoteHips;
            }
            emoteMoves.Sample(emote.Emote, emote.Time, emoteTurns, out float x, out float y, out float z);
            float w = (float)emote.Weight, mix = (float)emote.Mix;
            for (int i = 0, k = 0; i < emoteBones.Length; i++, k += 4)
            {
                var q = new Quaternion(emoteTurns[k], emoteTurns[k + 1], emoteTurns[k + 2], emoteTurns[k + 3]);
                if (mix < 1f)
                    q = Quaternion.Slerp(emoteBefore[i], q, mix);
                emotePose[i] = q;
                Transform bone = emoteBones[i];
                if (bone != null)
                    bone.localRotation = w < 1f ? Quaternion.Slerp(bone.localRotation, q, w) : q;
            }
            emoteHips = new Vector3(x, y, z);
            if (mix < 1f)
                emoteHips = Vector3.Lerp(emoteHipsBefore, emoteHips, mix);
            Transform hips = emoteBones[emoteMoves.Hips];
            if (hips != null)
                hips.localPosition = w < 1f ? Vector3.Lerp(hips.localPosition, emoteHips, w) : emoteHips;
            if (fitOn)
                FitFeet();                          // (this look's own soles on the floor)
            GunToBack(w);
        }

        // the gun out of his hands onto his back (a handgun to his hip) and back again with the emote's share, round his right
        // side as every gun goes; the one that hangs there already goes along with the back
        void GunToBack(float w)
        {
            if (holster != null && holsterShown)
                PlaceHolster();
            if (weapon == null || !weaponShown)
                return;
            CarriedAt(shape, out Vector3 end, out Quaternion turned);
            Vector3 beside = RolePosOr(RUpperR) + rootScene.rotation * At(shape.Stock ? CarriedGun.LongBeside : CarriedGun.HandBeside);
            float u = 1f - w;
            weapon.SetPositionAndRotation(holdPos * (u * u) + beside * (2f * u * w) + end * (w * w), Quaternion.Slerp(holdRot, turned, w));
        }
    }
}
