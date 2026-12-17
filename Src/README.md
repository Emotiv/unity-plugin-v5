# Emotiv Cortex SDK for Unity

A Unity package for building Unity applications that work with Emotiv headsets. This SDK provides easy APIs for authentication, headset connection, real-time data streaming, and BCI training workflows.

**Supported Platforms:**
- **Mobile**: Android and iOS (real headsets only)
- **Desktop**: macOS and Windows as standalone application or in the Unity Editor (Editor must run on the matching OS, e.g. macOS Editor on a macOS machine, Windows Editor on a Windows machine)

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

> **Native plug-in notice:** This SDK includes native plug-ins. According to [Unity documentation](https://docs.unity3d.com/Manual/plug-in-inspector.html), once Unity loads a native plug-in, it remains loaded for the current Editor session. After changing native plug-in code, restart the Unity Editor to apply the changes; otherwise, the Editor continues using the previously loaded version. This also applies when running the plug-in in Play mode, provided that its architecture matches the running Editor.

#### 3. Create a Cortex App

Register your Cortex App ID to begin development.

**Client ID and Client Secret**

After registering your Cortex App ID, EMOTIV automatically generates the following credentials for your software application:

- **Client ID** (also called **App ID**): a public identifier for your developer application.

- **Client Secret**: a private key used to prove your app is allowed to request access (used during authentication/authorization). Keep it confidential. Do not embed it in public repositories or client-side apps.

After creating the credentials, contact [Emotiv Customer Support](https://www.emotiv.com/contact) to grant authentication permission for your application. Without this permission, authentication may fail with a **Mismatching redirect URI** error.

To learn how to register your Cortex App ID and begin development, refer to this [guide](https://www.emotiv.com/knowledge-base/register-cortex-app-id-sdk).

#### 4. Configure application credentials and log level

After package installation, configure SDK settings in the Unity Editor:

1. Open **Tools > Emotiv Cortex SDK > Configuration**.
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

#### 5. Validate configuration

Open **Tools > Emotiv Cortex SDK** and go to the **Validation** tab.

Click **Validate All** to check the SDK configuration and platform requirements. Use the fix button shown in the relevant validation section to apply an automatic fix.

> **Before applying automatic fixes**, make sure:
> - **Client ID** and **Client Secret** are filled in the **Config** tab.
> - **Custom Main Manifest** (Android only) is enabled in **Player Settings > Android > Publishing Settings**.

The **SDK Configuration** section checks that `CortexRuntimeBootstrapper` has been added to the current scene. If it is missing, click **Add Bootstrapper to Scene**. This bootstrapper is required on every supported platform, not only for VR.

![Emotiv Cortex SDK Validation](./Images~/cortex-settings-validation.png)

**Android validation** checks and fixes:
- Required Bluetooth and location permissions in `AndroidManifest.xml`
- `UniWebViewAuthenticationActivity` deep-link intent filter (required for OAuth redirect)

> **Note:** After applying the Android fixes, rebuild your project to apply the manifest changes.

**iOS** requires no additional setup — the post-build step handles `Info.plist` automatically.

**VR validation** (only shown once **Enable VR Support** is turned on in the **Config** tab) checks and fixes:
- The required VR WebView asset (e.g. Vuplex 3D WebView) is imported into the project
- VR support is synced for the active supported build target
- A VR login WebView component is assigned on the scene's `CortexRuntimeBootstrapper` (and auto-resolves the common mistake of assigning the GameObject instead of its WebView component)

See [VR Application Support](#vr-application-support) below for full setup steps.

### Step 2: Add the Bootstrapper

[`CortexRuntimeBootstrapper`](Runtime/API/CortexRuntimeBootstrapper.cs) owns the SDK runtime and keeps it alive across scene transitions. Use **Tools > Emotiv Cortex SDK > Add Bootstrapper to Current Scene** to add it to your scene from the editor.

![Add Cortex Runtime Bootstrapper](./Images~/add-cortex-runtime-bootstrapper.png)

> After clicking **Save Configuration** in Step 1.4, the `EmotivCortexSettings.asset` is created in the `Assets/Settings` folder. After adding the bootstrapper, select the `CortexRuntimeBootstrapper` GameObject and assign this asset to the **Settings** field in the Inspector (shown above).

Service roles:

- [`CortexRuntimeManager`](Runtime/API/ICortexRuntimeManager.cs): root runtime container for all Cortex services.
- [`AuthService`](Runtime/API/Interfaces/IAuthService.cs): login state, app authorization (`GetApiInfoAsync`, `LoginAsync`, `InitAsync`).
- [`HeadsetService`](Runtime/API/Interfaces/IHeadsetService.cs): BLE scan, headset connect/disconnect, stream subscribe, sample retrieval.
- [`SimpleBCIService`](Runtime/API/Interfaces/ISimpleBCIService.cs): profile load and BCI training workflows.
- [`RecordService`](Runtime/API/Interfaces/IRecordService.cs): start and stop recording, marker creation and update.

The bootstrapper is scene-based. Add it to your first scene, then access `CortexRuntimeBootstrapper.CortexRuntime` from other scripts once the scene loads.

> **Note about Bluetooth Permissions**: 
> - **Android**: Bluetooth permissions are automatically requested by the bootstrapper when the runtime initializes. No manual permission code is required.
> - **iOS**: No additional permission setup is needed — the post-build step handles everything.

```csharp
using Emotiv.Cortex.API;
using UnityEngine;

public sealed class GameController : MonoBehaviour
{
    private async void Start()
    {
        while (CortexRuntimeBootstrapper.CortexRuntime == null)
        {
            await System.Threading.Tasks.Task.Delay(1000);
        }

        var result = await CortexRuntimeBootstrapper.CortexRuntime.Auth.GetApiInfoAsync();
        if (result.IsSuccess)
        {
            Debug.Log("Cortex runtime is ready.");
        }
    }
}
```
Use `CortexRuntimeBootstrapper.CortexRuntime` as your shared runtime instance.

---

### Step 3: Authentication & Authorization

[`AuthService`](Runtime/API/Interfaces/IAuthService.cs) manages authentication and authorization. The authentication flow differs by platform:

**Authentication Flow:**
1. Check the user's login state using `GetApiInfoAsync()`.
2. If the user is logged in but the app is not authorized, call `InitAsync()`.
3. If the user is not logged in, call `LoginAsync()` to open the login screen.

**Platform-Specific Login Behavior:**

- **Mobile (Android/iOS)**: A webview opens inside your app. After successful login, you are automatically redirected back to the application.
- **Windows and macOS (Editor and Standalone)**: Calling `LoginAsync()` opens a native WebView window for authentication. After authentication succeeds, the authorization code is processed automatically and the WebView window closes.
- **VR headsets (requires Vuplex 3D WebView)**: see [VR Headset Support](#vr-application-support) below.

Below is the key logic:

```csharp
public sealed class GameController : MonoBehaviour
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

### VR Application Support

The VR sample scene demonstrates how a VR application uses the Emotiv Cortex SDK to connect
to Emotiv headsets and subscribe to data streams. For VR applications running on devices such as
HTC Vive Focus Vision, the platform's
native/system browser windows are not visible to someone wearing the VR device. VR Support is an
optional SDK feature that performs the login flow inside an embedded 3D WebView instead. The current SDK version only supports the
[Vuplex 3D WebView](https://vuplex.com/webview) asset for this — it is a required dependency once
you enable VR Support, not one of several interchangeable options.

> **Supported VR application targets:** Windows PCVR and Android standalone VR devices.

> **Prerequisite:** Vuplex 3D WebView is a separate, commercially-licensed asset — it is **not**
> included with the Cortex SDK. Purchase and import the appropriate Vuplex package for your target
> platform (e.g. "3D WebView for Android" for standalone Android VR headsets or the Windows package
> for Windows PCVR) into your project before proceeding. VR Support cannot function without Vuplex.

**Setup:**

1. Open **Tools > Emotiv Cortex SDK > Configuration**, go to the **Config** tab, check **Enable VR
   Support**, and click **Save Configuration**. The SDK keeps the required build settings in sync
   for you — no manual Scripting Define Symbols editing needed.
2. Import Vuplex 3D WebView into your project (e.g. under `Assets/Vuplex`).
3. Add a `CanvasWebViewPrefab` instance to your scene (e.g. `CanvasWebViewPrefab.prefab` from the
   Vuplex package), and position/scale it under your VR camera rig as needed — the SDK does not
   change its position for you. Should leave the GameObject **disabled** in the scene; `LoginAsync()`
   enables it automatically when needed and disables it again once login completes.
4. Go to the **Validation** tab and expand **VR Validation** to confirm everything is set up
    correctly. After adding the `CortexRuntimeBootstrapper`, click **Fix VR Issue** to auto-assign
    the WebView to its **Vr Login Web View Prefab** field and resolve other common issues. If the
    bootstrapper is missing, use **Add Bootstrapper to Scene** in the **SDK Configuration** section
    first.

![VR sample scene overview](./Images~/vr-sample-scene-overview.png)

*The VR sample scene combines the Unity VR setup, Cortex runtime bootstrapper, and login WebView.*

For the complete setup and headset workflow, see the
[VR Headset Streaming Sample guide](Samples~/VR%20Demo/README.md).

Once configured, calling `LoginAsync()` automatically enables the webview if it's disabled, loads
the authorization URL into it, extracts the authorization code once the user completes login, and
disables the webview again — no extra glue code is required in your app. If VR Support isn't
enabled, or no webview is assigned, `LoginAsync()` falls back to the default platform login flow
described above.

---



After authorization, you can connect to a headset. If you don't have a physical headset, you can set up a virtual headset for testing on macOS Editor.

1. **Start Scanning**:
   > Starts scanning for headsets. The scan runs for about 20 seconds and will return a result when finished. You can call this API again to restart scanning.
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
   > Connects to a headset, creates a working session, and subscribes to the selected input data streams using the API. Both virtual and real headsets use the same API.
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

#### Setting Up a Virtual Headset (macOS and Windows Editor Only)

If you don't have a physical headset, you can use the Virtual Headset Simulator to develop and test your application. Once powered on, a virtual headset behaves exactly like a real headset.

**Step 1: Enable Virtual Headset Manager**

1. Select your `CortexRuntimeBootstrapper` GameObject in the scene.
2. In the Inspector, find the **Virtual Headset Manager** component.
3. Check the **Enable Virtual Headset Manager** checkbox to activate the simulator.

![Virtual Headset Manager](./Images~/virtual-headsets-manager.png)

The Virtual Headset Manager refreshes its list once after authorization. The list is refreshed again after creating, updating, powering on or off, or deleting a virtual headset. To request the latest list manually, click **Refresh** in the Virtual Headset List section of the Inspector.

**Step 2: Create a Virtual Headset**

1. In the Virtual Headset Manager Inspector, click **Add Virtual Headset**.
2. Select the headset type:
   - **MN8**
   - **Insight** (choose version 1.0 or 2.0)
3. Enter a name for your virtual headset (e.g., "DevHeadset").
4. Click **Create Virtual Headset**.

The virtual headset is now created but **powered off**. All sensors start with contact quality set to 4.

**Step 3: Turn On the Virtual Headset**

1. In the Virtual Headset Manager Inspector, locate your newly created virtual headset in the list.
2. Click the **Power On** button.

Once powered on, your virtual headset will appear in the headset list returned by [`GetHeadsets()`](Runtime/API/Interfaces/IHeadsetService.cs) and can be scanned and connected using the steps above.

**Step 4: Configure Virtual Headset Metrics (Optional)**

With the virtual headset powered on, you can simulate different conditions and performance metrics:

1. **Battery Level**: Choose one of the supported battery levels (20%, 40%, 60%, 80%, 100%).
2. **Contact Quality**: Set contact quality for individual sensors (0–4).
3. **Mental Command**: Simulate mental command actions (e.g., "push", "pull") and power levels.
4. **Performance Metrics**: Configure each performance metric by:
   - Enabling or disabling individual metrics (active/inactive toggle)
   - Setting the score or value for each metric

After making changes, click **Save** to apply them. These changes will immediately be reflected in the data streams subscribed from your virtual headset.

**Example**: If you subscribe to `DataSampleType.PerformanceMetrics` and `DataSampleType.MentalCommand`, you will see the simulated values in your `TakeLatestSample()` calls.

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
var neutralResult = await Runtime.SimpleBCI.StartTrainingAsync("MC", "neutral");
if (!neutralResult.IsSuccess)
{
    Debug.LogError($"Neutral training failed: {neutralResult.Error?.Message}");
    return;
}
```

Train a custom action and manually accept or reject the result. Check the response for success and training status:

```csharp
var result = await Runtime.SimpleBCI.StartTrainingAsync("MC", "push", autoAccept: false);
if (result.IsSuccess && result.Data?.TrainingSucceeded == true)
{
    await Runtime.SimpleBCI.AcceptTrainingAsync("MC");
    // or: await Runtime.SimpleBCI.CancelTrainingAsync("MC");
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

**Query Records**:
> Retrieve the records for the current user, with optional paging, ordering, and filters (keyword, tags, date range, duration, license).

```csharp
var recordsResult = await Runtime.Record.GetRecordsAsync(
    pageSize: 10,
    page: 0,
    orderBy: "startDatetime",
    ascendingOrder: false,
    keyword: "session",
    tags: new List<string> { "tag1" }
);

if (!recordsResult.IsSuccess)
{
    Debug.LogError($"Failed to get records: {recordsResult.Error?.Message}");
}
else
{
    foreach (var record in recordsResult.Data)
    {
        Debug.Log($"Record {record.RecordId}: {record.Title}");
    }
}
```

**Export a Record**:
> Export one or more data streams from a stopped record to files in an existing folder on disk, in CSV, EDF, EDFPLUS, or BDFPLUS format.

```csharp
var exportResult = await Runtime.Record.ExportRecordAsync(
    recordId: recordId,
    folder: "C:/Exports",
    format: "CSV",
    streams: new List<string> { "eeg", "mot" }
);

if (!exportResult.IsSuccess)
{
    Debug.LogError($"Failed to export record: {exportResult.Error?.Message}");
}
else
{
    Debug.Log($"Record exported: {exportResult.Data}");
}
```
