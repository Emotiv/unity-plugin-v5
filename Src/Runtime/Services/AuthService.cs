using System;
using System.Threading;
using System.Threading.Tasks;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using UnityEngine;
using System.Text;

namespace Emotiv.Cortex.Services
{
    internal class AuthService : IAuthService
    {
        private const string DefaultCloudServerAddress = "cerebrum.emotivcloud.com";
        private const string DefaultDesktopRedirectUri = "http://localhost:57070/oauth/callback"; // TODO(Someone): Should only use localhost for editor but use redirect uri for standalone build similar to for mobile platforms.
        private static readonly TimeSpan DesktopLoginTimeout = TimeSpan.FromMinutes(5);

        public bool IsCortexReady => _context.IsCortexReady;

        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;
        private readonly CortexRuntimeConfig _config;
        private readonly string _cloudServerAddress;
        private readonly string _desktopRedirectUri;
        private readonly GameObject _vrLoginWebViewGameObject;

        public AuthService(CortexRuntimeContext context, CortexApi cortexApi, CortexRuntimeConfig config)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            (_cloudServerAddress, _desktopRedirectUri) = LoadSdkConfig();

            // Bound to the VR login WebView GameObject assigned on CortexRuntimeBootstrapper, if any.
            _vrLoginWebViewGameObject = _config.EnableVRSupport
                ? _context.VrLoginWebViewGameObject
                : null;
            if (_vrLoginWebViewGameObject != null && VrLoginWebViewAdapterRegistry.Factory == null)
            {
                CortexLog.Warn(() => "A VR login WebView GameObject is assigned on CortexRuntimeBootstrapper, but no VR WebView integration was found. Import the matching WebView asset (e.g. Vuplex 3D WebView) and enable VR Support via Tools > Emotiv Cortex SDK > Configuration.");
            }

            // init for authentication flow use UniWebview on mobile platforms (skipped when a VR login WebView is assigned, since that handles Android/VR login instead)
#if (UNITY_IOS && !UNITY_EDITOR) || (UNITY_ANDROID && !UNITY_EDITOR)
            if (_vrLoginWebViewGameObject == null)
            {
                InitUniWebview(_config.ClientId);
            }
#endif
        }

        public bool TryGetInitializedAppAccessInfo(out AppAccessInfo appAccessInfo)
        {
            appAccessInfo = _context.AppAccessInfo;
             return appAccessInfo != null && appAccessInfo.User != null && appAccessInfo.InitDone;
        }
        
        public async Task<CortexResponse<AppAccessInfo>> GetApiInfoAsync()
        {
            var result = await _cortexApi.SendRequestResultAsync(
                method: "api.info",
                parameters: null,
                onProgress: null);
            if (!result.IsSuccess)
            {
                return CortexResponse<AppAccessInfo>.Fail(result.Error);
            }
            
            var appAccessInfo = result.Data!.ToObject<AppAccessInfo>();

            CortexLog.Info(() => $"GetApiInfoAsync() - API info retrieved successfully. Application: {appAccessInfo.Application?.ApplicationId}, User: {appAccessInfo.User?.EmotivId}, InitDone: {appAccessInfo.InitDone}");

            if (appAccessInfo.User != null && !string.Equals(appAccessInfo.User.LoggedInClientId, _config.ClientId, StringComparison.Ordinal))
            {
                CortexLog.Warn(() => $"GetApiInfoAsync() - Logged in client ID differs from the configured client ID. Logging out.");
                return await LogoutAsync();
            }

            _context.SetAppAccessInfo(appAccessInfo);
            return CortexResponse<AppAccessInfo>.Success(appAccessInfo);
        }

        public async Task<CortexResponse<AppAccessInfo>> InitAsync()
        {
            var parameters = new JObject
            {
                ["clientId"] = _config.ClientId,
                ["clientSecret"] = _config.ClientSecret
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "api.init",
                parameters: parameters,
                onProgress: null);

            if (!result.IsSuccess)
            {
                return CortexResponse<AppAccessInfo>.Fail(result.Error);
            }
            var appAccessInfo = result.Data!.ToObject<AppAccessInfo>();
            CortexLog.Info(() => $"InitAsync() - InitDone: {appAccessInfo.InitDone}");

            if (appAccessInfo.User != null && !string.Equals(appAccessInfo.User.LoggedInClientId, _config.ClientId, StringComparison.Ordinal))
            {
                CortexLog.Warn(() => $"InitAsync() - Logged in client ID differs from the configured client ID. Logging out.");
                return await LogoutAsync();
            }

            _context.SetAppAccessInfo(appAccessInfo);
            return CortexResponse<AppAccessInfo>.Success(appAccessInfo);
        }

