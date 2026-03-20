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
        internal sealed class SceneQueryOptions
        {
            public bool IncludeInactive = true;
            public bool IncludePrefabStage;
            public bool IncludeDontDestroyOnLoad;
            public string SceneName;
            public string ScenePath;
        }

        internal sealed class SceneGameObjectEntry
        {
            public SceneGameObjectEntry(GameObject gameObject, string path, string parentPath, string sceneName, string scenePath, int depth, bool isRoot, bool isPrefabStageObject, bool isDontDestroyOnLoadObject, string globalId)
            {
                GameObject = gameObject;
                InstanceId = gameObject.GetInstanceID();
                Name = gameObject.name;
                Path = path;
                ParentPath = parentPath;
                SceneName = sceneName;
                ScenePath = scenePath;
                Depth = depth;
                IsRoot = isRoot;
                IsPrefabStageObject = isPrefabStageObject;
                IsDontDestroyOnLoadObject = isDontDestroyOnLoadObject;
                GlobalId = globalId;
            }

            public GameObject GameObject { get; }
            public int InstanceId { get; }
            public string Name { get; }
            public string Path { get; }
            public string ParentPath { get; }
            public string SceneName { get; }
            public string ScenePath { get; }
            public int Depth { get; }
            public bool IsRoot { get; }
            public bool IsPrefabStageObject { get; }
            public bool IsDontDestroyOnLoadObject { get; }
            public string GlobalId { get; }
        }

        private static readonly List<SceneGameObjectEntry> Entries = new List<SceneGameObjectEntry>();
        private static readonly Dictionary<int, SceneGameObjectEntry> EntriesByInstanceId = new Dictionary<int, SceneGameObjectEntry>();
        private static readonly Dictionary<string, List<SceneGameObjectEntry>> EntriesByPath = new Dictionary<string, List<SceneGameObjectEntry>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, List<SceneGameObjectEntry>> EntriesByGlobalId = new Dictionary<string, List<SceneGameObjectEntry>>(StringComparer.OrdinalIgnoreCase);

        private static bool _isDirty = true;
        private static int _cachedSceneCount = -1;
        private static string _cachedPrefabStageAssetPath;
        private static int _cachedPrefabStageSceneHandle = -1;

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
            foreach (var entry in EnumerateLoadedSceneEntries(new SceneQueryOptions
                     {
                         IncludeInactive = includeInactive
                     }))
            {
                if (entry.GameObject != null)
                {
                    yield return entry.GameObject;
                }
            }
        }

        public static IEnumerable<SceneGameObjectEntry> EnumerateLoadedSceneEntries(bool includeInactive = true)
        {
            return EnumerateLoadedSceneEntries(new SceneQueryOptions
            {
                IncludeInactive = includeInactive
            });
        }

        public static IEnumerable<SceneGameObjectEntry> EnumerateLoadedSceneEntries(SceneQueryOptions options)
        {
            EnsureCache();
            options ??= new SceneQueryOptions();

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

                if (!DoesEntryMatchScope(entry, options))
                {
                    continue;
                }

                yield return entry;
            }
        }

        public static GameObject FindByPath(string path, bool includeInactive = true)
        {
            return FindByPath(path, new SceneQueryOptions
            {
                IncludeInactive = includeInactive
            });
        }

        public static GameObject FindByPath(string path, SceneQueryOptions options)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            EnsureCache();
            options ??= new SceneQueryOptions();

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
                    return FindByPath(path, options);
                }

                if (DoesEntryMatchScope(entry, options))
                {
                    return entry.GameObject;
                }
            }

            return null;
        }

        public static GameObject FindByReference(string path = null, int instanceId = 0, string globalId = null, SceneQueryOptions options = null)
        {
            options ??= new SceneQueryOptions();

            if (instanceId != 0)
            {
                var objectByInstanceId = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                if (objectByInstanceId != null && DoesObjectMatchScope(objectByInstanceId, options))
                {
                    return objectByInstanceId;
                }
            }

            if (!string.IsNullOrWhiteSpace(globalId))
            {
                var objectByGlobalId = ResolveByGlobalId(globalId);
                if (objectByGlobalId != null && DoesObjectMatchScope(objectByGlobalId, options))
                {
                    return objectByGlobalId;
                }

                var entryByGlobalId = FindEntryByGlobalId(globalId, options);
                if (entryByGlobalId != null)
                {
                    return entryByGlobalId.GameObject;
                }
            }

            return !string.IsNullOrWhiteSpace(path) ? FindByPath(path, options) : null;
        }

        public static SceneQueryOptions CreateQueryOptions(CommandRequest request, bool includeInactiveDefault = true)
        {
            return new SceneQueryOptions
            {
                IncludeInactive = request != null ? request.GetParam("includeInactive", includeInactiveDefault) : includeInactiveDefault,
                IncludePrefabStage = request != null && request.GetParam("includePrefabStage", false),
                IncludeDontDestroyOnLoad = request != null && request.GetParam("includeDontDestroyOnLoad", false),
                SceneName = request?.GetParam<string>("scene", null),
                ScenePath = request?.GetParam<string>("scenePath", null)
            };
        }

        public static GameObject FindByRequest(CommandRequest request, string pathKey = "path", string instanceIdKey = "instanceId", string globalIdKey = "globalId", bool includeInactiveDefault = true)
        {
            if (request == null)
            {
                return null;
            }

            return FindByReference(
                request.GetParam<string>(pathKey, null),
                request.GetParam(instanceIdKey, 0),
                request.GetParam<string>(globalIdKey, null),
                CreateQueryOptions(request, includeInactiveDefault));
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

        internal static SceneGameObjectEntry[] GetEntriesSnapshot()
        {
            EnsureCache();

            var snapshot = new List<SceneGameObjectEntry>(Entries.Count);
            for (var i = 0; i < Entries.Count; i++)
            {
                var entry = Entries[i];
                if (entry.GameObject == null)
                {
                    MarkDirty();
                    EnsureCache();
                    return GetEntriesSnapshot();
                }

                snapshot.Add(entry);
            }

            return snapshot.ToArray();
        }

        internal static SceneGameObjectEntry[] FindEntriesByPathAll(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return Array.Empty<SceneGameObjectEntry>();
            }

            EnsureCache();
            if (!EntriesByPath.TryGetValue(NormalizePath(path), out var matches))
            {
                return Array.Empty<SceneGameObjectEntry>();
            }

            var results = new List<SceneGameObjectEntry>(matches.Count);
            foreach (var entry in matches)
            {
                if (entry.GameObject == null)
                {
                    MarkDirty();
                    EnsureCache();
                    return FindEntriesByPathAll(path);
                }

                results.Add(entry);
            }

            return results.ToArray();
        }

        internal static SceneGameObjectEntry[] FindEntriesByGlobalIdAll(string globalId)
        {
            if (string.IsNullOrWhiteSpace(globalId))
            {
                return Array.Empty<SceneGameObjectEntry>();
            }

            EnsureCache();
            if (!EntriesByGlobalId.TryGetValue(globalId, out var matches))
            {
                return Array.Empty<SceneGameObjectEntry>();
            }

            var results = new List<SceneGameObjectEntry>(matches.Count);
            foreach (var entry in matches)
            {
                if (entry.GameObject == null)
                {
                    MarkDirty();
                    EnsureCache();
                    return FindEntriesByGlobalIdAll(globalId);
                }

                results.Add(entry);
            }

            return results.ToArray();
        }

        internal static bool IsEntryInScope(SceneGameObjectEntry entry, SceneQueryOptions options)
        {
            options ??= new SceneQueryOptions();
            return DoesEntryMatchScope(entry, options);
        }

        internal static string[] GetScopeExclusionReasons(SceneGameObjectEntry entry, SceneQueryOptions options)
        {
            var reasons = new List<string>();
            options ??= new SceneQueryOptions();

            if (entry == null)
            {
                reasons.Add("entry_missing");
                return reasons.ToArray();
            }

            if (entry.GameObject == null)
            {
                reasons.Add("gameObject_missing");
                return reasons.ToArray();
            }

            if (!options.IncludeInactive && !entry.GameObject.activeInHierarchy)
            {
                reasons.Add("includeInactive=false");
            }

            if (!options.IncludePrefabStage && entry.IsPrefabStageObject)
            {
                reasons.Add("includePrefabStage=false");
            }

            if (!options.IncludeDontDestroyOnLoad && entry.IsDontDestroyOnLoadObject)
            {
                reasons.Add("includeDontDestroyOnLoad=false");
            }

            if (!string.IsNullOrWhiteSpace(options.SceneName) &&
                !string.Equals(entry.SceneName, options.SceneName, StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add($"scene={options.SceneName}");
            }

            if (!string.IsNullOrWhiteSpace(options.ScenePath) &&
                !string.Equals(NormalizePath(entry.ScenePath), NormalizePath(options.ScenePath), StringComparison.OrdinalIgnoreCase))
            {
                reasons.Add($"scenePath={NormalizePath(options.ScenePath)}");
            }

            return reasons.ToArray();
        }

        internal static string GetScopeKind(SceneGameObjectEntry entry)
        {
            if (entry == null)
            {
                return "unknown";
            }

            if (entry.IsPrefabStageObject)
            {
                return "prefabStage";
            }

            if (entry.IsDontDestroyOnLoadObject)
            {
                return "ddol";
            }

            return "scene";
        }

        internal static object GetDiagnostics(SceneQueryOptions options = null)
        {
            var snapshot = GetEntriesSnapshot();
            options ??= new SceneQueryOptions();

            var scopedCount = 0;
            var sceneCount = 0;
            var prefabStageCount = 0;
            var ddolCount = 0;
            var scopedSceneCount = 0;
            var scopedPrefabStageCount = 0;
            var scopedDdolCount = 0;

            foreach (var entry in snapshot)
            {
                var kind = GetScopeKind(entry);
                switch (kind)
                {
                    case "prefabStage":
                        prefabStageCount++;
                        break;
                    case "ddol":
                        ddolCount++;
                        break;
                    default:
                        sceneCount++;
                        break;
                }

                if (!IsEntryInScope(entry, options))
                {
                    continue;
                }

                scopedCount++;
                switch (kind)
                {
                    case "prefabStage":
                        scopedPrefabStageCount++;
                        break;
                    case "ddol":
                        scopedDdolCount++;
                        break;
                    default:
                        scopedSceneCount++;
                        break;
                }
            }

            var loadedScenes = new List<object>();
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.IsValid())
                {
                    continue;
                }

                loadedScenes.Add(new
                {
                    name = scene.name,
                    path = scene.path,
                    handle = scene.handle,
                    isLoaded = scene.isLoaded,
                    isDirty = scene.isDirty,
                    rootCount = scene.rootCount
                });
            }

            var prefabStage = GetCurrentPrefabStageSafe();
            return new
            {
                cache = new
                {
                    totalEntries = snapshot.Length,
                    pathIndexCount = EntriesByPath.Count,
                    globalIdIndexCount = EntriesByGlobalId.Count,
                    instanceIdIndexCount = EntriesByInstanceId.Count,
                    isDirty = _isDirty,
                    cachedSceneCount = _cachedSceneCount
                },
                counts = new
                {
                    scene = sceneCount,
                    prefabStage = prefabStageCount,
                    ddol = ddolCount,
                    scoped = scopedCount,
                    scopedScene = scopedSceneCount,
                    scopedPrefabStage = scopedPrefabStageCount,
                    scopedDdol = scopedDdolCount
                },
                scope = new
                {
                    includeInactive = options.IncludeInactive,
                    includePrefabStage = options.IncludePrefabStage,
                    includeDontDestroyOnLoad = options.IncludeDontDestroyOnLoad,
                    scene = options.SceneName,
                    scenePath = options.ScenePath
                },
                activeScene = new
                {
                    name = SceneManager.GetActiveScene().name,
                    path = SceneManager.GetActiveScene().path,
                    handle = SceneManager.GetActiveScene().handle
                },
                loadedScenes = loadedScenes,
                prefabStage = new
                {
                    isOpen = prefabStage != null,
                    assetPath = prefabStage?.assetPath,
                    sceneHandle = prefabStage != null && prefabStage.scene.IsValid() ? prefabStage.scene.handle : -1,
                    rootCount = prefabStage != null && prefabStage.scene.IsValid() && prefabStage.scene.isLoaded ? prefabStage.scene.rootCount : 0
                }
            };
        }

        public static void MarkDirty()
        {
            _isDirty = true;
        }

        public static string GetHierarchyPath(GameObject gameObject)
        {
            return gameObject == null ? null : GetHierarchyPath(gameObject.transform);
        }

        public static string GetGlobalId(GameObject gameObject)
        {
            if (gameObject == null)
            {
                return null;
            }

            var entry = GetEntry(gameObject);
            if (entry != null && !string.IsNullOrWhiteSpace(entry.GlobalId))
            {
                return entry.GlobalId;
            }

            return ComputeGlobalId(gameObject);
        }

        private static string ComputeGlobalId(GameObject gameObject)
        {
            try
            {
                return GlobalObjectId.GetGlobalObjectIdSlow(gameObject).ToString();
            }
            catch
            {
                return null;
            }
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
            var prefabStage = GetCurrentPrefabStageSafe();
            var prefabStageAssetPath = prefabStage?.assetPath ?? string.Empty;
            var prefabStageSceneHandle = prefabStage != null && prefabStage.scene.IsValid()
                ? prefabStage.scene.handle
                : -1;

            if (!_isDirty &&
                _cachedSceneCount == SceneManager.sceneCount &&
                string.Equals(_cachedPrefabStageAssetPath, prefabStageAssetPath, StringComparison.OrdinalIgnoreCase) &&
                _cachedPrefabStageSceneHandle == prefabStageSceneHandle)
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
            EntriesByGlobalId.Clear();

            _cachedSceneCount = SceneManager.sceneCount;
            _isDirty = false;
            var prefabStage = GetCurrentPrefabStageSafe();
            _cachedPrefabStageAssetPath = prefabStage?.assetPath ?? string.Empty;
            _cachedPrefabStageSceneHandle = prefabStage != null && prefabStage.scene.IsValid()
                ? prefabStage.scene.handle
                : -1;

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                {
                    continue;
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    IndexHierarchy(root, null, scene.name, scene.path, 0, false, false);
                }
            }

            if (prefabStage != null && prefabStage.scene.IsValid() && prefabStage.scene.isLoaded)
            {
                foreach (var root in prefabStage.scene.GetRootGameObjects())
                {
                    IndexHierarchy(root, null, prefabStage.prefabContentsRoot != null ? prefabStage.prefabContentsRoot.name : prefabStage.assetPath, prefabStage.assetPath, 0, true, false);
                }
            }

            foreach (var root in GetDontDestroyOnLoadRoots())
            {
                IndexHierarchy(root, null, root.scene.name, root.scene.path, 0, false, true);
            }
        }

        private static void IndexHierarchy(GameObject gameObject, string parentPath, string sceneName, string scenePath, int depth, bool isPrefabStageObject, bool isDontDestroyOnLoadObject)
        {
            if (gameObject == null)
            {
                return;
            }

            var path = string.IsNullOrEmpty(parentPath)
                ? gameObject.name
                : parentPath + "/" + gameObject.name;
            var globalId = ComputeGlobalId(gameObject);

            var entry = new SceneGameObjectEntry(
                gameObject,
                path,
                parentPath,
                sceneName,
                scenePath,
                depth,
                gameObject.transform.parent == null,
                isPrefabStageObject,
                isDontDestroyOnLoadObject,
                globalId);
            Entries.Add(entry);
            EntriesByInstanceId[entry.InstanceId] = entry;

            var normalizedPath = NormalizePath(path);
            if (!EntriesByPath.TryGetValue(normalizedPath, out var matches))
            {
                matches = new List<SceneGameObjectEntry>();
                EntriesByPath[normalizedPath] = matches;
            }

            matches.Add(entry);

            if (!string.IsNullOrWhiteSpace(globalId))
            {
                if (!EntriesByGlobalId.TryGetValue(globalId, out var globalMatches))
                {
                    globalMatches = new List<SceneGameObjectEntry>();
                    EntriesByGlobalId[globalId] = globalMatches;
                }

                globalMatches.Add(entry);
            }

            foreach (Transform child in gameObject.transform)
            {
                IndexHierarchy(child.gameObject, path, sceneName, scenePath, depth + 1, isPrefabStageObject, isDontDestroyOnLoadObject);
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
            return string.IsNullOrWhiteSpace(path) ? null : path.Replace('\\', '/').Trim('/');
        }

        internal static PrefabStage GetCurrentPrefabStageSafe()
        {
            try
            {
                return PrefabStageUtility.GetCurrentPrefabStage();
            }
            catch
            {
                return null;
            }
        }

        private static GameObject ResolveByGlobalId(string globalId)
        {
            if (string.IsNullOrWhiteSpace(globalId))
            {
                return null;
            }

            try
            {
                if (GlobalObjectId.TryParse(globalId, out var parsed))
                {
                    return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) as GameObject;
                }
            }
            catch
            {
                // Ignore parse failures.
            }

            return null;
        }

        private static SceneGameObjectEntry FindEntryByGlobalId(string globalId, SceneQueryOptions options)
        {
            if (string.IsNullOrWhiteSpace(globalId))
            {
                return null;
            }

            EnsureCache();
            options ??= new SceneQueryOptions();

            if (!EntriesByGlobalId.TryGetValue(globalId, out var matches))
            {
                return null;
            }

            foreach (var entry in matches)
            {
                if (entry.GameObject == null)
                {
                    MarkDirty();
                    EnsureCache();
                    return FindEntryByGlobalId(globalId, options);
                }

                if (DoesEntryMatchScope(entry, options))
                {
                    return entry;
                }
            }

            return null;
        }

        private static IEnumerable<GameObject> GetDontDestroyOnLoadRoots()
        {
            var seen = new HashSet<int>();
            var allObjects = Resources.FindObjectsOfTypeAll<GameObject>();
            foreach (var gameObject in allObjects)
            {
                if (gameObject == null || !gameObject.scene.IsValid())
                {
                    continue;
                }

                if (!string.Equals(gameObject.scene.name, "DontDestroyOnLoad", StringComparison.Ordinal))
                {
                    continue;
                }

                if (gameObject.transform.parent != null)
                {
                    continue;
                }

                if (seen.Add(gameObject.GetInstanceID()))
                {
                    yield return gameObject;
                }
            }
        }

        private static bool DoesObjectMatchScope(GameObject gameObject, SceneQueryOptions options)
        {
            if (gameObject == null)
            {
                return false;
            }

            var entry = GetEntry(gameObject);
            if (entry != null)
            {
                return DoesEntryMatchScope(entry, options);
            }

            if (!options.IncludeInactive && !gameObject.activeInHierarchy)
            {
                return false;
            }

            return true;
        }

        private static bool DoesEntryMatchScope(SceneGameObjectEntry entry, SceneQueryOptions options)
        {
            if (entry == null || entry.GameObject == null)
            {
                return false;
            }

            if (!options.IncludeInactive && !entry.GameObject.activeInHierarchy)
            {
                return false;
            }

            if (!options.IncludePrefabStage && entry.IsPrefabStageObject)
            {
                return false;
            }

            if (!options.IncludeDontDestroyOnLoad && entry.IsDontDestroyOnLoadObject)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(options.SceneName) &&
                !string.Equals(entry.SceneName, options.SceneName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(options.ScenePath) &&
                !string.Equals(NormalizePath(entry.ScenePath), NormalizePath(options.ScenePath), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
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
