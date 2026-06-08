using System;
using System.Collections.Generic;

namespace Emotiv.Cortex.Editor.Validation
{
    public class SDKConfigurationValidator : IValidator
    {
        private readonly Func<string> _getClientId;
        private readonly Func<string> _getClientSecret;
        private readonly Action _openConfigTab;

        private readonly List<ValidationItem> _items;

        public string SectionTitle => "SDK Configuration";
        public PlatformStatus Status { get; private set; } = PlatformStatus.SetupRequired;
        public IReadOnlyList<ValidationItem> Items => _items;
        public bool HasFixes => false;

        public SDKConfigurationValidator(
            Func<string> getClientId,
            Func<string> getClientSecret,
            Action openConfigTab)
        {
            _getClientId = getClientId;
            _getClientSecret = getClientSecret;
            _openConfigTab = openConfigTab;

            _items = new List<ValidationItem>
            {
                new ValidationItem(
                    "Client ID configured",
                    "Client ID is required for Cortex authentication.",
                    openConfigTab),
                new ValidationItem(
                    "Client Secret configured",
                    "Client Secret is required for Cortex authentication.",
                    openConfigTab)
            };
        }

        public void Validate()
        {
            _items[0].IsPassed = !string.IsNullOrWhiteSpace(_getClientId());
            _items[1].IsPassed = !string.IsNullOrWhiteSpace(_getClientSecret());

            Status = (_items[0].IsPassed && _items[1].IsPassed)
                ? PlatformStatus.Ready
                : PlatformStatus.SetupRequired;
        }

        /// <summary>Credentials must be entered by the user; no automatic fix is available.</summary>
        public void FixAll() { }
    }
}
