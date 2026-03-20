using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIBridge.Editor
{
    [InitializeOnLoad]
    internal static class SceneGameObjectResolver
    {
        internal sealed class SceneGameObjectEntry
        {
            public SceneGameObjectEntry(GameObject gameObject, string path, string sceneName, bool isRoot)
            {
                GameObject = gameObject;
                InstanceId = gameObject.GetInstanceID();
                Name = gameObject.name;
                Path = path;
                SceneName = sceneName;
                IsRoot = isRoot;
            }

            public GameObject GameObject { get; }
            public int InstanceId { get; }
            public string Name { get; }
            public string Path { get; }
            public string SceneName { get; }
            public bool IsRoot { get; }
        }

        private static readonly List<SceneGameObjectEntry> Entries = new List<SceneGameObjectEntry>();
        private static readonly Dictionary<int, SceneGameObjectEntry> EntriesByInstanceId = new Dictionary<int, SceneGameObjectEntry>();
        private static readonly Dictionary<string, List<SceneGameObjectEntry>> EntriesByPath = new Dictionary<string, List<SceneGameObjectEntry>>(StringComparer.OrdinalIgnoreCase);

        private static bool _isDirty = true;
        private static int _cachedSceneCount = -1;

        static SceneGameObjectResolver()
        {
            EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            Undo.undoRedoPerformed -= OnUndoRedoPerformed;
            Undo.undoRedoPerformed += OnUndoRedoPerformed;

            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;

            EditorSceneManager.sceneClosed -= OnSceneClosed;
            EditorSceneManager.sceneClosed += OnSceneClosed;

            EditorSceneManager.newSceneCreated -= OnNewSceneCreated;
            EditorSceneManager.newSceneCreated += OnNewSceneCreated;

            EditorSceneManager.activeSceneChangedInEditMode -= OnActiveSceneChangedInEditMode;
            EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChangedInEditMode;

            MarkDirty();
        }

        public static IEnumerable<GameObject> EnumerateLoadedSceneGameObjects(bool includeInactive = true)
        {
            foreach (var entry in EnumerateLoadedSceneEntries(includeInactive))
            {
                if (entry.GameObject != null)
                {
                    yield return entry.GameObject;
                }
            }
        }

        public static IEnumerable<SceneGameObjectEntry> EnumerateLoadedSceneEntries(bool includeInactive = true)
        {
            EnsureCache();

            for (var i = 0; i < Entries.Count; i++)
            {
                var entry = Entries[i];
                if (entry.GameObject == null)
                {
                    MarkDirty();
                    EnsureCache();
                    i = -1;
                    continue;
                }

                if (!includeInactive && !entry.GameObject.activeInHierarchy)
                {
                    continue;
                }

                yield return entry;
            }
        }

        public static GameObject FindByPath(string path, bool includeInactive = true)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            EnsureCache();

            if (!EntriesByPath.TryGetValue(NormalizePath(path), out var matches))
            {
                return null;
            }

            foreach (var entry in matches)
            {
                if (entry.GameObject == null)
                {
                    MarkDirty();
                    EnsureCache();
                    return FindByPath(path, includeInactive);
                }

                if (includeInactive || entry.GameObject.activeInHierarchy)
                {
                    return entry.GameObject;
                }
            }

            return null;
        }

        public static SceneGameObjectEntry GetEntry(GameObject gameObject)
        {
            if (gameObject == null)
            {
                return null;
            }

            EnsureCache();
            EntriesByInstanceId.TryGetValue(gameObject.GetInstanceID(), out var entry);
            if (entry != null && entry.GameObject == null)
            {
                MarkDirty();
                EnsureCache();
                EntriesByInstanceId.TryGetValue(gameObject.GetInstanceID(), out entry);
            }

            return entry;
        }

        public static void MarkDirty()
        {
            _isDirty = true;
        }

        public static string GetHierarchyPath(GameObject gameObject)
        {
            return gameObject == null ? null : GetHierarchyPath(gameObject.transform);
        }

        public static string GetLiveHierarchyPath(Transform transform)
        {
            return transform == null ? null : BuildHierarchyPath(transform);
        }

        public static string GetHierarchyPath(Transform transform)
        {
            if (transform == null)
            {
                return null;
            }

            var gameObject = transform.gameObject;
            var entry = GetEntry(gameObject);
            if (entry != null)
            {
                return entry.Path;
            }

            return BuildHierarchyPath(transform);
        }

        private static void EnsureCache()
        {
            if (!_isDirty && _cachedSceneCount == SceneManager.sceneCount)
            {
                return;
            }

            RebuildCache();
        }

        private static void RebuildCache()
        {
            Entries.Clear();
            EntriesByInstanceId.Clear();
            EntriesByPath.Clear();

            _cachedSceneCount = SceneManager.sceneCount;
            _isDirty = false;

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                {
                    continue;
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    IndexHierarchy(root, null, scene.name);
                }
            }
        }

        private static void IndexHierarchy(GameObject gameObject, string parentPath, string sceneName)
        {
            if (gameObject == null)
            {
                return;
            }

            var path = string.IsNullOrEmpty(parentPath)
                ? gameObject.name
                : parentPath + "/" + gameObject.name;

            var entry = new SceneGameObjectEntry(gameObject, path, sceneName, gameObject.transform.parent == null);
            Entries.Add(entry);
            EntriesByInstanceId[entry.InstanceId] = entry;

            var normalizedPath = NormalizePath(path);
            if (!EntriesByPath.TryGetValue(normalizedPath, out var matches))
            {
                matches = new List<SceneGameObjectEntry>();
                EntriesByPath[normalizedPath] = matches;
            }

            matches.Add(entry);

            foreach (Transform child in gameObject.transform)
            {
                IndexHierarchy(child.gameObject, path, sceneName);
            }
        }

        private static string BuildHierarchyPath(Transform transform)
        {
            var path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }

            return path;
        }

        private static string NormalizePath(string path)
        {
            return path.Replace('\\', '/').Trim('/');
        }

        private static void OnHierarchyChanged()
        {
            MarkDirty();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            MarkDirty();
        }

        private static void OnUndoRedoPerformed()
        {
            MarkDirty();
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            MarkDirty();
        }

        private static void OnSceneClosed(Scene scene)
        {
            MarkDirty();
        }

        private static void OnNewSceneCreated(Scene scene, NewSceneSetup setup, NewSceneMode mode)
        {
            MarkDirty();
        }

        private static void OnActiveSceneChangedInEditMode(Scene previousScene, Scene nextScene)
        {
            MarkDirty();
        }
    }
}
