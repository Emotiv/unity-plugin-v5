using System.Linq;
using UnityEditor;

namespace Emotiv.Cortex.Editor.Validation
{
    /// <summary>
    /// Keeps the USING_3D_VUPLEX scripting define in sync with the "Enable VR Support" setting for the
    /// supported Unity build targets.
    /// </summary>
    public static class VRDefineSymbolUtility
    {
        public const string VuplexDefine = "USING_3D_VUPLEX";

        private static readonly BuildTargetGroup[] SupportedTargetGroups =
        {
            BuildTargetGroup.Standalone,
            BuildTargetGroup.Android
        };

        public static void Apply(bool enableVRSupport)
        {
            // Do not enable the optional Vuplex assembly until its dependency is available.
            bool shouldEnableDefine = enableVRSupport && VrWebViewFieldResolver.GetWebViewType() != null;

            foreach (var target in SupportedTargetGroups)
            {
                var defines = GetDefines(target);
                bool hasDefine = defines.Contains(VuplexDefine);

                if (shouldEnableDefine && !hasDefine)
                    defines.Add(VuplexDefine);
                else if (!shouldEnableDefine && hasDefine)
                    defines.Remove(VuplexDefine);
                else
                    continue;

                PlayerSettings.SetScriptingDefineSymbolsForGroup(target, string.Join(";", defines));
            }
        }

        public static bool HasDefine(BuildTargetGroup target)
        {
            return GetDefines(target).Contains(VuplexDefine);
        }

        public static bool IsSupportedVrTarget(BuildTarget target)
        {
            return target == BuildTarget.Android || target == BuildTarget.StandaloneWindows64;
        }

        private static System.Collections.Generic.List<string> GetDefines(BuildTargetGroup target)
        {
            return PlayerSettings.GetScriptingDefineSymbolsForGroup(target)
                .Split(';')
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .ToList();
        }
    }
}
