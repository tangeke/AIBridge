using System;
using UnityEditor;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Prefab operations: instantiate, save, unpack, inspect, apply
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class PrefabCommand : ICommand, IRefreshAwareCommand, ICommandMetadataProvider
    {
        public string Type => "prefab";
        public bool RequiresRefresh => false;

        public bool ShouldRefresh(CommandRequest request)
        {
            var action = request.GetParam("action", "instantiate");
            switch (action.ToLowerInvariant())
            {
                case "save":
                case "apply":
                case "revert":
                    return true;
                default:
                    return false;
            }
        }

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "instantiate");

            try
            {
                switch (action.ToLower())
                {
                    case "instantiate":
                        return InstantiatePrefab(request);
                    case "save":
                        return SaveAsPrefab(request);
                    case "unpack":
                        return UnpackPrefab(request);
                    case "get_info":
                        return GetPrefabInfo(request);
                    case "get_hierarchy":
                        return GetPrefabHierarchy(request);
                    case "open_stage":
                        return ExecutePrefabStageAction(request, "open");
                    case "close_stage":
                        return ExecutePrefabStageAction(request, "close");
                    case "get_stage_state":
                        return ExecutePrefabStageAction(request, "get_state");
                    case "wait_stage_opened":
                        return ExecutePrefabStageAction(request, "wait_opened");
                    case "apply":
                        return ApplyPrefab(request);
                    case "get_overrides":
                        return GetOverrides(request);
                    case "revert":
                        return RevertPrefab(request);
                    case "validate":
                        return ValidatePrefab(request);
                    case "validate_missing_refs":
                        return ValidateMissingPrefabReferences(request);
                    case "find_broken_instances":
                        return FindBrokenInstances(request);
                    case "checkpoint_create":
                        return CreateCheckpoint(request);
                    case "checkpoint_list":
                        return ListCheckpoints(request);
                    case "checkpoint_diff":
                        return DiffCheckpoint(request);
                    case "checkpoint_restore":
                        return RestoreCheckpoint(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: instantiate, save, unpack, get_info, get_hierarchy, open_stage, close_stage, get_stage_state, wait_stage_opened, apply, get_overrides, revert, validate, validate_missing_refs, find_broken_instances, checkpoint_create, checkpoint_list, checkpoint_diff, checkpoint_restore");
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
                category = "prefabs",
                supportsAsync = true,
                destructive = true,
                actions = new[]
                {
                    Action("instantiate", "Instantiate a prefab asset into the current scene.", true),
                    Action("save", "Save a GameObject as a prefab asset.", true),
                    Action("unpack", "Unpack a prefab instance.", true),
                    Action("get_info", "Inspect a prefab asset or prefab instance."),
                    Action("get_hierarchy", "Get the prefab asset hierarchy."),
                    Action("open_stage", "Open a prefab asset in Prefab Stage."),
                    Action("close_stage", "Close the active Prefab Stage."),
                    Action("get_stage_state", "Inspect Prefab Stage state."),
                    Action("wait_stage_opened", "Wait until Prefab Stage open state matches a target.", false),
                    Action("apply", "Apply prefab instance overrides back to the source prefab.", true),
                    Action("get_overrides", "Inspect prefab instance overrides."),
                    Action("revert", "Revert prefab instance overrides.", true),
                    Action("validate", "Run prefab QA checks such as missing scripts, missing references, duplicate paths, and UI health."),
                    Action("validate_missing_refs", "List missing script/reference issues in a prefab asset."),
                    Action("find_broken_instances", "Find loaded prefab instances that are disconnected, missing assets, or broken."),
                    Action("checkpoint_create", "Create a checkpoint for a prefab asset.", true),
                    Action("checkpoint_list", "List checkpoints for a prefab asset."),
                    Action("checkpoint_diff", "Compare a prefab asset against a checkpoint or compare two checkpoints."),
                    Action("checkpoint_restore", "Restore a prefab asset from a checkpoint.", true)
                }
            };
        }

        private CommandResult InstantiatePrefab(CommandRequest request)
        {
            var prefabPath = request.GetParam<string>("prefabPath");
            if (string.IsNullOrEmpty(prefabPath))
            {
                return CommandResult.Failure(request.id, "Missing 'prefabPath' parameter");
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                return CommandResult.Failure(request.id, $"Prefab not found at path: {prefabPath}");
            }

            // Get optional position
            var posX = request.GetParam("posX", 0f);
            var posY = request.GetParam("posY", 0f);
            var posZ = request.GetParam("posZ", 0f);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.position = new Vector3(posX, posY, posZ);

            // Select the new instance
            Selection.activeGameObject = instance;
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPath,
                instanceName = instance.name,
                position = new { x = posX, y = posY, z = posZ }
            });
        }

        private CommandResult SaveAsPrefab(CommandRequest request)
        {
            var gameObjectPath = request.GetParam<string>("gameObjectPath");
            var savePath = request.GetParam<string>("savePath");

            if (string.IsNullOrEmpty(savePath))
            {
                return CommandResult.Failure(request.id, "Missing 'savePath' parameter");
            }

            GameObject go;

            if (!string.IsNullOrEmpty(gameObjectPath))
            {
                go = ResolveSceneTarget(request, "gameObjectPath");
                if (go == null)
                {
                    return CommandResult.Failure(request.id, $"GameObject not found: {gameObjectPath}");
                }
            }
            else
            {
                go = Selection.activeGameObject;
                if (go == null)
                {
                    return CommandResult.Failure(request.id, "No GameObject selected and no 'gameObjectPath' provided");
                }
            }

            // Ensure path ends with .prefab
            if (!savePath.EndsWith(".prefab"))
            {
                savePath += ".prefab";
            }

            var savedPrefab = PrefabUtility.SaveAsPrefabAsset(go, savePath);

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                prefabPath = savePath,
                saved = savedPrefab != null
            });
        }

        private CommandResult UnpackPrefab(CommandRequest request)
        {
            var gameObjectPath = request.GetParam<string>("gameObjectPath", null);
            var completely = request.GetParam("completely", false);

            GameObject go;

            if (!string.IsNullOrEmpty(gameObjectPath))
            {
                go = ResolveSceneTarget(request, "gameObjectPath");
                if (go == null)
                {
                    return CommandResult.Failure(request.id, $"GameObject not found: {gameObjectPath}");
                }
            }
            else
            {
                go = Selection.activeGameObject;
                if (go == null)
                {
                    return CommandResult.Failure(request.id, "No GameObject selected and no 'gameObjectPath' provided");
                }
            }

            if (!PrefabUtility.IsPartOfAnyPrefab(go))
            {
                return CommandResult.Failure(request.id, $"GameObject '{go.name}' is not part of a prefab");
            }

            var mode = completely
                ? PrefabUnpackMode.Completely
                : PrefabUnpackMode.OutermostRoot;

            PrefabUtility.UnpackPrefabInstance(go, mode, InteractionMode.AutomatedAction);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                unpacked = true,
                completely = completely
            });
        }

        private CommandResult GetPrefabInfo(CommandRequest request)
        {
            var prefabPath = request.GetParam<string>("prefabPath", null);
            var gameObjectPath = request.GetParam<string>("gameObjectPath", null);

            GameObject target = null;

            if (!string.IsNullOrEmpty(prefabPath))
            {
                target = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (target == null)
                {
                    return CommandResult.Failure(request.id, $"Prefab not found at path: {prefabPath}");
                }
            }
            else if (!string.IsNullOrEmpty(gameObjectPath))
            {
                target = ResolveSceneTarget(request, "gameObjectPath");
                if (target == null)
                {
                    return CommandResult.Failure(request.id, $"GameObject not found: {gameObjectPath}");
                }
            }
            else
            {
                target = Selection.activeGameObject;
                if (target == null)
                {
                    return CommandResult.Failure(request.id, "No target specified. Provide 'prefabPath', 'gameObjectPath', or select a GameObject");
                }
            }

            var isPrefabAsset = PrefabUtility.IsPartOfPrefabAsset(target);
            var isPrefabInstance = PrefabUtility.IsPartOfPrefabInstance(target);
            var prefabAssetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target);
            var prefabType = PrefabUtility.GetPrefabAssetType(target).ToString();
            var prefabStatus = PrefabUtility.GetPrefabInstanceStatus(target).ToString();

            return CommandResult.Success(request.id, new
            {
                name = target.name,
                path = !isPrefabAsset ? SceneGameObjectResolver.GetHierarchyPath(target) : null,
                instanceId = !isPrefabAsset ? target.GetInstanceID() : 0,
                globalId = !isPrefabAsset ? SceneGameObjectResolver.GetGlobalId(target) : null,
                isPrefabAsset = isPrefabAsset,
                isPrefabInstance = isPrefabInstance,
                prefabAssetPath = prefabAssetPath,
                prefabType = prefabType,
                prefabStatus = prefabStatus
            });
        }

        private CommandResult GetPrefabHierarchy(CommandRequest request)
        {
            var prefabPath = request.GetParam<string>("prefabPath");
            if (string.IsNullOrEmpty(prefabPath))
            {
                return CommandResult.Failure(request.id, "Missing 'prefabPath' parameter");
            }

            var depth = Math.Max(0, request.GetParam("depth", 5));
            var includeInactive = request.GetParam("includeInactive", true);
            var includeComponents = request.GetParam("includeComponents", true);

            var prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabRoot == null)
            {
                return CommandResult.Failure(request.id, $"Prefab not found at path: {prefabPath}");
            }

            var hierarchy = new System.Collections.Generic.List<PrefabHierarchyNode>();
            var truncated = false;

            if (includeInactive || prefabRoot.activeSelf)
            {
                hierarchy.Add(BuildHierarchyNode(prefabRoot, prefabRoot.name, depth, includeInactive, includeComponents, ref truncated));
            }

            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPath,
                prefabName = prefabRoot.name,
                depth = depth,
                includeInactive = includeInactive,
                includeComponents = includeComponents,
                rootCount = hierarchy.Count,
                truncated = truncated,
                hierarchy = hierarchy
            });
        }

        private PrefabHierarchyNode BuildHierarchyNode(GameObject go, string path, int remainingDepth, bool includeInactive, bool includeComponents, ref bool truncated)
        {
            var node = new PrefabHierarchyNode
            {
                name = go.name,
                path = path,
                active = go.activeSelf,
                childCount = go.transform.childCount,
                components = new System.Collections.Generic.List<string>(),
                children = new System.Collections.Generic.List<PrefabHierarchyNode>()
            };

            if (includeComponents)
            {
                foreach (var component in go.GetComponents<Component>())
                {
                    if (component != null)
                    {
                        node.components.Add(component.GetType().Name);
                    }
                }
            }

            if (remainingDepth <= 0)
            {
                if (go.transform.childCount > 0)
                {
                    truncated = true;
                }

                return node;
            }

            foreach (Transform child in go.transform)
            {
                if (!includeInactive && !child.gameObject.activeSelf)
                {
                    continue;
                }

                node.children.Add(BuildHierarchyNode(
                    child.gameObject,
                    path + "/" + child.gameObject.name,
                    remainingDepth - 1,
                    includeInactive,
                    includeComponents,
                    ref truncated));
            }

            return node;
        }

        private CommandResult ApplyPrefab(CommandRequest request)
        {
            var gameObjectPath = request.GetParam<string>("gameObjectPath", null);

            GameObject go;

            if (!string.IsNullOrEmpty(gameObjectPath))
            {
                go = ResolveSceneTarget(request, "gameObjectPath");
                if (go == null)
                {
                    return CommandResult.Failure(request.id, $"GameObject not found: {gameObjectPath}");
                }
            }
            else
            {
                go = Selection.activeGameObject;
                if (go == null)
                {
                    return CommandResult.Failure(request.id, "No GameObject selected and no 'gameObjectPath' provided");
                }
            }

            if (!PrefabUtility.IsPartOfPrefabInstance(go))
            {
                return CommandResult.Failure(request.id, $"GameObject '{go.name}' is not a prefab instance");
            }

            var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            PrefabUtility.ApplyPrefabInstance(go, InteractionMode.AutomatedAction);

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                prefabPath = prefabPath,
                applied = true
            });
        }

        private CommandResult ExecutePrefabStageAction(CommandRequest request, string prefabStageAction)
        {
            var stageRequest = new CommandRequest
            {
                id = request.id,
                type = "prefab_stage",
                @params = request.@params != null
                    ? new System.Collections.Generic.Dictionary<string, object>(request.@params)
                    : new System.Collections.Generic.Dictionary<string, object>(),
                timeout = request.timeout,
                clientId = request.clientId,
                sessionId = request.sessionId,
                batchId = request.batchId,
                parentId = request.parentId,
                submittedAtUtc = request.submittedAtUtc,
                cancellable = request.cancellable,
                metadata = request.metadata
            };
            stageRequest.@params["action"] = prefabStageAction;

            return new PrefabStageCommand().Execute(stageRequest);
        }

        private CommandResult GetOverrides(CommandRequest request)
        {
            var go = GetTargetPrefabInstance(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "No prefab instance selected or found");
            }

            var objectOverrides = PrefabUtility.GetObjectOverrides(go, false);
            var addedComponents = PrefabUtility.GetAddedComponents(go);
            var removedComponents = PrefabUtility.GetRemovedComponents(go);
            var addedGameObjects = PrefabUtility.GetAddedGameObjects(go);
            var removedGameObjects = PrefabUtility.GetRemovedGameObjects(go);

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go),
                objectOverrideCount = objectOverrides.Count,
                addedComponentCount = addedComponents.Count,
                removedComponentCount = removedComponents.Count,
                addedGameObjectCount = addedGameObjects.Count,
                removedGameObjectCount = removedGameObjects.Count,
                objectOverrides = objectOverrides.ConvertAll(overrideInfo =>
                {
                    var assetObject = overrideInfo.GetAssetObject();
                    return new
                    {
                        instanceObject = overrideInfo.instanceObject != null ? overrideInfo.instanceObject.name : null,
                        assetObject = assetObject != null ? assetObject.name : null,
                        transformPath = overrideInfo.instanceObject is GameObject gameObject ? GetHierarchyPath(gameObject.transform) : null
                    };
                }),
                addedComponents = addedComponents.ConvertAll(component => new
                {
                    componentType = component.instanceComponent != null ? component.instanceComponent.GetType().Name : null,
                    gameObjectName = component.instanceComponent != null ? component.instanceComponent.gameObject.name : null
                }),
                removedComponents = removedComponents.ConvertAll(component => new
                {
                    assetComponentType = component.assetComponent != null ? component.assetComponent.GetType().Name : null,
                    containingObject = component.containingInstanceGameObject != null ? component.containingInstanceGameObject.name : null
                }),
                addedGameObjects = addedGameObjects.ConvertAll(item => new
                {
                    name = item.instanceGameObject != null ? item.instanceGameObject.name : null,
                    path = item.instanceGameObject != null ? GetHierarchyPath(item.instanceGameObject.transform) : null
                }),
                removedGameObjects = removedGameObjects.ConvertAll(item => new
                {
                    assetName = item.assetGameObject != null ? item.assetGameObject.name : null,
                    containingObject = item.parentOfRemovedGameObjectInInstance != null ? item.parentOfRemovedGameObjectInInstance.name : null
                })
            });
        }

        private CommandResult RevertPrefab(CommandRequest request)
        {
            var go = GetTargetPrefabInstance(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "No prefab instance selected or found");
            }

            var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            PrefabUtility.RevertPrefabInstance(go, InteractionMode.AutomatedAction);
            AssetDatabase.Refresh();
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                prefabPath = prefabPath,
                reverted = true
            });
        }

        private CommandResult ValidatePrefab(CommandRequest request)
        {
            var prefabPath = ResolvePrefabAssetPath(request, out var error);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, error ?? "Prefab path not found");
            }

            var prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabRoot == null)
            {
                return CommandResult.Failure(request.id, $"Prefab not found at path: {prefabPath}");
            }

            var profile = request.GetParam("profile", "basic");
            var includeInactive = request.GetParam("includeInactive", true);
            var maxIssues = Math.Max(1, request.GetParam("maxIssues", 100));
            var issues = HierarchyQaAnalyzer.AnalyzePrefabRoot(prefabRoot, profile, includeInactive, maxIssues);

            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPath,
                prefabName = prefabRoot.name,
                profile = profile,
                issueCount = issues.Count,
                issues = issues
            });
        }

        private CommandResult ValidateMissingPrefabReferences(CommandRequest request)
        {
            var prefabPath = ResolvePrefabAssetPath(request, out var error);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, error ?? "Prefab path not found");
            }

            var prefabRoot = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabRoot == null)
            {
                return CommandResult.Failure(request.id, $"Prefab not found at path: {prefabPath}");
            }

            var includeInactive = request.GetParam("includeInactive", true);
            var maxIssues = Math.Max(1, request.GetParam("maxIssues", 100));
            var issues = HierarchyQaAnalyzer.AnalyzePrefabRoot(prefabRoot, "full", includeInactive, maxIssues)
                .FindAll(issue => string.Equals(issue.code, "component.missing_reference", StringComparison.Ordinal) || string.Equals(issue.code, "component.missing_script", StringComparison.Ordinal));

            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPath,
                issueCount = issues.Count,
                issues = issues
            });
        }

        private CommandResult FindBrokenInstances(CommandRequest request)
        {
            var prefabPathFilter = request.GetParam<string>("prefabPath", null) ?? request.GetParam<string>("assetPath", null);
            var instances = new System.Collections.Generic.List<object>();

            for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    continue;
                }

                foreach (var root in scene.GetRootGameObjects())
                {
                    CollectBrokenInstances(root.transform, prefabPathFilter, instances);
                }
            }

            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPathFilter,
                count = instances.Count,
                instances = instances
            });
        }

        private CommandResult CreateCheckpoint(CommandRequest request)
        {
            var prefabPath = ResolvePrefabAssetPath(request, out var error);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, error ?? "Prefab path not found");
            }

            var metadata = CheckpointStore.Create("prefab", prefabPath, request.GetParam<string>("name", null), request.GetParam<string>("message", null));
            return CommandResult.Success(request.id, metadata);
        }

        private CommandResult ListCheckpoints(CommandRequest request)
        {
            var prefabPath = ResolvePrefabAssetPath(request, out var error);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, error ?? "Prefab path not found");
            }

            var checkpoints = CheckpointStore.List("prefab", prefabPath);
            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPath,
                count = checkpoints.Count,
                checkpoints = checkpoints
            });
        }

        private CommandResult DiffCheckpoint(CommandRequest request)
        {
            var prefabPath = ResolvePrefabAssetPath(request, out var error);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, error ?? "Prefab path not found");
            }

            var againstCurrent = request.GetParam("againstCurrent", true);
            CheckpointStore.CheckpointDiffResult diff;
            if (againstCurrent)
            {
                var checkpointId = request.GetParam<string>("checkpointId", null);
                if (string.IsNullOrWhiteSpace(checkpointId))
                {
                    return CommandResult.Failure(request.id, "checkpoint_diff against current requires 'checkpointId'");
                }

                diff = CheckpointStore.DiffAgainstCurrent("prefab", prefabPath, checkpointId);
            }
            else
            {
                var leftCheckpointId = request.GetParam<string>("leftCheckpointId", null);
                var rightCheckpointId = request.GetParam<string>("rightCheckpointId", null);
                if (string.IsNullOrWhiteSpace(leftCheckpointId) || string.IsNullOrWhiteSpace(rightCheckpointId))
                {
                    return CommandResult.Failure(request.id, "checkpoint_diff requires 'leftCheckpointId' and 'rightCheckpointId' when againstCurrent is false");
                }

                diff = CheckpointStore.DiffCheckpoints("prefab", prefabPath, leftCheckpointId, rightCheckpointId);
            }

            return CommandResult.Success(request.id, diff);
        }

        private CommandResult RestoreCheckpoint(CommandRequest request)
        {
            var prefabPath = ResolvePrefabAssetPath(request, out var error);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, error ?? "Prefab path not found");
            }

            var checkpointId = request.GetParam<string>("checkpointId", null);
            if (string.IsNullOrWhiteSpace(checkpointId))
            {
                return CommandResult.Failure(request.id, "checkpoint_restore requires 'checkpointId'");
            }

            var dryRun = request.GetParam("dryRun", false);
            var metadata = CheckpointStore.Restore("prefab", prefabPath, checkpointId, dryRun);
            if (!dryRun)
            {
                AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
            }

            return CommandResult.Success(request.id, new
            {
                prefabPath = prefabPath,
                checkpoint = metadata,
                restored = !dryRun,
                dryRun = dryRun
            });
        }

        private string ResolvePrefabAssetPath(CommandRequest request, out string error)
        {
            error = null;
            var prefabPath = request.GetParam<string>("prefabPath", null);
            if (!string.IsNullOrWhiteSpace(prefabPath))
            {
                return prefabPath;
            }

            var assetPath = request.GetParam<string>("assetPath", null);
            if (!string.IsNullOrWhiteSpace(assetPath))
            {
                return assetPath;
            }

            var target = Selection.activeGameObject;
            if (target != null)
            {
                var derivedPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(target);
                if (!string.IsNullOrWhiteSpace(derivedPath))
                {
                    return derivedPath;
                }
            }

            error = "Provide 'prefabPath' or select a prefab instance";
            return null;
        }

        private void CollectBrokenInstances(Transform transform, string prefabPathFilter, System.Collections.Generic.List<object> instances)
        {
            var go = transform.gameObject;
            if (PrefabUtility.IsPartOfPrefabInstance(go) && PrefabUtility.GetNearestPrefabInstanceRoot(go) == go)
            {
                var prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
                var status = PrefabUtility.GetPrefabInstanceStatus(go);
                if ((string.IsNullOrWhiteSpace(prefabPathFilter) || string.Equals(prefabPath, prefabPathFilter, StringComparison.OrdinalIgnoreCase)) &&
                    status != PrefabInstanceStatus.Connected)
                {
                    instances.Add(new
                    {
                        name = go.name,
                        path = SceneGameObjectResolver.GetHierarchyPath(go.transform),
                        scenePath = go.scene.path,
                        prefabPath = prefabPath,
                        status = status.ToString()
                    });
                }
            }

            foreach (Transform child in transform)
            {
                CollectBrokenInstances(child, prefabPathFilter, instances);
            }
        }

        private GameObject GetTargetPrefabInstance(CommandRequest request)
        {
            var gameObjectPath = request.GetParam<string>("gameObjectPath", null);
            var go = !string.IsNullOrEmpty(gameObjectPath)
                ? ResolveSceneTarget(request, "gameObjectPath")
                : Selection.activeGameObject;

            if (go == null || !PrefabUtility.IsPartOfPrefabInstance(go))
            {
                return null;
            }

            return PrefabUtility.GetNearestPrefabInstanceRoot(go);
        }

        private GameObject ResolveSceneTarget(CommandRequest request, string pathKey)
        {
            var hasExplicitReference =
                !string.IsNullOrEmpty(request.GetParam<string>(pathKey, null)) ||
                request.GetParam("instanceId", 0) != 0 ||
                !string.IsNullOrEmpty(request.GetParam<string>("globalId", null));

            var go = SceneGameObjectResolver.FindByRequest(request, pathKey);
            return go ?? (hasExplicitReference ? null : Selection.activeGameObject);
        }

        private string GetHierarchyPath(Transform transform)
        {
            return SceneGameObjectResolver.GetHierarchyPath(transform);
        }

        private static CommandActionMetadata Action(string name, string description, bool destructive = false)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description,
                destructive = destructive
            };
        }

        [Serializable]
        private class PrefabHierarchyNode
        {
            public string name;
            public string path;
            public bool active;
            public System.Collections.Generic.List<string> components;
            public int childCount;
            public System.Collections.Generic.List<PrefabHierarchyNode> children;
        }
    }
}
