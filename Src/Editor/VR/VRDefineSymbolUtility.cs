using System.Linq;
using UnityEditor;
using UnityEditor.Build;

namespace Emotiv.Cortex.Editor.Validation
{
    /// <summary>
    /// Keeps the USING_3D_VUPLEX scripting define in sync with the "Enable VR Support" setting for the
    /// currently selected Unity build target.
    /// </summary>
    public static class VRDefineSymbolUtility
    {
        public const string VuplexDefine = "USING_3D_VUPLEX";

        public static void Apply(bool enableVRSupport)
        {
            var target = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
            var defines = GetDefines(target);
            bool hasDefine = defines.Contains(VuplexDefine);

            if (enableVRSupport && !hasDefine)
                defines.Add(VuplexDefine);
            else if (!enableVRSupport && hasDefine)
                defines.Remove(VuplexDefine);
            else
                return;

            PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
        }

        private static System.Collections.Generic.List<string> GetDefines(NamedBuildTarget target)
        {
            return PlayerSettings.GetScriptingDefineSymbols(target)
                .Split(';')
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .ToList();
        }
    }
}
