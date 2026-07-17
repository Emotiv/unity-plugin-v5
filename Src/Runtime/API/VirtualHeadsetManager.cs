using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Emotiv.Cortex.API.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.API
{
    /// <summary>
    /// Manages virtual headset emulation within the Cortex runtime environment.
    /// 
    /// This component provides runtime control over virtual headsets in the Inspector during play mode.
    /// Virtual headsets allow for testing and development without physical hardware connected.
    /// 
    /// <h3>Features:</h3>
    /// <list type="bullet">
    /// <item><description>Create, update, turn on/off, and delete virtual headsets</description></item>
    /// <item><description>Automatic refresh of virtual headset list every 5 seconds (configurable)</description></item>
    /// <item><description>Access to virtual headset configurations and status</description></item>
    /// </list>
    /// 
    /// <h3>Setup:</h3>
    /// Enable this manager via <see cref="CortexRuntimeBootstrapper.EnableVirtualHeadsetManager"/> in the Inspector.
    /// Virtual headset management is disabled by default.
    /// 
    /// <h3>Requirements:</h3>
    /// <list type="bullet">
    /// <item><description>User must be authenticated and logged in</description></item>
    /// <item><description>Runtime initialization must be complete</description></item>
    /// <item><description>CortexRuntimeBootstrapper must have virtual headset manager enabled</description></item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VirtualHeadsetManager : MonoBehaviour
    {
        [SerializeField]
        private float _refreshIntervalSeconds = 5f;

        private const string Tag = "[VirtualHeadsetManager]";

        private readonly List<VirtualHeadset> _headsets = new List<VirtualHeadset>();
        private readonly Dictionary<string, VirtualHeadset> _headsetById = new Dictionary<string, VirtualHeadset>(StringComparer.OrdinalIgnoreCase);
        private ICortexRuntimeManager _runtime;
        private Coroutine _refreshCoroutine;
        private Task _refreshTask;
        private bool _featuresRequested;

        private Dictionary<string, List<VirtualHeadsetPMName>> _pmFeatures = new Dictionary<string, List<VirtualHeadsetPMName>>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, List<VirtualHeadsetPMName>> GetPMFeatures()
        {
            return _pmFeatures;
        }

        public bool HasRuntime => _runtime != null;

        public float RefreshIntervalSeconds
        {
            get => _refreshIntervalSeconds;
            set => _refreshIntervalSeconds = Mathf.Max(0.1f, value);
        }

        private void OnEnable()
        {
            StartRefreshLoop();
        }

        private void OnDisable()
        {
            StopRefreshLoop();
        }

        public void BindRuntime(ICortexRuntimeManager runtime)
        {
            _runtime = runtime;
            if (HasRuntime)
            {
                RefreshVirtualHeadsets();
                StartRefreshLoop();
            }
            else
            {
                StopRefreshLoop();
            }
        }

        public IReadOnlyList<VirtualHeadset> GetVirtualHeadsets()
        {
            var copy = new List<VirtualHeadset>(_headsets.Count);
            for (var index = 0; index < _headsets.Count; index++)
            {
                copy.Add(CloneVirtualHeadset(_headsets[index]));
            }

            return copy;
        }

        public VirtualHeadset GetConfig(string headsetId)
        {
            if (string.IsNullOrWhiteSpace(headsetId))
            {
                return null;
            }

            return _headsetById.TryGetValue(headsetId, out var headset)
                ? CloneVirtualHeadset(headset)
                : null;
        }

        public void RefreshVirtualHeadsets()
        {
            if (!CanRefreshVirtualHeadsets())
            {
                return;
            }

            RequestVirtualHeadsetFeaturesOnce();

            if (_refreshTask != null && !_refreshTask.IsCompleted)
            {
                CortexLog.Info(Tag, () => "RefreshVirtualHeadsets() is already in progress.");
                return;
            }

            _refreshTask = RefreshVirtualHeadsetsAsync();
        }

        public void CreateVirtualHeadset(string type, string name)
        {
            _ = CreateVirtualHeadsetAsync(type, name);
        }

        public void UpdateVirtualHeadset(string headsetId, VirtualHeadset config)
        {
            _ = UpdateVirtualHeadsetAsync(headsetId, config);
        }

        public void TurnOnVirtualHeadset(string headsetId)
        {
            _ = SetPowerStateAsync(headsetId, true);
        }

        public void TurnOffVirtualHeadset(string headsetId)
        {
            _ = SetPowerStateAsync(headsetId, false);
        }

        public void DeleteVirtualHeadset(string headsetId)
        {
            _ = DeleteVirtualHeadsetAsync(headsetId);
        }

        private void StartRefreshLoop()
        {
            if (!isActiveAndEnabled || !HasRuntime || _refreshCoroutine != null)
            {
                return;
            }
            CortexLog.Info(Tag, () => "Starting refresh loop.");

            _refreshCoroutine = StartCoroutine(RefreshLoopAsync());
        }

        private void StopRefreshLoop()
        {
            if (_refreshCoroutine == null)
            {
                return;
            }
            CortexLog.Info(Tag, () => "Stopping refresh loop.");

            StopCoroutine(_refreshCoroutine);
            _refreshCoroutine = null;
        }

        private System.Collections.IEnumerator RefreshLoopAsync()
        {
            while (isActiveAndEnabled && HasRuntime)
            {
                if (CanRefreshVirtualHeadsets())
                {
                    RequestVirtualHeadsetFeaturesOnce();
                    RefreshVirtualHeadsets();
                }

                yield return new WaitForSeconds(_refreshIntervalSeconds);
            }

            _refreshCoroutine = null;
        }

        private bool CanRefreshVirtualHeadsets()
        {
            return HasRuntime
                && _runtime.Auth != null
                && _runtime.Auth.TryGetInitializedAppAccessInfo(out _);
        }

        private void RequestVirtualHeadsetFeaturesOnce()
        {
            if (_featuresRequested || !CanRefreshVirtualHeadsets())
            {
                return;
            }

            _featuresRequested = true;
            _ = RequestVirtualHeadsetFeaturesAsync();
        }

        private async Task RequestVirtualHeadsetFeaturesAsync()
        {
            try
            {
                CortexLog.Info(Tag, () => $"Requesting virtual headset features...");
                var result = await _runtime.VirtualHeadset.GetFeaturesAsync();
                if (!result.IsSuccess)
                {
                    CortexLog.Error(Tag, () => $"Failed to load virtual headset features: {result.Error?.Message}");
                    return;
                }

                if (result.Data != null)
                {
                    _pmFeatures.Clear();
                    foreach (var property in result.Data.Properties())
                    {
                        var headsetTypeKey = property.Name;
                        if (property.Value is JArray metricsArray)
                        {
                            var metrics = new List<VirtualHeadsetPMName>();
                            foreach (var metricToken in metricsArray)
                            {
                                if (metricToken is JObject metricObject)
                                {
                                    var metric = metricObject.ToObject<VirtualHeadsetPMName>();
                                    if (metric != null)
                                    {
                                        metrics.Add(metric);
                                    }
                                }
                            }
                            _pmFeatures[headsetTypeKey] = metrics;
                        }
                    }
                }

                CortexLog.Info(Tag, () => $"Loaded virtual headset features: {result.Data}");
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"RequestVirtualHeadsetFeaturesAsync() threw: {ex.Message}");
            }
        }

        private async Task RefreshVirtualHeadsetsAsync()
        {
            try
            {
                if (!HasRuntime)
                {
                    return;
                }

                var result = await _runtime.VirtualHeadset.GetVirtualHeadsetsAsync();
                if (!result.IsSuccess)
                {
                    CortexLog.Error(Tag, () => $"Failed to refresh virtual headsets: {result.Error?.Message}");
                    return;
                }

                ReplaceCache(result.Data);
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"RefreshVirtualHeadsetsAsync() threw: {ex.Message}");
            }
            finally
            {
                _refreshTask = null;
            }
        }

        private async Task CreateVirtualHeadsetAsync(string type, string name)
        {
            if (!HasRuntime)
            {
                CortexLog.Warn(Tag, () => "Runtime is not available.");
                return;
            }

            if (string.IsNullOrWhiteSpace(type))
            {
                CortexLog.Warn(Tag, () => "Virtual headset type is empty.");
                return;
            }

            var payload = ToDefaultVirtualHeadsetObject(type, name);
            var result = await _runtime.VirtualHeadset.CreateAsync(payload);
            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"Failed to create virtual headset: {result.Error?.Message}");
                return;
            }

            UpsertCache(result.Data);
        }

        private async Task UpdateVirtualHeadsetAsync(string headsetId, VirtualHeadset config)
        {
            if (!HasRuntime)
            {
                CortexLog.Warn(Tag, () => "Runtime is not available.");
                return;
            }

            if (string.IsNullOrWhiteSpace(headsetId))
            {
                CortexLog.Warn(Tag, () => "Headset id is empty.");
                return;
            }

            var payload = CreatePayload(config);
            var result = await _runtime.VirtualHeadset.UpdateAsync(headsetId, payload);
            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"Failed to update virtual headset {headsetId}: {result.Error?.Message}");
                return;
            }

            UpsertCache(result.Data);
        }

        private async Task SetPowerStateAsync(string headsetId, bool isPoweredOn)
        {
            var config = GetConfig(headsetId);
            // if no  config exists, return without creating a new one, as we don't want to create a new headset just to set the power state
            if (config == null)
            {
                CortexLog.Warn(Tag, () => $"No config found for headset {headsetId}. Cannot set power state.");
                return;
            }

            config.PowerOn = isPoweredOn;
            await UpdateVirtualHeadsetAsync(headsetId, config);
        }

        private async Task DeleteVirtualHeadsetAsync(string headsetId)
        {
            if (!HasRuntime)
            {
                CortexLog.Warn(Tag, () => "Runtime is not available.");
                return;
            }

            if (string.IsNullOrWhiteSpace(headsetId))
            {
                CortexLog.Warn(Tag, () => "Headset id is empty.");
                return;
            }

            var result = await _runtime.VirtualHeadset.DeleteAsync(headsetId);
            if (!result.IsSuccess)
            {
                CortexLog.Error(Tag, () => $"Failed to delete virtual headset {headsetId}: {result.Error?.Message}");
                return;
            }

            _headsetById.Remove(headsetId);
            _headsets.RemoveAll(headset => string.Equals(headset.VirtualHeadsetId, headsetId, StringComparison.OrdinalIgnoreCase));
        }

        private void ReplaceCache(IReadOnlyList<VirtualHeadset> headsets)
        {
            _headsetById.Clear();
            _headsets.Clear();

            if (headsets == null)
            {
                return;
            }

            for (var index = 0; index < headsets.Count; index++)
            {
                UpsertCache(headsets[index]);
            }
        }

        private void UpsertCache(VirtualHeadset headset)
        {
            if (headset == null || string.IsNullOrWhiteSpace(headset.VirtualHeadsetId))
            {
                return;
            }

            var clone = CloneVirtualHeadset(headset);
            _headsetById[clone.VirtualHeadsetId] = clone;

            for (var index = 0; index < _headsets.Count; index++)
            {
                if (string.Equals(_headsets[index].VirtualHeadsetId, clone.VirtualHeadsetId, StringComparison.OrdinalIgnoreCase))
                {
                    _headsets[index] = clone;
                    return;
                }
            }

            _headsets.Add(clone);
        }

        private static JObject CreatePayload(VirtualHeadset config)
        {
            if (config == null)
            {
                return new JObject();
            }

            var payload = JObject.FromObject(config);
            //exclude properties that are not needed for update
            payload.Remove("serial");
            payload.Remove("type");
            return payload;
        }

        private JObject ToDefaultVirtualHeadsetObject(string type, string name)
        {
            var headsetType = HeadsetUtils.ParseHeadsetTypeCode(type);
            var defaultCqSensors = HeadsetUtils.GetDefaultCqSensors(headsetType);
            var cq = new JObject();
            foreach (var sensor in defaultCqSensors)
            {
                cq[sensor] = 4;
            }
            var pm = ToDefaultVirtualHeadsetPMDataObject(type);

            return new JObject
            {
                ["type"] = type ?? string.Empty,
                ["name"] = name ?? string.Empty,
                ["powerOn"] = false,
                ["battery"] = 4, // range battery level from 0 to 4
                ["cq"] = cq,
                ["pm"] = pm
            };
        }

        // to default pm data object by headset type
        private JObject ToDefaultVirtualHeadsetPMDataObject(string type)
        {
            // check _pmFeatures for the headset type, if not found, return empty JObject
            if (string.IsNullOrWhiteSpace(type) || !_pmFeatures.TryGetValue(type, out var pmMetrics))
            {
                return new JObject();
            }
            var pmData = new JObject();

            foreach (var pmMetric in pmMetrics)
            {
                string metricName = pmMetric.Name;
                VirtualHeadsetPMData pmDataItem = new VirtualHeadsetPMData
                {
                    IsActive = true,
                    Score = 0.5f
                };
                JObject pmDataObject = JObject.FromObject(pmDataItem);
                pmData[metricName] = pmDataObject;
            }

            return pmData;
        }

        private static VirtualHeadset CloneVirtualHeadset(VirtualHeadset source)
        {
            if (source == null)
            {
                return null;
            }

            var serialized = JsonConvert.SerializeObject(source);
            return JsonConvert.DeserializeObject<VirtualHeadset>(serialized);
        }
    }
}
