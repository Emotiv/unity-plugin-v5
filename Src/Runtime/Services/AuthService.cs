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
        private const string Tag = "[AuthService]";
        private const string DefaultCloudServerAddress = "cerebrum.emotivcloud.com";
        private const string DefaultDesktopRedirectUri = "http://localhost:57070/oauth/callback"; // TODO(Someone): Should only use localhost for editor but use redirect uri for standalone build similar to for mobile platforms.
        private static readonly TimeSpan DesktopLoginTimeout = TimeSpan.FromMinutes(5);

        public bool IsCortexReady => _context.IsCortexReady;

        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;
        private readonly CortexRuntimeConfig _config;
        private readonly string _cloudServerAddress;
        private readonly string _desktopRedirectUri;
        private string _webViewRedirectUri;

        public AuthService(CortexRuntimeContext context, CortexApi cortexApi, CortexRuntimeConfig config)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            (_cloudServerAddress, _desktopRedirectUri) = LoadSdkConfig();

            // Windows always uses WebView2 — skip UniWebView even if UNITY_STANDALONE_OSX is set
            // (e.g. Windows Editor with macOS active build target)
#if !UNITY_STANDALONE_WIN && !UNITY_EDITOR_WIN
#if ((UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR) || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            InitUniWebview(_config.ClientId);
#endif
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

            CortexLog.Info(Tag, () => $"GetApiInfoAsync() - API info retrieved successfully. Application: {appAccessInfo.Application?.ApplicationId}, User: {appAccessInfo.User?.EmotivId}, License: {appAccessInfo.License?.LicenseId}, InitDone: {appAccessInfo.InitDone}");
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
            CortexLog.Info(Tag, () => $"InitAsync() - API initialized successfully. Application: {appAccessInfo.Application?.ApplicationId}, User: {appAccessInfo.User?.EmotivId}, License: {appAccessInfo.License?.LicenseId}, InitDone: {appAccessInfo.InitDone}");

            _context.SetAppAccessInfo(appAccessInfo);
            return CortexResponse<AppAccessInfo>.Success(appAccessInfo);
        }

        public async Task<CortexResponse<AppAccessInfo>> LoginAsync()
        {
            // Windows check must come first: UNITY_STANDALONE_OSX can be true on a Windows machine
            // when the active build target in the Editor is macOS — we must not route to UniWebView there.
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return await LoginWithWindowsWebView2Async();
#elif ((UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR) || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            var tcs = new TaskCompletionSource<CortexResponse<AppAccessInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
            UniWebViewManager.Instance.StartAuthorization(
                onSuccess: async (authCode) => {
                    try
                    {
                        CortexLog.Info(Tag, () => "UniWebView Authorization succeeded! Starting login with auth code");
                        var result = await LoginWithAuthenticationCodeAsync(authCode);
                        tcs.TrySetResult(result);
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetException(ex);
                    }
                },
                onError: (errorCode, errorMessage) => {
                    CortexLog.Error(Tag, () => $"Authorization failed! Error {errorCode}: {errorMessage}");
                    tcs.TrySetResult(CortexResponse<AppAccessInfo>.Fail(
                        new ApiError(errorMessage, (int?)errorCode)));
                }
            );
            return await tcs.Task;
#else
            throw new NotSupportedException("Login is only supported on Android, iOS, Windows, and macOS platforms.");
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
                return await GetApiInfoAsync();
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
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            parameters["redirectUri"] = _desktopRedirectUri;
#elif UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
            if (!string.IsNullOrEmpty(_webViewRedirectUri))
                parameters["redirectUri"] = _webViewRedirectUri;
#endif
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

#if UNITY_EDITOR || UNITY_STANDALONE_OSX || UNITY_STANDALONE_WIN
        private async Task<CortexResponse<AppAccessInfo>> LoginWithDesktopBrowserAsync()
        {
            if (!TryValidateDesktopRedirectUri())
            {
                string message = $"Invalid desktop redirect URI: {_desktopRedirectUri}. Please check the SDK configuration.";
                CortexLog.Error(Tag, () => message);
                return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1000));
            }

            string listenerPrefix = BuildDesktopListenerPrefix(_desktopRedirectUri);
            string callbackPath = BuildDesktopCallbackPath(_desktopRedirectUri);
            string state = GenerateState();
            string authorizationUrl = BuildAuthorizationUrl(_config.ClientId, _desktopRedirectUri, state);

            using (var cts = new CancellationTokenSource(DesktopLoginTimeout))
            using (var listener = new HttpListener())
            {
                Task<string> callbackTask;

                try
                {
                    listener.Prefixes.Add(listenerPrefix);
                    listener.Start();
                    callbackTask = WaitForDesktopAuthorizationCodeAsync(listener, callbackPath, state, cts.Token);
                }
                catch (Exception ex)
                {
                    CortexLog.Error(Tag, () => $"Failed to start desktop OAuth listener: {ex.Message}");
                    return CortexResponse<AppAccessInfo>.Fail(
                        new ApiError($"Failed to start local OAuth callback listener: {ex.Message}", -1001));
                }

                CortexLog.Info(Tag, () => "Opening OAuth authorization URL in the system browser.");
                Application.OpenURL(authorizationUrl);

                try
                {
                    string authCode = await callbackTask;
                    CortexLog.Info(Tag, () => "Desktop browser authorization succeeded. Starting login with auth code.");
                    return await LoginWithAuthenticationCodeAsync(authCode);
                }
                catch (OperationCanceledException)
                {
                    string message = $"OAuth authorization timed out after {DesktopLoginTimeout.TotalSeconds:0} seconds.";
                    CortexLog.Error(Tag, () => message);
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1002));
                }
                catch (Exception ex)
                {
                    CortexLog.Error(Tag, () => $"Desktop OAuth authorization failed: {ex.Message}");
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(ex.Message, -1003));
                }
            }
        }

        private async Task<string> WaitForDesktopAuthorizationCodeAsync(HttpListener listener, string expectedCallbackPath, string expectedState, CancellationToken cancellationToken)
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

                    if (query.TryGetValue("error", out string oauthError))
                    {
                        string errorDescription = query.TryGetValue("error_description", out string description)
                            ? description
                            : oauthError;

                        await WriteBrowserResponseAsync(
                            context.Response,
                            400,
                            "Authorization Failed",
                            "Authorization failed. You can close this browser tab and return to Unity.");

                        throw new InvalidOperationException(errorDescription);
                    }

                    if (!query.TryGetValue("state", out string actualState) ||
                        !string.Equals(actualState, expectedState, StringComparison.Ordinal))
                    {
                        await WriteBrowserResponseAsync(
                            context.Response,
                            400,
                            "Authorization Failed",
                            "Authorization state validation failed. You can close this browser tab and return to Unity.");

                        throw new InvalidOperationException("OAuth state validation failed.");
                    }

                    if (!query.TryGetValue("code", out string code) || string.IsNullOrEmpty(code))
                    {
                        await WriteBrowserResponseAsync(
                            context.Response,
                            400,
                            "Authorization Failed",
                            "Authorization code was not returned. You can close this browser tab and return to Unity.");

                        throw new InvalidOperationException("Authorization code was not returned by the OAuth callback.");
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

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        private async Task<CortexResponse<AppAccessInfo>> LoginWithWindowsWebView2Async()
        {
            if (!TryValidateDesktopRedirectUri())
            {
                string message = $"Invalid desktop redirect URI: {_desktopRedirectUri}. Please check the SDK configuration.";
                CortexLog.Error(Tag, () => message);
                return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1000));
            }

            string state = GenerateState();
            string authUrl = BuildAuthorizationUrl(_config.ClientId, _desktopRedirectUri, state);

            using (var cts = new CancellationTokenSource(DesktopLoginTimeout))
            {
                try
                {
                    CortexLog.Info(Tag, () => "Opening OAuth authorization URL in WebView2 window.");
                    string callbackUrl = await WindowsWebView2Login.StartAsync(authUrl, _desktopRedirectUri, cts.Token);

                    var query = ParseQuery(new Uri(callbackUrl).Query);

                    if (query.TryGetValue("error", out string oauthError))
                    {
                        string errorDescription = query.TryGetValue("error_description", out string desc)
                            ? desc : oauthError;
                        throw new InvalidOperationException(errorDescription);
                    }

                    if (!query.TryGetValue("state", out string actualState) ||
                        !string.Equals(actualState, state, StringComparison.Ordinal))
                        throw new InvalidOperationException("OAuth state validation failed.");

                    if (!query.TryGetValue("code", out string code) || string.IsNullOrEmpty(code))
                        throw new InvalidOperationException("Authorization code was not returned by the OAuth callback.");

                    CortexLog.Info(Tag, () => "WebView2 authorization succeeded. Starting login with auth code.");
                    return await LoginWithAuthenticationCodeAsync(code);
                }
                catch (OperationCanceledException)
                {
                    string message = $"OAuth authorization timed out after {DesktopLoginTimeout.TotalSeconds:0} seconds.";
                    CortexLog.Error(Tag, () => message);
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(message, -1002));
                }
                catch (Exception ex)
                {
                    CortexLog.Error(Tag, () => $"WebView2 OAuth authorization failed: {ex.Message}");
                    return CortexResponse<AppAccessInfo>.Fail(new ApiError(ex.Message, -1003));
                }
            }
        }
#endif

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

#if ((UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR) || UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        private void InitUniWebview(string clientId)
        {
            string hash = Md5(clientId);
            
            if (string.IsNullOrEmpty(hash))
            {
                // log error and return early if hash generation fails
                CortexLog.Error(Tag, () => "InitUniWebview(): Failed to generate hash from clientId. Check if clientId is valid.");
                return;
            }
            
            string prefixRedirectUrl = "emotiv-" + hash;
            string redirectUrl = prefixRedirectUrl + "://authorize";

            _webViewRedirectUri = redirectUrl;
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
