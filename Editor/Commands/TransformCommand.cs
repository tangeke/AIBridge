using System;
using UnityEditor;
using UnityEngine;

namespace AIBridge.Editor
{
    /// <summary>
    /// Transform operations: get, set_position, set_rotation, set_scale, set_parent
    /// </summary>
    public class TransformCommand : ICommand, ICommandMetadataProvider
    {
        public string Type => "transform";
        public bool RequiresRefresh => false;

        public CommandResult Execute(CommandRequest request)
        {
            var action = request.GetParam("action", "get");

            try
            {
                switch (action.ToLower())
                {
                    case "get":
                        return Get(request);
                    case "set_position":
                        return SetPosition(request);
                    case "set_rotation":
                        return SetRotation(request);
                    case "set_scale":
                        return SetScale(request);
                    case "set_parent":
                        return SetParent(request);
                    case "set":
                        return SetTransform(request);
                    case "set_sibling_index":
                        return SetSiblingIndex(request);
                    case "look_at":
                        return LookAt(request);
                    case "reset":
                        return Reset(request);
                    default:
                        return CommandResult.Failure(request.id, $"Unknown action: {action}. Supported: get, set_position, set_rotation, set_scale, set_parent, set, set_sibling_index, look_at, reset");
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
                    Action("get", "Get world/local transform information."),
                    Action("set_position", "Set world or local position.", true),
                    Action("set_rotation", "Set world or local rotation.", true),
                    Action("set_scale", "Set local scale or a uniform scale.", true),
                    Action("set_parent", "Change parent transform.", true),
                    Action("set", "Patch transform position, rotation, scale, parent, and local/world mode in one call.", true),
                    Action("set_sibling_index", "Set sibling order for a transform.", true,
                        Param("index", "Target sibling index", false),
                        Param("first", "Move to first sibling", false, "false"),
                        Param("last", "Move to last sibling", false, "false")),
                    Action("look_at", "Rotate a transform to look at coordinates or another target object.", true),
                    Action("reset", "Reset local position, rotation, and/or scale.", true)
                }
            };
        }

