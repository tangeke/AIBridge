using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Inspector operations: get_properties, set_property, get_components
    /// Supports multiple sub-commands via "action" parameter
    /// </summary>
    public class InspectorCommand : ICommand, IRefreshAwareCommand, ICommandMetadataProvider
    {
        public string Type => "inspector";
        public bool RequiresRefresh => false;

        public bool ShouldRefresh(CommandRequest request)
        {
            return false;
        }

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get_components");

            try
            {
                switch (action.ToLower())
                {
                    case "get_components":
                        return GetComponents(request);
                    case "get_properties":
                        return GetProperties(request);
                    case "set_property":
                        return SetProperty(request);
                    case "add_component":
                        return AddComponent(request);
                    case "ensure_component":
                        return EnsureComponent(request);
                    case "remove_component":
                        return RemoveComponent(request);
                    case "set_properties":
                        return SetProperties(request);
                    case "set_component_enabled":
                        return SetComponentEnabled(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: get_components, get_properties, set_property, set_properties, add_component, ensure_component, remove_component, set_component_enabled");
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
                category = "components",
                supportsAsync = false,
                destructive = true,
                actions = new[]
                {
                    Action("get_components", "List components on a target GameObject."),
                    Action("get_properties", "Read serialized properties from a target component."),
                    Action("set_property", "Set a single serialized property on a component.", true),
                    Action("set_properties", "Set multiple serialized properties on a component in one call.", true,
                        Param("properties", "Object map of propertyName to value", true)),
                    Action("add_component", "Add a component by type name.", true, Param("typeName", "Component type name", true)),
                    Action("ensure_component", "Add a component only if it does not already exist.", true, Param("typeName", "Component type name", true)),
                    Action("remove_component", "Remove a component from a GameObject.", true),
                    Action("set_component_enabled", "Enable or disable a Behaviour component.", true,
                        Param("enabled", "Target enabled state", true))
                }
            };
        }

        private CommandResult GetComponents(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var components = new List<ComponentInfo>();
            var allComponents = go.GetComponents<Component>();

            for (var i = 0; i < allComponents.Length; i++)
            {
                var comp = allComponents[i];
                if (comp == null) continue;

                var info = new ComponentInfo
                {
                    index = i,
                    typeName = comp.GetType().Name,
                    fullTypeName = comp.GetType().FullName,
                    instanceId = comp.GetInstanceID()
                };

                // Check if it's enabled (for Behaviour types)
                if (comp is Behaviour behaviour)
                {
                    info.enabled = behaviour.enabled;
                }

                components.Add(info);
            }

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                path = SceneGameObjectResolver.GetHierarchyPath(go),
                instanceId = go.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(go),
                components = components,
                count = components.Count
            });
        }

        private CommandResult GetProperties(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var componentName = request.GetParam<string>("componentName", null);
            var componentIndex = request.GetParam("componentIndex", -1);

            var component = ResolveTargetComponent(go, componentName, componentIndex);

            if (component == null)
            {
                return CommandResult.Failure(request.id, "Component not found. Provide 'componentName' or 'componentIndex'");
            }

            var properties = new List<PropertyInfo>();
            var so = new SerializedObject(component);
            so.UpdateIfRequiredOrScript();
            var iterator = so.GetIterator();
            var enterChildren = true;

            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = false;

                var propInfo = new PropertyInfo
                {
                    name = iterator.name,
                    displayName = iterator.displayName,
                    propertyType = iterator.propertyType.ToString(),
                    editable = iterator.editable,
                    isExpanded = iterator.isExpanded,
                    hasChildren = iterator.hasChildren,
                    depth = iterator.depth
                };

                // Get value based on type
                propInfo.value = GetPropertyValue(iterator);

                properties.Add(propInfo);
            }

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                path = SceneGameObjectResolver.GetHierarchyPath(go),
                instanceId = go.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(go),
                componentName = component.GetType().Name,
                properties = properties
            });
        }

        private CommandResult SetProperty(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var componentName = request.GetParam<string>("componentName", null);
            var componentIndex = request.GetParam("componentIndex", -1);
            var propertyName = request.GetParam<string>("propertyName");

            if (string.IsNullOrEmpty(propertyName))
            {
                return CommandResult.Failure(request.id, "Missing 'propertyName' parameter");
            }

            var component = ResolveTargetComponent(go, componentName, componentIndex);

            if (component == null)
            {
                return CommandResult.Failure(request.id, "Component not found");
            }

            var so = new SerializedObject(component);
            so.UpdateIfRequiredOrScript();
            var prop = so.FindProperty(propertyName);

            if (prop == null)
            {
                return CommandResult.Failure(request.id, $"Property not found: {propertyName}");
            }

            Undo.RecordObject(component, $"Set Property {propertyName}");

            var success = false;
            string error = null;

            if (prop.propertyType == SerializedPropertyType.ObjectReference)
            {
                success = TrySetObjectReferenceProperty(request, component, prop, out error);
            }
            else
            {
                var value = request.GetParam<object>("value", null);
                if (value == null)
                {
                    return CommandResult.Failure(request.id, "Missing 'value' parameter");
                }

                success = SetPropertyValue(prop, value);
            }

            if (!success)
            {
                return CommandResult.Failure(request.id, error ?? $"Failed to set property value for type: {prop.propertyType}");
            }

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(component);
            if (PrefabUtility.IsPartOfPrefabInstance(component))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                componentName = component.GetType().Name,
                propertyName = propertyName,
                propertyType = prop.propertyType.ToString(),
                newValue = GetPropertyValue(prop),
                resolvedReference = prop.propertyType == SerializedPropertyType.ObjectReference
                    ? DescribeObjectReference(prop.objectReferenceValue)
                    : null
            });
        }

        private CommandResult AddComponent(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var typeName = request.GetParam<string>("typeName");
            if (string.IsNullOrEmpty(typeName))
            {
                return CommandResult.Failure(request.id, "Missing 'typeName' parameter");
            }

            var componentType = ComponentTypeResolver.Resolve(typeName);

            if (componentType == null)
            {
                return CommandResult.Failure(request.id, $"Component type not found: {typeName}");
            }

            if (!typeof(Component).IsAssignableFrom(componentType))
            {
                return CommandResult.Failure(request.id, $"Type is not a Component: {typeName}");
            }

            var newComponent = UnityEditor.Undo.AddComponent(go, componentType);

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                addedComponent = newComponent.GetType().Name,
                instanceId = newComponent.GetInstanceID()
            });
        }

        private CommandResult EnsureComponent(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var typeName = request.GetParam<string>("typeName");
            if (string.IsNullOrEmpty(typeName))
            {
                return CommandResult.Failure(request.id, "Missing 'typeName' parameter");
            }

            var componentType = ComponentTypeResolver.Resolve(typeName);
            if (componentType == null || !typeof(Component).IsAssignableFrom(componentType))
            {
                return CommandResult.Failure(request.id, $"Component type not found: {typeName}");
            }

            var existing = go.GetComponent(componentType);
            if (existing != null)
            {
                return CommandResult.Success(request.id, new
                {
                    gameObjectName = go.name,
                    componentName = existing.GetType().Name,
                    instanceId = existing.GetInstanceID(),
                    added = false
                });
            }

            var added = UnityEditor.Undo.AddComponent(go, componentType);
            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                componentName = added.GetType().Name,
                instanceId = added.GetInstanceID(),
                added = true
            });
        }

        private CommandResult RemoveComponent(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var componentName = request.GetParam<string>("componentName", null);
            var componentIndex = request.GetParam("componentIndex", -1);
            var componentInstanceId = request.GetParam("componentInstanceId", 0);

            Component component = null;

            if (componentInstanceId != 0)
            {
                component = EditorUtility.InstanceIDToObject(componentInstanceId) as Component;
            }
            else if (componentIndex >= 0)
            {
                var components = go.GetComponents<Component>();
                if (componentIndex < components.Length)
                {
                    component = components[componentIndex];
                }
            }
            else if (!string.IsNullOrEmpty(componentName))
            {
                foreach (var comp in go.GetComponents<Component>())
                {
                    if (comp != null && (comp.GetType().Name == componentName || comp.GetType().FullName == componentName))
                    {
                        component = comp;
                        break;
                    }
                }
            }

            if (component == null)
            {
                return CommandResult.Failure(request.id, "Component not found");
            }

            // Prevent removing Transform
            if (component is Transform)
            {
                return CommandResult.Failure(request.id, "Cannot remove Transform component");
            }

            var removedTypeName = component.GetType().Name;
            UnityEditor.Undo.DestroyObjectImmediate(component);

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                removedComponent = removedTypeName
            });
        }

        private CommandResult SetProperties(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var componentName = request.GetParam<string>("componentName", null);
            var componentIndex = request.GetParam("componentIndex", -1);
            var component = ResolveTargetComponent(go, componentName, componentIndex);
            if (component == null)
            {
                return CommandResult.Failure(request.id, "Component not found");
            }

            var rawProperties = request.GetParam<object>("properties", null) as Dictionary<string, object>;
            if (rawProperties == null || rawProperties.Count == 0)
            {
                return CommandResult.Failure(request.id, "Missing or empty 'properties' parameter");
            }

            var so = new SerializedObject(component);
            so.UpdateIfRequiredOrScript();
            Undo.RecordObject(component, $"Set Properties {component.GetType().Name}");

            var applied = new List<object>();
            foreach (var entry in rawProperties)
            {
                var prop = so.FindProperty(entry.Key);
                if (prop == null)
                {
                    return CommandResult.Failure(request.id, $"Property not found: {entry.Key}");
                }

                if (!SetPropertyValue(prop, entry.Value))
                {
                    return CommandResult.Failure(request.id, $"Failed to set property '{entry.Key}' of type {prop.propertyType}");
                }

                applied.Add(new
                {
                    propertyName = entry.Key,
                    value = GetPropertyValue(prop)
                });
            }

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(component);
            if (PrefabUtility.IsPartOfPrefabInstance(component))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            }

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                componentName = component.GetType().Name,
                properties = applied
            });
        }

        private CommandResult SetComponentEnabled(CommandRequest request)
        {
            var go = GetTargetGameObject(request);
            if (go == null)
            {
                return CommandResult.Failure(request.id, "GameObject not found");
            }

            var componentName = request.GetParam<string>("componentName", null);
            var componentIndex = request.GetParam("componentIndex", -1);
            var component = ResolveTargetComponent(go, componentName, componentIndex);
            if (!(component is Behaviour behaviour))
            {
                return CommandResult.Failure(request.id, "Target component was not found or is not a Behaviour");
            }

            if (!request.HasParam("enabled"))
            {
                return CommandResult.Failure(request.id, "Missing 'enabled' parameter");
            }

            Undo.RecordObject(behaviour, $"Set Component Enabled {behaviour.GetType().Name}");
            behaviour.enabled = request.GetParam("enabled", behaviour.enabled);
            EditorUtility.SetDirty(behaviour);
            if (PrefabUtility.IsPartOfPrefabInstance(behaviour))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(behaviour);
            }

            return CommandResult.Success(request.id, new
            {
                gameObjectName = go.name,
                componentName = behaviour.GetType().Name,
                enabled = behaviour.enabled
            });
        }

        private GameObject GetTargetGameObject(CommandRequest request)
        {
            return SceneGameObjectResolver.FindByRequest(request) ?? Selection.activeGameObject;
        }

        private Component ResolveTargetComponent(GameObject go, string componentName, int componentIndex)
        {
            if (go == null)
            {
                return null;
            }

            if (componentIndex >= 0)
            {
                var components = go.GetComponents<Component>();
                return componentIndex < components.Length ? components[componentIndex] : null;
            }

            if (string.IsNullOrEmpty(componentName))
            {
                return null;
            }

            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp != null &&
                    (string.Equals(comp.GetType().Name, componentName, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(comp.GetType().FullName, componentName, StringComparison.OrdinalIgnoreCase)))
                {
                    return comp;
                }
            }

            return null;
        }

        private object GetPropertyValue(SerializedProperty prop)
        {
            try
            {
                switch (prop.propertyType)
                {
                    case SerializedPropertyType.Integer:
                        return prop.intValue;
                    case SerializedPropertyType.Boolean:
                        return prop.boolValue;
                    case SerializedPropertyType.Float:
                        return prop.floatValue;
                    case SerializedPropertyType.String:
                        return prop.stringValue;
                    case SerializedPropertyType.Color:
                        return $"({prop.colorValue.r}, {prop.colorValue.g}, {prop.colorValue.b}, {prop.colorValue.a})";
                    case SerializedPropertyType.ObjectReference:
                        return prop.objectReferenceValue?.name;
                    case SerializedPropertyType.Enum:
                        return GetEnumPropertyValue(prop);
                    case SerializedPropertyType.Vector2:
                        return $"({prop.vector2Value.x}, {prop.vector2Value.y})";
                    case SerializedPropertyType.Vector3:
                        return $"({prop.vector3Value.x}, {prop.vector3Value.y}, {prop.vector3Value.z})";
                    case SerializedPropertyType.Vector4:
                        return $"({prop.vector4Value.x}, {prop.vector4Value.y}, {prop.vector4Value.z}, {prop.vector4Value.w})";
                    case SerializedPropertyType.Rect:
                        return $"({prop.rectValue.x}, {prop.rectValue.y}, {prop.rectValue.width}, {prop.rectValue.height})";
                    case SerializedPropertyType.ArraySize:
                        return prop.intValue;
                    case SerializedPropertyType.Bounds:
                        return $"Center: {prop.boundsValue.center}, Size: {prop.boundsValue.size}";
                    case SerializedPropertyType.Quaternion:
                        return $"({prop.quaternionValue.x}, {prop.quaternionValue.y}, {prop.quaternionValue.z}, {prop.quaternionValue.w})";
                    default:
                        return prop.propertyType.ToString();
                }
            }
            catch (Exception ex)
            {
                return $"<unavailable: {ex.GetType().Name}: {ex.Message}>";
            }
        }

        private object GetEnumPropertyValue(SerializedProperty prop)
        {
            var displayNames = prop.enumDisplayNames ?? prop.enumNames;
            var index = prop.enumValueIndex;
            if (displayNames != null && index >= 0 && index < displayNames.Length)
            {
                return displayNames[index];
            }

            return $"{prop.intValue} (enum_raw)";
        }

        private bool SetPropertyValue(SerializedProperty prop, object value)
        {
            if (value == null) return false;

            try
            {
                switch (prop.propertyType)
                {
                    case SerializedPropertyType.Integer:
                        prop.intValue = Convert.ToInt32(value);
                        return true;
                    case SerializedPropertyType.Boolean:
                        prop.boolValue = Convert.ToBoolean(value);
                        return true;
                    case SerializedPropertyType.Float:
                        prop.floatValue = Convert.ToSingle(value);
                        return true;
                    case SerializedPropertyType.String:
                        prop.stringValue = value.ToString();
                        return true;
                    case SerializedPropertyType.Enum:
                        if (value is double dVal)
                        {
                            prop.enumValueIndex = (int)dVal;
                        }
                        else if (value is int intVal)
                        {
                            prop.enumValueIndex = intVal;
                        }
                        else
                        {
                            // Try to find by name
                            var enumName = value.ToString();
                            for (var i = 0; i < prop.enumNames.Length; i++)
                            {
                                if (prop.enumNames[i] == enumName)
                                {
                                    prop.enumValueIndex = i;
                                    return true;
                                }
                            }
                        }
                        return true;
                    default:
                        return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private bool TrySetObjectReferenceProperty(
            CommandRequest request,
            Component component,
            SerializedProperty prop,
            out string error)
        {
            error = null;

            var clearReference = request.GetParam("clearReference", false);
            var valueGlobalId = request.GetParam<string>("valueGlobalId", null);
            var valueAssetPath = request.GetParam<string>("valueAssetPath", null);
            var valueComponentName = request.GetParam<string>("valueComponentName", null);
            var valueComponentIndex = request.HasParam("valueComponentIndex")
                ? request.GetParam("valueComponentIndex", -1)
                : -1;

            if (!clearReference && string.IsNullOrWhiteSpace(valueGlobalId) && string.IsNullOrWhiteSpace(valueAssetPath))
            {
                var rawValue = request.GetParam<object>("value", null);
                if (rawValue is string rawString && !string.IsNullOrWhiteSpace(rawString))
                {
                    if (rawString.StartsWith("GlobalObjectId_", StringComparison.OrdinalIgnoreCase))
                    {
                        valueGlobalId = rawString;
                    }
                    else if (rawString.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
                    {
                        valueAssetPath = rawString;
                    }
                }
            }

            if (clearReference)
            {
                prop.objectReferenceValue = null;
                return true;
            }

            var expectedType = GetExpectedObjectReferenceType(component.GetType(), prop.propertyPath);
            UnityEngine.Object sourceObject = null;

            if (!string.IsNullOrWhiteSpace(valueGlobalId))
            {
                if (!TryResolveReferenceByGlobalId(valueGlobalId, out sourceObject, out error))
                {
                    return false;
                }
            }
            else if (!string.IsNullOrWhiteSpace(valueAssetPath))
            {
                if (!TryResolveReferenceByAssetPath(valueAssetPath, expectedType, out sourceObject, out error))
                {
                    return false;
                }
            }
            else
            {
                error = "ObjectReference properties require one of: 'clearReference', 'valueGlobalId', or 'valueAssetPath'";
                return false;
            }

            if (!TryAdaptResolvedReference(sourceObject, expectedType, valueComponentName, valueComponentIndex, out var resolvedReference, out error))
            {
                return false;
            }

            prop.objectReferenceValue = resolvedReference;
            return true;
        }

        private bool TryResolveReferenceByGlobalId(string globalId, out UnityEngine.Object resolvedObject, out string error)
        {
            resolvedObject = null;
            error = null;

            if (string.IsNullOrWhiteSpace(globalId))
            {
                error = "Missing 'valueGlobalId'";
                return false;
            }

            try
            {
                if (GlobalObjectId.TryParse(globalId, out var parsed))
                {
                    resolvedObject = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed);
                }
            }
            catch
            {
                // Fall through to resolver lookup.
            }

            if (resolvedObject == null)
            {
                resolvedObject = SceneGameObjectResolver.FindByReference(
                    globalId: globalId,
                    options: new SceneGameObjectResolver.SceneQueryOptions
                    {
                        IncludeInactive = true,
                        IncludePrefabStage = true,
                        IncludeDontDestroyOnLoad = true
                    });
            }

            if (resolvedObject == null)
            {
                error = $"Unable to resolve object from globalId: {globalId}";
                return false;
            }

            return true;
        }

        private bool TryResolveReferenceByAssetPath(
            string assetPath,
            Type expectedType,
            out UnityEngine.Object resolvedObject,
            out string error)
        {
            resolvedObject = null;
            error = null;

            if (string.IsNullOrWhiteSpace(assetPath))
            {
                error = "Missing 'valueAssetPath'";
                return false;
            }

            if (expectedType != null &&
                expectedType != typeof(UnityEngine.Object) &&
                !typeof(Component).IsAssignableFrom(expectedType))
            {
                resolvedObject = AssetDatabase.LoadAssetAtPath(assetPath, expectedType);
            }

            if (resolvedObject == null)
            {
                var allAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
                if (expectedType != null && expectedType != typeof(UnityEngine.Object))
                {
                    foreach (var asset in allAssets)
                    {
                        if (asset != null && expectedType.IsInstanceOfType(asset))
                        {
                            resolvedObject = asset;
                            break;
                        }
                    }
                }

                if (resolvedObject == null && allAssets.Length > 0)
                {
                    resolvedObject = allAssets[0];
                }
            }

            if (resolvedObject == null)
            {
                resolvedObject = AssetDatabase.LoadMainAssetAtPath(assetPath);
            }

            if (resolvedObject == null)
            {
                error = $"Unable to load asset from path: {assetPath}";
                return false;
            }

            return true;
        }

        private bool TryAdaptResolvedReference(
            UnityEngine.Object sourceObject,
            Type expectedType,
            string valueComponentName,
            int valueComponentIndex,
            out UnityEngine.Object resolvedReference,
            out string error)
        {
            resolvedReference = null;
            error = null;

            if (sourceObject == null)
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(valueComponentName) || valueComponentIndex >= 0)
            {
                var selectedGameObject = sourceObject as GameObject ?? (sourceObject as Component)?.gameObject;
                if (selectedGameObject == null)
                {
                    error = "Component selection requires the resolved reference to be a GameObject or Component";
                    return false;
                }

                if (!TryResolveComponentReference(selectedGameObject, expectedType, valueComponentName, valueComponentIndex, out var explicitComponent, out error))
                {
                    return false;
                }

                resolvedReference = explicitComponent;
                return true;
            }

            if (expectedType == null || expectedType == typeof(UnityEngine.Object))
            {
                resolvedReference = sourceObject;
                return true;
            }

            if (expectedType.IsInstanceOfType(sourceObject))
            {
                resolvedReference = sourceObject;
                return true;
            }

            if (typeof(GameObject).IsAssignableFrom(expectedType))
            {
                if (sourceObject is GameObject sourceGameObject)
                {
                    resolvedReference = sourceGameObject;
                    return true;
                }

                if (sourceObject is Component sourceComponent)
                {
                    resolvedReference = sourceComponent.gameObject;
                    return true;
                }
            }

            if (typeof(Component).IsAssignableFrom(expectedType))
            {
                var componentGameObject = sourceObject as GameObject ?? (sourceObject as Component)?.gameObject;
                if (componentGameObject == null)
                {
                    error = $"Resolved object '{sourceObject.name}' is not compatible with expected component type '{expectedType.Name}'";
                    return false;
                }

                if (!TryResolveComponentReference(componentGameObject, expectedType, null, -1, out var resolvedComponent, out error))
                {
                    return false;
                }

                resolvedReference = resolvedComponent;
                return true;
            }

            error = $"Resolved object '{sourceObject.name}' ({sourceObject.GetType().Name}) is not assignable to property type '{expectedType.Name}'";
            return false;
        }

        private bool TryResolveComponentReference(
            GameObject gameObject,
            Type expectedType,
            string componentName,
            int componentIndex,
            out Component component,
            out string error)
        {
            component = null;
            error = null;

            if (gameObject == null)
            {
                error = "GameObject is required to resolve a component reference";
                return false;
            }

            var components = gameObject.GetComponents<Component>();
            if (componentIndex >= 0)
            {
                if (componentIndex >= components.Length)
                {
                    error = $"Component index {componentIndex} is out of range on '{gameObject.name}'";
                    return false;
                }

                component = components[componentIndex];
                if (component == null)
                {
                    error = $"Component at index {componentIndex} on '{gameObject.name}' is missing";
                    return false;
                }

                if (expectedType != null && expectedType != typeof(Component) && !expectedType.IsInstanceOfType(component))
                {
                    error = $"Component at index {componentIndex} on '{gameObject.name}' is '{component.GetType().Name}', expected '{expectedType.Name}'";
                    return false;
                }

                return true;
            }

            if (!string.IsNullOrWhiteSpace(componentName))
            {
                foreach (var candidate in components)
                {
                    if (candidate == null)
                    {
                        continue;
                    }

                    if (!string.Equals(candidate.GetType().Name, componentName, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(candidate.GetType().FullName, componentName, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (expectedType != null && expectedType != typeof(Component) && !expectedType.IsInstanceOfType(candidate))
                    {
                        continue;
                    }

                    component = candidate;
                    return true;
                }

                error = $"Component '{componentName}' was not found on '{gameObject.name}'";
                return false;
            }

            if (expectedType != null && expectedType != typeof(Component))
            {
                component = gameObject.GetComponent(expectedType);
                if (component != null)
                {
                    return true;
                }

                error = $"GameObject '{gameObject.name}' does not have a component assignable to '{expectedType.Name}'";
                return false;
            }

            error = $"GameObject '{gameObject.name}' resolved successfully, but a specific component is required. Provide 'valueComponentName' or 'valueComponentIndex'.";
            return false;
        }

        private Type GetExpectedObjectReferenceType(Type componentType, string propertyPath)
        {
            var fieldType = ResolveSerializedPropertyType(componentType, propertyPath);
            return fieldType != null && typeof(UnityEngine.Object).IsAssignableFrom(fieldType)
                ? fieldType
                : null;
        }

        private Type ResolveSerializedPropertyType(Type targetType, string propertyPath)
        {
            if (targetType == null || string.IsNullOrWhiteSpace(propertyPath))
            {
                return null;
            }

            var currentType = targetType;
            var pathParts = propertyPath.Split('.');
            for (var i = 0; i < pathParts.Length; i++)
            {
                var part = pathParts[i];
                if (part == "Array" && i + 1 < pathParts.Length && IsArrayDataPath(pathParts[i + 1]))
                {
                    currentType = GetCollectionElementType(currentType);
                    if (currentType == null)
                    {
                        return null;
                    }

                    i++;
                    continue;
                }

                if (IsArrayDataPath(part))
                {
                    currentType = GetCollectionElementType(currentType);
                    if (currentType == null)
                    {
                        return null;
                    }

                    continue;
                }

                var field = GetFieldInTypeHierarchy(currentType, part);
                if (field == null)
                {
                    return null;
                }

                currentType = field.FieldType;
            }

            return currentType;
        }

        private bool IsArrayDataPath(string pathPart)
        {
            return !string.IsNullOrEmpty(pathPart) &&
                   pathPart.StartsWith("data[", StringComparison.Ordinal) &&
                   pathPart.EndsWith("]", StringComparison.Ordinal);
        }

        private FieldInfo GetFieldInTypeHierarchy(Type type, string fieldName)
        {
            while (type != null)
            {
                var field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null)
                {
                    return field;
                }

                type = type.BaseType;
            }

            return null;
        }

        private Type GetCollectionElementType(Type type)
        {
            if (type == null)
            {
                return null;
            }

            if (type.IsArray)
            {
                return type.GetElementType();
            }

            if (type.IsGenericType)
            {
                var genericArgs = type.GetGenericArguments();
                if (genericArgs.Length == 1)
                {
                    return genericArgs[0];
                }
            }

            return null;
        }

        private object DescribeObjectReference(UnityEngine.Object reference)
        {
            if (reference == null)
            {
                return null;
            }

            var referencedGameObject = reference as GameObject ?? (reference as Component)?.gameObject;
            return new
            {
                name = reference.name,
                typeName = reference.GetType().Name,
                assetPath = AssetDatabase.GetAssetPath(reference),
                instanceId = reference.GetInstanceID(),
                globalId = GetGlobalObjectId(reference),
                hierarchyPath = referencedGameObject != null ? SceneGameObjectResolver.GetHierarchyPath(referencedGameObject) : null
            };
        }

        private string GetGlobalObjectId(UnityEngine.Object obj)
        {
            if (obj == null)
            {
                return null;
            }

            try
            {
                return GlobalObjectId.GetGlobalObjectIdSlow(obj).ToString();
            }
            catch
            {
                return null;
            }
        }

        [Serializable]
        private class ComponentInfo
        {
            public int index;
            public string typeName;
            public string fullTypeName;
            public int instanceId;
            public bool enabled = true;
        }

        [Serializable]
        private class PropertyInfo
        {
            public string name;
            public string displayName;
            public string propertyType;
            public object value;
            public bool editable;
            public bool isExpanded;
            public bool hasChildren;
            public int depth;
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
    }
}
