using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIBridge.Editor
{
    internal static class SceneGameObjectResolver
    {
        public static IEnumerable<GameObject> EnumerateLoadedSceneGameObjects(bool includeInactive = true)
        {
            var seen = new HashSet<int>();

            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                {
                    continue;
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var gameObject in EnumerateHierarchy(root, includeInactive))
                    {
                        if (seen.Add(gameObject.GetInstanceID()))
                        {
                            yield return gameObject;
                        }
                    }
                }
            }
        }

        public static GameObject FindByPath(string path, bool includeInactive = true)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            var normalizedPath = NormalizePath(path);
            foreach (var gameObject in EnumerateLoadedSceneGameObjects(includeInactive))
            {
                if (string.Equals(GetHierarchyPath(gameObject), normalizedPath, StringComparison.OrdinalIgnoreCase))
                {
                    return gameObject;
                }
            }

            return null;
        }

        public static string GetHierarchyPath(GameObject gameObject)
        {
            return gameObject == null ? null : GetHierarchyPath(gameObject.transform);
        }

        public static string GetHierarchyPath(Transform transform)
        {
            if (transform == null)
            {
                return null;
            }

            var path = transform.name;
            while (transform.parent != null)
            {
                transform = transform.parent;
                path = transform.name + "/" + path;
            }

            return path;
        }

        private static IEnumerable<GameObject> EnumerateHierarchy(GameObject root, bool includeInactive)
        {
            if (root == null)
            {
                yield break;
            }

            if (!includeInactive && !root.activeInHierarchy)
            {
                yield break;
            }

            yield return root;

            foreach (Transform child in root.transform)
            {
                foreach (var descendant in EnumerateHierarchy(child.gameObject, includeInactive))
                {
                    yield return descendant;
                }
            }
        }

        private static string NormalizePath(string path)
        {
            return path.Replace('\\', '/').Trim('/');
        }
    }
}
