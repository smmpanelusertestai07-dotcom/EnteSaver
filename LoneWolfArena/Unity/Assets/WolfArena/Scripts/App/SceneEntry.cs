using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.App
{
    /// <summary>
    /// The one object every scene but Bootstrap holds (ProjectSetup makes the scenes of SceneNames.All:
    /// a camera and a "SceneEntry" object; lanes never make scenes, PLAN 2.3). In Awake it adds the entry
    /// component registered for its scene, which builds the scene's content in code. A lane registers its
    /// entry before the first scene loads:
    ///   [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    ///   static void Reg() => SceneEntry.Register&lt;ArenaEntry&gt;(SceneNames.Arena);
    /// Nothing registered: one log line, and the scene stays empty.
    /// </summary>
    public sealed class SceneEntry : MonoBehaviour
    {
        static readonly Dictionary<string, Type> Entries = new Dictionary<string, Type>(StringComparer.Ordinal);

        /// <summary>The entry component made in Awake; null when nothing is registered for the scene.</summary>
        public MonoBehaviour Entry { get; private set; }

        /// <summary>
        /// T builds the scene named sceneName (one of SceneNames). The same T again changes nothing; another
        /// type for a scene that has one is a mistake two lanes would make, so it throws.
        /// </summary>
        public static void Register<T>(string sceneName) where T : MonoBehaviour => Register(sceneName, typeof(T));

        /// <summary>Register&lt;T&gt; for a type known at run time (a MonoBehaviour type).</summary>
        public static void Register(string sceneName, Type entryType)
        {
            if (string.IsNullOrEmpty(sceneName))
                throw new ArgumentException("SceneEntry.Register needs a scene name (SceneNames)", nameof(sceneName));
            if (entryType == null || !typeof(MonoBehaviour).IsAssignableFrom(entryType) || entryType.IsAbstract)
                throw new ArgumentException("SceneEntry.Register needs a MonoBehaviour type, not " + entryType, nameof(entryType));
            if (Entries.TryGetValue(sceneName, out var found) && found != entryType)
                throw new InvalidOperationException("SceneEntry: the scene " + sceneName + " already has the entry "
                    + found.FullName + "; " + entryType.FullName + " cannot replace it");
            Entries[sceneName] = entryType;
        }

        /// <summary>The entry type registered for a scene, or null.</summary>
        public static Type EntryFor(string sceneName)
        {
            return sceneName != null && Entries.TryGetValue(sceneName, out var found) ? found : null;
        }

        /// <summary>Tests only: forgets a scene's entry (true when it had one).</summary>
        public static bool Unregister(string sceneName)
        {
            return sceneName != null && Entries.Remove(sceneName);
        }

        void Awake()
        {
            string sceneName = gameObject.scene.name;
            var type = EntryFor(sceneName);
            if (type == null)
            {
                Debug.Log("WolfArena: scene " + sceneName + " has no entry registered (SceneEntry.Register): it stays empty");
                return;
            }
            Entry = (MonoBehaviour)gameObject.AddComponent(type);
        }
    }
}
