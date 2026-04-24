using Emotiv.Cortex.API.Models;
using UnityEngine;

namespace Emotiv.Cortex.Settings
{
    [CreateAssetMenu(fileName = "EmotivCortexSettings", menuName = "Emotiv/Cortex Settings")]
    public class EmotivCortexSettings : ScriptableObject
    {
        public string ClientId = "";
        public string ClientSecret = "";
        public bool EnableDebugLog = false;
        public CortexLogLevel DebugLogLevel = CortexLogLevel.Error;

        public static EmotivCortexSettings Load()
        {
            var loaded = Resources.FindObjectsOfTypeAll<EmotivCortexSettings>();
            return loaded != null && loaded.Length > 0 ? loaded[0] : null;
        }

        public CortexRuntimeConfig ToRuntimeConfig()
        {
            var config = new CortexRuntimeConfig(ClientId, ClientSecret)
            {
                EnableDebugLog = EnableDebugLog,
                DebugLogLevel = DebugLogLevel,
            };

            return config;
        }
    }
}
