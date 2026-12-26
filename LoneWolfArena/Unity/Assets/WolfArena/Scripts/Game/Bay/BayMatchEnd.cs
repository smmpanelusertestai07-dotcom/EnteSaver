// How a match on MONSOON BAY ends for the player: who is out has his place and may watch the one who put him out, then the one
// who beat that one; the last man standing has won, and the camera goes round him. What is shown of it: UI.Hud/BayEndPage.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;

namespace WolfArena.Game.Bay
{
    public enum BayEnd { None, Out, Won }

    public sealed partial class BayMatch
    {
        double damageWas;

        /// <summary>How it ended for the player (None: he is in it).</summary>
        public BayEnd Ended { get; private set; }
        /// <summary>Since when, in s of the phone's clock.</summary>
        public float EndedAt { get; private set; }
        /// <summary>Since when one man stands (0: the match runs).</summary>
        public float OverAt { get; private set; }
        /// <summary>The most he took off somebody in one moment (a shot, all its pellets together).</summary>
        public int BestHit { get; private set; }
        public int YourDamage => (int)Math.Round(You.Stats.Damage);
        /// <summary>s he was in it, from the landing on.</summary>
        public int YourTime => Mathf.Max(0, (int)((Me.Alive && Town.Winner == null ? Clock : Me.OutAt) - BayTown.BOATS_S));
        /// <summary>The HUD's pause button and the phone's BACK in a running match or walk (App/BayEntry: the settings and the way out).</summary>
        public event Action PauseAsked;

        void End(BayMan m)
        {
            if (Ended != BayEnd.None)
                return;
            if (!m.You && !(Me.Alive && Town.Alive == 1))
                return;
            Ended = Me.Alive ? BayEnd.Won : BayEnd.Out;
            EndedAt = Time.unscaledTime;
            Record(false);
            if (Ended != BayEnd.Won)
                return;
            You.Frozen = true;
            You.HoldFire = true;
            You.Win();
            if (Hud != null)
                Hud.MatchOver = true;
            Play("victory_sting", -2.0);
            gameObject.AddComponent<BayWinView>().Show(You.transform, eye);
        }

        // it is played: who is out hears who won
        void OverTick()
        {
            if (OverAt > 0f || Town.Winner == null || !Many)
                return;
            OverAt = Time.unscaledTime;
            if (Ended == BayEnd.Out)
                Hud?.ShowCenter(Town.Winner.Name, 3.2f, Marigold, 56, "LAST ONE DRY");
        }

        // ------------------------------------------------------------------ what stays of it in the profile

        bool counts;

        /// <summary>The match as the profile keeps it, once it is over for the player or left: GameState.RecordMatch's result (null before,
        /// and for a walk alone).</summary>
        public GDict Result { get; private set; }

        // a match counts from a few seconds ashore on: who leaves then has played it
        void CountTick()
        {
            if (!counts && Many && Clock >= BayTown.BOATS_S + BayXp.COUNTS_S)
                Counts();
        }

        void Counts()
        {
            if (counts)
                return;
            counts = true;
            if (Services.TryGet<GameState>(out var game))
                game.CountMatch(GameState.BAY_MODE);
        }

        // once: he won, he is out (whether he watches on or goes), or he left while he was in it
        void Record(bool left)
        {
            if (Result != null || !Many || left && !counts)
                return;
            Counts();
            bool won = Ended == BayEnd.Won;
            int place = won ? 1 : left ? Town.Alive : Me.Place;
            FighterStats st = You.Stats;
            Result = new GDict
            {
                { "won", won }, { "place", (long)place }, { "men", (long)BayTown.MEN }, { "kills", (long)Me.Kills }, { "damage", (long)YourDamage },
                { "headshots", (long)st.Headshots }, { "shots", (long)st.Shots }, { "hits", (long)st.Hits }, { "taken", (long)st.Taken },
                { "accuracy", st.Shots > 0 ? 100.0 * st.Hits / st.Shots : 0.0 }, { "deaths", won || left ? 0L : 1L }, { "time", (double)YourTime }, { "enemy", OutWords(won || left) },
                { "enemy_id", "" }, { "mode", GameState.BAY_NAME }, { "mode_id", GameState.BAY_MODE }, { "map", MapName },
                { "weapon", You.Weapon().Def.Name }, { "score_player", 0L }, { "score_bot", 0L }, { "local", false },
                { "xp", left ? 0L : BayXp.Of(place, BayTown.MEN, Me.Kills, st.Damage, YourTime) },
            };
            if (left)
                Result["left"] = true;
            if (Services.TryGet<GameState>(out var game))
                game.RecordMatch(Result);
        }

