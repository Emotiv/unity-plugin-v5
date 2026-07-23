using System;
using System.Collections.Generic;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using UnityEditor;
using UnityEngine;

namespace Emotiv.Cortex.Editor.VirtualHeadsets
{
    [CustomEditor(typeof(VirtualHeadsetManager))]
    internal sealed class VirtualHeadsetManagerEditor : UnityEditor.Editor
    {
        private const string CreateSectionTitle = "Create Virtual Headset";
        private const int MaxCreateNameLength = 20;

        private static readonly HeadsetType[] SupportedTypes =
        {
            HeadsetType.HEADSET_TYPE_MN8,
            HeadsetType.HEADSET_TYPE_INSIGHT // insight 1.0 and 2.0 are both supported, but the version is selected separately
        };

        private static readonly string[] BatteryLabels = { "100%", "80%", "60%", "40%", "20%" };
        private static readonly string[] MentalCommandActionLabels = { "Neutral", "Push", "Pull", "Lift", "Drop" };
        private static readonly string[] MentalCommandActionValues = { "neutral", "push", "pull", "lift", "drop" };

        private readonly Dictionary<string, bool> _headsetFoldouts = new Dictionary<string, bool>(StringComparer.Ordinal);
        private HeadsetType _createHeadsetType = HeadsetType.HEADSET_TYPE_MN8;
        private int _createInsightVersionIndex;
        private string _createHeadsetName = string.Empty;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.LabelField("Virtual Headset Manager", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            EditorGUILayout.HelpBox(
                "This component binds to the CortexRuntimeBootstrapper on the same GameObject, or to the current runtime if one already exists. The runtime service only works after login and InitDone.",
                MessageType.Info);

            serializedObject.ApplyModifiedProperties();

            var manager = (VirtualHeadsetManager)target;
            DrawRuntimeStatus(manager);

            EditorGUILayout.Space(8);
            DrawCreateSection(manager);

            EditorGUILayout.Space(8);
            DrawHeadsetList(manager);
        }

        private static void DrawRuntimeStatus(VirtualHeadsetManager manager)
        {
            var isPlaying = EditorApplication.isPlaying;
            if (!isPlaying)
            {
                EditorGUILayout.HelpBox("Enter Play Mode to load and manage virtual headsets.", MessageType.Warning);
                return;
            }

            if (!manager.HasRuntime)
            {
                EditorGUILayout.HelpBox("CortexRuntimeBootstrapper is not bound yet.", MessageType.Warning);
                return;
            }

            var headsets = manager.GetVirtualHeadsets();
            EditorGUILayout.LabelField("Loaded headsets", headsets.Count.ToString());
        }

        private void DrawHeadsetList(VirtualHeadsetManager manager)
        {
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Virtual Headset List", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Refresh", EditorStyles.miniButton, GUILayout.Width(70)))
            {
                manager.RefreshVirtualHeadsets();
            }

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(4);