        public async Task<CortexResponse<AiAcknowledgement>> SetAiAcknowledgementAsync(bool accepted)
        {
            var parameters = new JObject
            {
                ["accepted"] = accepted
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "privacy.setAiAcknowledgement",
                parameters: parameters,
                onProgress: null);

            if (!result.IsSuccess)
            {
                return CortexResponse<AiAcknowledgement>.Fail(result.Error);
            }

            var acknowledgement = result.Data?.ToObject<AiAcknowledgement>();
            if (acknowledgement == null)
            {
                return CortexResponse<AiAcknowledgement>.Fail(
                    new ApiError("Failed to parse AI acknowledgement response."));
            }

            return CortexResponse<AiAcknowledgement>.Success(acknowledgement);
        }

        public async Task<CortexResponse<AiAcknowledgement>> GetAiAcknowledgementAsync()
        {
            var result = await _cortexApi.SendRequestResultAsync(
                method: "privacy.getAiAcknowledgement",
                parameters: null,
                onProgress: null);

            if (!result.IsSuccess)
            {
                return CortexResponse<AiAcknowledgement>.Fail(result.Error);
            }

            var acknowledgement = result.Data?.ToObject<AiAcknowledgement>();
            if (acknowledgement == null)
            {
                return CortexResponse<AiAcknowledgement>.Fail(
                    new ApiError("Failed to parse AI acknowledgement response."));
            }

            return CortexResponse<AiAcknowledgement>.Success(acknowledgement);
        }

        public async Task<CortexResponse<AppAccessInfo>> LoginAsync()
        {

            if (_config.EnableVRSupport && _vrLoginWebViewGameObject != null)
            {
                var factory = VrLoginWebViewAdapterRegistry.Factory;
                var vrWebView = factory?.Invoke(_vrLoginWebViewGameObject);
                CortexLog.Info(() => $"vrWebView created: {vrWebView != null}  : factory is null: {factory == null}");
                if (vrWebView == null)
                {
                    const string message = "A VR login WebView GameObject is assigned on CortexRuntimeBootstrapper, but no matching VR WebView integration is available. Import the matching WebView asset (e.g. Vuplex 3D WebView) and enable VR Support.";
                    CortexLog.Error(() => message);
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1006));
                }

                return await LoginWithVrWebViewAsync(vrWebView);
            }
#if (UNITY_IOS && !UNITY_EDITOR) || (UNITY_ANDROID && !UNITY_EDITOR)
            var tcs = new TaskCompletionSource<CortexResponse<AppAccessInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
            UniWebViewManager.Instance.StartAuthorization(
                onSuccess: async (authCode) => {
                    try
                    {
                        CortexLog.Info(() => "UniWebView Authorization succeeded! Starting login with auth code");
                        var result = await LoginWithAuthenticationCodeAsync(authCode);
                        tcs.TrySetResult(result);
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetException(ex);
                    }
                },
                onError: (errorCode, errorMessage) => {
                    CortexLog.Error(() => $"Authorization failed! Error {errorCode}: {errorMessage}");
                    tcs.TrySetResult(CortexResponse<AppAccessInfo>.Fail(
                        new ApiError(errorMessage, (int?)errorCode)));
                }
            );
            return await tcs.Task;
#elif (UNITY_STANDALONE_WIN && !UNITY_EDITOR) || (UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN) || (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
            return await LoginWithDesktopAsync();
#else
            throw new NotSupportedException("Login is only supported on Android, iOS (device), macOS Standalone/Editor, and Windows Standalone/Editor (matching Build Target) platforms");
