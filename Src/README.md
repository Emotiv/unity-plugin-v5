# Cortex Unity Plugin

A Unity plugin for connecting to Emotiv headsets via Cortex, subscribing to data streams, and training.

---

## Getting Started

### Step 1: Preparation

**Dependencies**

Install `Newtonsoft Json Unity Package` via the Unity Package Manager.

**Import the SDK**

Import the `unity-plugin-v5` package into your Unity project via **Assets > Import Package**. The package includes all required native libraries for Android and iOS — no additional downloads needed.

**Get your credentials**

Register your application at the [Emotiv Developer Portal](https://www.emotiv.com/developer/) to obtain your **Client ID** and **Client Secret**.

---
After importing the package, configure your credentials directly in the Unity Editor:

Open the Emotiv Cortex SDK configuration window via **Tools > Emotiv Cortex SDK**.
In the Config tab, enter your Client ID and Client Secret.
(Optional) Enable Debug Log and select the desired log level to see detailed SDK logs in the Console.
Click Save Configuration.
![screenshot](Editor/img-tool-config.png)

The settings are saved to Assets/Settings/EmotivCortexSettings.asset and automatically added to the Preloaded Assets list in Player Settings, so they can be loaded and used by your runtime initialization code.

### Step 2: Grant Bluetooth Permission

**Android**

Request the required permissions at runtime before calling any SDK APIs. The permissions differ by Android API level:

```csharp
// Android API >= 31 (Android 12+)
string[] permissions = new[]
{
    "android.permission.ACCESS_FINE_LOCATION",
    "android.permission.BLUETOOTH_SCAN",
    "android.permission.BLUETOOTH_CONNECT"
};

// Android API < 31
// string[] permissions = new[]
// {
//     "android.permission.ACCESS_FINE_LOCATION",
//     "android.permission.BLUETOOTH"
// };

foreach (var permission in permissions)
{
    if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(permission))
        UnityEngine.Android.Permission.RequestUserPermission(permission);
}
```

**iOS**

Add `NSBluetoothAlwaysUsageDescription` to your `Info.plist` with a description explaining why Bluetooth access is needed.

---

### Step 3: Initialize

`CortexRuntimeManager` is the entry point to the SDK. It lazily initializes the `Auth`, `Headset`, and `SimpleBCI` services and manages their lifecycle. It requires a `CortexRuntimeConfig` with your Client ID and Client Secret.

There are two ways to supply your configuration:

---

#### Option A: Editor Configuration (recommended)

After saving your credentials in the Config tab (see Step 1), load the saved `CortexSettings` asset at runtime and convert it to a `CortexRuntimeConfig`:

```csharp
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Settings;
using UnityEngine;

public class IntroSplash : MonoBehaviour
{
    public static ICortexRuntimeManager CortexRuntime { get; private set; }

    private void Awake()
    {
        if (CortexRuntime != null)
        {
            Destroy(gameObject);
            return;
        }

        // Load credentials that were saved via Tools > Emotiv Cortex SDK
        var settings = CortexSettings.Load();
        if (settings == null)
        {
            Debug.LogError("EmotivCortexSettings asset not found. Configure it via Tools > Emotiv Cortex SDK.");
            return;
        }

        var config = settings.ToRuntimeConfig();
        CortexRuntime = new CortexRuntimeManager(config);
        DontDestroyOnLoad(gameObject);
    }
}
```

---

#### Option B: Code Configuration

Supply your credentials directly in code by constructing a `CortexRuntimeConfig` manually. Optionally enable debug logging:

```csharp
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using UnityEngine;

public class IntroSplash : MonoBehaviour
{
    public static ICortexRuntimeManager CortexRuntime { get; private set; }

    private void Awake()
    {
        if (CortexRuntime != null)
        {
            Destroy(gameObject);
            return;
        }

        var config = new CortexRuntimeConfig("YOUR_CLIENT_ID", "YOUR_CLIENT_SECRET")
        {
            EnableDebugLog = true,
            DebugLogLevel = CortexLogLevel.Info
        };

        CortexRuntime = new CortexRuntimeManager(config);
        DontDestroyOnLoad(gameObject);
    }
}
```

> **Note:** Avoid hardcoding credentials in source files that are committed to version control.

---

---

### Step 4: Authentication & Authorization

`AuthService` (`runtime.Auth`) handles authentication and authorization with the Emotiv Cortex API.

Call `GetApiInfoAsync()` on startup to check the current login state, then branch based on the result:
- No user logged in → call `LoginAsync()` to open the Emotiv login screen *(Android/iOS only)*
- User logged in but not yet initialized → call `InitAsync()` to authorize the app

```csharp
private async void InitializeAsync()
{
    var result = await CortexRuntime.Auth.GetApiInfoAsync();
    if (!result.IsSuccess) return;

    if (result.Data.User == null || string.IsNullOrEmpty(result.Data.User.EmotivId))
    {
        // No user logged in — open login screen (mobile only)
        await CortexRuntime.Auth.LoginAsync();
    }
    else if (!result.Data.InitDone)
    {
        // Already logged in — authorize the app
        await CortexRuntime.Auth.InitAsync();
    }
}
```

---

### Step 5: Scan & Connect Headset

`HeadsetService` (`runtime.Headset`) manages Bluetooth scanning, headset connection, and data stream subscription.

- `ScanHeadsetAsync()` — starts a BLE scan; discovered devices are returned within ~20 seconds. Call again to re-scan.
- `GetHeadsets()` — returns the current list of discovered headsets, updated ~every 1 second.
- `ConnectHeadsetAsync()` — connects to a headset and subscribes to the specified data streams.

```csharp
await runtime.Headset.ScanHeadsetAsync();

// Wait or poll until headsets appear
var headsets = runtime.Headset.GetHeadsets();
if (headsets.Count == 0) return;

var result = await runtime.Headset.ConnectHeadsetAsync(
    headsets[0].Id,
    streams: new List<DataSampleType>
    {
        DataSampleType.DeviceInfo,
        DataSampleType.MentalCommand
    }
);
if (!result.IsSuccess)
    Debug.LogError($"Connect failed: {result.Error.Message}");
```

---

## After Essential Steps

Once connected, you can train BCI actions, read sensor data, record sessions, and more.

### Train Mental Command

`SimpleBCIService` (`runtime.SimpleBCI`) manages BCI training workflows after an active headset session is established.

Load a profile first, then train actions. `LoadProfileAsync()` loads an existing profile for the headset or creates a new one if none exists.

```csharp
// Load or create profile for this headset
await runtime.SimpleBCI.LoadProfileAsync(headsetId);

// Train neutral baseline (required before training other actions)
await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "neutral");

// Train a custom action and manually accept or reject the result
var result = await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "push", autoAccept: false);
if (result.IsSuccess && result.Data?.TrainingSucceeded == true)
{
    await runtime.SimpleBCI.AcceptTrainingAsync("mentalCommand");
    // or: await runtime.SimpleBCI.CancelTrainingAsync("mentalCommand");
}
Debug.Log($"Score: {result.Data?.TrainingScore}");
```

> Pass `autoAccept: true` to `StartTrainingAsync()` to automatically accept on success.

### Configure Mental Command (Optional)

After loading a profile, set which actions are active and adjust their sensitivity (1–10):

```csharp
await runtime.SimpleBCI.ConfigureMentalCommandAsync(
    actionSensitivities: new Dictionary<string, int> { { "push", 7 }, { "pull", 5 } },
    activeActions: new List<string> { "push", "pull" }
);
```

### Read Subscribed Data

Call `TakeLatestSample()` in `Update()` or on a polling timer. The stream must be subscribed at `ConnectHeadsetAsync()` or via `SubscribeDataAsync()`.

**Mental Command** — requires `LoadProfileAsync()` first for meaningful output:

```csharp
if (runtime.Headset.TakeLatestSample(headsetId, DataSampleType.MentalCommand, out var sample)
    && sample is MentalCommandDataSample mc)
{
    Debug.Log($"Action: {mc.Action}  Power: {mc.Power}");
}
```

**Device Info** (battery + contact quality):

```csharp
if (runtime.Headset.TakeLatestSample(headsetId, DataSampleType.DeviceInfo, out var sample)
    && sample is DeviceInformationSample devInfo)
{
    Debug.Log($"Battery: {devInfo.Battery?.AveragePercent}%  CQ Overall: {devInfo.CQOverall}");
    if (devInfo.CQValues.TryGetValue("T7", out var t7))
        Debug.Log($"T7 CQ: {t7}");
    if (devInfo.CQValues.TryGetValue("T8", out var t8))
        Debug.Log($"T8 CQ: {t8}");
}
```