            var headsets = manager.GetVirtualHeadsets();
            if (headsets.Count == 0)
            {
                EditorGUILayout.HelpBox("No virtual headsets have been loaded yet.", MessageType.Info);
            }
            else
            {
                foreach (var headset in headsets)
                {
                    DrawHeadsetItem(manager, headset);
                    EditorGUILayout.Space(4);
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawHeadsetItem(VirtualHeadsetManager manager, VirtualHeadset headset)
        {
            if (headset == null || string.IsNullOrWhiteSpace(headset.VirtualHeadsetId))
            {
                return;
            }

            var foldoutState = GetFoldoutState(headset.VirtualHeadsetId);
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.BeginHorizontal();

            var newFoldoutState = EditorGUILayout.Foldout(foldoutState, GUIContent.none, true);
            if (newFoldoutState != foldoutState)
            {
                SetFoldoutState(headset.VirtualHeadsetId, newFoldoutState);
            }

            EditorGUILayout.LabelField(GetHeadsetDisplayId(headset), GUILayout.MinWidth(120));
            EditorGUILayout.LabelField(GetHeadsetDisplayName(VirtualHeadsetEditorUtils.GetHeadsetType(headset)), GUILayout.Width(90));
            EditorGUILayout.LabelField(headset.PowerOn ? "On" : "Off", GUILayout.Width(40));

            EditorGUILayout.EndHorizontal();

            if (newFoldoutState)
            {
                DrawExpandedHeadset(manager, headset);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawExpandedHeadset(VirtualHeadsetManager manager, VirtualHeadset headset)
        {
            var state = GetDraftState(manager, headset.VirtualHeadsetId, VirtualHeadsetEditorUtils.GetHeadsetType(headset), headset.Name);
            VirtualHeadsetEditorUtils.NormalizeConfigForType(state.Draft, VirtualHeadsetEditorUtils.GetHeadsetType(state.Draft));

            EditorGUI.indentLevel++;
            DrawReadOnlyInfoField("Headset Type", GetHeadsetDisplayName(VirtualHeadsetEditorUtils.GetHeadsetType(headset)));
            DrawReadOnlyInfoField("S/N:", string.IsNullOrWhiteSpace(headset.Serial) ? "-" : headset.Serial);
            state.Draft.Name = DrawLimitedTextField("Headset Name", state.Draft.Name, MaxCreateNameLength);
            DrawEditableConfig(manager, state.Draft);

            EditorGUILayout.Space(8);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Save", GUILayout.Width(100)))
            {
                var configToSave = VirtualHeadsetEditorUtils.CloneConfig(state.Draft);
                // Preserve the current PowerOn state - should only be changed via Turn On/Off buttons
                configToSave.PowerOn = headset.PowerOn;
                manager.UpdateVirtualHeadset(headset.VirtualHeadsetId, configToSave);
            }

            if (GUILayout.Button("Reset", GUILayout.Width(100)))
            {
                state.Draft = VirtualHeadsetEditorUtils.CloneConfig(manager.GetConfig(headset.VirtualHeadsetId) ?? state.Draft);
                VirtualHeadsetEditorUtils.NormalizeConfigForType(state.Draft, VirtualHeadsetEditorUtils.GetHeadsetType(state.Draft));
            }

            if (headset.PowerOn)
            {
                if (GUILayout.Button("Turn Off", GUILayout.Width(100)))
                {
                    manager.TurnOffVirtualHeadset(headset.VirtualHeadsetId);
                }
            }
            else
            {
                if (GUILayout.Button("Turn On", GUILayout.Width(100)))
                {
                    manager.TurnOnVirtualHeadset(headset.VirtualHeadsetId);
                }
            }

            if (GUILayout.Button("Delete", GUILayout.Width(100)))
            {
                if (EditorUtility.DisplayDialog("Delete Virtual Headset", "Delete this virtual headset?", "Delete", "Cancel"))
                {
                    manager.DeleteVirtualHeadset(headset.VirtualHeadsetId);
                }
            }

            GUILayout.FlexibleSpace();

            EditorGUILayout.EndHorizontal();
            EditorGUI.indentLevel--;
        }

        private void DrawCreateSection(VirtualHeadsetManager manager)
        {
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField(CreateSectionTitle, EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            EditorGUILayout.BeginHorizontal();
            _createHeadsetType = DrawHeadsetTypeSelector(_createHeadsetType);
            EditorGUILayout.EndHorizontal();

            if (_createHeadsetType == HeadsetType.HEADSET_TYPE_INSIGHT)
            {
                EditorGUILayout.BeginHorizontal();
                _createInsightVersionIndex = DrawInsightVersionSelector(_createInsightVersionIndex);
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                _createInsightVersionIndex = 0;
            }

            _createHeadsetName = DrawCreateNameField(_createHeadsetName);

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Create Virtual Headset", GUILayout.Height(22), GUILayout.Width(180)))
            {
                manager.CreateVirtualHeadset(
                    GetCreateTypeCode(_createHeadsetType, _createInsightVersionIndex),
                    _createHeadsetName);
            }

            GUILayout.FlexibleSpace();

            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        private static string DrawCreateNameField(string currentName)
        {
            return DrawLimitedTextField("Name", currentName, MaxCreateNameLength);
        }

        private static int DrawInsightVersionSelector(int currentIndex)
        {
            var versionLabels = new[] { "1.0", "2.0" };
            var newIndex = EditorGUILayout.Popup("Version", Mathf.Clamp(currentIndex, 0, versionLabels.Length - 1), versionLabels);
            return Mathf.Clamp(newIndex, 0, versionLabels.Length - 1);
        }

        private static string GetCreateTypeCode(HeadsetType headsetType, int insightVersionIndex)
        {
            if (headsetType == HeadsetType.HEADSET_TYPE_INSIGHT)
            {
                return insightVersionIndex == 1 ? "INSIGHT2" : "INSIGHT";
            }

            return HeadsetUtils.GetTypeCode(headsetType);
        }

        private static VirtualHeadset CreateDefaultConfig(HeadsetType type, string headsetName = "")
        {
            var config = new VirtualHeadset
            {
                Name = headsetName,
                Battery = 4,
                Mc = new VirtualHeadsetMentalCommand(),
                PowerOn = true,
                Serial = string.Empty,
                Type = HeadsetUtils.GetTypeCode(type),
                VirtualHeadsetId = string.Empty,
                Cq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
                Pm = new Dictionary<string, VirtualHeadsetPMData>(StringComparer.OrdinalIgnoreCase)
            };

            VirtualHeadsetEditorUtils.NormalizeConfigForType(config, type);
            return config;
        }

        private static HeadsetType DrawHeadsetTypeSelector(HeadsetType currentType)
        {
            var typeLabels = new string[SupportedTypes.Length];
            var currentIndex = 0;

            for (var index = 0; index < SupportedTypes.Length; index++)
            {
                var type = SupportedTypes[index];
                typeLabels[index] = HeadsetUtils.GetTypeDisplayName(type);

                if (type == currentType)
                {
                    currentIndex = index;
                }
            }

            var newIndex = EditorGUILayout.Popup("Headset Type", currentIndex, typeLabels);
            return SupportedTypes[Mathf.Clamp(newIndex, 0, SupportedTypes.Length - 1)];
        }

        private void DrawEditableConfig(VirtualHeadsetManager manager, VirtualHeadset config)
        {
            if (config == null)
            {
                EditorGUILayout.HelpBox("Config is not initialized.", MessageType.Error);
                return;
            }

            config.Battery = DrawBatteryField(config.Battery);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Contact Quality", EditorStyles.boldLabel);
            DrawSensorFields(config);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Mental Command", EditorStyles.boldLabel);
            DrawMentalCommandFields(config);
            config.Mc.Power = EditorGUILayout.Slider("Power", config.Mc.Power, 0f, 1f);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Performance Metrics", EditorStyles.boldLabel);
            DrawPerformanceMetricsFields(manager, config);
        }

        private static void DrawMentalCommandFields(VirtualHeadset config)
        {
            if (config.Mc == null)
            {
                config.Mc = new VirtualHeadsetMentalCommand();
            }

            var currentIndex = 0;
            for (var index = 0; index < MentalCommandActionValues.Length; index++)
            {
                if (string.Equals(config.Mc.Action, MentalCommandActionValues[index], StringComparison.OrdinalIgnoreCase))
                {
                    currentIndex = index;
                    break;
                }
            }

            var newIndex = EditorGUILayout.Popup("Action", currentIndex, MentalCommandActionLabels);
            config.Mc.Action = MentalCommandActionValues[Mathf.Clamp(newIndex, 0, MentalCommandActionValues.Length - 1)];
        }

        private static int DrawBatteryField(int currentBattery)
        {
            var currentIndex = Mathf.Clamp(4 - Mathf.Clamp(currentBattery, 0, 4), 0, BatteryLabels.Length - 1);
            var newIndex = EditorGUILayout.Popup("Battery", currentIndex, BatteryLabels);
            return Mathf.Clamp(4 - Mathf.Clamp(newIndex, 0, BatteryLabels.Length - 1), 0, 4);
        }

        private static void DrawReadOnlyInfoField(string label, string value)
        {
            EditorGUILayout.LabelField(label, value ?? string.Empty);
        }

        private static string DrawLimitedTextField(string label, string currentValue, int maxLength)
        {
            var nextValue = currentValue ?? string.Empty;

            EditorGUILayout.BeginHorizontal();
            var controlRect = EditorGUILayout.GetControlRect();
            var fieldRect = EditorGUI.PrefixLabel(controlRect, new GUIContent(label));
            var counterWidth = 52f;
            var spacing = 4f;
            var textFieldRect = new Rect(fieldRect.x, fieldRect.y, Mathf.Max(0f, fieldRect.width - counterWidth - spacing), fieldRect.height);
            var counterRect = new Rect(textFieldRect.xMax + spacing, fieldRect.y, counterWidth, fieldRect.height);

            nextValue = GUI.TextField(textFieldRect, nextValue, maxLength);
            GUI.Label(counterRect, $"{nextValue.Length}/{maxLength}");
            EditorGUILayout.EndHorizontal();

            return nextValue;
        }

        private static void DrawSensorFields(VirtualHeadset config)
        {
            if (config.Cq == null)
            {
                config.Cq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            }

            foreach (var sensorName in HeadsetUtils.GetDefaultCqSensors(VirtualHeadsetEditorUtils.GetHeadsetType(config)))
            {
                if (!config.Cq.TryGetValue(sensorName, out var sensor))
                {
                    sensor = 0;
                }

                config.Cq[sensorName] = EditorGUILayout.IntSlider(sensorName, sensor, 0, 4);
            }
        }

        private void DrawPerformanceMetricsFields(VirtualHeadsetManager manager, VirtualHeadset config)
        {
            if (manager == null || config == null)
            {
                return;
            }

            if (config.Pm == null)
            {
                config.Pm = new Dictionary<string, VirtualHeadsetPMData>(StringComparer.OrdinalIgnoreCase);
            }

            var pmFeatures = manager.GetPMFeatures();
            if (pmFeatures == null || pmFeatures.Count == 0)
            {
                EditorGUILayout.HelpBox("Performance metrics not loaded yet. Wait for features to load.", MessageType.Info);
                return;
            }

            var headsetType = VirtualHeadsetEditorUtils.GetHeadsetType(config);
            var typeCode = HeadsetUtils.GetTypeCode(headsetType);

            if (string.IsNullOrWhiteSpace(typeCode) || !pmFeatures.TryGetValue(typeCode, out var metrics) || metrics.Count == 0)
            {
                EditorGUILayout.HelpBox("No performance metrics available for this headset type.", MessageType.Info);
                return;
            }

            // Draw each metric
            foreach (var metric in metrics)
            {
                if (string.IsNullOrWhiteSpace(metric.Name))
                {
                    continue;
                }

                // Get existing PM data or create new with defaults
                var pmData = config.Pm.TryGetValue(metric.Name, out var existing) ? existing : new VirtualHeadsetPMData();

                EditorGUILayout.BeginVertical("box");
                
                // Metric name with switch for active/inactive
                pmData.IsActive = EditorGUILayout.ToggleLeft(metric.DisplayedName ?? metric.Name, pmData.IsActive);

                // Score slider - disabled when metric is inactive
                EditorGUI.BeginDisabledGroup(!pmData.IsActive);
                EditorGUI.indentLevel++;
                var scoreValue = pmData.Score ?? 0.5f;
                scoreValue = EditorGUILayout.Slider("Score", scoreValue, 0f, 1f);
                pmData.Score = scoreValue;
                EditorGUI.indentLevel--;
                EditorGUI.EndDisabledGroup();

                EditorGUILayout.EndVertical();

                // Always write back to dictionary to ensure changes persist
                config.Pm[metric.Name] = pmData;
            }
        }

        private static string GetHeadsetDisplayName(HeadsetType type)
        {
            switch (type)
            {
                case HeadsetType.HEADSET_TYPE_MN8:
                    return "MN8";
                case HeadsetType.HEADSET_TYPE_INSIGHT:
                    return "Insight 1.0";
                case HeadsetType.HEADSET_TYPE_INSIGHT2:
                    return "Insight 2.0";
                default:
                    return type.ToString();
            }
        }

        private static string GetHeadsetDisplayId(VirtualHeadset headset)
        {
            if (headset == null)
            {
                return string.Empty;
            }

            var headsetType = VirtualHeadsetEditorUtils.GetHeadsetType(headset);
            var typeCode = HeadsetUtils.GetTypeCode(headsetType);
            var serial = string.IsNullOrWhiteSpace(headset.Serial)
                ? string.Empty
                : headset.Serial.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(typeCode))
            {
                return string.IsNullOrWhiteSpace(serial) ? string.Empty : serial;
            }

            return string.IsNullOrWhiteSpace(serial)
                ? typeCode
                : typeCode + "-" + serial;
        }

        private bool GetFoldoutState(string headsetId)
        {
            if (!_headsetFoldouts.TryGetValue(headsetId, out var expanded))
            {
                expanded = false;
                _headsetFoldouts[headsetId] = false;
            }

            return expanded;
        }

        private void SetFoldoutState(string headsetId, bool expanded)
        {
            _headsetFoldouts[headsetId] = expanded;
        }

        private HeadsetDraftState GetDraftState(VirtualHeadsetManager manager, string headsetId, HeadsetType headsetType, string customName)
        {
            if (!_draftStates.TryGetValue(headsetId, out var state))
            {
                var cachedConfig = manager == null ? null : manager.GetConfig(headsetId);
                state = new HeadsetDraftState
                {
                    Draft = cachedConfig == null
                        ? CreateDefaultConfig(headsetType, customName)
                        : VirtualHeadsetEditorUtils.CloneConfig(cachedConfig)
                };
                _draftStates[headsetId] = state;
            }

            return state;
        }

        private readonly Dictionary<string, HeadsetDraftState> _draftStates = new Dictionary<string, HeadsetDraftState>(StringComparer.Ordinal);

        private sealed class HeadsetDraftState
        {
            public VirtualHeadset Draft;
        }
    }
}
