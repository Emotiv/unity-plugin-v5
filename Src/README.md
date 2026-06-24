# Emotiv Cortex SDK

A Unity package for building Unity applications that work with Emotiv headsets. This SDK provides easy APIs for authentication, headset connection, real-time data streaming, and BCI training workflows, supporting both Android and iOS platforms.

---

## Getting Started

### Step 1: Setup

Before building your Unity application with Emotiv Cortex SDK, complete the setup below.

#### 1. Get the tarball

Contact Emotiv to request the Cortex SDK package tarball. You will receive a `.tgz` file in a format similar to `com.emotiv.cortex-5.0.0-release.1.tgz`.

The package includes all required native libraries for Android and iOS. No additional SDK download is required.

#### 2. Install package from tarball via Package Manager

Install the SDK package from local tarball in Unity Package Manager.

For the official step-by-step UI flow, see [Unity Package Manager documentation](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-tarball.html).

#### 3. Create a Cortex App

Register your Cortex App ID to begin development.

**Client ID and Client Secret**

After registering your Cortex App ID, EMOTIV automatically generates the following credentials for your software application:

- **Client ID** (also called **App ID**): a public identifier for your developer application.

- **Client Secret**: a private key used to prove your app is allowed to request access (used during authentication/authorization). Keep it confidential. Do not embed it in public repositories or client-side apps.

