using System.Collections.Generic;

namespace Emotiv.Cortex.Editor.Validation
{
    public interface IValidator
    {
        string SectionTitle { get; }
        PlatformStatus Status { get; }
        IReadOnlyList<ValidationItem> Items { get; }

        /// <summary>True when this validator can automatically fix one or more failing checks.</summary>
        bool HasFixes { get; }

        void Validate();
        void FixAll();
    }
}