#endif
        }

        public async Task<CortexResponse<AppAccessInfo>> LogoutAsync()
        {
            var result = await _cortexApi.SendRequestResultAsync(
                method: "logout",
                parameters: null,
                onProgress: null);

            if (result.IsSuccess)
            {
                var response = await GetApiInfoAsync();
                return response;
            }

            return CortexResponse<AppAccessInfo>.Fail(result.Error);
        }

        private async Task<CortexResponse<AppAccessInfo>> LoginWithAuthenticationCodeAsync(string code)
        {
            var parameters = new JObject
            {
                ["clientId"] = _config.ClientId,
                ["clientSecret"] = _config.ClientSecret,
                ["code"] = code,

            };
            bool includeRedirectUri = _vrLoginWebViewGameObject != null;
#if (UNITY_STANDALONE_WIN && !UNITY_EDITOR) || (UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN) || (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
            includeRedirectUri = true;
#endif
            if (includeRedirectUri)
            {
                parameters["redirectUri"] = _desktopRedirectUri;
            }
            var result = await _cortexApi.SendRequestResultAsync(
                method: "loginWithAuthenticationCode",
                parameters: parameters,
                onProgress: null);

            if (!result.IsSuccess)
            {
                return CortexResponse<AppAccessInfo>.Fail(result.Error);
            }

            return await InitAsync();
        }

        private async Task<CortexResponse<AppAccessInfo>> LoginWithVrWebViewAsync(IVrLoginWebView vrWebView)
        {
            var webViewGameObject = vrWebView.GameObject;

            // Prevent the component's configured initial URL (if any) from loading and overwriting the auth URL:
            // Vuplex's BaseWebViewPrefab._initBase() fires Initialized before loading InitialUrl, so it would otherwise win the race.
            vrWebView.SetInitialUrl(null);

            // The component is expected to be disabled by default in the scene; enable it to start/resume initialization.
            if (!webViewGameObject.activeSelf)
            {
                webViewGameObject.SetActive(true);
            }

            string state = GenerateState();
            string authUrl = BuildAuthorizationUrl(_config.ClientId, _desktopRedirectUri, state);

            await vrWebView.WaitUntilInitializedAsync();

            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            // The redirect URI has no server listening, so navigation to it fails; the code still arrives via the load-failed URL.
            void OnUrlChanged(string url) => TryCompleteRedirect(url);
            void OnLoadFailed(string url) => TryCompleteRedirect(url);
            void TryCompleteRedirect(string url)
            {
                if (IsVrRedirectUrl(url))
                {
                    tcs.TrySetResult(url);
                }
            }

            vrWebView.AddUrlChangedListener(OnUrlChanged);
            vrWebView.AddLoadFailedListener(OnLoadFailed);
            vrWebView.Visible = true;
            vrWebView.LoadUrl(authUrl);

            string redirectUrl;
            try
            {
                redirectUrl = await tcs.Task;
            }
            finally
            {
                vrWebView.RemoveUrlChangedListener(OnUrlChanged);
                vrWebView.RemoveLoadFailedListener(OnLoadFailed);
                // Restore the default disabled state now that the login flow has completed.
                webViewGameObject.SetActive(false);
            }

            (string code, string authError) = TryExtractCallbackCode(ParseQuery(new Uri(redirectUrl).Query));
            if (authError != null)
            {
                CortexLog.Error(() => $"VR WebView OAuth Error: {authError}");
                return CortexResponse<AppAccessInfo>.Fail(new ApiError($"Authentication failed: {authError}", -1005));
            }

            CortexLog.Info(() => "VR WebView authorization code extracted. Starting token exchange.");
            return await LoginWithAuthenticationCodeAsync(code);
        }

        private bool IsVrRedirectUrl(string url)
        {
            if (string.IsNullOrEmpty(url) ||
                !Uri.TryCreate(url, UriKind.Absolute, out Uri navigatedUri) ||
                !Uri.TryCreate(_desktopRedirectUri, UriKind.Absolute, out Uri redirectUri))
            {
                return false;
            }

            return string.Equals(
                navigatedUri.GetLeftPart(UriPartial.Path).TrimEnd('/'),
                redirectUri.GetLeftPart(UriPartial.Path).TrimEnd('/'),
                StringComparison.OrdinalIgnoreCase);
        }

