using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AIBridge.Editor
{
    internal static class HierarchyQaAnalyzer
    {
        [Serializable]
        internal sealed class QaIssue
        {
            public string code;
            public string severity;
            public string message;
            public string path;
            public string component;
        }

        internal static List<QaIssue> AnalyzeSceneRoots(IList<GameObject> roots, string profile, bool includeInactive, int maxIssues)
        {
            return AnalyzeRoots(roots, profile, includeInactive, maxIssues, true);
        }

        internal static List<QaIssue> AnalyzePrefabRoot(GameObject root, string profile, bool includeInactive, int maxIssues)
        {
            return AnalyzeRoots(new[] { root }, profile, includeInactive, maxIssues, false);
        }

        private static List<QaIssue> AnalyzeRoots(IList<GameObject> roots, string profile, bool includeInactive, int maxIssues, bool sceneContext)
        {
            var issues = new List<QaIssue>();
            var seenPaths = new HashSet<string>(StringComparer.Ordinal);
            var activeAudioListeners = 0;
            var hasCanvas = false;
            var hasEventSystem = false;
            var uiProfile = string.Equals(profile, "ui", StringComparison.OrdinalIgnoreCase) || string.Equals(profile, "full", StringComparison.OrdinalIgnoreCase);
            var fullProfile = string.Equals(profile, "full", StringComparison.OrdinalIgnoreCase);

            foreach (var root in roots)
            {
                Walk(root, root.name, includeInactive, issues, seenPaths, ref activeAudioListeners, ref hasCanvas, ref hasEventSystem, uiProfile, fullProfile, maxIssues);
                if (issues.Count >= maxIssues)
                {
                    break;
                }
            }

            if (sceneContext && uiProfile && hasCanvas && !hasEventSystem && issues.Count < maxIssues)
            {
                issues.Add(new QaIssue
                {
                    code = "scene.ui.missing_eventsystem",
                    severity = "warning",
                    message = "Scene contains a Canvas but no EventSystem was found.",
                    path = null,
                    component = "EventSystem"
                });
            }

            if (sceneContext && fullProfile && activeAudioListeners > 1 && issues.Count < maxIssues)
            {
                issues.Add(new QaIssue
                {
                    code = "scene.audio.multiple_audio_listeners",
                    severity = "warning",
                    message = $"Scene has {activeAudioListeners} enabled AudioListeners.",
                    path = null,
                    component = "AudioListener"
                });
            }

            return issues;
        }

        private static void Walk(GameObject go, string path, bool includeInactive, List<QaIssue> issues, HashSet<string> seenPaths, ref int activeAudioListeners, ref bool hasCanvas, ref bool hasEventSystem, bool uiProfile, bool fullProfile, int maxIssues)
        {
            if (issues.Count >= maxIssues)
            {
                return;
            }

            if (!includeInactive && !go.activeInHierarchy)
            {
                return;
            }

            if (!seenPaths.Add(path))
            {
                issues.Add(new QaIssue
                {
                    code = "hierarchy.duplicate_path",
                    severity = "warning",
                    message = "Duplicate hierarchy path detected.",
                    path = path,
                    component = null
                });
                if (issues.Count >= maxIssues)
                {
                    return;
                }
            }

            var components = go.GetComponents<Component>();
            foreach (var component in components)
            {
                if (component == null)
                {
                    issues.Add(new QaIssue
                    {
                        code = "component.missing_script",
                        severity = "error",
                        message = "Missing script reference detected.",
                        path = path,
                        component = null
                    });
                    if (issues.Count >= maxIssues)
                    {
                        return;
                    }
                    continue;
                }

                if (component is Canvas)
                {
                    hasCanvas = true;
                }

                if (component is EventSystem)
                {
                    hasEventSystem = true;
                }

                if (component is AudioListener listener && listener.enabled && go.activeInHierarchy)
                {
                    activeAudioListeners++;
                }

                if (uiProfile && component is Button button && button.targetGraphic == null)
                {
                    issues.Add(new QaIssue
                    {
                        code = "ui.button.missing_target_graphic",
                        severity = "warning",
                        message = "Button has no targetGraphic assigned.",
                        path = path,
                        component = component.GetType().Name
                    });
                    if (issues.Count >= maxIssues)
                    {
                        return;
                    }
                }

                if (fullProfile)
                {
                    AppendMissingReferenceIssues(component, path, issues, maxIssues);
                    if (issues.Count >= maxIssues)
                    {
                        return;
                    }
                }
            }

            foreach (Transform child in go.transform)
            {
                Walk(child.gameObject, path + "/" + child.gameObject.name, includeInactive, issues, seenPaths, ref activeAudioListeners, ref hasCanvas, ref hasEventSystem, uiProfile, fullProfile, maxIssues);
                if (issues.Count >= maxIssues)
                {
                    return;
                }
            }
        }

        private static void AppendMissingReferenceIssues(Component component, string path, List<QaIssue> issues, int maxIssues)
        {
            var serializedObject = new SerializedObject(component);
            var iterator = serializedObject.GetIterator();
            var enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (iterator.propertyPath == "m_Script")
                {
                    continue;
                }

                if (iterator.propertyType == SerializedPropertyType.ObjectReference &&
                    iterator.objectReferenceValue == null &&
                    iterator.objectReferenceInstanceIDValue != 0)
                {
                    issues.Add(new QaIssue
                    {
                        code = "component.missing_reference",
                        severity = "warning",
                        message = $"Missing object reference on property '{iterator.displayName}'.",
                        path = path,
                        component = component.GetType().Name
                    });

                    if (issues.Count >= maxIssues)
                    {
                        return;
                    }
                }
            }
        }
    }
}
