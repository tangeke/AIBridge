using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Prefab Stage operations: open, close, get_state
    /// </summary>
    public class PrefabStageCommand : ICommand
    {
        public string Type => "prefab_stage";
        public bool RequiresRefresh => true;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get_state");

            try
            {
                switch (action.ToLowerInvariant())
                {
                    case "open":
                        return Open(request);
                    case "close":
                        return Close(request);
                    case "get_state":
                        return GetState(request);
                    case "wait_opened":
                        return WaitOpened(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: open, close, get_state, wait_opened");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        private CommandResult Open(CommandRequest request)
        {
            var prefabPath = ResolvePrefabPath(request);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                return CommandResult.Failure(request.id, "No prefab specified. Provide 'prefabPath' or 'assetPath', or select a prefab asset / prefab instance");
            }

            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabAsset == null)
            {
                return CommandResult.Failure(request.id, $"Prefab not found at path: {prefabPath}");
            }

            var currentStage = SceneGameObjectResolver.GetCurrentPrefabStageSafe();
            var alreadyOpen = currentStage != null &&
                              string.Equals(currentStage.assetPath, prefabPath, StringComparison.OrdinalIgnoreCase);

            if (!alreadyOpen)
            {
                PrefabStageUtility.OpenPrefab(prefabPath);
            }

            SceneGameObjectResolver.MarkDirty();
            return CommandResult.Success(request.id, BuildStageState("open", alreadyOpen ? "already_open" : "opened"));
        }

        private CommandResult Close(CommandRequest request)
        {
            var currentStage = SceneGameObjectResolver.GetCurrentPrefabStageSafe();
            if (currentStage == null)
            {
                return CommandResult.Success(request.id, BuildClosedState("close", "already_closed"));
            }

            if (!TryClosePrefabStage())
            {
                return CommandResult.Failure(request.id, "Failed to close Prefab Stage. No supported StageUtility close method was found.");
            }

            SceneGameObjectResolver.MarkDirty();
            var stageAfterClose = SceneGameObjectResolver.GetCurrentPrefabStageSafe();
            return CommandResult.Success(request.id, stageAfterClose == null
                ? BuildClosedState("close", "closed")
                : BuildStageState("close", "still_open"));
        }

        private CommandResult GetState(CommandRequest request)
        {
            var state = BuildStageState("get_state", "ok");
            return CommandResult.Success(request.id, state);
        }

        private CommandResult WaitOpened(CommandRequest request)
        {
            var requestedPrefabPath = request.GetParam<string>("prefabPath", null) ?? request.GetParam<string>("assetPath", null);
            return CommandWaitScheduler.Register(
                request,
                "waiting_prefab_stage",
                string.IsNullOrWhiteSpace(requestedPrefabPath)
                    ? "Waiting for Prefab Stage state"
                    : $"Waiting for Prefab Stage '{requestedPrefabPath}'");
        }

        private object BuildStageState(string action, string result)
        {
            var stage = SceneGameObjectResolver.GetCurrentPrefabStageSafe();
            if (stage == null)
            {
                return BuildClosedState(action, result);
            }

            var prefabContentsRoot = stage.prefabContentsRoot;
            var selectedGameObject = Selection.activeGameObject;
            var selectedEntry = selectedGameObject != null ? SceneGameObjectResolver.GetEntry(selectedGameObject) : null;

            return new
            {
                action = action,
                result = result,
                isOpen = true,
                prefabAssetPath = stage.assetPath,
                prefabName = prefabContentsRoot != null ? prefabContentsRoot.name : GetPrefabAssetName(stage.assetPath),
                stageSceneName = stage.scene.name,
                stageScenePath = stage.scene.path,
                stageSceneHandle = stage.scene.handle,
                prefabContentsRootName = prefabContentsRoot != null ? prefabContentsRoot.name : null,
                rootCount = stage.scene.IsValid() && stage.scene.isLoaded ? stage.scene.rootCount : 0,
                selectionInStage = selectedEntry != null && selectedEntry.IsPrefabStageObject,
                selectionPath = selectedEntry != null && selectedEntry.IsPrefabStageObject ? selectedEntry.Path : null,
                selectionGlobalId = selectedEntry != null && selectedEntry.IsPrefabStageObject ? selectedEntry.GlobalId : null
            };
        }

        private object BuildClosedState(string action, string result)
        {
            return new
            {
                action = action,
                result = result,
                isOpen = false,
                prefabAssetPath = (string)null,
                prefabName = (string)null,
                stageSceneName = (string)null,
                stageScenePath = (string)null,
                stageSceneHandle = -1,
                prefabContentsRootName = (string)null,
                rootCount = 0,
                selectionInStage = false,
                selectionPath = (string)null,
                selectionGlobalId = (string)null
            };
        }

        private string ResolvePrefabPath(CommandRequest request)
        {
            var prefabPath = request.GetParam<string>("prefabPath", null);
            if (string.IsNullOrWhiteSpace(prefabPath))
            {
                prefabPath = request.GetParam<string>("assetPath", null);
            }

            if (!string.IsNullOrWhiteSpace(prefabPath))
            {
                return prefabPath;
            }

            if (Selection.activeObject != null)
            {
                var selectedAssetPath = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (!string.IsNullOrWhiteSpace(selectedAssetPath) &&
                    selectedAssetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                {
                    return selectedAssetPath;
                }
            }

            var activeGameObject = Selection.activeGameObject;
            if (activeGameObject != null)
            {
                var instancePrefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(activeGameObject);
                if (!string.IsNullOrWhiteSpace(instancePrefabPath))
                {
                    return instancePrefabPath;
                }
            }

            return null;
        }

        private bool TryClosePrefabStage()
        {
            var stageUtilityType = System.Type.GetType("UnityEditor.SceneManagement.StageUtility, UnityEditor");
            if (stageUtilityType == null)
            {
                return false;
            }

            var goToMainStage = stageUtilityType.GetMethod("GoToMainStage", BindingFlags.Public | BindingFlags.Static);
            if (goToMainStage != null)
            {
                goToMainStage.Invoke(null, null);
                return true;
            }

            var goBackToPreviousStage = stageUtilityType.GetMethod("GoBackToPreviousStage", BindingFlags.Public | BindingFlags.Static);
            if (goBackToPreviousStage != null)
            {
                goBackToPreviousStage.Invoke(null, null);
                return true;
            }

            return false;
        }

        private string GetPrefabAssetName(string prefabPath)
        {
            return string.IsNullOrWhiteSpace(prefabPath)
                ? null
                : System.IO.Path.GetFileNameWithoutExtension(prefabPath);
        }
    }
}