#if (UNITY_STANDALONE_WIN && !UNITY_EDITOR) || (UNITY_EDITOR_WIN && UNITY_STANDALONE_WIN) || (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
        private async Task<CortexResponse<AppAccessInfo>> LoginWithDesktopAsync()
        {
            if (!TryValidateDesktopRedirectUri())
            {
                string message = $"Invalid desktop redirect URI: {_desktopRedirectUri}. Please check the SDK configuration.";
                CortexLog.Error(() => message);
                return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1000));
            }

            string state = GenerateState();
            string authUrl = BuildAuthorizationUrl(_config.ClientId, _desktopRedirectUri, state);

            using (var timeoutCts = new CancellationTokenSource(DesktopLoginTimeout))
            using (var userCancelCts = new CancellationTokenSource())
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, userCancelCts.Token))
            {
                try
                {
#if UNITY_STANDALONE_WIN
                    CortexLog.Info(() => "Opening OAuth authorization URL in WebView2 window.");
                    for (; !cts.IsCancellationRequested;)
                    {
                        Action closeWebView = null;
                        string callbackUrl = null;

                        try
                        {
                            var resultTuple = await WindowsWebView2Login.StartAsync(authUrl, _desktopRedirectUri, cts.Token);
                            callbackUrl = resultTuple.CallbackUrl;
                            closeWebView = resultTuple.CloseWindow;

                            if (!string.IsNullOrEmpty(callbackUrl))
                            {
                                (string code, string authError) = TryExtractCallbackCode(ParseQuery(new Uri(callbackUrl).Query));

                                if (authError != null)
                                {
                                    CortexLog.Error(() => $"OAuth Error: {authError}");
                                    closeWebView?.Invoke();
                                    closeWebView = null;
                                    return CortexResponse<AppAccessInfo>.Fail(new ApiError($"Authentication failed: {authError}", -1005));
                                }

                                CortexLog.Info(() => "WebView2 authorization code extracted. Starting token exchange while keeping window open...");

                                var loginResult = await LoginWithAuthenticationCodeAsync(code);

                                await Task.Delay(1500);

                                CortexLog.Info(() => "Closing WebView2 window and focusing Unity game app.");
                                closeWebView?.Invoke();
                                closeWebView = null;

                                return loginResult;
                            }
                        }
                        catch (Exception ex)
                        {
                            CortexLog.Error(() => $"WebView2 Window Error: {ex.Message}");
                            return CortexResponse<AppAccessInfo>.Fail(new ApiError($"WebView2 error: {ex.Message}", -1004));
                        }
                        finally
                        {
                            closeWebView?.Invoke();
                        }
                    }
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError("OAuth authorization was canceled.", -1003));
#elif (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
                    string listenerPrefix = BuildDesktopListenerPrefix(_desktopRedirectUri);
                    string callbackPath = BuildDesktopCallbackPath(_desktopRedirectUri);

                    using (var listener = new HttpListener())
                    {
                        Task<string> callbackTask;

                        try
                        {
                            listener.Prefixes.Add(listenerPrefix);
                            listener.Start();
                            callbackTask = WaitForDesktopAuthorizationCodeAsync(listener, callbackPath, cts.Token);
                        }
                        catch (Exception ex)
                        {
                            CortexLog.Error(() => $"Failed to start desktop OAuth listener: {ex.Message}");
                            return CortexResponse<AppAccessInfo>.Fail(
                                new ApiError($"Failed to start local OAuth callback listener: {ex.Message}", -1001));
                        }

#if (UNITY_STANDALONE_OSX && !UNITY_EDITOR) || (UNITY_EDITOR_OSX && UNITY_STANDALONE_OSX)
                        CortexLog.Info(() => "Opening OAuth authorization URL in native WKWebView window.");
                        using (MacOSWKWebViewLogin.ShowLoginWindow(authUrl, onUserClosedWindow: () => userCancelCts.Cancel()))
                        {
                            string authCode = await callbackTask;
                            CortexLog.Info(() => "WKWebView authorization succeeded. Starting login with auth code.");
                            return await LoginWithAuthenticationCodeAsync(authCode);
                        }
#else
                        CortexLog.Info(() => "Opening OAuth authorization URL in the system browser.");
                        Application.OpenURL(authUrl);

                        string authCode = await callbackTask;
                        CortexLog.Info(() => "Desktop browser authorization succeeded. Starting login with auth code.");
                        return await LoginWithAuthenticationCodeAsync(authCode);
#endif
                    }
#endif
                }
                catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested)
                {
                    string message = $"OAuth authorization timed out after {DesktopLoginTimeout.TotalSeconds:0} seconds.";
                    CortexLog.Error(() => message);
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1002));
                }
                catch (OperationCanceledException ex) when (userCancelCts.IsCancellationRequested)
                {
                    const string message = "OAuth authorization canceled by user.";
                    CortexLog.Info(() => message);
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1003));
                }
                catch (Exception ex)
                {
                    CortexLog.Error(() => $"Desktop OAuth authorization failed: {ex.Message}");
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(ex.Message, -1003));
                }
            }
        }

        private async Task<string> WaitForDesktopAuthorizationCodeAsync(HttpListener listener, string expectedCallbackPath, CancellationToken cancellationToken)
        {
            using (cancellationToken.Register(listener.Stop))
            {
                while (true)
                {
                    HttpListenerContext context;

                    try
                    {
                        context = await listener.GetContextAsync();
                    }
                    catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }
                    catch (HttpListenerException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    Uri requestUri = context.Request.Url;
                    if (!IsDesktopCallbackPath(requestUri, expectedCallbackPath))
                    {
                        await WriteBrowserResponseAsync(
                            context.Response,
                            404,
                            "Not Found",
                            "This local endpoint only handles the OAuth callback.");
                        continue;
                    }

                    Dictionary<string, string> query = ParseQuery(requestUri.Query);

                    (string code, string authError) = TryExtractCallbackCode(query);
                    if (authError != null)
                    {
                        string browserMsg = query.ContainsKey("error")
                            ? "Authorization failed. You can close this browser tab and return to Unity."
                            : "Authorization code was not returned. You can close this browser tab and return to Unity.";
                        await WriteBrowserResponseAsync(context.Response, 400, "Authorization Failed", browserMsg);
                        throw new InvalidOperationException(authError);
                    }

                    await WriteBrowserResponseAsync(
                        context.Response,
                        200,
                        "Authorization Complete",
                        "Authorization complete. You can close this browser tab and return to Unity.");

                    return code;
                }
            }
        }

        private bool IsDesktopCallbackPath(Uri requestUri, string expectedCallbackPath)
        {
            string path = NormalizeCallbackPath(requestUri.AbsolutePath);
            return string.Equals(path, expectedCallbackPath, StringComparison.OrdinalIgnoreCase);
        }

        private async Task WriteBrowserResponseAsync(HttpListenerResponse response, int statusCode, string title, string message)
        {
            string html = "<!doctype html><html><head><meta charset=\"utf-8\"><title>" +
                          EscapeHtml(title) +
                          "</title></head><body><h1>" +
                          EscapeHtml(title) +
                          "</h1><p>" +
                          EscapeHtml(message) +
                          "</p></body></html>";

            byte[] buffer = Encoding.UTF8.GetBytes(html);
            response.StatusCode = statusCode;
            response.ContentType = "text/html; charset=utf-8";
            response.ContentLength64 = buffer.Length;

            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.Close();
        }

        private string EscapeHtml(string value)
        {
            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&#39;");
        }
