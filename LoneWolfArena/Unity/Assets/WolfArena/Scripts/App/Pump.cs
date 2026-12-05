// CONTRACT: Assets/WolfArena/Scripts/App/Pump.cs, assembly WolfArena.App (core's pre-branch commit; then the
// foundation lane's).
// The one frame loop for the engine-free services (Godot's _process of the autoloads): ServerApi.Process,
// Cloud.Process ... are added once in their lane's Register step and run every frame on the main thread, in
// the order added, BEFORE any scene script (Godot processes the autoloads first). Created by AppRoot.Start
// on a DontDestroyOnLoad object.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.App
{
    [DefaultExecutionOrder(-10000)]
    public sealed class Pump : MonoBehaviour
    {
        static readonly List<Action<double>> Steps = new List<Action<double>>();
        static Pump instance;

        public static void Add(Action<double> process)
        {
            if (process != null && !Steps.Contains(process)) Steps.Add(process);
        }

        public static void Remove(Action<double> process) => Steps.Remove(process);

        public static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("WolfArena.Pump");
            if (Application.isPlaying) DontDestroyOnLoad(go);   // EditMode tests: a plain object
            instance = go.AddComponent<Pump>();
        }

        /// Tests only: forgets every step and the pump object (with AppRoot.ResetForTests and Services.Reset).
        public static void ResetForTests()
        {
            Steps.Clear();
            if (instance != null)
            {
                if (Application.isPlaying) Destroy(instance.gameObject);
                else DestroyImmediate(instance.gameObject);
            }
            instance = null;
        }

        /// Tests: one frame of the loop without the engine's.
        public static void StepForTests(double delta)
        {
            for (int i = 0; i < Steps.Count; i++) Steps[i](delta);
        }

        void Update()
        {
            double delta = Time.unscaledDeltaTime;
            for (int i = 0; i < Steps.Count; i++) Steps[i](delta);
        }
    }
}
