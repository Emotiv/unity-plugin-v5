using System;
using Emotiv.Cortex.Settings;
using UnityEngine;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.API
{
    /// <summary>
    /// Initializes and manages the Cortex runtime lifecycle throughout the game.
    /// 
    /// This bootstrap component holds and manages an instance of <see cref="CortexRuntimeManager"/>,
    /// ensuring it persists across scene transitions using <see cref="Object.DontDestroyOnLoad(Object)"/>.
    /// The bootstrapper follows a singleton pattern and automatically initializes the runtime on startup.
    /// 
    /// <h3>Features:</h3>
    /// <list type="bullet">
    /// <item><description>Singleton pattern - only one instance persists across all scenes</description></item>
    /// <item><description>Automatic runtime initialization during Start()</description></item>
    /// <item><description>Optional Android Bluetooth permission handling with configurable retry logic</description></item>
    /// <item><description>Optional VirtualHeadsetManager binding for headset emulation (disabled by default)</description></item>
    /// <item><description>Optional VR login WebView binding for VR headsets (e.g. via the Vuplex 3D WebView integration) — see the "VrLoginWebViewPrefab" field and Tools > Emotiv Cortex SDK > Configuration</description></item>
    /// </list>
    /// 
    /// <h3>Usage Example:</h3>
    /// <code>
    /// // Add the bootstrapper to a scene, then access the shared runtime from any script.
    /// var runtime = CortexRuntimeBootstrapper.CortexRuntime;
    /// </code>
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class CortexRuntimeBootstrapper : MonoBehaviour
    {
        private static CortexRuntimeBootstrapper _instance;
        private CortexRuntimeManager _runtime;

        [SerializeField]
        private CortexSettings _settings;

        [SerializeField]
        private bool _enableVirtualHeadsetManager = false;

        [SerializeField, Min(0)]
        private int _bluetoothPermissionMaxRetryCount = 3;

        [Tooltip("The VR login WebView GameObject placed in your scene (e.g. a Vuplex CanvasWebViewPrefab instance), positioned/scaled under your VR camera rig as needed. When assigned and VR Support is enabled with a matching WebView asset imported, LoginAsync() automatically loads the OAuth URL into it and hides it again once login completes. See Tools > Emotiv Cortex SDK > Configuration > Validation for setup status.")]
        [SerializeField]
        private GameObject _vrLoginWebViewPrefab;

        /// <summary>
        /// Gets the Cortex runtime manager instance. Returns null until initialization completes.
        /// </summary>
        public static ICortexRuntimeManager CortexRuntime => _instance?._runtime;

        /// <summary>
        /// Gets whether virtual headset emulation is enabled (default: false).
        /// </summary>
        public bool EnableVirtualHeadsetManager => _enableVirtualHeadsetManager;

        /// <summary>
        /// Gets the maximum retry count for Android Bluetooth permission requests (default: 3).
        /// </summary>
        public int BluetoothPermissionMaxRetryCount => Mathf.Max(0, _bluetoothPermissionMaxRetryCount);

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
#if USING_3D_VUPLEX
            TryRegisterVuplexIntegration();
#endif
            CortexLog.Info(() => "CortexRuntimeBootstrapper initialized and will persist across scenes.");
            ApplyVirtualHeadsetManagerState();
        }

#if USING_3D_VUPLEX
        private static void TryRegisterVuplexIntegration()
        {
            const string fullTypeName = "Emotiv.Cortex.Internal.VuplexIntegrationBootstrap";
            var type = Type.GetType(fullTypeName + ", Emotiv.Cortex.Runtime.Vuplex");
            if (type == null)
            {
                try
                {
                    var assembly = System.Reflection.Assembly.Load("Emotiv.Cortex.Runtime.Vuplex");
                    type = assembly.GetType(fullTypeName);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogError("[Cortex][Vuplex] Vuplex assembly load failed: " + ex.Message);
                }
            }
            if (type == null)
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var candidate = assembly.GetType(fullTypeName);
                    if (candidate != null)
                    {
                        type = candidate;
                        break;
                    }
                }
            }
            var registerMethod = type?.GetMethod("Register", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            registerMethod?.Invoke(null, null);
        }