#endif

        private (string Code, string Error) TryExtractCallbackCode(Dictionary<string, string> query)
        {
            bool hasCode = query.TryGetValue("code", out string code);

            if (query.TryGetValue("error", out string oauthError))
            {
                string errorDescription = query.TryGetValue("error_description", out string desc) ? desc : oauthError;
                CortexLog.Warn(() => $"TryExtractCallbackCode(): OAuth provider returned error '{oauthError}'.");
                return (null, errorDescription);
            }

            if (!hasCode || string.IsNullOrEmpty(code))
            {
                CortexLog.Warn(() => "TryExtractCallbackCode(): no authorization code was returned.");
                return (null, "Authorization code was not returned by the OAuth callback.");
            }

            return (code, null);
        }

        private Dictionary<string, string> ParseQuery(string query)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);

            if (string.IsNullOrEmpty(query))
            {
                return values;
            }

            string trimmedQuery = query[0] == '?' ? query.Substring(1) : query;
            string[] pairs = trimmedQuery.Split('&');

            foreach (string pair in pairs)
            {
                if (string.IsNullOrEmpty(pair))
                {
                    continue;
                }

                int separatorIndex = pair.IndexOf('=');
                string rawKey = separatorIndex >= 0 ? pair.Substring(0, separatorIndex) : pair;
                string rawValue = separatorIndex >= 0 ? pair.Substring(separatorIndex + 1) : string.Empty;
                values[DecodeQueryComponent(rawKey)] = DecodeQueryComponent(rawValue);
            }

            return values;
        }

        private string DecodeQueryComponent(string value)
        {
            return Uri.UnescapeDataString(value.Replace("+", " "));
        }

        private string GenerateState()
        {
            byte[] bytes = new byte[32];

            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            return Convert.ToBase64String(bytes);
        }

        private string BuildAuthorizationUrl(string clientId, string redirectUri, string state = null)
        {
            string authorizationUrl = $"https://{_cloudServerAddress}/api/oauth/authorize/?response_type=code" +
                        $"&client_id={Uri.EscapeDataString(clientId)}" +
                        $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                        "&hide_signup=1&hide_social_signin=1";

            if (!string.IsNullOrEmpty(state))
            {
                authorizationUrl += $"&state={Uri.EscapeDataString(state)}";
            }

            return authorizationUrl;
        }

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        private void InitUniWebview(string clientId)
        {
            string hash = Md5(clientId);
            
            if (string.IsNullOrEmpty(hash))
            {
                // log error and return early if hash generation fails
                CortexLog.Error(() => "InitUniWebview(): Failed to generate hash from clientId. Check if clientId is valid.");
                return;
            }
            
            string prefixRedirectUrl = "emotiv-" + hash;
            string redirectUrl = prefixRedirectUrl + "://authorize";

            string authorizationUrl = BuildAuthorizationUrl(clientId, redirectUrl);
            UniWebViewManager.Instance.Init(
                authorizationUrl,
                prefixRedirectUrl
            );
        }

        private string Md5(string s)
        {
            using (var md5 = MD5.Create())
            {
                byte[] inputBytes = Encoding.UTF8.GetBytes(s);
                byte[] hashBytes = md5.ComputeHash(inputBytes);
                return BitConverter.ToString(hashBytes).Replace("-", "").ToLower();
            }
        }
