using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AIBridge.Editor
{
    /// <summary>
    /// Material and shader authoring helpers.
    /// </summary>
    public class MaterialCommand : ICommand, ICommandMetadataProvider
    {
        public string Type => "material";
        public bool RequiresRefresh => false;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get_materials");

            try
            {
                switch (action.ToLowerInvariant())
                {
                    case "get_materials":
                        return GetMaterials(request);
                    case "assign_material":
                        return AssignMaterial(request);
                    case "set_shader":
                        return SetShader(request);
                    case "get_properties":
                        return GetProperties(request);
                    case "set_property":
                        return SetProperty(request);
                    default:
                        return CommandResult.Failure(request.id, "Unknown action: " + action + ". Supported: get_materials, assign_material, set_shader, get_properties, set_property");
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
                category = "materials",
                supportsAsync = false,
                destructive = true,
                actions = new[]
                {
                    Action("get_materials", "List renderer material slots and material/shader info."),
                    Action("assign_material", "Assign a material asset to a renderer slot.", true),
                    Action("set_shader", "Set a shader on a material asset or renderer material slot.", true),
                    Action("get_properties", "List shader properties on a target material."),
                    Action("set_property", "Set a typed shader property on a target material.", true)
                }
            };
        }

        private CommandResult GetMaterials(CommandRequest request)
        {
            if (!TryResolveMaterialTarget(request, false, out var target, out var error))
            {
                return CommandResult.Failure(request.id, error);
            }

            var materials = target.Renderer != null ? target.Renderer.sharedMaterials : new[] { target.Material };
            var results = new List<object>();
            for (var i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                if (material == null)
                {
                    continue;
                }

                results.Add(DescribeMaterial(material, i));
            }

            return CommandResult.Success(request.id, new
            {
                rendererPath = target.RendererGameObject != null ? SceneGameObjectResolver.GetHierarchyPath(target.RendererGameObject) : null,
                targetScope = target.Scope,
                materials = results,
                count = results.Count
            });
        }

        private CommandResult AssignMaterial(CommandRequest request)
        {
            if (!TryResolveMaterialTarget(request, true, out var target, out var error))
            {
                return CommandResult.Failure(request.id, error);
            }

            var material = ResolveMaterialAsset(request, out error);
            if (material == null)
            {
                return CommandResult.Failure(request.id, error ?? "Material asset not found");
            }

            if (target.Renderer == null)
            {
                return CommandResult.Failure(request.id, "assign_material requires a renderer target");
            }

            Undo.RecordObject(target.Renderer, $"Assign Material {material.name}");
            var materials = target.Scope == "shared" ? target.Renderer.sharedMaterials : target.Renderer.materials;
            materials[target.MaterialIndex] = material;
            if (target.Scope == "shared")
            {
                target.Renderer.sharedMaterials = materials;
            }
            else
            {
                target.Renderer.materials = materials;
            }

            EditorUtility.SetDirty(target.Renderer);
            return CommandResult.Success(request.id, new
            {
                rendererPath = SceneGameObjectResolver.GetHierarchyPath(target.RendererGameObject),
                materialIndex = target.MaterialIndex,
                assignedMaterial = DescribeMaterial(material, target.MaterialIndex),
                targetScope = target.Scope
            });
        }

        private CommandResult SetShader(CommandRequest request)
        {
            if (!TryResolveMaterialTarget(request, true, out var target, out var error))
            {
                return CommandResult.Failure(request.id, error);
            }

            var shader = ResolveShader(request, out error);
            if (shader == null)
            {
                return CommandResult.Failure(request.id, error ?? "Shader not found");
            }

            Undo.RecordObject(target.Material, $"Set Shader {shader.name}");
            target.Material.shader = shader;
            EditorUtility.SetDirty(target.Material);

            return CommandResult.Success(request.id, new
            {
                material = DescribeMaterial(target.Material, target.MaterialIndex),
                shader = shader.name,
                targetScope = target.Scope
            });
        }

        private CommandResult GetProperties(CommandRequest request)
        {
            if (!TryResolveMaterialTarget(request, false, out var target, out var error))
            {
                return CommandResult.Failure(request.id, error);
            }

            var shader = target.Material.shader;
            var includeValues = request.GetParam("includeValues", false);
            var includeHidden = request.GetParam("includeHidden", false);
            var maxProperties = Math.Max(1, request.GetParam("maxProperties", 128));
            var propertyNameFilter = request.GetParam<string>("propertyName", null);
            var results = new List<object>();
            var propertyCount = shader.GetPropertyCount();
            for (var i = 0; i < propertyCount; i++)
            {
                if (results.Count >= maxProperties)
                {
                    break;
                }

                var propertyName = shader.GetPropertyName(i);
                if (!string.IsNullOrWhiteSpace(propertyNameFilter) &&
                    !string.Equals(propertyName, propertyNameFilter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var propertyType = shader.GetPropertyType(i);
                var hidden = shader.GetPropertyFlags(i).HasFlag(ShaderPropertyFlags.HideInInspector);
                if (hidden && !includeHidden)
                {
                    continue;
                }

                results.Add(new Dictionary<string, object>
                {
                    ["name"] = propertyName,
                    ["description"] = SafeGetPropertyDescription(shader, i),
                    ["type"] = propertyType.ToString(),
                    ["hidden"] = hidden
                });

                if (includeValues)
                {
                    ((Dictionary<string, object>)results[results.Count - 1])["value"] = GetMaterialPropertyValue(target.Material, shader, i, propertyName, propertyType);
                }
            }

            return CommandResult.Success(request.id, new
            {
                material = DescribeMaterial(target.Material, target.MaterialIndex),
                properties = results,
                count = results.Count,
                includeValues = includeValues,
                includeHidden = includeHidden,
                propertyName = propertyNameFilter,
                totalPropertyCount = propertyCount,
                truncated = string.IsNullOrWhiteSpace(propertyNameFilter) && results.Count < propertyCount
            });
        }

        private CommandResult SetProperty(CommandRequest request)
        {
            if (!TryResolveMaterialTarget(request, true, out var target, out var error))
            {
                return CommandResult.Failure(request.id, error);
            }

            var propertyName = request.GetParam<string>("propertyName", null);
            if (string.IsNullOrWhiteSpace(propertyName))
            {
                return CommandResult.Failure(request.id, "Missing 'propertyName' parameter");
            }

            if (!target.Material.HasProperty(propertyName))
            {
                return CommandResult.Failure(request.id, $"Material does not expose shader property: {propertyName}");
            }

            var shader = target.Material.shader;
            var propertyIndex = FindPropertyIndex(shader, propertyName);
            if (propertyIndex < 0)
            {
                return CommandResult.Failure(request.id, $"Unable to locate shader property metadata for: {propertyName}");
            }

            var propertyType = shader.GetPropertyType(propertyIndex);
            var assetPath = AssetDatabase.GetAssetPath(target.Material);
            object responseValue = null;
            var isAssetMaterial = !string.IsNullOrWhiteSpace(assetPath);
            var usedSerializedPath = isAssetMaterial &&
                                     TrySetSerializedMaterialProperty(target.Material, propertyName, propertyType, request, out responseValue, out error);

            if (!usedSerializedPath)
            {
                if (isAssetMaterial)
                {
                    return CommandResult.Failure(request.id, error ?? $"Failed to update asset-backed material property safely: {propertyName}");
                }

                Undo.RecordObject(target.Material, $"Set Material Property {propertyName}");
                switch (propertyType)
                {
                    case ShaderPropertyType.Color:
                        responseValue = ReadColor(request, target.Material.GetColor(propertyName));
                        target.Material.SetColor(propertyName, (Color)responseValue);
                        break;
                    case ShaderPropertyType.Vector:
                        responseValue = ReadVector(request, target.Material.GetVector(propertyName));
                        target.Material.SetVector(propertyName, (Vector4)responseValue);
                        break;
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        responseValue = Convert.ToSingle(request.GetParam("value", target.Material.GetFloat(propertyName)));
                        target.Material.SetFloat(propertyName, (float)responseValue);
                        break;
                    case ShaderPropertyType.Texture:
                        var texture = ResolveTexture(request, out error);
                        if (texture == null)
                        {
                            return CommandResult.Failure(request.id, error ?? "Texture asset not found");
                        }

                        responseValue = texture != null ? new { name = texture.name, assetPath = AssetDatabase.GetAssetPath(texture) } : null;
                        target.Material.SetTexture(propertyName, texture);
                        break;
                    default:
                        return CommandResult.Failure(request.id, $"Unsupported shader property type: {propertyType}");
                }
            }

            EditorUtility.SetDirty(target.Material);
            if (isAssetMaterial)
            {
                AssetDatabase.SaveAssetIfDirty(target.Material);
            }

            return CommandResult.Success(request.id, new
            {
                material = DescribeMaterial(target.Material, target.MaterialIndex),
                propertyName = propertyName,
                propertyType = propertyType.ToString(),
                updateMode = usedSerializedPath ? "serialized" : "runtime",
                value = ToJsonSafeMaterialValue(responseValue, propertyType)
            });
        }

        private bool TryResolveMaterialTarget(CommandRequest request, bool requireWritableMaterial, out MaterialTarget target, out string error)
        {
            target = new MaterialTarget();
            error = null;

            var materialAssetPath = request.GetParam<string>("materialAssetPath", null);
            var materialGuid = request.GetParam<string>("materialGuid", null);
            if (!string.IsNullOrWhiteSpace(materialAssetPath) || !string.IsNullOrWhiteSpace(materialGuid))
            {
                target.Material = ResolveMaterialAsset(request, out error);
                if (target.Material == null)
                {
                    return false;
                }

                target.Scope = "asset";
                target.MaterialIndex = 0;
                return true;
            }

            var go = SceneGameObjectResolver.FindByRequest(request) ?? Selection.activeGameObject;
            if (go == null)
            {
                error = "Renderer target not found";
                return false;
            }

            var renderer = go.GetComponent<Renderer>();
            if (renderer == null)
            {
                error = $"GameObject '{go.name}' does not have a Renderer";
                return false;
            }

            var materialIndex = request.GetParam("materialIndex", 0);
            var materials = renderer.sharedMaterials;
            if (materialIndex < 0 || materialIndex >= materials.Length)
            {
                error = $"Material index {materialIndex} is out of range";
                return false;
            }

            target.Renderer = renderer;
            target.RendererGameObject = go;
            target.MaterialIndex = materialIndex;
            target.Scope = request.GetParam<string>("targetScope", "shared")?.ToLowerInvariant() == "instance" ? "instance" : "shared";
            target.Material = target.Scope == "instance" ? renderer.materials[materialIndex] : renderer.sharedMaterials[materialIndex];

            if (requireWritableMaterial && target.Material == null)
            {
                error = $"Renderer material slot {materialIndex} is empty";
                return false;
            }

            return true;
        }

        private Material ResolveMaterialAsset(CommandRequest request, out string error)
        {
            error = null;
            var materialAssetPath = request.GetParam<string>("materialAssetPath", null);
            if (string.IsNullOrWhiteSpace(materialAssetPath))
            {
                var materialGuid = request.GetParam<string>("materialGuid", null);
                if (!string.IsNullOrWhiteSpace(materialGuid))
                {
                    materialAssetPath = AssetDatabase.GUIDToAssetPath(materialGuid);
                }
            }

            if (string.IsNullOrWhiteSpace(materialAssetPath))
            {
                error = "Provide materialAssetPath or materialGuid";
                return null;
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(materialAssetPath);
            if (material == null)
            {
                error = $"Unable to load Material asset: {materialAssetPath}";
            }

            return material;
        }

        private Shader ResolveShader(CommandRequest request, out string error)
        {
            error = null;
            var shaderName = request.GetParam<string>("shaderName", null);
            if (!string.IsNullOrWhiteSpace(shaderName))
            {
                var namedShader = Shader.Find(shaderName);
                if (namedShader != null)
                {
                    return namedShader;
                }
            }

            var shaderAssetPath = request.GetParam<string>("shaderAssetPath", null);
            if (string.IsNullOrWhiteSpace(shaderAssetPath))
            {
                var shaderGuid = request.GetParam<string>("shaderGuid", null);
                if (!string.IsNullOrWhiteSpace(shaderGuid))
                {
                    shaderAssetPath = AssetDatabase.GUIDToAssetPath(shaderGuid);
                }
            }

            if (!string.IsNullOrWhiteSpace(shaderAssetPath))
            {
                var assetShader = AssetDatabase.LoadAssetAtPath<Shader>(shaderAssetPath);
                if (assetShader != null)
                {
                    return assetShader;
                }
            }

            error = "Provide a valid shaderName, shaderAssetPath, or shaderGuid";
            return null;
        }

        private static Texture ResolveTexture(CommandRequest request, out string error)
        {
            error = null;
            var textureAssetPath = request.GetParam<string>("textureAssetPath", null);
            if (string.IsNullOrWhiteSpace(textureAssetPath))
            {
                var textureGuid = request.GetParam<string>("textureGuid", null);
                if (!string.IsNullOrWhiteSpace(textureGuid))
                {
                    textureAssetPath = AssetDatabase.GUIDToAssetPath(textureGuid);
                }
            }

            if (string.IsNullOrWhiteSpace(textureAssetPath))
            {
                error = "Provide textureAssetPath or textureGuid for texture properties";
                return null;
            }

            var texture = AssetDatabase.LoadAssetAtPath<Texture>(textureAssetPath);
            if (texture == null)
            {
                error = $"Unable to load Texture asset: {textureAssetPath}";
            }

            return texture;
        }

        private static int FindPropertyIndex(Shader shader, string propertyName)
        {
            var count = shader.GetPropertyCount();
            for (var i = 0; i < count; i++)
            {
                if (shader.GetPropertyName(i) == propertyName)
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool TrySetSerializedMaterialProperty(Material material, string propertyName, ShaderPropertyType propertyType, CommandRequest request, out object responseValue, out string error)
        {
            responseValue = null;
            error = null;

            var serializedObject = new SerializedObject(material);
            serializedObject.UpdateIfRequiredOrScript();

            switch (propertyType)
            {
                case ShaderPropertyType.Color:
                {
                    var entry = FindSavedPropertyEntry(serializedObject.FindProperty("m_SavedProperties.m_Colors"), propertyName);
                    if (entry == null)
                    {
                        error = $"Serialized color property not found on material asset: {propertyName}";
                        return false;
                    }

                    Undo.RecordObject(material, $"Set Material Property {propertyName}");
                    var color = ReadColor(request, entry.FindPropertyRelative("second").colorValue);
                    entry.FindPropertyRelative("second").colorValue = color;
                    serializedObject.ApplyModifiedProperties();
                    responseValue = color;
                    return true;
                }
                case ShaderPropertyType.Vector:
                {
                    var entry = FindSavedPropertyEntry(serializedObject.FindProperty("m_SavedProperties.m_Colors"), propertyName);
                    if (entry == null)
                    {
                        error = $"Serialized vector property not found on material asset: {propertyName}";
                        return false;
                    }

                    Undo.RecordObject(material, $"Set Material Property {propertyName}");
                    var vector = ReadVector(request, entry.FindPropertyRelative("second").vector4Value);
                    entry.FindPropertyRelative("second").vector4Value = vector;
                    serializedObject.ApplyModifiedProperties();
                    responseValue = vector;
                    return true;
                }
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                {
                    var entry = FindSavedPropertyEntry(serializedObject.FindProperty("m_SavedProperties.m_Floats"), propertyName);
                    if (entry == null)
                    {
                        error = $"Serialized float property not found on material asset: {propertyName}";
                        return false;
                    }

                    Undo.RecordObject(material, $"Set Material Property {propertyName}");
                    var floatValue = Convert.ToSingle(request.GetParam("value", entry.FindPropertyRelative("second").floatValue));
                    entry.FindPropertyRelative("second").floatValue = floatValue;
                    serializedObject.ApplyModifiedProperties();
                    responseValue = floatValue;
                    return true;
                }
                case ShaderPropertyType.Texture:
                {
                    var entry = FindSavedPropertyEntry(serializedObject.FindProperty("m_SavedProperties.m_TexEnvs"), propertyName);
                    if (entry == null)
                    {
                        error = $"Serialized texture property not found on material asset: {propertyName}";
                        return false;
                    }

                    var texture = ResolveTexture(request, out error);
                    if (texture == null)
                    {
                        return false;
                    }

                    Undo.RecordObject(material, $"Set Material Property {propertyName}");
                    entry.FindPropertyRelative("second").FindPropertyRelative("m_Texture").objectReferenceValue = texture;
                    serializedObject.ApplyModifiedProperties();
                    responseValue = texture != null ? new { name = texture.name, assetPath = AssetDatabase.GetAssetPath(texture) } : null;
                    return true;
                }
                default:
                    error = $"Serialized material path does not support property type: {propertyType}";
                    return false;
            }
        }

        private static object ToJsonSafeMaterialValue(object value, ShaderPropertyType propertyType)
        {
            if (value == null)
            {
                return null;
            }

            switch (propertyType)
            {
                case ShaderPropertyType.Color:
                    if (value is Color color)
                    {
                        return new { r = color.r, g = color.g, b = color.b, a = color.a };
                    }
                    break;
                case ShaderPropertyType.Vector:
                    if (value is Vector4 vector)
                    {
                        return new { x = vector.x, y = vector.y, z = vector.z, w = vector.w };
                    }
                    break;
            }

            return value;
        }

        private static SerializedProperty FindSavedPropertyEntry(SerializedProperty arrayProperty, string propertyName)
        {
            if (arrayProperty == null || !arrayProperty.isArray)
            {
                return null;
            }

            for (var i = 0; i < arrayProperty.arraySize; i++)
            {
                var entry = arrayProperty.GetArrayElementAtIndex(i);
                var key = entry.FindPropertyRelative("first");
                if (key != null && string.Equals(key.stringValue, propertyName, StringComparison.Ordinal))
                {
                    return entry;
                }
            }

            return null;
        }

        private static object GetMaterialPropertyValue(Material material, Shader shader, int propertyIndex, string propertyName, ShaderPropertyType propertyType)
        {
            switch (propertyType)
            {
                case ShaderPropertyType.Color:
                {
                    var color = material.GetColor(propertyName);
                    return new { r = color.r, g = color.g, b = color.b, a = color.a };
                }
                case ShaderPropertyType.Vector:
                {
                    var vector = material.GetVector(propertyName);
                    return new { x = vector.x, y = vector.y, z = vector.z, w = vector.w };
                }
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                    return material.GetFloat(propertyName);
                case ShaderPropertyType.Texture:
                    var texture = material.GetTexture(propertyName);
                    return texture != null ? new { name = texture.name, assetPath = AssetDatabase.GetAssetPath(texture) } : null;
                default:
                    return null;
            }
        }

        private static string SafeGetPropertyDescription(Shader shader, int propertyIndex)
        {
            try
            {
                return shader.GetPropertyDescription(propertyIndex);
            }
            catch
            {
                return null;
            }
        }

        private static Color ReadColor(CommandRequest request, Color fallback)
        {
            if (request.HasParam("r") || request.HasParam("g") || request.HasParam("b") || request.HasParam("a"))
            {
                return new Color(
                    request.GetParam("r", fallback.r),
                    request.GetParam("g", fallback.g),
                    request.GetParam("b", fallback.b),
                    request.GetParam("a", fallback.a));
            }

            var colorHex = request.GetParam<string>("colorHex", null);
            if (!string.IsNullOrWhiteSpace(colorHex) && ColorUtility.TryParseHtmlString(colorHex, out var parsedColor))
            {
                return parsedColor;
            }

            return fallback;
        }

        private static Vector4 ReadVector(CommandRequest request, Vector4 fallback)
        {
            return new Vector4(
                request.GetParam("x", fallback.x),
                request.GetParam("y", fallback.y),
                request.GetParam("z", fallback.z),
                request.GetParam("w", fallback.w));
        }

        private static object DescribeMaterial(Material material, int materialIndex)
        {
            return new
            {
                materialIndex = materialIndex,
                name = material.name,
                assetPath = AssetDatabase.GetAssetPath(material),
                shader = material.shader != null ? material.shader.name : null
            };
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

        private sealed class MaterialTarget
        {
            public Renderer Renderer;
            public GameObject RendererGameObject;
            public Material Material;
            public int MaterialIndex;
            public string Scope;
        }
    }
}
