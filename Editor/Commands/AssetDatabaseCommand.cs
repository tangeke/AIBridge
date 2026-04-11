using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Asset database operations: find, import, refresh, search
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class AssetDatabaseCommand : ICommand, IRefreshAwareCommand, ICommandMetadataProvider
    {
        public string Type => "asset";
        public bool RequiresRefresh => false;

        /// <summary>
        /// Predefined search mode filters
        /// </summary>
        private static readonly Dictionary<string, string> SearchModeFilters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "all", "" },
            { "prefab", "t:Prefab" },
            { "scene", "t:Scene" },
            { "script", "t:Script" },
            { "texture", "t:Texture" },
            { "material", "t:Material" },
            { "audio", "t:AudioClip" },
            { "animation", "t:AnimationClip" },
            { "shader", "t:Shader" },
            { "font", "t:Font" },
            { "model", "t:Model" },
            { "so", "t:ScriptableObject" }
        };

        private static readonly Dictionary<string, string> ResolveTypeFilterAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "prefab", "Prefab" },
            { "scene", "Scene" },
            { "script", "Script" },
            { "texture", "Texture" },
            { "texture2d", "Texture2D" },
            { "material", "Material" },
            { "audioclip", "AudioClip" },
            { "audio", "AudioClip" },
            { "animation", "AnimationClip" },
            { "shader", "Shader" },
            { "font", "Font" },
            { "model", "Model" },
            { "scriptableobject", "ScriptableObject" },
            { "so", "ScriptableObject" },
            { "sprite", "Sprite" }
        };

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "find");

            try
            {
                switch (action.ToLower())
                {
                    case "find":
                        return FindAssets(request);
                    case "search":
                        return SearchAssets(request);
                    case "import":
                        return ImportAsset(request);
                    case "refresh":
                        return RefreshAssets(request);
                    case "get_path":
                        return GetAssetPath(request);
                    case "get_guid":
                        return GetAssetGuid(request);
                    case "load":
                        return LoadAsset(request);
                    case "get_info":
                        return GetAssetInfo(request);
                    case "dependencies":
                        return GetDependencies(request);
                    case "create_folder":
                        return CreateFolder(request);
                    case "exists":
                        return AssetExists(request);
                    case "move":
                        return MoveAsset(request);
                    case "copy":
                        return CopyAsset(request);
                    case "delete":
                        return DeleteAsset(request);
                    case "resolve":
                        return ResolveAssets(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: find, search, import, refresh, get_path, get_guid, load, get_info, dependencies, create_folder, exists, move, copy, delete, resolve");
                }
            }
            catch (Exception ex)
            {
                return CommandResult.FromException(request.id, ex);
            }
        }

        public bool ShouldRefresh(CommandRequest request)
        {
            return false;
        }

        public CommandMetadata GetMetadata()
        {
            return new CommandMetadata
            {
                category = "assets",
                supportsAsync = false,
                destructive = true,
                actions = new[]
                {
                    Action("find", "Find assets using a Unity filter.", false, false, Param("filter", "Unity search filter", true), Param("searchInFolders", "Comma-separated folders", false), Param("maxResults", "Maximum number of returned results", false, "100")),
                    Action("search", "Search assets using a predefined mode or custom filter.", false, false, Param("mode", "Search mode", false, "all"), Param("filter", "Custom Unity filter", false), Param("keyword", "Optional keyword", false)),
                    Action("import", "Reimport an asset path.", false, false, Param("assetPath", "Asset path to import", true), Param("forceUpdate", "Force update during import", false, "false")),
                    Action("refresh", "Refresh the asset database.", false, false, Param("forceUpdate", "Force update all assets", false, "false")),
                    Action("get_path", "Resolve an asset path from a GUID.", false, false, Param("guid", "Asset GUID", true)),
                    Action("get_guid", "Resolve a GUID from an asset path.", false, false, Param("assetPath", "Asset path", true)),
                    Action("load", "Load the main asset at a path.", false, false, Param("assetPath", "Asset path", true)),
                    Action("get_info", "Get asset metadata and optional dependencies.", false, false, Param("assetPath", "Asset path", false), Param("guid", "Asset GUID", false)),
                    Action("dependencies", "List asset dependencies.", false, false, Param("assetPath", "Asset path", false), Param("guid", "Asset GUID", false), Param("recursive", "Include transitive dependencies", false, "true")),
                    Action("create_folder", "Create a folder under a valid parent folder.", false, true, Param("parentFolder", "Parent folder path", true), Param("folderName", "Folder name", true)),
                    Action("exists", "Check whether an asset exists by path or GUID.", false, false, Param("assetPath", "Asset path", false), Param("guid", "Asset GUID", false)),
                    Action("resolve", "Resolve assets exactly by name, type, or both; optionally scoped to Resources folders for assignment workflows.", false, false,
                        Param("name", "Exact asset base name", false),
                        Param("typeName", "Exact asset type or alias such as Prefab, Material, ScriptableObject, Sprite", false),
                        Param("scope", "Search scope: all or resources", false, "all"),
                        Param("searchInFolders", "Comma-separated folders to search in", false),
                        Param("requireSingle", "Fail if the query resolves to zero or multiple matches", false, "false"),
                        Param("maxResults", "Maximum number of results to return", false, "50")),
                    Action("move", "Move an asset to another asset path.", false, true, Param("assetPath", "Source asset path", false), Param("guid", "Source asset GUID", false), Param("destinationAssetPath", "Destination asset path", true), Param("dryRun", "Return the planned action without mutating", false, "false")),
                    Action("copy", "Copy an asset to another asset path.", false, true, Param("assetPath", "Source asset path", false), Param("guid", "Source asset GUID", false), Param("destinationAssetPath", "Destination asset path", true), Param("overwrite", "Overwrite destination if it exists", false, "false"), Param("dryRun", "Return the planned action without mutating", false, "false")),
                    Action("delete", "Delete an asset by path or GUID.", false, true, Param("assetPath", "Asset path", false), Param("guid", "Asset GUID", false), Param("dryRun", "Return the planned action without mutating", false, "false"))
                }
            };
        }

        private CommandResult ResolveAssets(CommandRequest request)
        {
            var name = request.GetParam<string>("name", null);
            var typeName = request.GetParam<string>("typeName", null);
            var scope = request.GetParam("scope", "all");
            var searchInFolders = request.GetParam<string>("searchInFolders", null);
            var requireSingle = request.GetParam("requireSingle", false);
            var maxResults = Math.Max(1, request.GetParam("maxResults", 50));

            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(typeName))
            {
                return CommandResult.Failure(request.id, "asset resolve requires 'name', 'typeName', or both");
            }

            var filterParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                filterParts.Add("t:" + NormalizeResolveTypeFilter(typeName));
            }
            if (!string.IsNullOrWhiteSpace(name))
            {
                filterParts.Add(name);
            }

            var filter = string.Join(" ", filterParts).Trim();
            var folders = ParseSearchFolders(searchInFolders);
            var guids = folders != null && folders.Length > 0
                ? AssetDatabase.FindAssets(filter, folders)
                : AssetDatabase.FindAssets(filter);

            if (guids.Length == 0 && !string.IsNullOrWhiteSpace(typeName))
            {
                var fallbackFilter = string.IsNullOrWhiteSpace(name) ? string.Empty : name;
                guids = folders != null && folders.Length > 0
                    ? AssetDatabase.FindAssets(fallbackFilter, folders)
                    : AssetDatabase.FindAssets(fallbackFilter);
            }

            if (guids.Length == 0 && !string.IsNullOrWhiteSpace(name))
            {
                guids = FindCandidateGuidsByExactAssetName(name, folders, scope);
            }

            var results = new List<object>();
            foreach (var guid in guids)
            {
                if (results.Count >= maxResults)
                {
                    break;
                }

                var assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrWhiteSpace(assetPath))
                {
                    continue;
                }

                if (string.Equals(scope, "resources", StringComparison.OrdinalIgnoreCase) && !TryGetResourcePath(assetPath, out var resourcePath))
                {
                    continue;
                }

                var assetType = AssetDatabase.GetMainAssetTypeAtPath(assetPath);
                var assetName = Path.GetFileNameWithoutExtension(assetPath);
                var resolvedName = assetName;
                var resolvedType = assetType?.Name ?? "Unknown";

                if (!TryMatchResolvedAsset(assetPath, assetType, name, typeName, out resolvedName, out resolvedType))
                {
                    continue;
                }

                results.Add(new
                {
                    guid = guid,
                    assetPath = assetPath,
                    name = resolvedName,
                    type = resolvedType,
                    resourcePath = TryGetResourcePath(assetPath, out var resolvedResourcePath) ? resolvedResourcePath : null
                });
            }

            if (requireSingle && results.Count != 1)
            {
                return CommandResult.Failure(request.id, $"asset resolve expected exactly one match but found {results.Count}");
            }

            return CommandResult.Success(request.id, new
            {
                name = name,
                typeName = typeName,
                scope = scope,
                filter = filter,
                count = results.Count,
                matches = results
            });
        }

        private CommandResult FindAssets(CommandRequest request)
        {
            var filter = request.GetParam("filter", "");
            var searchInFolders = request.GetParam<string>("searchInFolders", null);
            var maxResults = request.GetParam("maxResults", 100);

            string[] guids;
            if (!string.IsNullOrEmpty(searchInFolders))
            {
                var folders = searchInFolders.Split(',');
                guids = AssetDatabase.FindAssets(filter, folders);
            }
            else
            {
                guids = AssetDatabase.FindAssets(filter);
            }

            var results = new List<AssetInfo>();
            var count = Math.Min(guids.Length, maxResults);

            for (var i = 0; i < count; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var assetType = AssetDatabase.GetMainAssetTypeAtPath(path);

                results.Add(new AssetInfo
                {
                    guid = guids[i],
                    path = path,
                    type = assetType?.Name ?? "Unknown"
                });
            }

            return CommandResult.Success(request.id, new
            {
                assets = results,
                totalFound = guids.Length,
                returned = count
            });
        }

        /// <summary>
        /// Search assets with predefined modes (simplified wrapper for FindAssets)
        /// </summary>
        private CommandResult SearchAssets(CommandRequest request)
        {
            var mode = request.GetParam("mode", "all");
            var customFilter = request.GetParam<string>("filter", null);
            var keyword = request.GetParam<string>("keyword", null);
            var searchInFolders = request.GetParam<string>("searchInFolders", null);
            var maxResults = request.GetParam("maxResults", 100);

            // Determine the filter to use
            string filter;
            if (!string.IsNullOrEmpty(customFilter))
            {
                // Custom filter overrides mode
                filter = customFilter;
            }
            else if (SearchModeFilters.TryGetValue(mode, out var modeFilter))
            {
                filter = modeFilter;
            }
            else
            {
                // Return available modes if invalid mode specified
                var availableModes = string.Join(", ", SearchModeFilters.Keys);
                return CommandResult.Failure(request.id, $"Unknown mode: {mode}. Available modes: {availableModes}");
            }

            // Append keyword to filter if provided
            if (!string.IsNullOrEmpty(keyword))
            {
                filter = string.IsNullOrEmpty(filter) ? keyword : $"{filter} {keyword}";
            }

            // Execute search
            string[] guids;
            if (!string.IsNullOrEmpty(searchInFolders))
            {
                var folders = searchInFolders.Split(',');
                for (var i = 0; i < folders.Length; i++)
                {
                    folders[i] = folders[i].Trim();
                }
                guids = AssetDatabase.FindAssets(filter, folders);
            }
            else
            {
                guids = AssetDatabase.FindAssets(filter);
            }

            var results = new List<SearchAssetInfo>();
            var count = Math.Min(guids.Length, maxResults);

            for (var i = 0; i < count; i++)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var assetType = AssetDatabase.GetMainAssetTypeAtPath(path);
                var assetName = System.IO.Path.GetFileNameWithoutExtension(path);

                results.Add(new SearchAssetInfo
                {
                    guid = guids[i],
                    path = path,
                    name = assetName,
                    type = assetType?.Name ?? "Unknown"
                });
            }

            return CommandResult.Success(request.id, new
            {
                assets = results,
                mode = mode,
                filter = filter,
                totalFound = guids.Length,
                returned = count
            });
        }

        private CommandResult ImportAsset(CommandRequest request)
        {
            var assetPath = request.GetParam<string>("assetPath");
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Missing 'assetPath' parameter");
            }

            var options = request.GetParam("forceUpdate", false)
                ? ImportAssetOptions.ForceUpdate
                : ImportAssetOptions.Default;

            AssetDatabase.ImportAsset(assetPath, options);

            return CommandResult.Success(request.id, new
            {
                assetPath = assetPath,
                imported = true
            });
        }

        private CommandResult RefreshAssets(CommandRequest request)
        {
            var options = request.GetParam("forceUpdate", false)
                ? ImportAssetOptions.ForceUpdate
                : ImportAssetOptions.Default;

            AssetDatabase.Refresh(options);

            return CommandResult.Success(request.id, new
            {
                refreshed = true
            });
        }

        private CommandResult GetAssetPath(CommandRequest request)
        {
            var guid = request.GetParam<string>("guid");
            if (string.IsNullOrEmpty(guid))
            {
                return CommandResult.Failure(request.id, "Missing 'guid' parameter");
            }

            var path = AssetDatabase.GUIDToAssetPath(guid);

            return CommandResult.Success(request.id, new
            {
                guid = guid,
                path = path,
                exists = !string.IsNullOrEmpty(path)
            });
        }

        private CommandResult GetAssetGuid(CommandRequest request)
        {
            var assetPath = request.GetParam<string>("assetPath");
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Missing 'assetPath' parameter");
            }

            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            return CommandResult.Success(request.id, new
            {
                assetPath = assetPath,
                guid = guid,
                exists = !string.IsNullOrEmpty(guid)
            });
        }

        private CommandResult LoadAsset(CommandRequest request)
        {
            var assetPath = request.GetParam<string>("assetPath");
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Missing 'assetPath' parameter");
            }

            var asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (asset == null)
            {
                return CommandResult.Failure(request.id, $"Asset not found at path: {assetPath}");
            }

            return CommandResult.Success(request.id, new
            {
                name = asset.name,
                path = assetPath,
                type = asset.GetType().Name,
                instanceId = asset.GetInstanceID()
            });
        }

        private CommandResult GetAssetInfo(CommandRequest request)
        {
            var assetPath = ResolveAssetPath(request);
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Provide 'assetPath' or 'guid'");
            }

            var asset = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (asset == null)
            {
                return CommandResult.Failure(request.id, $"Asset not found at path: {assetPath}");
            }

            var includeDependencies = request.GetParam("includeDependencies", false);
            var dependencies = includeDependencies
                ? AssetDatabase.GetDependencies(assetPath, true)
                : Array.Empty<string>();
            var labels = AssetDatabase.GetLabels(asset);
            var subAssets = AssetDatabase.LoadAllAssetRepresentationsAtPath(assetPath);

            return CommandResult.Success(request.id, new
            {
                guid = AssetDatabase.AssetPathToGUID(assetPath),
                path = assetPath,
                name = asset.name,
                type = asset.GetType().Name,
                isMainAsset = AssetDatabase.IsMainAsset(asset),
                isSubAsset = AssetDatabase.IsSubAsset(asset),
                labels = labels,
                subAssetCount = subAssets.Length,
                dependencyCount = dependencies.Length,
                dependencies = dependencies
            });
        }

        private CommandResult GetDependencies(CommandRequest request)
        {
            var assetPath = ResolveAssetPath(request);
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Provide 'assetPath' or 'guid'");
            }

            var recursive = request.GetParam("recursive", true);
            var dependencies = AssetDatabase.GetDependencies(assetPath, recursive);
            var results = new List<object>();

            foreach (var dependency in dependencies)
            {
                results.Add(new
                {
                    path = dependency,
                    guid = AssetDatabase.AssetPathToGUID(dependency),
                    type = AssetDatabase.GetMainAssetTypeAtPath(dependency)?.Name ?? "Unknown"
                });
            }

            return CommandResult.Success(request.id, new
            {
                assetPath = assetPath,
                recursive = recursive,
                count = results.Count,
                dependencies = results
            });
        }

        private CommandResult CreateFolder(CommandRequest request)
        {
            var parentFolder = request.GetParam<string>("parentFolder");
            var folderName = request.GetParam<string>("folderName");
            if (string.IsNullOrEmpty(parentFolder) || string.IsNullOrEmpty(folderName))
            {
                return CommandResult.Failure(request.id, "Missing 'parentFolder' or 'folderName' parameter");
            }

            if (!AssetDatabase.IsValidFolder(parentFolder))
            {
                return CommandResult.Failure(request.id, $"Invalid parent folder: {parentFolder}");
            }

            var guid = AssetDatabase.CreateFolder(parentFolder, folderName);
            var folderPath = AssetDatabase.GUIDToAssetPath(guid);

            return CommandResult.Success(request.id, new
            {
                guid = guid,
                path = folderPath,
                created = !string.IsNullOrEmpty(folderPath)
            });
        }

        private CommandResult AssetExists(CommandRequest request)
        {
            var assetPath = ResolveAssetPath(request);
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Provide 'assetPath' or 'guid'");
            }

            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            return CommandResult.Success(request.id, new
            {
                assetPath = assetPath,
                guid = guid,
                exists = !string.IsNullOrEmpty(guid)
            });
        }

        private CommandResult MoveAsset(CommandRequest request)
        {
            var assetPath = ResolveAssetPath(request);
            var destinationAssetPath = request.GetParam<string>("destinationAssetPath");
            if (string.IsNullOrEmpty(assetPath) || string.IsNullOrEmpty(destinationAssetPath))
            {
                return CommandResult.Failure(request.id, "Provide source 'assetPath'/'guid' and 'destinationAssetPath'");
            }

            if (string.Equals(assetPath, destinationAssetPath, StringComparison.OrdinalIgnoreCase))
            {
                return CommandResult.Failure(request.id, "Source and destination asset paths must be different");
            }

            EnsureParentFolderExists(destinationAssetPath, request.id);
            if (request.GetParam("dryRun", false))
            {
                return CommandResult.Success(request.id, new
                {
                    sourceAssetPath = assetPath,
                    destinationAssetPath = destinationAssetPath,
                    moved = false,
                    dryRun = true
                });
            }

            var moveError = AssetDatabase.MoveAsset(assetPath, destinationAssetPath);
            if (!string.IsNullOrEmpty(moveError))
            {
                return CommandResult.Failure(request.id, moveError);
            }

            return CommandResult.Success(request.id, new
            {
                sourceAssetPath = assetPath,
                destinationAssetPath = destinationAssetPath,
                moved = true,
                guid = AssetDatabase.AssetPathToGUID(destinationAssetPath)
            });
        }

        private CommandResult CopyAsset(CommandRequest request)
        {
            var assetPath = ResolveAssetPath(request);
            var destinationAssetPath = request.GetParam<string>("destinationAssetPath");
            if (string.IsNullOrEmpty(assetPath) || string.IsNullOrEmpty(destinationAssetPath))
            {
                return CommandResult.Failure(request.id, "Provide source 'assetPath'/'guid' and 'destinationAssetPath'");
            }

            if (string.Equals(assetPath, destinationAssetPath, StringComparison.OrdinalIgnoreCase))
            {
                return CommandResult.Failure(request.id, "Source and destination asset paths must be different");
            }

            EnsureParentFolderExists(destinationAssetPath, request.id);
            var overwrite = request.GetParam("overwrite", false);
            if (request.GetParam("dryRun", false))
            {
                return CommandResult.Success(request.id, new
                {
                    sourceAssetPath = assetPath,
                    destinationAssetPath = destinationAssetPath,
                    copied = false,
                    overwrite = overwrite,
                    dryRun = true
                });
            }

            if (!overwrite && AssetDatabase.LoadMainAssetAtPath(destinationAssetPath) != null)
            {
                return CommandResult.Failure(request.id, $"Destination asset already exists: {destinationAssetPath}");
            }

            if (overwrite && AssetDatabase.LoadMainAssetAtPath(destinationAssetPath) != null && !AssetDatabase.DeleteAsset(destinationAssetPath))
            {
                return CommandResult.Failure(request.id, $"Failed to overwrite existing asset at: {destinationAssetPath}");
            }

            if (!AssetDatabase.CopyAsset(assetPath, destinationAssetPath))
            {
                return CommandResult.Failure(request.id, $"Failed to copy asset from '{assetPath}' to '{destinationAssetPath}'");
            }

            return CommandResult.Success(request.id, new
            {
                sourceAssetPath = assetPath,
                destinationAssetPath = destinationAssetPath,
                copied = true,
                guid = AssetDatabase.AssetPathToGUID(destinationAssetPath)
            });
        }

        private CommandResult DeleteAsset(CommandRequest request)
        {
            var assetPath = ResolveAssetPath(request);
            if (string.IsNullOrEmpty(assetPath))
            {
                return CommandResult.Failure(request.id, "Provide 'assetPath' or 'guid'");
            }

            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (request.GetParam("dryRun", false))
            {
                return CommandResult.Success(request.id, new
                {
                    assetPath = assetPath,
                    guid = guid,
                    deleted = false,
                    dryRun = true
                });
            }

            if (!AssetDatabase.DeleteAsset(assetPath))
            {
                return CommandResult.Failure(request.id, $"Failed to delete asset: {assetPath}");
            }

            return CommandResult.Success(request.id, new
            {
                assetPath = assetPath,
                guid = guid,
                deleted = true
            });
        }

        private string ResolveAssetPath(CommandRequest request)
        {
            var assetPath = request.GetParam<string>("assetPath", null);
            if (!string.IsNullOrEmpty(assetPath))
            {
                return assetPath;
            }

            var guid = request.GetParam<string>("guid", null);
            return string.IsNullOrEmpty(guid) ? null : AssetDatabase.GUIDToAssetPath(guid);
        }

        private static string[] ParseSearchFolders(string searchInFolders)
        {
            if (string.IsNullOrWhiteSpace(searchInFolders))
            {
                return null;
            }

            var folders = searchInFolders.Split(',');
            for (var i = 0; i < folders.Length; i++)
            {
                folders[i] = folders[i].Trim();
            }

            return folders;
        }

        private static string NormalizeResolveTypeFilter(string typeName)
        {
            return ResolveTypeFilterAliases.TryGetValue(typeName, out var alias)
                ? alias
                : typeName;
        }

        private static bool MatchesTypeName(Type assetType, string requestedTypeName, string assetPath)
        {
            if (assetType == null)
            {
                return false;
            }

            var normalized = NormalizeResolveTypeFilter(requestedTypeName);
            if (string.Equals(assetType.Name, normalized, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(assetType.FullName, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(normalized, "Prefab", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(Path.GetExtension(assetPath), ".prefab", StringComparison.OrdinalIgnoreCase);
            }

            if (string.Equals(normalized, "Scene", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(Path.GetExtension(assetPath), ".unity", StringComparison.OrdinalIgnoreCase);
            }

            if (string.Equals(normalized, "Model", StringComparison.OrdinalIgnoreCase))
            {
                var extension = Path.GetExtension(assetPath);
                return string.Equals(extension, ".fbx", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(extension, ".obj", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        private static bool TryMatchResolvedAsset(string assetPath, Type mainAssetType, string requestedName, string requestedTypeName, out string resolvedName, out string resolvedType)
        {
            resolvedName = Path.GetFileNameWithoutExtension(assetPath);
            resolvedType = mainAssetType?.Name ?? "Unknown";

            var nameMatchesMain = string.IsNullOrWhiteSpace(requestedName) || string.Equals(resolvedName, requestedName, StringComparison.OrdinalIgnoreCase);
            var typeMatchesMain = string.IsNullOrWhiteSpace(requestedTypeName) || MatchesTypeName(mainAssetType, requestedTypeName, assetPath);
            if (nameMatchesMain && typeMatchesMain)
            {
                return true;
            }

            var subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            foreach (var subAsset in subAssets)
            {
                if (subAsset == null)
                {
                    continue;
                }

                var subName = subAsset.name;
                var subType = subAsset.GetType();
                var nameMatches = string.IsNullOrWhiteSpace(requestedName) || string.Equals(subName, requestedName, StringComparison.OrdinalIgnoreCase);
                var typeMatches = string.IsNullOrWhiteSpace(requestedTypeName) || MatchesTypeName(subType, requestedTypeName, assetPath);
                if (nameMatches && typeMatches)
                {
                    resolvedName = subName;
                    resolvedType = subType.Name;
                    return true;
                }
            }

            if (!string.IsNullOrWhiteSpace(requestedTypeName) && TryLoadTypedAsset(assetPath, NormalizeResolveTypeFilter(requestedTypeName), out var typedAsset))
            {
                var typedName = typedAsset.name;
                if (string.IsNullOrWhiteSpace(requestedName) || string.Equals(typedName, requestedName, StringComparison.OrdinalIgnoreCase) || string.Equals(resolvedName, requestedName, StringComparison.OrdinalIgnoreCase))
                {
                    resolvedName = typedName;
                    resolvedType = typedAsset.GetType().Name;
                    return true;
                }
            }

            return false;
        }

        private static bool TryLoadTypedAsset(string assetPath, string normalizedTypeName, out UnityEngine.Object asset)
        {
            asset = null;
            switch (normalizedTypeName)
            {
                case "Sprite":
                    asset = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                    return asset != null;
                case "Material":
                    asset = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                    return asset != null;
                case "Shader":
                    asset = AssetDatabase.LoadAssetAtPath<Shader>(assetPath);
                    return asset != null;
                case "AudioClip":
                    asset = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                    return asset != null;
                case "AnimationClip":
                    asset = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
                    return asset != null;
                case "Font":
                    asset = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
                    return asset != null;
                case "Scene":
                    asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(assetPath);
                    return asset != null;
                case "Prefab":
                case "GameObject":
                    asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                    return asset != null;
                default:
                    return false;
            }
        }

        private static bool TryGetResourcePath(string assetPath, out string resourcePath)
        {
            resourcePath = null;
            var normalized = assetPath.Replace('\\', '/');
            var marker = "/Resources/";
            var index = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return false;
            }

            var relative = normalized.Substring(index + marker.Length);
            resourcePath = Path.ChangeExtension(relative, null)?.Replace('\\', '/');
            return !string.IsNullOrWhiteSpace(resourcePath);
        }

        private static string[] FindCandidateGuidsByExactAssetName(string exactName, string[] folders, string scope)
        {
            var results = new List<string>();
            var allAssetPaths = AssetDatabase.GetAllAssetPaths();
            foreach (var assetPath in allAssetPaths)
            {
                if (!assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (string.Equals(scope, "resources", StringComparison.OrdinalIgnoreCase) && !TryGetResourcePath(assetPath, out _))
                {
                    continue;
                }

                if (folders != null && folders.Length > 0)
                {
                    var inFolderScope = false;
                    for (var i = 0; i < folders.Length; i++)
                    {
                        var folder = folders[i];
                        if (!string.IsNullOrWhiteSpace(folder) && assetPath.StartsWith(folder.Trim().TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase))
                        {
                            inFolderScope = true;
                            break;
                        }
                    }

                    if (!inFolderScope)
                    {
                        continue;
                    }
                }

                if (!string.Equals(Path.GetFileNameWithoutExtension(assetPath), exactName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var guid = AssetDatabase.AssetPathToGUID(assetPath);
                if (!string.IsNullOrWhiteSpace(guid))
                {
                    results.Add(guid);
                }
            }

            return results.ToArray();
        }

        private static void EnsureParentFolderExists(string assetPath, string requestId)
        {
            var parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent) || !AssetDatabase.IsValidFolder(parent))
            {
                throw new InvalidOperationException($"Parent folder does not exist for destination asset path: {assetPath}");
            }
        }

        private static CommandActionMetadata Action(string name, string description, bool isAsync = false, bool destructive = false, params CommandParameterMetadata[] parameters)
        {
            return new CommandActionMetadata
            {
                name = name,
                description = description,
                isAsync = isAsync,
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
        private class AssetInfo
        {
            public string guid;
            public string path;
            public string type;
        }

        [Serializable]
        private class SearchAssetInfo
        {
            public string guid;
            public string path;
            public string name;
            public string type;
        }
    }
}
