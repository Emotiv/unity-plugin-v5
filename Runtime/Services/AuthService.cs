using System;
using System.Threading;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;
using Newtonsoft.Json.Linq;
using Emotiv.Cortex.Core;
using System.Security.Cryptography;
using UnityEngine;
using System.Text;

namespace Emotiv.Cortex.Service
{
    internal class AuthService : IAuthService
    {
        private const string CloudServerAddress = "cerebrum.emotivcloud.com";

        /// <summary>
        /// Maximum time to wait for Cortex connection to be established before timing out.
        /// </summary>
        private const int ConnectionTimeoutMs = 10000; // 10 seconds

        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;
        private readonly EmotivCortexConfig _config;

        public AuthService(CortexRuntimeContext context, CortexApi cortexApi, EmotivCortexConfig config)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
            _config = config ?? throw new ArgumentNullException(nameof(config));

            // init for authentication flow use UniWebview on mobile platforms
#if UNITY_ANDROID || UNITY_IOS
            InitUniWebview(_config.ClientId);
#endif
        }
        
        public async Task<CortexResponse<AppAccessInfo>> GetApiInfoAsync()
        {
            try
            {
                // Create a timeout-aware cancellation token for connection wait
                using (var timeoutCts = new CancellationTokenSource(ConnectionTimeoutMs))
                {
                    // Wait until Cortex is ready before proceeding with API calls
                    while (!_context.IsCortexReady)
                    {
                        // Check if timeout was triggered
                        timeoutCts.Token.ThrowIfCancellationRequested();
                        await Task.Delay(100, timeoutCts.Token);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                var timeoutError = new ApiError(
                    $"AuthService: GetApiInfoAsync(): Cortex connection timeout after {ConnectionTimeoutMs}ms",
                    ErrorCode.ConnectionTimeout);
                return CortexResponse<AppAccessInfo>.Fail(timeoutError);
            }

            // delay 3s to ensure connection stability before making API calls. TODO(someone): wait cortex ready signal instead of fixed delay
            await Task.Delay(3000);

            var result = await _cortexApi.SendRequestResultAsync(
                method: "api.info",
                parameters: null,
                onProgress: null);

            if (!result.IsSuccess)
            {
                return CortexResponse<AppAccessInfo>.Fail(result.Error);
            }

            try
            {
                // convert jobj to AppAccessInfo
                var apiInfo = result.Data!.ToObject<AppAccessInfo>();
                if (apiInfo == null)
                {
                    return CortexResponse<AppAccessInfo>.Fail(
                        new ApiError("AuthService: GetApiInfoAsync(): Failed to retrieve API info", ErrorCode.NoApiInfo));
                }

                UnityEngine.Debug.Log($"AuthService: GetApiInfoAsync() - API info retrieved successfully. Application: {apiInfo.Application?.ApplicationId}, User: {apiInfo.User?.EmotivId}, License: {apiInfo.License?.LicenseId}, InitDone: {apiInfo.InitDone}");
                _context.SetApiInfo(apiInfo);
                return CortexResponse<AppAccessInfo>.Success(apiInfo);
            }
            catch (Exception ex)
            {
                return CortexResponse<AppAccessInfo>.Fail(
                    new ApiError($"AuthService: GetApiInfoAsync(): Exception occurred - {ex.Message}", ErrorCode.NoApiInfo));
            }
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
            try
            {
                var apiInfo = result.Data!.ToObject<AppAccessInfo>();
                if (apiInfo == null)
                {
                    return CortexResponse<AppAccessInfo>.Fail(
                        new ApiError("AuthService: InitAsync(): Failed to initialize API ", ErrorCode.NoApiInfo));
                }
                
                UnityEngine.Debug.Log($"AuthService: InitAsync() - API initialized successfully. Application: {apiInfo.Application?.ApplicationId}, User: {apiInfo.User?.EmotivId}, License: {apiInfo.License?.LicenseId}, InitDone: {apiInfo.InitDone}");

                _context.SetApiInfo(apiInfo);
                return CortexResponse<AppAccessInfo>.Success(apiInfo);
            }
            catch (Exception ex)
            {
                return CortexResponse<AppAccessInfo>.Fail(
                    new ApiError($"AuthService: InitAsync(): Exception occurred - {ex.Message}", ErrorCode.NoApiInfo));
            }
        }

        public async Task<CortexResponse<AppAccessInfo>> LoginAsync()
        {
            UnityEngine.Debug.Log("AuthService: LoginAsync(): Start login flow");
#if UNITY_ANDROID || UNITY_IOS
            var tcs = new TaskCompletionSource<CortexResponse<AppAccessInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
            UniWebViewManager.Instance.StartAuthorization(
                onSuccess: async (authCode) => {
                    try
                    {
                        Debug.Log("UniWebView Authorization succeeded! Starting login with auth code");
                        var result = await LoginWithAuthenticationCodeAsync(authCode);
                        tcs.TrySetResult(result);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"AuthService: LoginAsync(): Exception in onSuccess callback - {ex.Message}");
                        tcs.TrySetException(ex);
                    }
                },
                onError: (errorCode, errorMessage) => {
                    try
                    {
                        Debug.LogError($"Authorization failed! Error {errorCode}: {errorMessage}");
                        tcs.TrySetResult(CortexResponse<AppAccessInfo>.Fail(
                            new ApiError(errorMessage, ErrorCode.LoginFailed)));
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"AuthService: LoginAsync(): Exception in onError callback - {ex.Message}");
                        tcs.TrySetException(ex);
                    }
                }
            );
            return await tcs.Task;
#else
            await Task.Yield();
            return CortexResponse<AppAccessInfo>.Fail(
                new ApiError("Login is only supported on Android and iOS platforms", ErrorCode.NotSupportedPlatform));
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
            UnityEngine.Debug.Log("AuthService: LoginWithAuthenticationCodeAsync(): code: " + code);
            var parameters = new JObject
            {
                ["clientId"] = _config.ClientId,
                ["clientSecret"] = _config.ClientSecret,
                ["code"] = code
            };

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


        private void InitUniWebview(string clientId)
        {
#if UNITY_ANDROID || UNITY_IOS
            string server = CloudServerAddress;
            string hash = Md5(clientId);
            
            if (string.IsNullOrEmpty(hash))
            {
                throw new InvalidOperationException("Failed to compute MD5 hash for client ID during UniWebView initialization.");
            }
            
            string prefixRedirectUrl = "emotiv-" + hash;
            string redirectUrl = prefixRedirectUrl + "://authorize";

            string authorizationUrl = $"https://{server}/api/oauth/authorize/?response_type=code" +
                        $"&client_id={Uri.EscapeDataString(clientId)}" +
                        $"&redirect_uri={Uri.EscapeDataString(redirectUrl)}" + "&hide_signup=1&hide_social_signin=1";
            UniWebViewManager.Instance.Init(
                authorizationUrl,
                prefixRedirectUrl
            );
#else
// throw exception if not mobile
            throw new NotSupportedException("Authentication flow is only supported on Android and iOS platforms.");
#endif
        }

        private string Md5(string s)
        {
            try
            {
                using (var md5 = MD5.Create())
                {
                    byte[] inputBytes = Encoding.UTF8.GetBytes(s);
                    byte[] hashBytes = md5.ComputeHash(inputBytes);
                    return BitConverter.ToString(hashBytes).Replace("-", "").ToLower();
                }
            }
            catch (Exception e)
            {
                Debug.LogError(e);
                return string.Empty;
            }
        }
        
    }
}
