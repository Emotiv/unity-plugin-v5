// filepath: Assets/Editor/ExportUnityPackage.cs
using UnityEditor;

public class ExportUnityPackage
{
    [MenuItem("Tools/Export CortexUnitySDK")]
    public static void Export()
    {
        AssetDatabase.ExportPackage(
            "Assets/CortexUnitySDK",
            "CortexUnitySDK.unitypackage",
            ExportPackageOptions.Recurse
        );
        UnityEngine.Debug.Log("Exported CortexUnitySDK.unitypackage");
    }
}