        // who or what put him out, as HISTORY says it after OUT BY
        string OutWords(bool standing) =>
            standing ? "" : Me.OutBy != null ? Me.OutBy.Name : Me.OutCause == "self" ? "OWN GRENADE" : Me.OutCause == "zone" ? "THE WATER" : "A LONG FALL";

        public void RecordLeft() => Record(true);

        void HitTick()
        {
            double now = You.Stats.Damage;
            if (now > damageWas)
                BestHit = Math.Max(BestHit, (int)Math.Round(now - damageWas));
            damageWas = now;
        }

        /// <summary>Whom the player watches after he is out.</summary>
        public BayMan Seen => You.Spectating != null ? You.Spectating.Man : null;

        /// <summary>The next one to watch: the one who beat him, else the next of those left.</summary>
        public void WatchNext(bool another)
        {
            BayMan was = Seen, to = was != null && !was.Alive ? was.OutBy : null;
            if (was == null && Me.OutBy != null)
                to = Me.OutBy;
            if (another || to == null || !to.Alive || to == Me)
            {
                to = null;
                int from = was != null ? was.Index : 0;
                for (int k = 1; k <= BayTown.MEN && to == null; k++)
                    if (Town.Men[(from + k) % BayTown.MEN].Alive)
                        to = Town.Men[(from + k) % BayTown.MEN];
            }
            if (to == null || to == Me)
                return;
            You.Spectating = bodies[to.Index].F;
            Town.Watched = to;
            modesIn = 0.0;
        }

        // the watched one is out: on to the next
        void WatchTick()
        {
            if (Ended == BayEnd.Out && Town.Winner == null && You.SpectateWait <= 0.0 && (Seen == null || !Seen.Alive))
                WatchNext(false);
        }

        public void Again()
        {
            Hold(false);
            BayStart.Go();
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoArena();                               // (its own page stands over it at once: App's MatchCover)
        }

        /// <summary>Against bots the match waits while a page lies over it.</summary>
        public static void Hold(bool on) => Time.timeScale = on ? 0f : 1f;

        public void ToLobby()
        {
            RecordLeft();
            Hold(false);
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }

        /// <summary>The pause button and BACK: its page over a running match, out of one that is over.</summary>
        public void OpenPause()
        {
            if (Ended == BayEnd.None && PauseAsked != null)
                PauseAsked();
            else
                ToLobby();
        }

        // what the pages say for the gun somebody was put out with
        public WeaponDef OutGun => Me.OutBy != null && Weapons.DEFS.TryGetValue(outGun, out WeaponDef d) ? d : null;
        string outGun = "";
    }

    /// <summary>The winner's own picture: the camera goes slowly round him from behind to his face.</summary>
    [DefaultExecutionOrder(100)]
    sealed class BayWinView : MonoBehaviour
    {
        const float TURN_S = 5.5f, FAR = 3.3f, UP = 1.25f;
        Transform you, eye;
        Camera cam;
        float at, from, fov;

        /// <summary>`body`: the winner's, at his feet, his face to its front.</summary>
        public void Show(Transform body, Transform camera)
        {
            you = body;
            eye = camera;
            cam = camera.GetComponent<Camera>();
            Vector3 d = camera.position - body.position;
            from = Mathf.Atan2(d.x, d.z);
            fov = cam != null ? cam.fieldOfView : 60f;
        }

        void LateUpdate()
        {
            at += Time.deltaTime;
            float t = Mathf.Clamp01(at / TURN_S), ease = t * t * (3f - 2f * t);
            Vector3 body = you.position, face = you.forward;
            float to = Mathf.Atan2(face.x, face.z) + 0.42f, turn = from + Mathf.DeltaAngle(from * Mathf.Rad2Deg, to * Mathf.Rad2Deg) * Mathf.Deg2Rad * ease + at * 0.02f;
            Vector3 look = body + new Vector3(0f, 1.12f, 0f), dir = new Vector3(Mathf.Sin(turn), 0f, Mathf.Cos(turn));
            Vector3 want = look + dir * FAR + new Vector3(0f, UP - 0.9f - 0.35f * ease, 0f), way = want - look;
            float far = way.magnitude;
            if (Physics.SphereCast(look, 0.18f, way / far, out RaycastHit hit, far, 1 << Layers.World, QueryTriggerInteraction.Ignore))
                want = look + way / far * Mathf.Max(0.9f, hit.distance);
            float s = 1f - Mathf.Exp(-7f * Time.deltaTime * Mathf.Clamp01(at * 2f));
            eye.position = Vector3.Lerp(eye.position, want, at < 0.6f ? s : 1f);
            eye.rotation = Quaternion.LookRotation(look + new Vector3(0f, 0.1f, 0f) - eye.position);
            if (cam != null)
                cam.fieldOfView = Mathf.Lerp(fov, 46f, ease);
        }
    }
}
