using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// GameObject operations: create, destroy, find, set_active, rename, duplicate
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class GameObjectCommand : ICommand, IRefreshAwareCommand, ICommandMetadataProvider
    {
        public string Type => "gameobject";
        public bool RequiresRefresh => false;

        public bool ShouldRefresh(CommandRequest request)
        {
            return false;
        }

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "find");

            try
            {
                switch (action.ToLower())
                {
                    case "create":
                        return Create(request);
                    case "destroy":
                        return Destroy(request);
                    case "find":
                        return Find(request);
                    case "query":
                        return Query(request);
                    case "explain_query":
                        return ExplainQuery(request);
                    case "resolver_diagnostics":
                        return ResolverDiagnostics(request);
                    case "set_active":
                        return SetActive(request);
                    case "set_state":
                        return SetState(request);
                    case "rename":
                        return Rename(request);
                    case "duplicate":
                        return Duplicate(request);
                    case "get_info":
                        return GetInfo(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: create, destroy, find, query, explain_query, resolver_diagnostics, set_active, set_state, rename, duplicate, get_info");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        public CommandMetadata GetMetadata()
        {
            return new CommandMetadata
            {
                category = "objects",
                supportsAsync = false,
                destructive = true,
                actions = new[]
                {
                    Action("create", "Create a GameObject, optionally as a primitive.", true),
                    Action("destroy", "Destroy a target GameObject.", true),
                    Action("find", "Find GameObjects by name, path, tag, component, or global id."),
                    Action("query", "Query GameObjects with richer filters and component info."),
                    Action("explain_query", "Explain why a GameObject query matches or filters entries."),
                    Action("resolver_diagnostics", "Inspect resolver scope and index diagnostics."),
                    Action("set_active", "Set or toggle active state on a GameObject.", true),
                    Action("set_state", "Patch GameObject state fields such as active, tag, layer, static flag, and name.", true,
                        Param("active", "Explicit active state", false),
                        Param("tag", "Tag name", false),
                        Param("layer", "Layer name", false),
                        Param("isStatic", "Static flag", false),
                        Param("newName", "Optional new name", false)),
                    Action("rename", "Rename a GameObject.", true, Param("newName", "New object name", true)),
                    Action("duplicate", "Duplicate a GameObject.", true),
                    Action("get_info", "Get a rich summary of a GameObject and its components.")
                }
            };
        }

        private CommandResult Create(CommandRequest request)
        {
            var name = request.GetParam("name", "New GameObject");
            var primitiveType = request.GetParam<string>("primitiveType", null);
            var parentPath = request.GetParam<string>("parentPath", null);

            GameObject go;

            if (!string.IsNullOrEmpty(primitiveType))
            {
                if (Enum.TryParse<PrimitiveType>(primitiveType, true, out var primitive))
                {
                    go = GameObject.CreatePrimitive(primitive);
                    go.name = name;
                }
                else
                {
                    return CommandResult.Failure(request.id, $"Unknown primitive type: {primitiveType}. Supported: Cube, Sphere, Capsule, Cylinder, Plane, Quad");
                }
            }
            else
            {
                go = new GameObject(name);
            }

            if (!string.IsNullOrEmpty(parentPath))
            {
                var parent = SceneGameObjectResolver.FindByPath(parentPath);
                if (parent != null)
                {
                    go.transform.SetParent(parent.transform, false);
                }
            }

            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            Selection.activeGameObject = go;
            var path = SceneGameObjectResolver.GetLiveHierarchyPath(go.transform);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                name = go.name,
                path = path,
                instanceId = go.GetInstanceID()
            });
        }

        private CommandResult Destroy(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found. Provide 'path' or 'instanceId', or select a GameObject");
            }

            var name = go.name;
            var path = GetGameObjectPath(go);

            Undo.DestroyObjectImmediate(go);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                action = "destroy",
                destroyedName = name,
                destroyedPath = path
            });
        }

        private CommandResult Find(CommandRequest request)
        {
            var name = request.GetParam<string>("name", null);
            var tag = request.GetParam<string>("tag", null);
            var withComponent = request.GetParam<string>("withComponent", null);
            var globalId = request.GetParam<string>("globalId", null);
            var pathContains = request.GetParam<string>("pathContains", null);
            var pathEquals = NormalizePath(request.GetParam<string>("pathEquals", null));
            var parentPath = NormalizePath(request.GetParam<string>("parentPath", null));
            var includeInactive = request.GetParam("includeInactive", true);
            var directChildrenOnly = request.GetParam("directChildrenOnly", false);
            var depth = request.HasParam("depth") ? request.GetParam("depth", -1) : -1;
            var maxResults = request.GetParam("maxResults", 50);

            var results = new List<GameObjectInfo>();
            var componentCache = !string.IsNullOrEmpty(withComponent)
                ? new Dictionary<int, List<string>>()
                : null;
            var scope = SceneGameObjectResolver.CreateQueryOptions(request, includeInactive);

            foreach (var entry in EnumerateCandidateEntries(scope, globalId))
            {
                if (results.Count >= maxResults)
                {
                    break;
                }

                var obj = entry.GameObject;
                if (obj == null)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(name) && entry.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(tag) && !string.Equals(obj.tag, tag, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!MatchesPathFilters(entry, pathContains, pathEquals, parentPath, directChildrenOnly, depth))
                {
                    continue;
                }

                var componentNames = componentCache != null ? GetComponentNames(obj, componentCache) : null;
                if (!string.IsNullOrEmpty(withComponent) && !HasMatchingComponent(componentNames, withComponent))
                {
                    continue;
                }

                results.Add(CreateGameObjectInfo(obj, entry, componentNames));
            }

            return CommandResult.Success(request.id, new
            {
                results = results,
                count = results.Count
            });
        }

        private CommandResult Query(CommandRequest request)
        {
            var nameContains = request.GetParam<string>("nameContains", null);
            var globalId = request.GetParam<string>("globalId", null);
            var pathContains = request.GetParam<string>("pathContains", null);
            var pathEquals = NormalizePath(request.GetParam<string>("pathEquals", null));
            var parentPath = NormalizePath(request.GetParam<string>("parentPath", null));
            var tag = request.GetParam<string>("tag", null);
            var layer = request.GetParam<string>("layer", null);
            var withComponent = request.GetParam<string>("withComponent", null);
            var includeInactive = request.GetParam("includeInactive", true);
            var rootOnly = request.GetParam("rootOnly", false);
            var prefabOnly = request.GetParam("prefabOnly", false);
            var includeComponents = request.GetParam("includeComponents", false);
            var directChildrenOnly = request.GetParam("directChildrenOnly", false);
            var depth = request.HasParam("depth") ? request.GetParam("depth", -1) : -1;
            var limit = Math.Max(1, request.GetParam("limit", 100));

            var results = new List<GameObjectInfo>();
            var componentCache = includeComponents || !string.IsNullOrEmpty(withComponent)
                ? new Dictionary<int, List<string>>()
                : null;
            var scope = SceneGameObjectResolver.CreateQueryOptions(request, includeInactive);

            foreach (var entry in EnumerateCandidateEntries(scope, globalId))
            {
                if (results.Count >= limit)
                {
                    break;
                }

                var obj = entry.GameObject;
                if (obj == null)
                {
                    continue;
                }

                if (rootOnly && !entry.IsRoot)
                {
                    continue;
                }

                if (prefabOnly && !PrefabUtility.IsPartOfPrefabInstance(obj))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(nameContains) && entry.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                if (!MatchesPathFilters(entry, pathContains, pathEquals, parentPath, directChildrenOnly, depth))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(tag) && !string.Equals(obj.tag, tag, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(layer) && !string.Equals(LayerMask.LayerToName(obj.layer), layer, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var componentNames = componentCache != null ? GetComponentNames(obj, componentCache) : null;
                if (!string.IsNullOrEmpty(withComponent) && !HasMatchingComponent(componentNames, withComponent))
                {
                    continue;
                }

                results.Add(CreateGameObjectInfo(obj, entry, componentNames));
            }

            return CommandResult.Success(request.id, new
            {
                results = results,
                count = results.Count,
                limit = limit
            });
        }

        private CommandResult ExplainQuery(CommandRequest request)
        {
            var nameContains = request.GetParam<string>("nameContains", null);
            var globalId = request.GetParam<string>("globalId", null);
            var pathContains = request.GetParam<string>("pathContains", null);
            var pathEquals = NormalizePath(request.GetParam<string>("pathEquals", null));
            var parentPath = NormalizePath(request.GetParam<string>("parentPath", null));
            var tag = request.GetParam<string>("tag", null);
            var layer = request.GetParam<string>("layer", null);
            var withComponent = request.GetParam<string>("withComponent", null);
            var includeInactive = request.GetParam("includeInactive", true);
            var rootOnly = request.GetParam("rootOnly", false);
            var prefabOnly = request.GetParam("prefabOnly", false);
            var directChildrenOnly = request.GetParam("directChildrenOnly", false);
            var depth = request.HasParam("depth") ? request.GetParam("depth", -1) : -1;

            var scope = SceneGameObjectResolver.CreateQueryOptions(request, includeInactive);
            var allEntries = new List<SceneGameObjectResolver.SceneGameObjectEntry>(SceneGameObjectResolver.GetEntriesSnapshot());
            var componentCache = !string.IsNullOrEmpty(withComponent)
                ? new Dictionary<int, List<string>>()
                : null;

            var scopeMatched = new List<SceneGameObjectResolver.SceneGameObjectEntry>();
            var scopeExcluded = new List<SceneGameObjectResolver.SceneGameObjectEntry>();
            foreach (var entry in allEntries)
            {
                if (SceneGameObjectResolver.IsEntryInScope(entry, scope))
                {
                    scopeMatched.Add(entry);
                }
                else
                {
                    scopeExcluded.Add(entry);
                }
            }

            var afterRootOnly = FilterEntries(scopeMatched, entry => !rootOnly || entry.IsRoot);
            var afterPrefabOnly = FilterEntries(afterRootOnly, entry => !prefabOnly || PrefabUtility.IsPartOfPrefabInstance(entry.GameObject));
            var afterName = FilterEntries(afterPrefabOnly, entry => string.IsNullOrEmpty(nameContains) || entry.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0);
            var afterPath = FilterEntries(afterName, entry => MatchesPathFilters(entry, pathContains, pathEquals, parentPath, directChildrenOnly, depth));
            var afterTag = FilterEntries(afterPath, entry => string.IsNullOrEmpty(tag) || string.Equals(entry.GameObject.tag, tag, StringComparison.OrdinalIgnoreCase));
            var afterLayer = FilterEntries(afterTag, entry => string.IsNullOrEmpty(layer) || string.Equals(LayerMask.LayerToName(entry.GameObject.layer), layer, StringComparison.OrdinalIgnoreCase));
            var afterGlobalId = FilterEntries(afterLayer, entry => string.IsNullOrEmpty(globalId) || string.Equals(entry.GlobalId, globalId, StringComparison.OrdinalIgnoreCase));
            var finalMatches = FilterEntries(afterGlobalId, entry =>
            {
                if (string.IsNullOrEmpty(withComponent))
                {
                    return true;
                }

                var componentNames = GetComponentNames(entry.GameObject, componentCache);
                return HasMatchingComponent(componentNames, withComponent);
            });

            var globalIdMatches = !string.IsNullOrEmpty(globalId)
                ? SceneGameObjectResolver.FindEntriesByGlobalIdAll(globalId)
                : Array.Empty<SceneGameObjectResolver.SceneGameObjectEntry>();
            var pathEqualsMatches = !string.IsNullOrEmpty(pathEquals)
                ? SceneGameObjectResolver.FindEntriesByPathAll(pathEquals)
                : Array.Empty<SceneGameObjectResolver.SceneGameObjectEntry>();

            var explanations = new List<string>();
            if (!string.IsNullOrEmpty(globalId))
            {
                if (globalIdMatches.Length == 0)
                {
                    explanations.Add("globalId 不存在于当前 resolver 索引中。");
                }
                else if (CountScopedMatches(globalIdMatches, scope) == 0)
                {
                    explanations.Add($"globalId 存在，但被作用域过滤排除：{string.Join(", ", CollectScopeReasons(globalIdMatches, scope))}");
                }
                else if (finalMatches.Count == 0)
                {
                    explanations.Add("globalId 已命中作用域，但被额外查询过滤条件排除了。");
                }
            }

            if (!string.IsNullOrEmpty(pathEquals))
            {
                if (pathEqualsMatches.Length == 0)
                {
                    explanations.Add("pathEquals 没有命中任何索引对象。");
                }
                else if (CountScopedMatches(pathEqualsMatches, scope) == 0)
                {
                    explanations.Add($"pathEquals 存在，但被作用域过滤排除：{string.Join(", ", CollectScopeReasons(pathEqualsMatches, scope))}");
                }
            }

            if (!string.IsNullOrWhiteSpace(scope.ScenePath) && scopeMatched.Count == 0)
            {
                explanations.Add("scenePath 过滤后没有剩余对象。");
            }

            if (finalMatches.Count == 0 && explanations.Count == 0)
            {
                explanations.Add("对象已进入当前作用域，但被 name/tag/layer/path/component/rootOnly/prefabOnly/depth 等后续过滤条件排除。");
            }

            return CommandResult.Success(request.id, new
            {
                action = "explain_query",
                scope = new
                {
                    includeInactive = scope.IncludeInactive,
                    includePrefabStage = scope.IncludePrefabStage,
                    includeDontDestroyOnLoad = scope.IncludeDontDestroyOnLoad,
                    scene = scope.SceneName,
                    scenePath = scope.ScenePath
                },
                filters = new
                {
                    nameContains = nameContains,
                    globalId = globalId,
                    pathContains = pathContains,
                    pathEquals = pathEquals,
                    parentPath = parentPath,
                    tag = tag,
                    layer = layer,
                    withComponent = withComponent,
                    rootOnly = rootOnly,
                    prefabOnly = prefabOnly,
                    directChildrenOnly = directChildrenOnly,
                    depth = depth
                },
                counts = new
                {
                    totalEntries = allEntries.Count,
                    scopeMatched = scopeMatched.Count,
                    afterRootOnly = afterRootOnly.Count,
                    afterPrefabOnly = afterPrefabOnly.Count,
                    afterName = afterName.Count,
                    afterPath = afterPath.Count,
                    afterTag = afterTag.Count,
                    afterLayer = afterLayer.Count,
                    afterGlobalId = afterGlobalId.Count,
                    finalMatches = finalMatches.Count
                },
                references = new
                {
                    globalId = BuildReferenceDiagnostic(globalId, globalIdMatches, scope),
                    pathEquals = BuildReferenceDiagnostic(pathEquals, pathEqualsMatches, scope)
                },
                explanations = explanations,
                sampleMatches = BuildEntrySamples(finalMatches, 10),
                scopeExcludedSamples = BuildScopedExclusionSamples(scopeExcluded, scope, 5)
            });
        }

        private CommandResult ResolverDiagnostics(CommandRequest request)
        {
            var includeInactive = request.GetParam("includeInactive", true);
            var scope = SceneGameObjectResolver.CreateQueryOptions(request, includeInactive);
            return CommandResult.Success(request.id, new
            {
                action = "resolver_diagnostics",
                diagnostics = SceneGameObjectResolver.GetDiagnostics(scope)
            });
        }

        private IEnumerable<SceneGameObjectResolver.SceneGameObjectEntry> EnumerateCandidateEntries(
            SceneGameObjectResolver.SceneQueryOptions scope,
            string globalId)
        {
            if (string.IsNullOrWhiteSpace(globalId))
            {
                return SceneGameObjectResolver.EnumerateLoadedSceneEntries(scope);
            }

            var gameObject = SceneGameObjectResolver.FindByReference(globalId: globalId, options: scope);
            if (gameObject == null)
            {
                return Array.Empty<SceneGameObjectResolver.SceneGameObjectEntry>();
            }

            var entry = SceneGameObjectResolver.GetEntry(gameObject);
            return entry == null
                ? Array.Empty<SceneGameObjectResolver.SceneGameObjectEntry>()
                : new[] { entry };
        }

        private List<SceneGameObjectResolver.SceneGameObjectEntry> FilterEntries(
            IEnumerable<SceneGameObjectResolver.SceneGameObjectEntry> entries,
            Func<SceneGameObjectResolver.SceneGameObjectEntry, bool> predicate)
        {
            var results = new List<SceneGameObjectResolver.SceneGameObjectEntry>();
            foreach (var entry in entries)
            {
                if (entry != null && predicate(entry))
                {
                    results.Add(entry);
                }
            }

            return results;
        }

        private int CountScopedMatches(
            IEnumerable<SceneGameObjectResolver.SceneGameObjectEntry> entries,
            SceneGameObjectResolver.SceneQueryOptions scope)
        {
            var count = 0;
            foreach (var entry in entries)
            {
                if (SceneGameObjectResolver.IsEntryInScope(entry, scope))
                {
                    count++;
                }
            }

            return count;
        }

        private string[] CollectScopeReasons(
            IEnumerable<SceneGameObjectResolver.SceneGameObjectEntry> entries,
            SceneGameObjectResolver.SceneQueryOptions scope)
        {
            var reasons = new List<string>();
            foreach (var entry in entries)
            {
                var entryReasons = SceneGameObjectResolver.GetScopeExclusionReasons(entry, scope);
                foreach (var reason in entryReasons)
                {
                    if (!reasons.Contains(reason))
                    {
                        reasons.Add(reason);
                    }
                }
            }

            return reasons.ToArray();
        }

        private object BuildReferenceDiagnostic(
            string requested,
            SceneGameObjectResolver.SceneGameObjectEntry[] matches,
            SceneGameObjectResolver.SceneQueryOptions scope)
        {
            if (string.IsNullOrWhiteSpace(requested))
            {
                return null;
            }

            var scopedMatches = new List<SceneGameObjectResolver.SceneGameObjectEntry>();
            foreach (var match in matches)
            {
                if (SceneGameObjectResolver.IsEntryInScope(match, scope))
                {
                    scopedMatches.Add(match);
                }
            }

            return new
            {
                requested = requested,
                exists = matches.Length > 0,
                totalMatches = matches.Length,
                scopedMatches = scopedMatches.Count,
                scopeExclusionReasons = CollectScopeReasons(matches, scope),
                sampleMatches = BuildEntrySamples(matches, 5)
            };
        }

        private object[] BuildEntrySamples(
            IEnumerable<SceneGameObjectResolver.SceneGameObjectEntry> entries,
            int limit)
        {
            var samples = new List<object>();
            foreach (var entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }

                samples.Add(new
                {
                    name = entry.Name,
                    path = entry.Path,
                    globalId = entry.GlobalId,
                    scenePath = entry.ScenePath,
                    scopeKind = SceneGameObjectResolver.GetScopeKind(entry),
                    activeInHierarchy = entry.GameObject != null && entry.GameObject.activeInHierarchy
                });

                if (samples.Count >= limit)
                {
                    break;
                }
            }

            return samples.ToArray();
        }

        private object[] BuildScopedExclusionSamples(
            IEnumerable<SceneGameObjectResolver.SceneGameObjectEntry> entries,
            SceneGameObjectResolver.SceneQueryOptions scope,
            int limit)
        {
            var samples = new List<object>();
            foreach (var entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }

                samples.Add(new
                {
                    path = entry.Path,
                    globalId = entry.GlobalId,
                    scopeKind = SceneGameObjectResolver.GetScopeKind(entry),
                    reasons = SceneGameObjectResolver.GetScopeExclusionReasons(entry, scope)
                });

                if (samples.Count >= limit)
                {
                    break;
                }
            }

            return samples.ToArray();
        }

        private CommandResult SetActive(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var active = request.GetParam("active", true);
            var toggle = request.GetParam("toggle", false);

            if (toggle)
            {
                active = !go.activeSelf;
            }

            Undo.RecordObject(go, $"Set Active {go.name}");
            go.SetActive(active);

            return CommandResult.Success(request.id, new
            {
                name = go.name,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy
            });
        }

        private CommandResult SetState(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            Undo.RecordObject(go, $"Patch GameObject State {go.name}");

            if (request.HasParam("active"))
            {
                go.SetActive(request.GetParam("active", go.activeSelf));
            }

            if (request.HasParam("newName"))
            {
                var newName = request.GetParam<string>("newName", go.name);
                if (!string.IsNullOrWhiteSpace(newName))
                {
                    go.name = newName;
                }
            }

            if (request.HasParam("tag"))
            {
                var tag = request.GetParam<string>("tag", null);
                if (!string.IsNullOrWhiteSpace(tag))
                {
                    go.tag = tag;
                }
            }

            if (request.HasParam("layer"))
            {
                var layerName = request.GetParam<string>("layer", null);
                var layerIndex = LayerMask.NameToLayer(layerName ?? string.Empty);
                if (layerIndex < 0)
                {
                    return CommandResult.Failure(request.id, $"Unknown layer: {layerName}");
                }

                go.layer = layerIndex;
            }

            if (request.HasParam("isStatic"))
            {
                go.isStatic = request.GetParam("isStatic", go.isStatic);
            }

            var path = SceneGameObjectResolver.GetLiveHierarchyPath(go.transform);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                name = go.name,
                path = path,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                tag = go.tag,
                layer = LayerMask.LayerToName(go.layer),
                isStatic = go.isStatic
            });
        }

        private CommandResult Rename(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var newName = request.GetParam<string>("newName");
            if (string.IsNullOrEmpty(newName))
            {
                return CommandResult.Failure(request.id, "Missing 'newName' parameter");
            }

            var oldName = go.name;

            Undo.RecordObject(go, $"Rename {oldName}");
            go.name = newName;
            var path = SceneGameObjectResolver.GetLiveHierarchyPath(go.transform);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                oldName = oldName,
                newName = go.name,
                path = path
            });
        }

        private CommandResult Duplicate(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var duplicate = UnityEngine.Object.Instantiate(go, go.transform.parent);
            duplicate.name = go.name;

            Undo.RegisterCreatedObjectUndo(duplicate, $"Duplicate {go.name}");
            Selection.activeGameObject = duplicate;
            var duplicatePath = SceneGameObjectResolver.GetLiveHierarchyPath(duplicate.transform);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                originalName = go.name,
                duplicateName = duplicate.name,
                duplicatePath = duplicatePath,
                duplicateInstanceId = duplicate.GetInstanceID()
            });
        }

        private CommandResult GetInfo(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var components = new List<string>();
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp != null)
                {
                    components.Add(comp.GetType().FullName);
                }
            }

            var childCount = go.transform.childCount;
            var children = new List<string>();
            for (var i = 0; i < Math.Min(childCount, 20); i++)
            {
                children.Add(go.transform.GetChild(i).name);
            }

            var entry = SceneGameObjectResolver.GetEntry(go);

            return CommandResult.Success(request.id, new
            {
                name = go.name,
                path = entry?.Path ?? GetGameObjectPath(go),
                parentPath = entry?.ParentPath,
                instanceId = go.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(go),
                tag = go.tag,
                layer = LayerMask.LayerToName(go.layer),
                layerIndex = go.layer,
                scene = entry?.SceneName ?? go.scene.name,
                scenePath = entry?.ScenePath ?? go.scene.path,
                depth = entry?.Depth ?? GetDepth(go.transform),
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                isStatic = go.isStatic,
                isPrefabInstance = PrefabUtility.IsPartOfPrefabInstance(go),
                components = components,
                childCount = childCount,
                children = children,
                parentName = go.transform.parent?.name
            });
        }

        private GameObject GetTargetGameObject(CommandRequest request)
        {
            return SceneGameObjectResolver.FindByRequest(request) ?? Selection.activeGameObject;
        }

        private string GetGameObjectPath(GameObject go)
        {
            return SceneGameObjectResolver.GetHierarchyPath(go);
        }

        private GameObjectInfo CreateGameObjectInfo(GameObject go)
        {
            return CreateGameObjectInfo(go, SceneGameObjectResolver.GetEntry(go), null);
        }

        private GameObjectInfo CreateGameObjectInfo(GameObject go, SceneGameObjectResolver.SceneGameObjectEntry entry, List<string> componentNames)
        {
            return new GameObjectInfo
            {
                name = entry?.Name ?? go.name,
                path = entry?.Path ?? GetGameObjectPath(go),
                parentPath = entry?.ParentPath,
                instanceId = go.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(go),
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                tag = go.tag,
                layer = LayerMask.LayerToName(go.layer),
                scene = entry?.SceneName ?? go.scene.name,
                scenePath = entry?.ScenePath ?? go.scene.path,
                depth = entry?.Depth ?? GetDepth(go.transform),
                isPrefabInstance = PrefabUtility.IsPartOfPrefabInstance(go),
                components = componentNames
            };
        }

        private List<string> GetComponentNames(GameObject go, Dictionary<int, List<string>> cache = null)
        {
            if (cache != null && cache.TryGetValue(go.GetInstanceID(), out var cached))
            {
                return cached;
            }

            var names = new List<string>();
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp != null)
                {
                    names.Add(comp.GetType().FullName);
                }
            }

            if (cache != null)
            {
                cache[go.GetInstanceID()] = names;
            }

            return names;
        }

        private bool HasMatchingComponent(List<string> componentNames, string componentName)
        {
            if (componentNames == null)
            {
                return false;
            }

            foreach (var name in componentNames)
            {
                if (string.Equals(name, componentName, StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith("." + componentName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private bool MatchesPathFilters(
            SceneGameObjectResolver.SceneGameObjectEntry entry,
            string pathContains,
            string pathEquals,
            string parentPath,
            bool directChildrenOnly,
            int depth)
        {
            if (entry == null)
            {
                return false;
            }

            if (depth >= 0 && entry.Depth > depth)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(parentPath) &&
                !string.Equals(entry.ParentPath, parentPath, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(pathEquals))
            {
                if (directChildrenOnly)
                {
                    if (!string.Equals(entry.ParentPath, pathEquals, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                else if (!string.Equals(entry.Path, pathEquals, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            if (!string.IsNullOrEmpty(pathContains))
            {
                var normalizedPathContains = NormalizePath(pathContains);
                if (directChildrenOnly && string.IsNullOrEmpty(parentPath) && string.IsNullOrEmpty(pathEquals))
                {
                    if (!string.Equals(entry.ParentPath, normalizedPathContains, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
                else if (entry.Path.IndexOf(normalizedPathContains, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        private string NormalizePath(string path)
        {
            return string.IsNullOrWhiteSpace(path) ? null : path.Replace('\\', '/').Trim('/');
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

        private static CommandActionMetadata Action(string name, string description, bool destructive = false, params CommandParameterMetadata[] parameters)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description,
                destructive = destructive,
                parameters = parameters
            };
        }

        private static CommandParameterMetadata Param(string name, string description, bool required, string defaultValue = null)
        {
            return new CommandParameterMetadata
            {
                name = name,
                description = description,
                required = required,
                defaultValue = defaultValue
            };
        }

        [Serializable]
        private class GameObjectInfo
        {
            public string name;
            public string path;
            public string parentPath;
            public int instanceId;
            public string globalId;
            public bool activeSelf;
            public bool activeInHierarchy;
            public string tag;
            public string layer;
            public string scene;
            public string scenePath;
            public int depth;
            public bool isPrefabInstance;
            public List<string> components;
        }
    }
}