        private CommandResult Get(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                path = SceneGameObjectResolver.GetHierarchyPath(transform),
                instanceId = transform.gameObject.GetInstanceID(),
                globalId = SceneGameObjectResolver.GetGlobalId(transform.gameObject),
                position = new { x = transform.position.x, y = transform.position.y, z = transform.position.z },
                localPosition = new { x = transform.localPosition.x, y = transform.localPosition.y, z = transform.localPosition.z },
                rotation = new { x = transform.eulerAngles.x, y = transform.eulerAngles.y, z = transform.eulerAngles.z },
                localRotation = new { x = transform.localEulerAngles.x, y = transform.localEulerAngles.y, z = transform.localEulerAngles.z },
                localScale = new { x = transform.localScale.x, y = transform.localScale.y, z = transform.localScale.z },
                parent = transform.parent?.name,
                childCount = transform.childCount
            });
        }

        private CommandResult SetPosition(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            var x = request.GetParam("x", transform.position.x);
            var y = request.GetParam("y", transform.position.y);
            var z = request.GetParam("z", transform.position.z);
            var local = request.GetParam("local", false);

            Undo.RecordObject(transform, $"Set Position {transform.name}");

            if (local)
            {
                transform.localPosition = new Vector3(x, y, z);
            }
            else
            {
                transform.position = new Vector3(x, y, z);
            }

            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                position = new { x = transform.position.x, y = transform.position.y, z = transform.position.z },
                localPosition = new { x = transform.localPosition.x, y = transform.localPosition.y, z = transform.localPosition.z }
            });
        }

        private CommandResult SetRotation(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            var x = request.GetParam("x", transform.eulerAngles.x);
            var y = request.GetParam("y", transform.eulerAngles.y);
            var z = request.GetParam("z", transform.eulerAngles.z);
            var local = request.GetParam("local", false);

            Undo.RecordObject(transform, $"Set Rotation {transform.name}");

            if (local)
            {
                transform.localEulerAngles = new Vector3(x, y, z);
            }
            else
            {
                transform.eulerAngles = new Vector3(x, y, z);
            }

            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                rotation = new { x = transform.eulerAngles.x, y = transform.eulerAngles.y, z = transform.eulerAngles.z }
            });
        }

        private CommandResult SetScale(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            var x = request.GetParam("x", transform.localScale.x);
            var y = request.GetParam("y", transform.localScale.y);
            var z = request.GetParam("z", transform.localScale.z);
            var uniform = request.GetParam("uniform", float.NaN);

            Undo.RecordObject(transform, $"Set Scale {transform.name}");

            if (!float.IsNaN(uniform))
            {
                transform.localScale = new Vector3(uniform, uniform, uniform);
            }
            else
            {
                transform.localScale = new Vector3(x, y, z);
            }

            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                localScale = new { x = transform.localScale.x, y = transform.localScale.y, z = transform.localScale.z }
            });
        }

        private CommandResult SetParent(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            var parentPath = request.GetParam<string>("parentPath", null);
            var parentInstanceId = request.GetParam("parentInstanceId", 0);
            var worldPositionStays = request.GetParam("worldPositionStays", true);

            Transform newParent = null;

            if (parentInstanceId != 0)
            {
                var parentGo = EditorUtility.InstanceIDToObject(parentInstanceId) as GameObject;
                newParent = parentGo?.transform;
            }
            else if (!string.IsNullOrEmpty(parentPath))
            {
                var parentGo = SceneGameObjectResolver.FindByPath(parentPath);
                newParent = parentGo?.transform;
            }

            Undo.SetTransformParent(transform, newParent, $"Set Parent {transform.name}");
            transform.SetParent(newParent, worldPositionStays);
            SceneGameObjectResolver.MarkDirty();

            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                parent = transform.parent?.name
            });
        }

        private CommandResult SetTransform(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            Undo.RecordObject(transform, $"Patch Transform {transform.name}");

            var local = request.GetParam("local", false);

            if (request.HasParam("x") || request.HasParam("y") || request.HasParam("z"))
            {
                var current = local ? transform.localPosition : transform.position;
                var x = request.GetParam("x", current.x);
                var y = request.GetParam("y", current.y);
                var z = request.GetParam("z", current.z);
                if (local)
                {
                    transform.localPosition = new Vector3(x, y, z);
                }
                else
                {
                    transform.position = new Vector3(x, y, z);
                }
            }

            if (request.HasParam("rotX") || request.HasParam("rotY") || request.HasParam("rotZ"))
            {
                var current = local ? transform.localEulerAngles : transform.eulerAngles;
                var x = request.GetParam("rotX", current.x);
                var y = request.GetParam("rotY", current.y);
                var z = request.GetParam("rotZ", current.z);
                if (local)
                {
                    transform.localEulerAngles = new Vector3(x, y, z);
                }
                else
                {
                    transform.eulerAngles = new Vector3(x, y, z);
                }
            }

            if (request.HasParam("uniformScale") || request.HasParam("scaleX") || request.HasParam("scaleY") || request.HasParam("scaleZ"))
            {
                if (request.HasParam("uniformScale"))
                {
                    var uniformScale = request.GetParam("uniformScale", 1f);
                    transform.localScale = new Vector3(uniformScale, uniformScale, uniformScale);
                }
                else
                {
                    var currentScale = transform.localScale;
                    var scaleX = request.GetParam("scaleX", currentScale.x);
                    var scaleY = request.GetParam("scaleY", currentScale.y);
                    var scaleZ = request.GetParam("scaleZ", currentScale.z);
                    transform.localScale = new Vector3(scaleX, scaleY, scaleZ);
                }
            }

            if (request.HasParam("parentPath") || request.HasParam("parentInstanceId"))
            {
                var parentPath = request.GetParam<string>("parentPath", null);
                var parentInstanceId = request.GetParam("parentInstanceId", 0);
                var worldPositionStays = request.GetParam("worldPositionStays", true);
                Transform newParent = null;
                if (parentInstanceId != 0)
                {
                    var parentGo = EditorUtility.InstanceIDToObject(parentInstanceId) as GameObject;
                    newParent = parentGo?.transform;
                }
                else if (!string.IsNullOrWhiteSpace(parentPath))
                {
                    var parentGo = SceneGameObjectResolver.FindByPath(parentPath);
                    newParent = parentGo?.transform;
                }

                Undo.SetTransformParent(transform, newParent, $"Patch Parent {transform.name}");
                transform.SetParent(newParent, worldPositionStays);
                SceneGameObjectResolver.MarkDirty();
            }

            return DescribeTransformResult(request.id, transform);
        }

        private CommandResult SetSiblingIndex(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            if (transform.parent == null)
            {
                return CommandResult.Failure(request.id, "Cannot change sibling index for a root object");
            }

            var first = request.GetParam("first", false);
            var last = request.GetParam("last", false);
            var index = request.GetParam("index", -1);

            Undo.RecordObject(transform, $"Set Sibling Index {transform.name}");
            if (first)
            {
                transform.SetAsFirstSibling();
            }
            else if (last)
            {
                transform.SetAsLastSibling();
            }
            else if (index >= 0)
            {
                transform.SetSiblingIndex(index);
            }
            else
            {
                return CommandResult.Failure(request.id, "Provide 'index', 'first', or 'last'");
            }

            SceneGameObjectResolver.MarkDirty();
            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                path = SceneGameObjectResolver.GetHierarchyPath(transform),
                siblingIndex = transform.GetSiblingIndex()
            });
        }

        private CommandResult LookAt(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            var targetX = request.GetParam("targetX", float.NaN);
            var targetY = request.GetParam("targetY", float.NaN);
            var targetZ = request.GetParam("targetZ", float.NaN);
            Transform targetTransform = null;

            var targetInstanceId = request.GetParam("targetInstanceId", 0);
            if (targetInstanceId != 0)
            {
                var targetGo = EditorUtility.InstanceIDToObject(targetInstanceId) as GameObject;
                targetTransform = targetGo?.transform;
            }

            if (targetTransform == null)
            {
                var targetPath = request.GetParam<string>("targetPath", null);
                if (!string.IsNullOrWhiteSpace(targetPath))
                {
                    var targetGo = SceneGameObjectResolver.FindByPath(targetPath);
                    targetTransform = targetGo?.transform;
                }
            }

            if (targetTransform == null && (float.IsNaN(targetX) || float.IsNaN(targetY) || float.IsNaN(targetZ)))
            {
                return CommandResult.Failure(request.id, "Provide target coordinates or targetPath/targetInstanceId");
            }

            Undo.RecordObject(transform, $"LookAt {transform.name}");
            if (targetTransform != null)
            {
                transform.LookAt(targetTransform.position);
            }
            else
            {
                transform.LookAt(new Vector3(targetX, targetY, targetZ));
            }

            return DescribeTransformResult(request.id, transform);
        }

        private CommandResult Reset(CommandRequest request)
        {
            var transform = GetTargetTransform(request);
            if (transform == null)
            {
                return CommandResult.Failure(request.id, "Transform not found");
            }

            var position = request.GetParam("position", true);
            var rotation = request.GetParam("rotation", true);
            var scale = request.GetParam("scale", true);

            Undo.RecordObject(transform, $"Reset Transform {transform.name}");

            if (position)
            {
                transform.localPosition = Vector3.zero;
            }
            if (rotation)
            {
                transform.localRotation = Quaternion.identity;
            }
            if (scale)
            {
                transform.localScale = Vector3.one;
            }

            return CommandResult.Success(request.id, new
            {
                name = transform.name,
                localPosition = new { x = transform.localPosition.x, y = transform.localPosition.y, z = transform.localPosition.z },
                localRotation = new { x = transform.localEulerAngles.x, y = transform.localEulerAngles.y, z = transform.localEulerAngles.z },
                localScale = new { x = transform.localScale.x, y = transform.localScale.y, z = transform.localScale.z }
            });
        }

        private CommandResult DescribeTransformResult(string requestId, Transform transform)
        {
            return CommandResult.Success(requestId, new
            {
                name = transform.name,
                path = SceneGameObjectResolver.GetHierarchyPath(transform),
                position = new { x = transform.position.x, y = transform.position.y, z = transform.position.z },
                localPosition = new { x = transform.localPosition.x, y = transform.localPosition.y, z = transform.localPosition.z },
                rotation = new { x = transform.eulerAngles.x, y = transform.eulerAngles.y, z = transform.eulerAngles.z },
                localRotation = new { x = transform.localEulerAngles.x, y = transform.localEulerAngles.y, z = transform.localEulerAngles.z },
                localScale = new { x = transform.localScale.x, y = transform.localScale.y, z = transform.localScale.z },
                siblingIndex = transform.parent != null ? transform.GetSiblingIndex() : 0,
                parent = transform.parent?.name
            });
        }

        private Transform GetTargetTransform(CommandRequest request)
        {
            var go = SceneGameObjectResolver.FindByRequest(request);
            return go != null ? go.transform : Selection.activeTransform;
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
