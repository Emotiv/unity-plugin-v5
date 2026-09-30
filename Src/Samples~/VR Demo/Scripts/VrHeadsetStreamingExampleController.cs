using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using TMPro;
using UnityEngine.UI;

public class VrHeadsetStreamingExampleController : MonoBehaviour
{
    [SerializeField] private float headsetRefreshInterval = 10f;

    public static ICortexRuntimeManager CortexRuntime
    {
        get
        {
            return CortexRuntimeBootstrapper.CortexRuntime;
        }
    }


    [SerializeField] private Button logoutButton;
    [SerializeField] private Button loginButton;
    [SerializeField] private Button scanHeadsetButton;
    [SerializeField] private Button connectHeadsetButton;
    [SerializeField] private Button disconnectHeadsetButton;
    [SerializeField] private TMP_Dropdown headsetDropdown;
    [SerializeField] private TMP_Text messageLogText;
    [SerializeField] private float contactQualityPollInterval = 0.1f;

    private Coroutine contactQualityCoroutine;
    private float headsetRefreshTimer;
    private string connectedHeadsetId;
    private bool isAuthenticated;
    private bool isHeadsetConnected;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    async void Start()
    {
        try
        {
            while (CortexRuntime == null)
            {
                await Task.Delay(1000); // Wait for 1 second before checking again
            }

            while (!CortexRuntime.Auth.IsCortexReady)
            {
                await Task.Delay(1000);
            }

            InitializeApiInfoAsync();
        }
        catch (NullReferenceException nex)
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: Start() - NullReferenceException: {nex.Message}\n{nex.StackTrace}");
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: Start() - Exception: {ex.Message}\n{ex.StackTrace}");
        }
        
    }

    private async void InitializeApiInfoAsync()
    {
        UnityEngine.Debug.Log("VrHeadsetStreamingExampleController: InitializeApiInfoAsync() - Calling GetApiInfoAsync");
        var result = await CortexRuntime.Auth.GetApiInfoAsync();
        if (result.IsSuccess)
        {
            var user = result.Data.User;
            if (user == null || string.IsNullOrEmpty(user.EmotivId))
            {
                SetInteractionForButtons(false);
                return;
            }
            else if (!result.Data.InitDone)
            {
                var initResult = await CortexRuntime.Auth.InitAsync();
                HandleAuthResult(initResult);
            }
            else
            {
                SetInteractionForButtons(true);
            }
        }
        else
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: InitializeApiInfoAsync() - GetApiInfoAsync() failed with error code: {result.Error.CortexCode}, message: {result.Error.Message}");
            return;
        }
    }

    public async Task LoginAsync()
    {
        UnityEngine.Debug.Log("VrHeadsetStreamingExampleController: LoginAsync() - Starting login");
        var result = await CortexRuntime.Auth.LoginAsync();
        HandleAuthResult(result);
    }

    private async void HandleAuthResult(CortexResponse<AppAccessInfo> result)
    {
        if (result.IsSuccess)
        {
           if (result.Data.InitDone)
           {
               SetInteractionForButtons(true);
               // update message log
               UpdateMessageLog("Authorization done. Now you can scan and connect to a headset.");
           }
        }
        else
        {
            // unknown authentication error
            UpdateMessageLog("Authentication failed: error " + (result.Error?.Message ?? "unknown"));
        }
    }

    public async Task ScanHeadsetAsync()
    {
        UnityEngine.Debug.Log("VrHeadsetStreamingExampleController: ScanHeadsetAsync() - Starting headset scan");
        UpdateMessageLog("Starting headset scan...");
        var result = await CortexRuntime.Headset.ScanHeadsetAsync();
        if (result.IsSuccess)
        {
            UnityEngine.Debug.Log("VrHeadsetStreamingExampleController: ScanHeadsetAsync() - Scan started successfully");
            UpdateMessageLog("Scan headset finished.");
        }
        else
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: ScanHeadsetAsync() - Scan failed with error code: {result.Error.CortexCode}, message: {result.Error.Message}");
            UpdateMessageLog($"Scan failed: {result.Error.Message}");
        }
    }

    public IReadOnlyList<Headset> GetHeadsets()
    {
        var headsets = CortexRuntime.Headset.GetHeadsets();

        if (isHeadsetConnected)
        {
            if (!headsets.Any(headset => headset.Id == connectedHeadsetId))
            {
                var disconnectedHeadsetId = connectedHeadsetId;
                ClearHeadsetConnectionState();
                UpdateMessageLog($"Headset disconnected: {disconnectedHeadsetId}");
                PopulateHeadsetDropdown(headsets);
            }

            return headsets;
        }

        if (headsetDropdown != null && headsetDropdown.IsExpanded)
        {
            return headsets;
        }

        UpdateMessageLog($"Found {headsets.Count} headset(s).");
        PopulateHeadsetDropdown(headsets);
        return headsets;
    }

    private void PopulateHeadsetDropdown(IReadOnlyList<Headset> headsets)
    {
        if (headsetDropdown == null)
        {
            return;
        }

        var selectedHeadsetId = GetSelectedHeadsetId();
        headsetDropdown.ClearOptions();
        headsetDropdown.AddOptions(headsets.Select(h => h.Id).ToList());
        SetDropdownSelection(selectedHeadsetId);
    }

    public async Task ConnectHeadsetAsync(string headsetId)
    {
        if (string.IsNullOrEmpty(headsetId))
        {
            UpdateMessageLog("Connect failed: no headset available.");
            return;
        }

        UnityEngine.Debug.Log($"VrHeadsetStreamingExampleController: ConnectHeadsetAsync() - Attempting to connect to headset {headsetId}");
        // list stream ContactQuality
        var streams = new List<DataSampleType> { DataSampleType.ContactQuality };
        var result = await CortexRuntime.Headset.ConnectHeadsetAsync(headsetId, null, streams);
        if (result.IsSuccess)
        {
            UnityEngine.Debug.Log($"VrHeadsetStreamingExampleController: ConnectHeadsetAsync() - Connected to headset {headsetId}");
            UpdateMessageLog($"Connected to headset: {headsetId}");
            connectedHeadsetId = headsetId;
            isHeadsetConnected = true;
            SetDropdownSelection(connectedHeadsetId);
            SetHeadsetDropdownInteraction();
            SetHeadsetConnectionButtons();

            if (contactQualityCoroutine != null)
            {
                StopCoroutine(contactQualityCoroutine);
            }

            contactQualityCoroutine = StartCoroutine(ReadContactQualityAsync(headsetId));
        }
        else
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: ConnectHeadsetAsync() - Connect failed with error code: {result.Error.CortexCode}, message: {result.Error.Message}");
            UpdateMessageLog($"Connect failed: {result.Error.Message}");
        }
    }

    public async Task DisconnectHeadsetAsync(string headsetId)
    {
        if (string.IsNullOrEmpty(headsetId))
        {
            UpdateMessageLog("Disconnect failed: no headset selected.");
            return;
        }

        UnityEngine.Debug.Log($"VrHeadsetStreamingExampleController: DisconnectHeadsetAsync() - Attempting to disconnect headset {headsetId}");
        var result = await CortexRuntime.Headset.DisconnectHeadsetAsync(headsetId);
        if (result.IsSuccess)
        {
            UnityEngine.Debug.Log($"VrHeadsetStreamingExampleController: DisconnectHeadsetAsync() - Disconnected headset {headsetId}");
            UpdateMessageLog($"Disconnected headset: {headsetId}");

            ClearHeadsetConnectionState();
            SetHeadsetConnectionButtons();
            GetHeadsets();
        }
        else
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: DisconnectHeadsetAsync() - Disconnect failed with error code: {result.Error.CortexCode}, message: {result.Error.Message}");
            UpdateMessageLog($"Disconnect failed: {result.Error.Message}");
        }
    }

    private System.Collections.IEnumerator ReadContactQualityAsync(string headsetId)
    {
        var wait = new WaitForSeconds(Mathf.Max(0.01f, contactQualityPollInterval));

        while (true)
        {
            if (CortexRuntime.Headset.TakeLatestSample(
                    headsetId,
                    DataSampleType.ContactQuality,
                    out DataSample dataSample) &&
                dataSample is ContactQualityDataSample contactQuality)
            {
                string contactQualityText = string.Join(
                    "; ",
                    contactQuality.Sensors.Select(sensor => $"{sensor.Key}: {sensor.Value:0.##}"));
                UpdateMessageLog(contactQualityText);
            }

            yield return wait;
        }
    }

    private void UpdateMessageLog(string message)
    {
        if (messageLogText == null)
        {
            return;
        }

        messageLogText.text = message;
    }

    public async Task LogoutAsync()
    {
        UnityEngine.Debug.Log("VrHeadsetStreamingExampleController: LogoutAsync() - Attempting to log out");
        var result = await CortexRuntime.Auth.LogoutAsync();
        if (result.IsSuccess)
        {
            UnityEngine.Debug.Log("VrHeadsetStreamingExampleController: LogoutAsync() - Logout succeeded");
            UpdateMessageLog("Logout succeeded. You can now log in again.");
            ClearHeadsetConnectionState();
            SetInteractionForButtons(false);
        }
        else
        {
            UnityEngine.Debug.LogError($"VrHeadsetStreamingExampleController: LogoutAsync() - Logout failed with error code: {result.Error.CortexCode}, message: {result.Error.Message}");
        }
    }

    private void SetInteractionForButtons(bool isAuthenticated)
    {
        this.isAuthenticated = isAuthenticated;

        if (loginButton != null)
        {
            loginButton.interactable = !isAuthenticated;
        }

        if (logoutButton != null)
        {
            logoutButton.interactable = isAuthenticated;
        }

        if (scanHeadsetButton != null)
        {
            scanHeadsetButton.interactable = isAuthenticated;
        }

        SetHeadsetConnectionButtons();
    }

    private void SetHeadsetConnectionButtons()
    {
        if (connectHeadsetButton != null)
        {
            connectHeadsetButton.interactable = isAuthenticated && !isHeadsetConnected;
        }

        if (disconnectHeadsetButton != null)
        {
            disconnectHeadsetButton.interactable = isAuthenticated && isHeadsetConnected;
        }
    }

    private void SetHeadsetDropdownInteraction()
    {
        if (headsetDropdown != null)
        {
            headsetDropdown.interactable = !isHeadsetConnected;
        }
    }

    private void SetDropdownSelection(string headsetId)
    {
        if (headsetDropdown == null || string.IsNullOrEmpty(headsetId))
        {
            return;
        }

        var selectedIndex = headsetDropdown.options.FindIndex(option => option.text == headsetId);
        if (selectedIndex >= 0)
        {
            headsetDropdown.SetValueWithoutNotify(selectedIndex);
        }
    }

    private void ClearHeadsetConnectionState()
    {
        if (contactQualityCoroutine != null)
        {
            StopCoroutine(contactQualityCoroutine);
            contactQualityCoroutine = null;
        }

        connectedHeadsetId = null;
        isHeadsetConnected = false;
        SetHeadsetDropdownInteraction();
        SetHeadsetConnectionButtons();
    }

    // Unity's Button OnClick inspector only lists public void methods, so these wrap the Task-returning APIs for UI binding.
    public void OnScanHeadsetButtonClicked() => _ = ScanHeadsetAsync();

    public void OnLoginButtonClicked() => _ = LoginAsync();

    public void OnLogoutButtonClicked() => _ = LogoutAsync();

    // Button OnClick supports a single dynamic string argument (e.g. bound to an input field's headset ID).
    public void OnConnectHeadsetButtonClicked() => _ = ConnectHeadsetAsync(GetSelectedHeadsetId());

    public void OnDisconnectHeadsetButtonClicked() => _ = DisconnectHeadsetAsync(GetSelectedHeadsetId());

    private string GetSelectedHeadsetId()
    {
        if (headsetDropdown == null || headsetDropdown.options.Count == 0)
        {
            return null;
        }

        return headsetDropdown.options[headsetDropdown.value].text;
    }


    // Update is called once per frame
    void Update()
    {
        headsetRefreshTimer += Time.deltaTime;
        if (headsetRefreshTimer >= Mathf.Max(0.01f, headsetRefreshInterval))
        {
            headsetRefreshTimer = 0f;
            if (CortexRuntime.Auth.TryGetInitializedAppAccessInfo(out _))
            {
                if (headsetDropdown != null && !headsetDropdown.IsExpanded)
                {
                    GetHeadsets();
                }
            }
        }
    }
}
