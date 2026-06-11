using System;

namespace Emotiv.Cortex.Editor.Validation
{
    public class ValidationItem
    {
        public string Name { get; }
        public bool IsPassed { get; set; }
        public string FailDescription { get; set; }

        /// <summary>
        /// Optional: invoked when the user clicks "Open Config" (SDK configuration items).
        /// </summary>
        public Action OpenConfig { get; }

        /// <summary>
        /// Optional: action that fixes this individual item (reserved for future per-item fix support).
        /// </summary>
        public Action Fix { get; }

        public ValidationItem(string name, string failDescription, Action openConfig = null, Action fix = null)
        {
            Name = name;
            FailDescription = failDescription;
            OpenConfig = openConfig;
            Fix = fix;
        }
    }
}
