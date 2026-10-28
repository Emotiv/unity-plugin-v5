# VR Headset Streaming Sample

This sample scene demonstrates how a VR application uses the Emotiv Cortex SDK to connect
to Emotiv headsets and subscribe to data streams. It shows the complete headset workflow:

1. Initialize the Cortex SDK.
2. Log in and authorize the Cortex application.
3. Scan for nearby headsets.
4. Select and connect to a headset.
5. Subscribe to the Contact Quality data stream.
6. Read and display Contact Quality values in the Unity UI.

The sample subscribes to Contact Quality to keep the example simple. The Cortex SDK supports additional data streams that you can request when connecting to a headset.

## Requirements

Before importing or opening this sample, make sure you have:

- Should install Unity 6000.0 or later.
- The prerequisites described in the [Cortex SDK README](../../README.md), including an Emotiv account, Cortex application credentials, and a supported headset or virtual headset where supported.
- A VR-capable Unity project with a compatible XR provider for your target VR device.
- The Vuplex 3D WebView asset for the VR login flow.

## Dependencies

### Unity packages and samples

Install these packages from `Window > Package Manager`:

- [XR Interaction Toolkit 3.6.1](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.6/manual/index.html). The sample was developed and tested with this version.
- [Input System](https://docs.unity3d.com/Packages/com.unity.inputsystem@latest/manual/index.html). Required by the XR Interaction Toolkit Starter Assets and XR Interaction Simulator for action-based controller input.
- [XR Plug-in Management](https://docs.unity3d.com/Manual/XRPluginManagement.html). Provides the project settings used to select and initialize the XR provider for the target platform.
- An [OpenXR provider package](https://docs.unity3d.com/Packages/com.unity.xr.openxr@latest/manual/index.html) for compatible target devices. A provider is not required for the optional phone touch fallback.

The XR Interaction Toolkit uses the new Input System, while the optional `MobileTouchXRController` uses Unity's legacy `Input.GetTouch()` API. Set `Edit > Project Settings > Player > Other Settings > Active Input Handling` to **Both** so both VR input and the Android touch fallback work.

After installing XR Interaction Toolkit, select it in Package Manager and import these samples from its **Samples** section:

- **Starter Assets**: provides the XR Origin and Teleportation Environment used by `CortexVrExample.unity`.
- **XR Interaction Simulator**: provides the XR Interaction Simulator used for testing.

The sample also requires TextMeshPro Essentials. Import it from `Window > TextMeshPro > Import TMP Essential Resources` after installing the Input System and XR packages.

Import both XR Toolkit samples and TMP Essentials before opening the scene. They are Unity/XR resources, not part of the Emotiv Cortex SDK package.

### Vuplex 3D WebView

This sample uses Vuplex 3D WebView to display the Emotiv authorization page inside the VR environment.

Vuplex is a separate, commercially licensed asset. It is not included with the Emotiv Cortex SDK and is not downloaded automatically when this sample is imported. For evaluation, you can [request a free 14-day 3D WebView trial](https://store.vuplex.com/free-trials/) through the Vuplex Developer Dashboard. For production use, purchase and import the Vuplex package that matches your target platform.

Examples:

- Use 3D WebView for Android for standalone Android VR headsets.
- Use the Windows 3D WebView package for officially supported Windows PCVR.

> This sample is documented for Android standalone VR and Windows PCVR. Install Vuplex before opening or running the sample scene. Missing Vuplex assemblies can cause compile errors or missing script references.

## Set up the project

Complete these steps before entering Play mode.

### 1. Import the sample and dependencies

1. Open the project containing the Emotiv Cortex SDK package.
2. In `Window > Package Manager`, select `Emotiv Cortex SDK`, expand **Samples**, and import **VR Demo**.
3. Install the Unity packages and import the XR Interaction Toolkit samples and TMP Essentials listed in [Dependencies](#dependencies).
4. Install and configure the XR provider for your target platform, then wait for Unity to finish compiling.

### 2. Enable VR Support and import Vuplex

1. Import the appropriate Vuplex 3D WebView package for your target platform.
2. Open `Tools > Emotiv Cortex SDK > Configuration`, go to the **Config** tab, check **Enable VR
   Support**, and click **Save Configuration**. The SDK keeps the required build settings in sync
   automatically — no manual scripting define symbols needed.
3. Wait for Unity to recompile.

### 3. Open and configure the scene

1. Open `Assets/Samples/Emotiv Cortex SDK/<version>/VRDemo/Scenes/CortexVrExample.unity`.
2. Locate the Vuplex `CanvasWebViewPrefab`, place it in front of the VR camera, and keep it disabled.
3. Configure the Cortex application credentials according to the main SDK README.
4. Open `Tools > Emotiv Cortex SDK > Configuration > Validation`, expand **VR Validation**, and click
   **Validate All**, then **Fix VR Issue**, to auto-assign the WebView to `CortexRuntimeBootstrapper`'s
   `Vr Login Web View Prefab` field and confirm the rest of the setup.

The scene includes the XR setup and `CortexRuntimeBootstrapper`. `LoginAsync()` enables the assigned WebView during login and disables it after the flow completes. Do not commit private client secrets.

![VR sample scene overview](../../Images~/vr-sample-scene-overview.png)

*The sample scene combines the Unity VR setup, Cortex runtime bootstrapper, and login WebView.*

### Optional: test on Android without a VR device

To test the scene on a regular Android device, add `MobileTouchXRController` to the scene's **XR Origin** GameObject. The component creates touch controls at runtime for movement, camera look, controller movement, and left/right controller clicks.

1. Select the **XR Origin** in `CortexVrExample.unity`.
2. Add the `MobileTouchXRController` component.
3. Build and run the scene on an Android device.
4. Use the on-screen controls to move and interact with the sample UI and Vuplex WebView.

The component automatically finds the camera and controller objects when they use the standard names **Main Camera**, **Left Controller**, and **Right Controller**. Assign the references manually in the Inspector if your XR Origin uses different names. This is a touch-testing fallback; validate the final experience with the target physical VR device.

## How the example works

### Initialization

`VrHeadsetStreamingExampleController` waits for the Cortex runtime and Cortex services to become ready. It then calls `GetApiInfoAsync()` to determine whether the user is already authorized.

### Login and authorization

The Login button calls:

```csharp
await CortexRuntime.Auth.LoginAsync();
```

With VR Support enabled and a WebView assigned, the SDK performs the authorization flow inside the VR environment. After successful authorization, the sample enables the headset controls.

### Scan for headsets

The Scan button calls:

```csharp
await CortexRuntime.Headset.ScanHeadsetAsync();
```

The sample refreshes the available headset list and displays the headset IDs in a dropdown.

### Select and connect to a headset

The sample refreshes the headset list every 10 seconds by default. The interval is editable in
the `VrHeadsetStreamingExampleController` Inspector.

- The selected headset is preserved by its ID when the list refreshes.
- A refresh is skipped while the dropdown is open so the user's selection is not interrupted.
- After a successful connection, the dropdown is locked to the connected headset.
- While connected, the sample checks whether the connected headset is still available without
    changing the dropdown.
- If the headset disappears, the sample treats it as an automatic disconnect, unlocks the
    dropdown, updates the controls, and resumes normal refreshes.
- Clicking **Disconnect** disconnects the connected headset, unlocks the dropdown, and refreshes
    the available headset list immediately.

### Connect and subscribe to Contact Quality

When a headset is selected, the sample connects and requests the Contact Quality stream:

```csharp
var streams = new List<DataSampleType>
{
    DataSampleType.ContactQuality
};

var result = await CortexRuntime.Headset.ConnectHeadsetAsync(
    headsetId,
    null,
    streams);
```

After connecting, the sample polls the latest Contact Quality sample and displays the values for each sensor.

### Subscribe to more data

You can request additional streams by adding more `DataSampleType` values to the list passed to `ConnectHeadsetAsync()`.

For example:

```csharp
var streams = new List<DataSampleType>
{
    DataSampleType.ContactQuality,
    // Add other supported data sample types here.
};
```

Use the corresponding Cortex SDK data sample model to read each stream. Refer to the main SDK documentation and API interfaces for the complete list of supported stream types.

For the controller implementation, see
[`VrHeadsetStreamingExampleController.cs`](Scripts/VrHeadsetStreamingExampleController.cs).

## Troubleshooting

### The sample does not compile because `Vuplex.WebView` is missing

Install the correct Vuplex 3D WebView asset. Then open `Tools > Emotiv Cortex SDK > Configuration`,
enable **Enable VR Support** in the **Config** tab, and save — the required build settings are kept
in sync automatically.

### The login page is not visible in VR

Check the following:

- A Vuplex `CanvasWebViewPrefab` is present in the scene.
- The WebView is positioned under or in front of the active XR camera rig.
- The WebView *component* (not just its GameObject) is assigned to `CortexRuntimeBootstrapper > Vr Login Web View Prefab` — use the **Validation** tab's **VR Validation** section to check and auto-fix this.
- The WebView uses a Vuplex package compatible with the current target platform.
- The WebView GameObject is not permanently disabled by another script.

### No headset appears after scanning

Check the following:

- The headset is powered on and available for pairing.
- Bluetooth permissions are enabled where required.
- Cortex services are running and the application is authorized.
- The selected headset is supported by the current platform and SDK version.

### XR objects or prefabs are missing

Install or re-enable XR Interaction Toolkit through Package Manager, then reimport the VR sample. Make sure the XR provider package and its project settings match the target device.
