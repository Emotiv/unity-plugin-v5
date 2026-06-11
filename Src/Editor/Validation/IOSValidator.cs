using System.Collections.Generic;

namespace Emotiv.Cortex.Editor.Validation
{
    public class IOSValidator : IValidator
    {
        private static readonly IReadOnlyList<ValidationItem> EmptyItems = new List<ValidationItem>();

        public string SectionTitle => "iOS Validation";
        public PlatformStatus Status => PlatformStatus.NotApplicable;
        public IReadOnlyList<ValidationItem> Items => EmptyItems;
        public bool HasFixes => false;

        public void Validate() { }
        public void FixAll() { }
    }
}
