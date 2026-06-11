using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using UnityEngine;

namespace Emotiv.Cortex.Settings
{
    [CreateAssetMenu(fileName = "EmotivCortexSettings", menuName = "Emotiv/Cortex Settings")]
    public class CortexSettings : ScriptableObject
    {
        private const string Tag = nameof(CortexSettings);
        private const string DefaultCloudServerAddress = "cerebrum.emotivcloud.com";

        public string ClientId = "";
        public string ClientSecret = "";
        public bool EnableDebugLog = false;
        public CortexLogLevel DebugLogLevel = CortexLogLevel.Error;

        public static CortexSettings Load()
        {
            var loaded = Resources.FindObjectsOfTypeAll<CortexSettings>();
            if (loaded == null || loaded.Length == 0)
            {
                CortexLog.Warn(Tag, () => "No CortexSettings asset found. Please create and configure one via Tools/Emotiv Cortex SDK.");
                return null;
            }
            if (loaded.Length > 1)
                CortexLog.Warn(Tag, () => "Multiple CortexSettings assets found. Using the first one. Consider removing duplicates.");
            return loaded[0];
        }

        public CortexRuntimeConfig ToRuntimeConfig()
        {
            var config = new CortexRuntimeConfig(ClientId, ClientSecret)
            {
                EnableDebugLog = EnableDebugLog,
                DebugLogLevel = DebugLogLevel,
                CloudServerAddress = LoadCloudServerAddress(),
            };

            return config;
        }

        private string LoadCloudServerAddress()
        {
            try
            {
                var asset = Resources.Load<TextAsset>("EmotivSDKConfig");
                if (asset == null)
                    return DefaultCloudServerAddress;

                var json = Newtonsoft.Json.Linq.JObject.Parse(asset.text);
                var value = json.Value<string>("cloudServerAddress");
                return !string.IsNullOrEmpty(value) ? value : DefaultCloudServerAddress;
            }
            catch
            {
                return DefaultCloudServerAddress;
            }
        }
    }
}