#endif

        private static (string cloudServerAddress, string desktopRedirectUri) LoadSdkConfig()
        {
            try
            {
                var asset = Resources.Load<TextAsset>("EmotivSDKConfig");
                if (asset == null)
                    return (DefaultCloudServerAddress, DefaultDesktopRedirectUri);

                var json = JObject.Parse(asset.text);
                var cloudServerAddress = json.Value<string>("cloudServerAddress");
                var desktopRedirectUri = json.Value<string>("desktopRedirectUri");

                return (
                    !string.IsNullOrEmpty(cloudServerAddress) ? cloudServerAddress : DefaultCloudServerAddress,
                    !string.IsNullOrEmpty(desktopRedirectUri) ? desktopRedirectUri : DefaultDesktopRedirectUri);
            }
            catch
            {
                return (DefaultCloudServerAddress, DefaultDesktopRedirectUri);
            }
        }

        private string BuildDesktopListenerPrefix(string redirectUri)
        {
            if (Uri.TryCreate(redirectUri, UriKind.Absolute, out Uri uri))
            {
                return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/') + "/";
            }

            return "";
        }

        private string BuildDesktopCallbackPath(string redirectUri)
        {
            if (Uri.TryCreate(redirectUri, UriKind.Absolute, out Uri uri))
            {
                return NormalizeCallbackPath(uri.AbsolutePath);
            }

            return "";
        }

        private bool TryValidateDesktopRedirectUri()
        {
            string listenerPrefix = BuildDesktopListenerPrefix(_desktopRedirectUri);
            string callbackPath = BuildDesktopCallbackPath(_desktopRedirectUri);
            return !string.IsNullOrEmpty(listenerPrefix) && !string.IsNullOrEmpty(callbackPath);
        }

        private static string NormalizeCallbackPath(string path)
        {
            string normalizedPath = string.IsNullOrEmpty(path) ? "/" : path.TrimEnd('/');
            return string.IsNullOrEmpty(normalizedPath) ? "/" : normalizedPath;
        }
    }
}
