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
        public string EncryptedClientId = "";
        public string EncryptedClientSecret = "";
        public bool EnableDebugLog = false;
        public CortexLogLevel DebugLogLevel = CortexLogLevel.Error;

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
            // Prefer encrypted values; fall back to legacy plaintext fields for older assets.
            string clientId = string.IsNullOrEmpty(EncryptedClientId)
                ? ClientId
                : CredentialEncryption.Decrypt(EncryptedClientId);
            string clientSecret = string.IsNullOrEmpty(EncryptedClientSecret)
                ? ClientSecret
                : CredentialEncryption.Decrypt(EncryptedClientSecret);

            var config = new CortexRuntimeConfig(clientId, clientSecret)
            {
                EnableDebugLog = EnableDebugLog,
                DebugLogLevel = DebugLogLevel,
            };

            return config;
        }
    }
}