To learn how to register your Cortex App ID and begin development, refer to this [guide](https://www.emotiv.com/knowledge-base/register-cortex-app-id-sdk).

#### 4. Configure application credentials and log level

After package installation, configure SDK settings in the Unity Editor:

1. Open **Tools > Emotiv Cortex SDK**.
2. In the **Config** tab, enter your **Client ID** and **Client Secret**.
3. (Optional) Enable **Debug Log** and choose a log level.
4. Click **Save Configuration**.

![Emotiv Cortex SDK settings](./Images~/cortex-settings.png)

Notes about logging behavior:

- Log level applies to **Cortex SDK internal logs only**.
- If log level is **Info**, all SDK logs are shown.
- If log level is **Warning**, only warning and error logs are shown.
- If log level is **Error**, only error logs are shown.
- Note that the error logs is always printed, even when **Debug Log** is disabled.

Settings are saved to `Assets/Settings/EmotivCortexSettings.asset` and automatically added to Preloaded Assets in Player Settings, so your runtime initialization can load them.

#### 5. macOS build preprocessing

The SDK now ships with its own editor-side build preprocess hook for macOS. It automatically removes stale `.app` output before a StandaloneOSX build and patches the Qt framework `Versions/A/Headers` folders in PackageCache so Unity's macOS build pipeline can resolve the framework symlink target correctly.

Do not add a project-local `CleanBuildPreprocess.cs` for this SDK unless you are intentionally overriding the package behavior.

#### 6. Configure authentication redirect (Android manual, iOS automatic)

The SDK uses UniWebView for login and redirect handling.

- **iOS**: UniWebView captures the redirect URL inside the app's private environment. No additional deep-link setup is required in this section.
- **Android**: Deep linking must be configured so authentication can return to your app.

For Android, follow [Unity manual: Deep linking on Android](https://docs.unity3d.com/6000.4/Documentation/Manual/deep-linking-android.html), and make sure your project customizes both:

- `AndroidManifest.xml` (intent filter for the redirect URI)
- `mainTemplate.gradle` (manifest placeholders for scheme values)

> **Note:** In **Player Settings > Resolution and Presentation**, set **Application Entry Point** to **UnityPlayerActivity**.

Demo snippet for `AndroidManifest.xml`:

```xml
<application>
    <!--Used when Application Entry is set to Activity, otherwise remove this activity block-->
    <activity android:name="com.unity3d.player.UnityPlayerActivity"
              android:theme="@style/UnityThemeSelector"
              android:exported="true">
        <intent-filter>
            <action android:name="android.intent.action.MAIN" />
            <category android:name="android.intent.category.LAUNCHER" />
        </intent-filter>
        <meta-data android:name="unityplayer.UnityActivity" android:value="true" />
    </activity>
    <activity
        android:name="com.onevcat.uniwebview.UniWebViewAuthenticationActivity"
        android:exported="true"
        android:launchMode="singleTask">
        <intent-filter>
            <action android:name="android.intent.action.VIEW" />
            <category android:name="android.intent.category.DEFAULT" />
            <category android:name="android.intent.category.BROWSABLE" />
            <data android:scheme="${customScheme}" android:host="authorize" />
        </intent-filter>
    </activity>
</application>
```

Demo snippet for `mainTemplate.gradle`:

```groovy
// Set client_id for development environment
String client_id = "your_application_client_id"
String value = client_id.md5()
manifestPlaceholders = [
        'customScheme': 'emotiv-' + value,
        "appAuthRedirectScheme": ""
]
```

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

`NSBluetoothAlwaysUsageDescription` is added to `Info.plist` automatically by the iOS post-build step ([CortexPostBuildProcessor.cs](Editor/PostProcessBuild/CortexPostBuildProcessor.cs)). No manual update is required.

---

### Step 3: Bootstrap Runtime Manager

[`CortexRuntimeManager`](Runtime/API/CortexRuntimeManager.cs) is the SDK entry point and lifecycle owner. It configures SDK logging, creates the Cortex API connection, and lazily exposes service instances.

Service roles:

- [`CortexRuntimeManager`](Runtime/API/ICortexRuntimeManager.cs): root runtime container for all Cortex services.
- [`AuthService`](Runtime/API/Interfaces/IAuthService.cs): login state, app authorization (`GetApiInfoAsync`, `LoginAsync`, `InitAsync`).
- [`HeadsetService`](Runtime/API/Interfaces/IHeadsetService.cs): BLE scan, headset connect/disconnect, stream subscribe, sample retrieval.
- [`SimpleBCIService`](Runtime/API/Interfaces/ISimpleBCIService.cs): profile load and BCI training workflows.
- [`RecordService`](Runtime/API/Interfaces/IRecordService.cs): start and stop recording, marker creation and update.

Create a startup script (for example, `CortexRuntimeBootstrapper.cs`) and initialize the runtime from saved `CortexSettings`.

> **Note:** Handle Bluetooth permission requests in **Step 2: Grant Bluetooth Permission**.

```csharp
using Emotiv.Cortex.API;
using Emotiv.Cortex.Settings;
using UnityEngine;

public sealed class CortexRuntimeBootstrapper : MonoBehaviour
{
    public static ICortexRuntimeManager Runtime { get; private set; }
    private static CortexRuntimeBootstrapper _instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateOnAppLoad()
    {
        if (_instance != null) return;

        var bootstrapObject = new GameObject("CortexRuntimeBootstrapper");
        _instance = bootstrapObject.AddComponent<CortexRuntimeBootstrapper>();
        DontDestroyOnLoad(bootstrapObject);
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        if (Runtime != null) return;

        // On Android, make sure Bluetooth permissions are requested in Step 2 before runtime usage.

        var settings = CortexSettings.Load();
        if (settings == null)
        {
            Debug.LogError("EmotivCortexSettings asset not found. Configure it via Tools > Emotiv Cortex SDK.");
            return;
        }

        Runtime = new CortexRuntimeManager(settings.ToRuntimeConfig());
    }
}
```

In the next steps, use `CortexRuntimeBootstrapper.Runtime` as your shared runtime instance.

---

### Step 4: Authentication & Authorization

[`AuthService`](Runtime/API/Interfaces/IAuthService.cs) will manage authentication and authorization. The flow is as follows:
1. Check the user's login state using `GetApiInfoAsync()`.
2. If the user is logged in but the app is not authorized, call `InitAsync()`.
3. If the user is not logged in, call `LoginAsync()` to open an embedded webview for login and redirect back to the application.

Below is the key logic:

```csharp
public sealed class CortexRuntimeBootstrapper : MonoBehaviour
{
    private async void Start()
    {
        if (Runtime == null) return;

        var result = await Runtime.Auth.GetApiInfoAsync();
        if (!result.IsSuccess)
        {
            Debug.LogError("Failed to retrieve API info: " + result.Error?.Message);
            return;
        }

        if (result.Data.User == null || string.IsNullOrEmpty(result.Data.User.EmotivId))
        {
            // User not logged in — open login screen
            var loginResult = await Runtime.Auth.LoginAsync();
            if (loginResult.IsSuccess && loginResult.Data.InitDone)
            {
                // Authorization successful
                Debug.Log("Authorization successful");
            }
        }
        else if (!result.Data.InitDone)
        {
            // User logged in — authorize the app
            var initResult = await Runtime.Auth.InitAsync();
            if (initResult.IsSuccess)
            {
                // Authorization successful
                Debug.Log("Authorization successful");
            }
        }
    }
}
```

---

### Step 5: Scan & Connect Headset

To use an Emotiv headset, follow these steps to scan for available devices, connect to one, and start receiving data streams.

1. **Start a Bluetooth Scan**:
   > Starts scanning for headsets. The scan runs for about 20 seconds and will return result when finished. You can call this API again to restart scanning.
   ```csharp
   await Runtime.Headset.ScanHeadsetAsync();
   ```

2. **Find Available Headsets**:
   > Call this API at any time to get the current list of available headsets. You don't need to wait for the scan to finish—the list updates automatically as headsets are found or lost.
   ```csharp
   var headsets = Runtime.Headset.GetHeadsets();
   if (headsets.Count == 0)
   {
       Debug.Log("No headsets found. Ensure the device is powered on and in range.");
       return;
   }
   ```

3. **Connect to a Headset and Subscribe Data**:
   > Connects to a headset, creates a working session, and subscribes to the selected input data streams using the API.
   ```csharp
   var result = await Runtime.Headset.ConnectHeadsetAsync(
       headsets[0].Id,
       streams: new List<DataSampleType> { DataSampleType.ContactQuality, DataSampleType.MentalCommand }
   );

   if (!result.IsSuccess)
   {
       Debug.LogError($"Failed to connect: {result.Error.Message}");
   }
   else
   {
       Debug.Log("Headset connected successfully.");
   }
   ```

---

## What You Can Do Next

With authorization and headset connection complete, you can now use the SDK's main features: BCI training, real-time live data streaming, session recording (planned), and markers (planned). The sections below walk through each workflow.

### Train Mental Command

[`SimpleBCIService`](Runtime/API/Interfaces/ISimpleBCIService.cs) (`Runtime.SimpleBCI`) manages BCI training workflows after an active headset session is established.

Load a profile first, then train actions. `LoadProfileAsync(headsetId)` loads an existing profile for the headset or creates a new one if none exists. Make sure you pass the correct `headsetId` (from the connected headset) and await the response:

```csharp
// Load or create profile for this headset
var profileResult = await Runtime.SimpleBCI.LoadProfileAsync(headsetId);
if (!profileResult.IsSuccess)
{
    Debug.LogError($"Failed to load profile: {profileResult.Error?.Message}");
    return;
}
```

Train the neutral baseline (required before training other actions):

```csharp
var neutralResult = await Runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "neutral");
if (!neutralResult.IsSuccess)
{
    Debug.LogError($"Neutral training failed: {neutralResult.Error?.Message}");
    return;
}
```

Train a custom action and manually accept or reject the result. Check the response for success and training status:

```csharp
var result = await Runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "push", autoAccept: false);
if (result.IsSuccess && result.Data?.TrainingSucceeded == true)
{
    await Runtime.SimpleBCI.AcceptTrainingAsync("mentalCommand");
    // or: await Runtime.SimpleBCI.CancelTrainingAsync("mentalCommand");
}
else
{
    Debug.LogError($"Training failed: {result.Error?.Message}");
}
Debug.Log($"Score: {result.Data?.TrainingScore}");
```

> Pass `autoAccept: true` to `StartTrainingAsync()` to automatically accept on success.

### Configure Mental Command (Optional)

After loading a profile, set which actions are active and adjust their sensitivity (1–10). Ensure you provide valid action names and sensitivity values:

```csharp
var configResult = await Runtime.SimpleBCI.ConfigureMentalCommandAsync(
    actionSensitivities: new Dictionary<string, int> { { "push", 7 }, { "pull", 5 } },
    activeActions: new List<string> { "push", "pull" }
);
if (!configResult.IsSuccess)
{
    Debug.LogError($"Configure failed: {configResult.Error?.Message}");
}
```

### Read Subscribed Data

Call `TakeLatestSample()` in `Update()` or on a polling timer. The stream must be subscribed at `ConnectHeadsetAsync()` or via `SubscribeDataAsync()`.

[`HeadsetService`](Runtime/API/Interfaces/IHeadsetService.cs) (`Runtime.Headset`) provides the API for reading data samples.

**Mental Command** — requires `LoadProfileAsync()` first for meaningful output:

```csharp
if (Runtime.Headset.TakeLatestSample(headsetId, DataSampleType.MentalCommand, out var sample)
    && sample is MentalCommandDataSample mc)
{
    Debug.Log($"Action: {mc.Action}  Power: {mc.Power}");
}
```

**Contact Quality** (battery + contact quality):

```csharp
if (Runtime.Headset.TakeLatestSample(headsetId, DataSampleType.ContactQuality, out var sample)
    && sample is ContactQualityDataSample cqInfo)
{
    Debug.Log($"Battery: {cqInfo.Battery?.AveragePercent}%  CQ Overall: {cqInfo.Overall}");
    if (cqInfo.Sensors.TryGetValue("T7", out var t7))
        Debug.Log($"T7 CQ: {t7}");
    if (cqInfo.Sensors.TryGetValue("T8", out var t8))
        Debug.Log($"T8 CQ: {t8}");
}
```

### Recording & Markers

[`RecordService`](Runtime/API/Interfaces/IRecordService.cs) (`Runtime.Record`) manages session recording and marker management workflows. You can start recording sessions, create markers to label events, update markers with additional metadata or convert them to interval markers, and stop recordings.

**Start a Recording Session**:
> Start a new recording session for the active headset. Provide a title and optionally add a description and tags for organization.

```csharp
var recordResult = await Runtime.Record.StartRecordAsync(
    headsetId: headsetId,
    title: "Recording title",
    description: "Record description",
    tags: new List<string> { "tag1", "tag2" }
);

if (!recordResult.IsSuccess)
{
    Debug.LogError($"Failed to start record: {recordResult.Error?.Message}");
    return;
}

var recordId = recordResult.Data.RecordId;
Debug.Log($"Recording started with ID: {recordId}");
```

**Create a Marker**:
> Create a marker at a specific time during an active recording. Markers label events or moments in the recording. The `value` parameter can be numeric (int or double) or string. The `time` parameter is in seconds since Unix epoch as a `double` — fractional seconds are supported for sub-second precision (e.g., `1780460518.123456`).

```csharp
double markerTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
var markerResult = await Runtime.Record.CreateMarkerAsync(
    recordId: recordId,
    label: "Marker label",
    time: markerTime,
    value: 1  // can be numeric (int, double) or string
);

if (!markerResult.IsSuccess)
{
    Debug.LogError($"Failed to create marker: {markerResult.Error?.Message}");
}
else
{
    Debug.Log($"Marker created with ID: {markerResult.Data.MarkerId}");
}
```

**Update Marker**:
> Update an existing marker by setting an `endTime` to convert it into an interval marker and/or add additional metadata (extras). Interval markers span a duration from their creation time to the specified end time. `endTime` follows the same format as `time` — seconds since Unix epoch as a `double`, with fractional seconds supported.

```csharp
double markerEndTime = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
var updateResult = await Runtime.Record.UpdateMarkerAsync(
    recordId: recordId,
    markerId: markerResult.Data.MarkerId,
    endTime: markerEndTime,  // converts to interval marker if set endTime for marker
    extras: new Newtonsoft.Json.Linq.JObject
    {
        { "key1", 0.95 },
        { "key2", 85 }
    }
);

if (!updateResult.IsSuccess)
{
    Debug.LogError($"Failed to update marker: {updateResult.Error?.Message}");
}
else
{
    Debug.Log("Marker updated successfully");
}
```

**Stop Recording Session**:
> Stop the active recording session for the specified headset. Once stopped, no further markers can be created for this recording.

```csharp
var stopResult = await Runtime.Record.StopRecordAsync(headsetId);
if (!stopResult.IsSuccess)
{
    Debug.LogError($"Failed to stop recording: {stopResult.Error?.Message}");
}
else
{
    Debug.Log("Recording stopped successfully");
}
```
