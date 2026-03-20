using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AIBridge.Editor
{
    /// <summary>
    /// Scene operations: load, save, get hierarchy
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class SceneCommand : ICommand
    {
        public string Type => "scene";
        public bool RequiresRefresh => true;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get_hierarchy");

            try
            {
                switch (action.ToLower())
                {
                    case "load":
                        return LoadScene(request);
                    case "save":
                        return SaveScene(request);
                    case "get_hierarchy":
                        return GetHierarchy(request);
                    case "get_active":
                        return GetActiveScene(request);
                    case "wait_loaded":
                        return WaitLoaded(request);
                    case "new":
                        return NewScene(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: load, save, get_hierarchy, get_active, wait_loaded, new");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        private CommandResult LoadScene(CommandRequest request)
        {
            var scenePath = request.GetParam<string>("scenePath");
            if (string.IsNullOrEmpty(scenePath))
            {
                return CommandResult.Failure(request.id, "Missing 'scenePath' parameter");
            }

            var modeStr = request.GetParam("mode", "single");
            var mode = modeStr.ToLower() == "additive"
                ? OpenSceneMode.Additive
                : OpenSceneMode.Single;

            var scene = EditorSceneManager.OpenScene(scenePath, mode);

            return CommandResult.Success(request.id, new
            {
                scenePath = scenePath,
                sceneName = scene.name,
                loaded = scene.isLoaded
            });
        }

        private CommandResult SaveScene(CommandRequest request)
        {
            var saveAs = request.GetParam<string>("saveAs", null);

            Scene scene;
            bool saved;

            if (!string.IsNullOrEmpty(saveAs))
            {
                scene = SceneManager.GetActiveScene();
                saved = EditorSceneManager.SaveScene(scene, saveAs);
            }
            else
            {
                saved = EditorSceneManager.SaveOpenScenes();
                scene = SceneManager.GetActiveScene();
            }

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                saved = saved
            });
        }

        private CommandResult GetHierarchy(CommandRequest request)
        {
            var depth = request.GetParam("depth", 3);
            var includeInactive = request.GetParam("includeInactive", true);

            var scene = SceneManager.GetActiveScene();
            var rootObjects = scene.GetRootGameObjects();
            var hierarchy = new List<HierarchyNode>();

            foreach (var root in rootObjects)
            {
                if (!includeInactive && !root.activeInHierarchy)
                {
                    continue;
                }

                hierarchy.Add(BuildHierarchyNode(root, depth, includeInactive));
            }

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                scenePath = scene.path,
                rootCount = hierarchy.Count,
                hierarchy = hierarchy
            });
        }

        private CommandResult GetActiveScene(CommandRequest request)
        {
            var scene = SceneManager.GetActiveScene();

            return CommandResult.Success(request.id, new
            {
                name = scene.name,
                path = scene.path,
                isLoaded = scene.isLoaded,
                isDirty = scene.isDirty,
                rootCount = scene.rootCount
            });
        }

        private CommandResult WaitLoaded(CommandRequest request)
        {
            var scenePath = request.GetParam<string>("scenePath", null);
            if (string.IsNullOrWhiteSpace(scenePath))
            {
                return CommandResult.Failure(request.id, "scene wait_loaded requires 'scenePath'");
            }

            return CommandWaitScheduler.Register(request, "waiting_scene_loaded", $"Waiting for scene '{scenePath}'");
        }

        private CommandResult NewScene(CommandRequest request)
        {
            var setup = request.GetParam("setup", "default");
            var newSceneSetup = setup.ToLower() == "empty"
                ? NewSceneSetup.EmptyScene
                : NewSceneSetup.DefaultGameObjects;

            var scene = EditorSceneManager.NewScene(newSceneSetup, NewSceneMode.Single);

            return CommandResult.Success(request.id, new
            {
                sceneName = scene.name,
                created = true
            });
        }

        private HierarchyNode BuildHierarchyNode(GameObject go, int remainingDepth, bool includeInactive)
        {
            var entry = SceneGameObjectResolver.GetEntry(go);
            var node = new HierarchyNode
            {
                name = go.name,
                path = entry?.Path ?? SceneGameObjectResolver.GetHierarchyPath(go),
                parentPath = entry?.ParentPath,
                instanceId = go.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(go),
                active = go.activeSelf,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                depth = entry?.Depth ?? GetDepth(go.transform),
                scenePath = entry?.ScenePath ?? go.scene.path,
                isPrefabInstance = PrefabUtility.IsPartOfPrefabInstance(go),
                components = new List<string>()
            };

            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null)
                {
                    node.components.Add(component.GetType().Name);
                }
            }

            if (remainingDepth > 0 && go.transform.childCount > 0)
            {
                node.children = new List<HierarchyNode>();

                foreach (Transform child in go.transform)
                {
                    if (!includeInactive && !child.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    node.children.Add(BuildHierarchyNode(child.gameObject, remainingDepth - 1, includeInactive));
                }
            }

            return node;
        }

        private int GetDepth(Transform transform)
        {
            var depth = 0;
            while (transform != null && transform.parent != null)
            {
                depth++;
                transform = transform.parent;
            }

            return depth;
        }

        [Serializable]
        private class HierarchyNode
        {
            public string name;
            public string path;
            public string parentPath;
            public int instanceId;
            public string globalId;
            public bool active;
            public bool activeSelf;
            public bool activeInHierarchy;
            public int depth;
            public string scenePath;
            public bool isPrefabInstance;
            public List<string> components;
            public List<HierarchyNode> children;
        }
    }
}
