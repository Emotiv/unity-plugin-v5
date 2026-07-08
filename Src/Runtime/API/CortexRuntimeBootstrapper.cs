using System;
using Emotiv.Cortex.Settings;
using UnityEngine;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.API
{
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class CortexRuntimeBootstrapper : MonoBehaviour
    {
        private const string Tag = "[CortexRuntimeBootstrapper]";
        private static CortexRuntimeBootstrapper _instance;
        private CortexRuntimeManager _runtime;

        [SerializeField]
        private bool _enableVirtualHeadsetManager = false;

        [SerializeField, Min(0)]
        private int _bluetoothPermissionMaxRetryCount = 3;

        public static ICortexRuntimeManager CortexRuntime => _instance?._runtime;

        public bool EnableVirtualHeadsetManager => _enableVirtualHeadsetManager;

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
            CortexLog.Info(Tag, () => "CortexRuntimeBootstrapper initialized and will persist across scenes.");
            ApplyVirtualHeadsetManagerState();
        }

        private async void Start()
        {
            try
            {
                await EnsureRuntimeAsync();
                BindVirtualHeadsetManager();
            }
            catch (Exception ex)
            {
                CortexLog.Error(Tag, () => $"Failed to initialize runtime: {ex}");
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

#if UNITY_ANDROID
            if (!await EnsureBluetoothPermissionsAsync())
            {
                CortexLog.Error(Tag, () => "Bluetooth permissions not granted. Cannot initialize Emotiv Cortex runtime.");
                return;
            }
            else
            {
                CortexLog.Info(Tag, () => "Bluetooth permissions granted.");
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

            var settings = CortexSettings.Load();
            if (settings == null)
            {
                CortexLog.Error(Tag, () => "EmotivCortexSettings asset not found. Configure it via Tools > Emotiv Cortex SDK > Configuration.");
                return;
            }

            _runtime = new CortexRuntimeManager(settings.ToRuntimeConfig());
        }

        private void ApplyVirtualHeadsetManagerState()
        {
            var manager = GetComponentInChildren<VirtualHeadsetManager>(true);
            if (manager != null)
            {
                manager.enabled = _enableVirtualHeadsetManager;
            }
        }

#if UNITY_ANDROID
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
                        CortexLog.Error(Tag, () => $"Required Android permission denied: {permission}. Cannot initialize Emotiv Cortex runtime.");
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
                    CortexLog.Info(Tag, () => $"Android permission denied: {permission}. Retrying ({attempt + 1}/{maxRetryCount}).");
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
        /// Ensures a CortexRuntimeBootstrapper instance exists. If one doesn't exist, attempts to load
        /// from Resources/CortexRuntimeBootstrapper.prefab. If that fails, creates one at runtime.
        /// This is useful for runtime initialization when the bootstrapper wasn't added to the scene.
        /// </summary>
        public static void EnsureBootstrapper()
        {
            if (_instance != null)
            {
                return;
            }

            // Try to load from Resources/CortexRuntimeBootstrapper.prefab
            var prefab = Resources.Load<CortexRuntimeBootstrapper>("CortexRuntimeBootstrapper");
            if (prefab != null)
            {
                Instantiate(prefab);
                CortexLog.Info(Tag, () => "CortexRuntimeBootstrapper instantiated from prefab.");
                return;
            }

            // Fallback: Create at runtime
            var obj = new GameObject("CortexRuntimeBootstrapper");
            obj.AddComponent<CortexRuntimeBootstrapper>();
            CortexLog.Warn(Tag, () => "CortexRuntimeBootstrapper prefab not found. Creating instance at runtime. Consider adding the prefab to your first scene.");
        }
        
    }
}
