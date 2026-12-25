// MONSOON BAY's match: the player with today's body, camera and HUD on the big map. For now the walk: no enemy, no end; the
// name of a place shows as one comes into it. The HUD reads it as it reads the hall (IArenaView).
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;

namespace WolfArena.Game.Bay
{
    /// <summary>The way into the bay: the mode page asks for it, the Arena scene's entry takes it once.</summary>
    public static class BayStart
    {
        public static bool Wanted { get; set; }

        public static void Go()
        {
            Wanted = true;
            if (Services.TryGet<GameState>(out var game))
                game.TeamMatch = new GDict();
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoArena();
        }

        public static bool Take()
        {
            bool was = Wanted;
            Wanted = false;
            return was;
        }
    }

    public sealed class BayMatch : MonoBehaviour, IArenaView
    {
        static readonly IReadOnlyDictionary<int, string> NoPicks = new Dictionary<int, string>();
        static readonly IReadOnlyDictionary<string, int> NoCooldowns = new Dictionary<string, int>();
        static readonly Color Cream = new Color32(0xF3, 0xEB, 0xD8, 255);

        ArenaSetup setup;
        IFighterView[] fighters = Array.Empty<IFighterView>();
        string place = "";
        float placeIn;

        public BayWorld World { get; private set; }
        public MotionWorld Motion { get; private set; }
        public Player You { get; private set; }
        public IHud Hud { get; private set; }
        public double Clock { get; private set; }
        public string Place => place;

        public static BayMatch Create(Transform parent, Camera camera, IHud hud)
        {
            var go = new GameObject("Bay match");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<BayMatch>();
            m.World = new BayWorld();
            m.Motion = m.World.NewMotionWorld();
            m.World.Build(go.transform);
            Physics.SyncTransforms();
            m.You = Player.Create(go.transform, camera, m.Motion);
            m.You.DisplayName = Arena.ProfileName();
            m.You.ResetForRound(m.World.SpawnA, m.World.SpawnAYaw);
            string pick = Arena.Setting("last_pick") as string;
            m.You.SetLoadout(pick != null && Weapons.DEFS.ContainsKey(pick) ? pick : Weapons.DEFAULT_PICK);
            m.You.EndlessHp = true;
            m.fighters = new IFighterView[] { m.You };
            m.World.Watch(camera);
            m.Hud = hud;
            if (hud != null)
            {
                hud.Bind(m.You, m);
                hud.PausePressed += m.OpenPause;
            }
            m.setup = new ArenaSetup(m, m.World, null, null, () => m.Hud);
            m.setup.Begin();
            return m;
        }

        void FixedUpdate()
        {
            Clock += FighterMotion.Dt;
            if (You.transform.localPosition.y < -6f)
                You.Place(World.SpawnA);
        }

        void Update()
        {
            World.Frame(Time.deltaTime);
            placeIn -= Time.deltaTime;
            if (placeIn > 0f)
                return;
            placeIn = 0.5f;
            Vector3 p = You.transform.localPosition;
            string now = World.Map.PlaceAt(p.x, -p.z);
            if (now == place)
                return;
            place = now;
            if (now != "")
                Hud?.ShowCenter(now, 2.2f, Cream, 56);
        }

        void OnDestroy()
        {
            setup?.Leave();
            if (Hud != null)
                Hud.PausePressed -= OpenPause;
            World?.Dispose();
        }

        // ------------------------------------------------------------------ what the HUD reads

        public int Phase => 1;
        public float PrepLeft => 0f;
        public float TimeLeft => (float)Clock;
        public float Elapsed => (float)Clock;
        public float MatchTime => (float)Clock;
        public int RoundIndex => 1;
        public int RoundsToWin => 1;
        public int ScorePlayer => 0;
        public int ScoreBot => 0;
        public string PickedWeapon => You.WeaponId(0);
        public string PickNote => "";
        public string Mode => "training";
        public string ModeName => World.MapName;
        public bool Practice => true;
        public bool Online => false;
        public int Stage() => 1;
        public float StageLeft() => (float)Clock;
        public string ZoneState => "stationary";
        public float ZoneRadius => World.ZoneStartRadius;
        public Vector3 ZoneCenter => Vector3.zero;
        public string ZoneWarning => "";
        public float ZoneNext() => 0f;
        public bool InZone(Vector3 pos) => true;
        public bool QuietStageChange() => true;
        public IReadOnlyDictionary<int, string> Picks => NoPicks;
        public IReadOnlyDictionary<string, int> PickCooldowns() => NoCooldowns;
        public string PreselectedPick() => PickedWeapon;
        public string LegalPick(string id) => id;
        public GDict EliminatedBy { get; } = new GDict();
        public string WatchedPlayerId(IFighterView f) => "";
        public IReadOnlyList<IFighterView> Fighters => fighters;
        IFighterView IArenaView.Player => You;
        public IFighterView Bot => null;
        public string MapName => World.MapName;
        public Rect MapRect => World.MapRect;
        public Texture MinimapTexture => World.MapPicture;
        public IReadOnlyList<Rect> Obstacles => World.Obstacles;
        public IReadOnlyList<GDict> ScoreboardRows() => Array.Empty<GDict>();
        public void RecordLeft() { }
        public void Repick() { }

        /// <summary>The HUD's pause button: out of the walk, back to the lobby.</summary>
        public void OpenPause()
        {
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }
    }
}
