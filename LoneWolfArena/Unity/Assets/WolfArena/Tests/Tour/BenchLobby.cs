// The qa lane (STEP 4): tests/bench_lobby.gd (pin d979e41), the lobby's frame time (a measure, no check; it needs a
// renderer: tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/bench_lobby.gd, or a device). The hero wears
// LW_BENCH_BUNDLE (default NIGHT ALPHA, the aura's outfit) at the graphics level LW_BENCH_GRAPHICS (default 0, LOW), alone
// on the podium, the frame rate uncapped (no v-sync, no frame cap); after LW_BENCH_WARM s (default 3) it times
// LW_BENCH_FRAMES frames (default 400) and prints one line:
//   BENCH lobby graphics=<n> bundle=<id> frames=<n> median_ms=.. p90_ms=.. mean_ms=.. cpu_ms=.. draw_calls=.. primitives=..
//   objects=..
// (cpu_ms: the renderer's own CPU time a frame: Unity's render thread's, FrameTimingManager; 0 where it tells nothing, as
// PerfGovernor reads it). Compare runs on the same machine only. Returns 0. Without a lobby on the screen it prints
// "BENCH no lobby" (this base boots into the arena: TourGaps.Lobby, TODO(lobby)). The options and the line are
// BenchLobbyRules' (engine-free); the draw calls and primitives are the profiler's (every pass: Monitors.FrameCounters),
// the objects the renderers in the lobby camera's frustum. Unity's own: the Editor runs on after the run, so the frame
// cap and v-sync are put back once the frames are timed.
//   LW_AUTOTEST=script:res://tests/bench_lobby.gd with the LW_BENCH_* options (uwrun shot, or uwrun test <worktree>
//   playmode WolfArena.Tour.Tests.BenchLobbyTests).
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.Tour.Tests
{
    [GodotScript("res://tests/bench_lobby.gd")]
    public sealed class BenchLobby : ScriptTour
    {
        static readonly FrameTiming[] Timing = new FrameTiming[1];

        public override IEnumerator Run(AutoTour at)
        {
            BenchLobbyRules.Options o = BenchLobbyRules.Read(Environment.GetEnvironmentVariable);
            yield return at.Wait(BenchLobbyRules.FIRST_WAIT_S);
            VisualElement lobby = TourGaps.Lobby();
            if (lobby == null)
            {
                at.Print(BenchLobbyRules.NO_LOBBY_LINE);
                yield return Gave(0);
                yield break;
            }
            MatchGaps.CloseModal(lobby);
            at.Game.Settings["graphics"] = o.Graphics;
            at.Game.Settings["visual_effects"] = true;
            at.Game.EmitSettingsChanged();
            at.Game.Profile["bundle"] = o.Bundle;
            TourGaps.Wear(lobby, o.Bundle);
            int capWas = Application.targetFrameRate;
            int vSyncWas = QualitySettings.vSyncCount;
            Application.targetFrameRate = Uncapped();          // Engine.max_fps = 0
            QualitySettings.vSyncCount = 0;                     // VSYNC_DISABLED
            App.LobbyEntry.LobbyRests = false;                  // (every frame drawn, though nobody touches it)
            try
            {
                using (var counters = new Monitors.FrameCounters())
                {
                    yield return at.Wait(o.Warm);
                    var times = new List<float>((int)Math.Max(o.Frames, 0));
                    double cpu = 0.0;
                    long last = TicksUsec();
                    for (long i = 0; i < o.Frames; i++)
                    {
                        yield return null;                     // (get_tree().process_frame)
                        long now = TicksUsec();
                        times.Add(BenchLobbyRules.FrameMs(now, last));
                        last = now;
                        cpu += RenderCpuMs();
                    }
                    long dc = counters.DrawCalls;
                    long pr = counters.Primitives;
                    long ob = Monitors.ObjectsInFrame(Camera.main);
                    at.Print(BenchLobbyRules.Line(o, times, cpu, dc, pr, ob));
                }
            }
            finally
            {
                Application.targetFrameRate = capWas;
                QualitySettings.vSyncCount = vSyncWas;
                App.LobbyEntry.LobbyRests = true;
            }
            yield return Gave(0);
        }

        /// <summary>No frame cap: Unity's -1 on a desktop; a phone's own default is 30 FPS, so there the screen's rate (its
        /// fastest: a phone's frames always wait for the screen).</summary>
        static int Uncapped() =>
            Application.isMobilePlatform ? Math.Max((int)Math.Round(Screen.currentResolution.refreshRateRatio.value), 1) : -1;

        /// <summary>Time.get_ticks_usec(): the real time since the start, in whole microseconds.</summary>
        static long TicksUsec() => (long)(Time.realtimeSinceStartupAsDouble * 1000000.0);

        /// <summary>viewport_get_measured_render_time_cpu: the latest frame's render thread time (ms).</summary>
        static double RenderCpuMs()
        {
            FrameTimingManager.CaptureFrameTimings();
            return FrameTimingManager.GetLatestTimings(1, Timing) == 0 ? 0.0 : Timing[0].cpuRenderThreadFrameTime;
        }
    }
}
