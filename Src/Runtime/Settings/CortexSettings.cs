using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using UnityEngine;

namespace Emotiv.Cortex.Settings
{
    [CreateAssetMenu(fileName = "EmotivCortexSettings", menuName = "Emotiv/Cortex Settings")]
    public class CortexSettings : ScriptableObject
    {
        public string ClientId = "";
        public string ClientSecret = "";
        public bool EnableDebugLog = false;
        public CortexLogLevel DebugLogLevel = CortexLogLevel.Error;

        /// <summary>
        /// Enables support for VR devices. VR authentication requires the 3D Vuplex WebView package.
        /// </summary>
        public bool EnableVRSupport = false;

        public static CortexSettings Load()
        {
            var loaded = Resources.FindObjectsOfTypeAll<CortexSettings>();
            if (loaded == null || loaded.Length == 0)
            {
                CortexLog.Warn(() => "No CortexSettings asset found. Please create and configure one via Tools/Emotiv Cortex SDK.");
                return null;
            }
            if (loaded.Length > 1)
                CortexLog.Warn(() => "Multiple CortexSettings assets found. Using the first one. Consider removing duplicates.");
            return loaded[0];
        }

        public CortexRuntimeConfig ToRuntimeConfig()
        {
            var config = new CortexRuntimeConfig(ClientId, ClientSecret)
            {
                EnableDebugLog = EnableDebugLog,
                DebugLogLevel = DebugLogLevel,
                EnableVRSupport = EnableVRSupport,
            };

            return config;
        }
    }
}
