# Emotiv Unity SDK

A Unity plugin for connecting to Emotiv headsets via Cortex, subscribe data, training.

---

## Quick Start

```csharp
// Initialize
var config = new CortexRuntimeConfig("YOUR_CLIENT_ID", "YOUR_CLIENT_SECRET");
var runtime = new CortexRuntimeManager(config);

// Authentication
var apiInfo = await runtime.Auth.GetApiInfoAsync();
if (apiInfo.Data?.User == null)
    await runtime.Auth.LoginAsync();  // not logged in
else
    await runtime.Auth.InitAsync();   // already logged in

// Scan and connect
await runtime.Headset.ScanHeadsetAsync();
var headsetId = runtime.Headset.GetHeadsets()[0].Id;
await runtime.Headset.ConnectHeadsetAsync(
    headsetId,
    streams: new List<DataSampleType> { DataSampleType.DeviceInfo}
);

// Load training profile and configure mental command info
await runtime.SimpleBCI.LoadProfileAsync(headsetId);
await runtime.SimpleBCI.ConfigureMentalCommandAsync(
    actionSensitivities: new Dictionary<string, int> { { "push", 7 } },
    activeActions: new List<string> { "push" }
);

// Start training (auto-accept on success)
var result = await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "push", autoAccept: true);

// Or manual accept/reject
var result2 = await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "pull", autoAccept: false);
if (result2.IsSuccess && result2.Data?.TrainingSucceeded == true)
    await runtime.SimpleBCI.AcceptTrainingAsync("mentalCommand");  // or CancelTrainingAsync()
```

---

## Installation

1. Add the unity-plugin-v5 as a submodule in your Unity project's `Assets/` directory:
   ```bash
   git submodule add git@github.com:Emotiv/unity-plugin-v5.git Assets/com.emotiv.sdk
   ```
2. Download the Embedded Emotiv Cortex library from Jenkins and place it in the appropriate folder:
   - **Android**: Download `EmotivCortexLib.aar` and place it in `Assets/com.emotiv.sdk/Runtime/Core/Android/EmotivCortexLib/`
   - **iOS**: Download the EmotivCortexLib.xcframework library and place them in `Assets/com.emotiv.sdk/Runtime/Core/Ios/`
3. Ensure these dependencies are present:
   - `Newtonsoft Json Unity Package` (via Unity Package Manager)
4. Add your **Client ID** and **Client Secret** from the [Emotiv Developer Portal](https://www.emotiv.com/developer/).

---

## Workflow

### Essential Step

```
┌─────────────────────────────────────────────────────────┐
│ 1. Authenticate                                         │
│    Auth.GetApiInfoAsync() → Auth.InitAsync()            │
│                          → Auth.LoginAsync()            │
└──────────────────────┬──────────────────────────────────┘
                       │
┌──────────────────────▼──────────────────────────────────┐
│ 2. Connect Headset                                      │
│    ScanHeadsetAsync() → GetHeadsets() →                 │
│    ConnectHeadsetAsync(streams)                         │
└──────────────────────┬──────────────────────────────────┘
                       │
            ┌──────────▼──────────┐
            │ Ready for Features  │
            └─────────────────────┘
```

### Features (After Connected)

| Feature | Steps |
|---------|-------|
| **Train BCI** | LoadProfileAsync() → StartTrainingAsync() → Accept/Cancel |
| **Read Mental Command Detection** | LoadProfileAsync() → TakeLatestSample(MentalCommand) in Update() |
| **Read Battery and CQ** | TakeLatestSample(DeviceInfo) in Update() |

**⚠️ Important:** 
- LoadProfileAsync() must be called first for BCI training and meaningful mental command detection results.
- Subscribe to data streams at ConnectHeadsetAsync() or via SubscribeDataAsync() before reading data with TakeLatestSample().

---

## Usage Examples

### Connect to a Headset

```csharp
await runtime.Headset.ScanHeadsetAsync();
var headsets = runtime.Headset.GetHeadsets();
if (headsets.Count == 0) return;

var result = await runtime.Headset.ConnectHeadsetAsync(
    headsets[0].Id,
    streams: new List<DataSampleType> { DataSampleType.DeviceInfo }
);
if (!result.IsSuccess)
    Debug.LogError($"Connect failed: {result.Error.Message}");
```

### Read DeviceInfo (Battery + CQ)

```csharp
// Call in Update() or on a timer
if (runtime.Headset.TakeLatestSample(headsetId, DataSampleType.DeviceInfo, out var sample)
    && sample is DeviceInformationSample devInfo)
{
    // Overall battery and CQ
    Debug.Log($"Battery: {devInfo.Battery?.AveragePercent}%  CQ Overall: {devInfo.CQOverall}");
    
    // Get individual electrode CQ (T7, T8, etc.)
    if (devInfo.CQValues.TryGetValue("T7", out var t7))
    {
        Debug.Log($"T7 CQ: {t7}");
    }
    if (devInfo.CQValues.TryGetValue("T8", out var t8))
    {
        Debug.Log($"T8 CQ: {t8}");
    }
}
```

### Load Profile and Train (Auto-Accept)

```csharp
await runtime.SimpleBCI.LoadProfileAsync(headsetId);

// Train neutral baseline (auto-accepted on success)
await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "neutral");

// Train custom action (auto-accepted on success)
var result = await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "pull");
Debug.Log($"Score: {result.Data?.TrainingScore}  Succeeded: {result.Data?.TrainingSucceeded}");
```

### Train with Manual Accept / Reject

```csharp
var result = await runtime.SimpleBCI.StartTrainingAsync("mentalCommand", "pull", autoAccept: false);

if (result.IsSuccess && result.Data?.TrainingSucceeded == true)
{
    await runtime.SimpleBCI.AcceptTrainingAsync("mentalCommand"); // call runtime.SimpleBCI.CancelTrainingAsync("mentalCommand") to reject the training
}
```

### Read/Configure Mental Command Detection

```csharp
// Load profile first (required for configuring mental command settings)
await runtime.SimpleBCI.LoadProfileAsync(headsetId);

// Get current mental command info
var mcInfo = runtime.SimpleBCI.GetMentalCommandInfo();

// Configure mental command sensitivity and active actions
var result = await runtime.SimpleBCI.ConfigureMentalCommandAsync(
    actionSensitivities: new Dictionary<string, int> { { "pull", 7 }, { "push", 7 } },
    activeActions: new List<string> { "pull", "push" }
);

if (result.IsSuccess)
{
    // Get updated mental command info after configuration
    var updatedMcInfo = runtime.SimpleBCI.GetMentalCommandInfo();
    Debug.Log($"Actions configured. Available actions: {string.Join(", ", updatedMcInfo.TrainedActions)}");
}
```

### Read Mental Command detection

```csharp
// Load profile first (required for meaningful mental command detection)
await runtime.SimpleBCI.LoadProfileAsync(headsetId);

// Then read mental command samples in Update() or polling loop
if (runtime.Headset.TakeLatestSample(headsetId, DataSampleType.MentalCommand, out var sample)
    && sample is MentalCommandDataSample mc)
{
    Debug.Log($"Action: {mc.Action}  Power: {mc.Power}");
}
```

---

## To Do

- Add DataSample for other data streams: EEG, Motion, Performance metrics etc..
- Inform headset disconnected to the Unity UI
- Add record and marker feature
- Training Facial expression and read "fac" data stream
- Support multiple headsets
- Add some examples to demo how to use the Emotiv Unity SDK APIs
