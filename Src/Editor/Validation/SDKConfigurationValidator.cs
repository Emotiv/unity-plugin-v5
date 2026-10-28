using System;
using System.Collections.Generic;
using Emotiv.Cortex.API;
using UnityEditor;
using UnityEngine;

namespace Emotiv.Cortex.Editor.Validation
{
    public class SDKConfigurationValidator : IValidator
    {
        private readonly Func<string> _getClientId;
        private readonly Func<string> _getClientSecret;

        private readonly List<ValidationItem> _items;

        public string SectionTitle => "SDK Configuration";
        public PlatformStatus Status { get; private set; } = PlatformStatus.SetupRequired;
        public IReadOnlyList<ValidationItem> Items => _items;
        public bool HasFixes => !HasBootstrapper();

        public SDKConfigurationValidator(
            Func<string> getClientId,
            Func<string> getClientSecret,
            Action openConfigTab)
        {
            _getClientId = getClientId;
            _getClientSecret = getClientSecret;

            _items = new List<ValidationItem>
            {
                new ValidationItem(
                    "Client ID configured",
                    "Client ID is required for Cortex authentication.",
                    openConfigTab),
                new ValidationItem(
                    "Client Secret configured",
                    "Client Secret is required for Cortex authentication.",
                    openConfigTab),
                new ValidationItem(
                    "CortexRuntimeBootstrapper added to scene",
                    "CortexRuntimeBootstrapper is required to initialize the SDK on every supported platform.")
            };
        }

        public void Validate()
        {
            _items[0].IsPassed = !string.IsNullOrWhiteSpace(_getClientId());
            _items[1].IsPassed = !string.IsNullOrWhiteSpace(_getClientSecret());
            _items[2].IsPassed = HasBootstrapper();

            Status = (_items[0].IsPassed && _items[1].IsPassed && _items[2].IsPassed)
                ? PlatformStatus.Ready
                : PlatformStatus.SetupRequired;
        }

        public void FixAll()
        {
            if (!HasBootstrapper())
                EmotivCortexSDKWindow.AddBootstrapperToCurrentScene();
        }

        private static bool HasBootstrapper()
        {
            return UnityEngine.Object.FindObjectOfType<CortexRuntimeBootstrapper>(true) != null;
        }
    }
}