#endif

        private async void Start()
        {
            try
            {
                await EnsureRuntimeAsync();
                BindVirtualHeadsetManager();
            }
            catch (Exception ex)
            {
                CortexLog.Error(() => $"Failed to initialize runtime: {ex}");
            }
        }

        private void OnEnable()
        {
            ApplyVirtualHeadsetManagerState();
        }


        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            if (_runtime != null)
            {
                _runtime.Dispose();
                _runtime = null;
            }
        }

        private async System.Threading.Tasks.Task EnsureRuntimeAsync()
        {
            if (_runtime != null)
            {
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!await EnsureBluetoothPermissionsAsync())
            {
                CortexLog.Error(() => "Bluetooth permissions not granted. Cannot initialize Emotiv Cortex runtime.");
                return;
            }
            else
            {
                CortexLog.Info(() => "Bluetooth permissions granted.");
            }
#endif

            EnsureRuntime();
        }

        private void EnsureRuntime()
        {
            if (_runtime != null)
            {
                return;
            }

            EnsureSupportedPlatform();

            var settings = _settings != null ? _settings : CortexSettings.Load();
            if (settings == null)
            {
                CortexLog.Error(() => "EmotivCortexSettings asset not found. Configure it via Tools > Emotiv Cortex SDK > Configuration.");
                return;
            }
            _runtime = new CortexRuntimeManager(settings.ToRuntimeConfig(), settings.EnableVRSupport ? _vrLoginWebViewPrefab : null);
        }

        private static void EnsureSupportedPlatform()
        {
#if (UNITY_IOS && !UNITY_EDITOR) || (UNITY_ANDROID && !UNITY_EDITOR) || (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX) || (UNITY_STANDALONE_WIN && !UNITY_EDITOR) || (UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN)
            return;
#else
            throw new PlatformNotSupportedException(
                "Emotiv Cortex SDK is only supported on iOS (device), Android (device), " +
                "macOS Standalone/Editor, and Windows Standalone/Editor (matching Build Target) platforms.");
#endif
        }

        private void ApplyVirtualHeadsetManagerState()
        {
            var manager = GetComponentInChildren<VirtualHeadsetManager>(true);
            if (manager != null)
            {
                manager.enabled = _enableVirtualHeadsetManager;
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static string[] GetRequiredPermissions()
        {
            if (GetAndroidVersion() >= 31)
            {
                return new[] {
                    "android.permission.ACCESS_FINE_LOCATION",
                    "android.permission.BLUETOOTH_SCAN",
                    "android.permission.BLUETOOTH_CONNECT"
                };
            }

            return new[] {
                "android.permission.ACCESS_FINE_LOCATION",
                "android.permission.BLUETOOTH"
            };
        }

        private static bool HasAllPermissions()
        {
            foreach (var permission in GetRequiredPermissions())
            {
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
                {
                    return false;
                }
            }

            return true;
        }

        private static int GetAndroidVersion()
        {
            var osInfo = SystemInfo.operatingSystem;
            if (osInfo.Contains("Android"))
            {
                var apiIndex = osInfo.IndexOf("API-");
                if (apiIndex != -1)
                {
                    var apiLevel = osInfo.Substring(apiIndex + 4).Split(' ')[0];
                    if (int.TryParse(apiLevel, out var androidVersion))
                    {
                        return androidVersion;
                    }
                }
            }

            return 0;
        }

        private async System.Threading.Tasks.Task<bool> EnsureBluetoothPermissionsAsync()
        {
            if (HasAllPermissions())
            {
                return true;
            }

            foreach (var permission in GetRequiredPermissions())
            {
                if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
                {
                    if (!await RequestPermissionAsync(permission, BluetoothPermissionMaxRetryCount))
                    {
                        CortexLog.Error(() => $"Required Android permission denied: {permission}. Cannot initialize Emotiv Cortex runtime.");
                        return false;
                    }
                }
            }

            return HasAllPermissions();
        }

        private static async System.Threading.Tasks.Task<bool> RequestPermissionAsync(string permission, int maxRetryCount)
        {
            if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
            {
                return true;
            }

            for (var attempt = 0; attempt <= maxRetryCount; attempt++)
            {
                var tcs = new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
                var callbacks = new UnityEngine.Android.PermissionCallbacks();

                callbacks.PermissionGranted += _ => tcs.TrySetResult(true);
                callbacks.PermissionDenied += _ => tcs.TrySetResult(false);
                callbacks.PermissionDeniedAndDontAskAgain += _ => tcs.TrySetResult(false);

                UnityEngine.Android.Permission.RequestUserPermission(permission, callbacks);

                if (await tcs.Task)
                {
                    return true;
                }

                if (attempt < maxRetryCount)
                {
                    CortexLog.Info(() => $"Android permission denied: {permission}. Retrying ({attempt + 1}/{maxRetryCount}).");
                }
            }

            return false;
        }
#endif

        private void BindVirtualHeadsetManager()
        {
            if (!_enableVirtualHeadsetManager)
            {
                return;
            }
            var manager = GetComponentInChildren<VirtualHeadsetManager>(true);
            if (manager != null)
            {
                manager.BindRuntime(CortexRuntime);
            }
        }

        /// <summary>
        /// Ensures a CortexRuntimeBootstrapper instance exists. Creates one at runtime if not found.
        /// </summary>
        public static void EnsureBootstrapper()
        {
            if (_instance != null)
            {
                return;
            }

            var obj = new GameObject("CortexRuntimeBootstrapper");
            obj.AddComponent<CortexRuntimeBootstrapper>();
            CortexLog.Info(() => "CortexRuntimeBootstrapper created at runtime. Add it to your first scene for a scene-based setup.");
        }
        
    }
}
