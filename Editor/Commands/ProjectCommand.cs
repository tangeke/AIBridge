using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Read-only project metadata and configuration queries.
    /// Expanded in the second-phase parity pass to cover more UnityMCP-style project surfaces.
    /// </summary>
    public class ProjectCommand : ICommand, ICommandMetadataProvider
    {
        public string Type => "project";
        public bool RequiresRefresh => false;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get_build_settings");

            try
            {
                switch (action.ToLowerInvariant())
                {
                    case "get_project_info":
                        return GetProjectInfo(request);
                    case "get_layers":
                        return GetLayers(request);
                    case "get_tags":
                        return GetTags(request);
                    case "get_sorting_layers":
                        return GetSortingLayers(request);
                    case "get_build_settings":
                        return GetBuildSettings(request);
                    case "get_packages":
                        return GetPackages(request);
                    case "get_player_settings":
                        return GetPlayerSettings(request);
                    case "get_quality_settings":
                        return GetQualitySettings(request);
                    case "get_physics_settings":
                        return GetPhysicsSettings(request);
                    case "get_audio_settings":
                        return GetAudioSettings(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: get_project_info, get_layers, get_tags, get_sorting_layers, get_build_settings, get_packages, get_player_settings, get_quality_settings, get_physics_settings, get_audio_settings");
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
                category = "project",
                supportsAsync = false,
                destructive = false,
                actions = new[]
                {
                    Action("get_project_info", "Get project path, project name, and Unity version."),
                    Action("get_layers", "List defined project layers."),
                    Action("get_tags", "List defined project tags."),
                    Action("get_sorting_layers", "List defined sorting layers."),
                    Action("get_build_settings", "List configured build scenes and related build settings metadata."),
                    Action("get_packages", "Read package dependencies from Packages/manifest.json."),
                    Action("get_player_settings", "Read a compact player-settings snapshot."),
                    Action("get_quality_settings", "Read quality settings and quality levels."),
                    Action("get_physics_settings", "Read key physics settings."),
                    Action("get_audio_settings", "Read key audio settings.")
                }
            };
        }

        private CommandResult GetProjectInfo(CommandRequest request)
        {
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            return CommandResult.Success(request.id, new
            {
                projectName = Path.GetFileName(projectRoot),
                projectRoot = projectRoot,
                dataPath = Application.dataPath,
                unityVersion = Application.unityVersion,
                platform = Application.platform.ToString()
            });
        }

        private CommandResult GetLayers(CommandRequest request)
        {
            return CommandResult.Success(request.id, new
            {
                layers = InternalEditorUtility.layers
            });
        }

        private CommandResult GetTags(CommandRequest request)
        {
            return CommandResult.Success(request.id, new
            {
                tags = InternalEditorUtility.tags
            });
        }

        private CommandResult GetSortingLayers(CommandRequest request)
        {
            var sortingLayers = new List<object>();
            foreach (var layer in SortingLayer.layers)
            {
                sortingLayers.Add(new
                {
                    id = layer.id,
                    name = layer.name,
                    value = layer.value
                });
            }

            return CommandResult.Success(request.id, new
            {
                sortingLayers = sortingLayers
            });
        }

        private CommandResult GetBuildSettings(CommandRequest request)
        {
            var scenes = new List<object>();
            foreach (var scene in EditorBuildSettings.scenes)
            {
                scenes.Add(new
                {
                    path = scene.path,
                    enabled = scene.enabled,
                    guid = AssetDatabase.AssetPathToGUID(scene.path)
                });
            }

            return CommandResult.Success(request.id, new
            {
                activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                activeBuildTargetGroup = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(),
                sceneCount = scenes.Count,
                scenes = scenes
            });
        }

        private CommandResult GetPackages(CommandRequest request)
        {
            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            var manifestPath = Path.Combine(projectRoot ?? string.Empty, "Packages", "manifest.json");
            if (!File.Exists(manifestPath))
            {
                return CommandResult.Failure(request.id, $"Package manifest not found: {manifestPath}");
            }

            var manifestJson = File.ReadAllText(manifestPath);
            var manifest = JObject.Parse(manifestJson);
            var dependencies = manifest["dependencies"] as JObject;
            var packages = new List<object>();
            if (dependencies != null)
            {
                foreach (var property in dependencies.Properties())
                {
                    packages.Add(new
                    {
                        name = property.Name,
                        source = property.Value?.ToString()
                    });
                }
            }

            return CommandResult.Success(request.id, new
            {
                manifestPath = manifestPath,
                packageCount = packages.Count,
                packages = packages
            });
        }

        private CommandResult GetPlayerSettings(CommandRequest request)
        {
            return CommandResult.Success(request.id, new
            {
                companyName = PlayerSettings.companyName,
                productName = PlayerSettings.productName,
                bundleVersion = PlayerSettings.bundleVersion,
                activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                activeBuildTargetGroup = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(),
                applicationIdentifier = PlayerSettings.applicationIdentifier,
                runInBackground = PlayerSettings.runInBackground,
                colorSpace = PlayerSettings.colorSpace.ToString(),
                graphicsJobs = PlayerSettings.graphicsJobs,
                scriptingBackend = PlayerSettings.GetScriptingBackend(EditorUserBuildSettings.selectedBuildTargetGroup).ToString(),
                apiCompatibilityLevel = PlayerSettings.GetApiCompatibilityLevel(EditorUserBuildSettings.selectedBuildTargetGroup).ToString()
            });
        }

        private CommandResult GetQualitySettings(CommandRequest request)
        {
            var qualityNames = QualitySettings.names;
            var qualities = new List<object>();
            for (var i = 0; i < qualityNames.Length; i++)
            {
                qualities.Add(new
                {
                    index = i,
                    name = qualityNames[i],
                    isCurrent = i == QualitySettings.GetQualityLevel()
                });
            }

            return CommandResult.Success(request.id, new
            {
                currentQualityLevel = QualitySettings.GetQualityLevel(),
                masterTextureLimit = QualitySettings.globalTextureMipmapLimit,
                anisotropicFiltering = QualitySettings.anisotropicFiltering.ToString(),
                antiAliasing = QualitySettings.antiAliasing,
                vSyncCount = QualitySettings.vSyncCount,
                qualities = qualities
            });
        }

        private CommandResult GetPhysicsSettings(CommandRequest request)
        {
            return CommandResult.Success(request.id, new
            {
                gravity = Physics.gravity,
                defaultSolverIterations = Physics.defaultSolverIterations,
                defaultSolverVelocityIterations = Physics.defaultSolverVelocityIterations,
                simulationMode = Physics.simulationMode.ToString(),
                queriesHitBackfaces = Physics.queriesHitBackfaces,
                queriesHitTriggers = Physics.queriesHitTriggers
            });
        }

        private CommandResult GetAudioSettings(CommandRequest request)
        {
            var configuration = AudioSettings.GetConfiguration();
            return CommandResult.Success(request.id, new
            {
                volume = AudioListener.volume,
                pause = AudioListener.pause,
                speakerMode = AudioSettings.speakerMode.ToString(),
                outputSampleRate = AudioSettings.outputSampleRate,
                dspTime = AudioSettings.dspTime,
                dspBufferSize = configuration.dspBufferSize,
                numRealVoices = configuration.numRealVoices,
                numVirtualVoices = configuration.numVirtualVoices
            });
        }

        private static CommandActionMetadata Action(string name, string description)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description
            };
        }
    }
}
