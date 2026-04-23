using System;
using UnityEngine;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.Internal
{
    public sealed class UnityCortexLogger : ICortexLogger
    {
        public void Log(CortexLogLevel level, string tag, string message, Exception? ex = null)
        {
            var full = string.IsNullOrEmpty(tag) ? message : $"{tag} {message}";

            switch (level)
            {
                case CortexLogLevel.Error:
                    if (ex != null) Debug.LogError(full + "\n" + ex);
                    else Debug.LogError(full);
                    break;
                case CortexLogLevel.Warning:
                    Debug.LogWarning(full);
                    break;
                default:
                    Debug.Log(full);
                    break;
            }
        }
    }
}
