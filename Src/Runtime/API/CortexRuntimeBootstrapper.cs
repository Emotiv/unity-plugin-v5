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

        public static ICortexRuntimeManager CortexRuntime => _instance?._runtime;

        public bool EnableVirtualHeadsetManager => _enableVirtualHeadsetManager;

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
            await EnsureRuntimeAsync();
            BindVirtualHeadsetManager();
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
                CortexLog.Warn(Tag, () => "Bluetooth permissions not granted. Cannot initialize Emotiv Cortex runtime.");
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
                    UnityEngine.Android.Permission.RequestUserPermission(permission);
                    while (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
                    {
                        await System.Threading.Tasks.Task.Delay(100);
                    }
                }
            }

            return HasAllPermissions();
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
