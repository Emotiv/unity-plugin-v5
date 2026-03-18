using System;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core;
using Newtonsoft.Json;
using System.Security.Cryptography;
using UnityEngine;
using System.Text;

namespace Emotiv.Cortex.Service
{
    internal class AuthService : IAuthService
    {
        private readonly CortexRuntimeContext _context;
        private readonly CortexAPI _cortexApi;
        private readonly EmotivCortexConfig _config;

        public AuthService(CortexRuntimeContext context, CortexAPI cortexApi, EmotivCortexConfig config)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
            _config = config ?? throw new ArgumentNullException(nameof(config));

            // init for authentication flow use UniWebview
            InitAuthentication(_config.ClientId);
        }
        
        public async Task<CortexResult<ApiDataInfo>> GetApiInfoAsync()
        {
            while (!_context.IsConnected)
            {
                // Wait until Cortex connection is established before proceeding with API calls
                await Task.Delay(1000);
            }
            // delay 3s to ensure connection stability before making API calls
            await Task.Delay(3000);

            var result = await _cortexApi.SendRequestResultAsync(
                method: "api.info",
                parameters: null,
                onProgress: null,
                timeout: null);

            if (!result.IsSuccess)
            {
                var error = result.Error;
                error.Code = CortexErrorCode.NoApiInfoData;
                return CortexResult<ApiDataInfo>.Fail(error);
            }

            try
            {
                // convert jobj to ApiDataInfo
                var apiInfo = result.Data!.ToObject<ApiDataInfo>();
                UnityEngine.Debug.Log($"AuthService: GetApiInfoAsync() - API info retrieved successfully. Application: {apiInfo.Application?.ApplicationId}, User: {apiInfo.User?.EmotivId}, License: {apiInfo.License?.LicenseId}, InitDone: {apiInfo.InitDone}");
                if (apiInfo == null)
                {
                    return CortexResult<ApiDataInfo>.Fail(
                        CortexErrorMapper.FromErrorCode(CortexErrorCode.NoApiInfoData));
                }

                _context.SetApiInfo(apiInfo);
                return CortexResult<ApiDataInfo>.Success(apiInfo);
            }
            catch (Exception ex)
            {
                
                UnityEngine.Debug.LogError($"AuthService: GetApiInfoAsync() - Exception: {ex.Message}\n{ex.StackTrace}");

                return CortexResult<ApiDataInfo>.Fail(
                    new CortexError(CortexErrorCode.NoApiInfoData, ex.Message));
            }
        }
        public async Task<CortexResult<ApiDataInfo>> InitAsync()
        {
            while (!_context.IsConnected)
            {
                // Wait until Cortex connection is established before proceeding with API calls
                await Task.Delay(1000);
            }

            var parameters = new JObject
            {
                ["clientId"] = _config.ClientId,
                ["clientSecret"] = _config.ClientSecret
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "api.init",
                parameters: parameters,
                onProgress: null,
                timeout: null);
            UnityEngine.Debug.Log($"AuthService: InitAsync() - api.init response received. Success: {result.IsSuccess}, Data: {result.Data}");

            if (!result.IsSuccess)
            {
                var error = result.Error;
                error.Code = CortexErrorCode.AuthorizationFailed;
                return CortexResult<ApiDataInfo>.Fail(error);
            }
            try
            {
                var apiInfo = result.Data!.ToObject<ApiDataInfo>();
                if (apiInfo == null)
                {
                    return CortexResult<ApiDataInfo>.Fail(
                        CortexErrorMapper.FromErrorCode(CortexErrorCode.AuthorizationFailed));
                }
                UnityEngine.Debug.Log($"AuthService: InitAsync() - API initialized successfully. Application: {apiInfo.Application?.ApplicationId}, User: {apiInfo.User?.EmotivId}, License: {apiInfo.License?.LicenseId}, InitDone: {apiInfo.InitDone}");
                _context.SetApiInfo(apiInfo);
                return CortexResult<ApiDataInfo>.Success(apiInfo);
            }
            catch (Exception ex)
            {
                return CortexResult<ApiDataInfo>.Fail(
                    new CortexError(CortexErrorCode.AuthorizationFailed, ex.Message));
            }
        }

        public async Task<CortexResult<ApiDataInfo>> LoginAsync()
        {
            UnityEngine.Debug.Log("AuthService: LoginAsync(): Start login flow");
#if UNITY_ANDROID || UNITY_IOS
            var tcs = new TaskCompletionSource<CortexResult<ApiDataInfo>>();
            UniWebViewManager.Instance.StartAuthorization(
                onSuccess: async (authCode) => {
                    Debug.Log("UniWebView Authorization succeeded! Starting login with auth code");
                    var result = await LoginWithAuthenticationCodeAsync(authCode);
                    tcs.TrySetResult(result);
                },
                onError: (errorCode, errorMessage) => {
                    Debug.LogError($"Authorization failed! Error {errorCode}: {errorMessage}");
                    tcs.TrySetResult(CortexResult<ApiDataInfo>.Fail(
                        CortexErrorMapper.FromErrorCode(CortexErrorCode.AuthorizationFailed)));
                }
            );
            return await tcs.Task;
#else
            await Task.Yield();
            return CortexResult<ApiDataInfo>.Fail(
                CortexErrorMapper.FromErrorCode(CortexErrorCode.UnknownError));
#endif
        }

        public async Task<CortexResult<ApiDataInfo>> Logout()
        {
            var result = await _cortexApi.SendRequestResultAsync(
                method: "logout",
                parameters: null,
                onProgress: null,
                timeout: null);

            if (result.IsSuccess)
            {
                return await GetApiInfoAsync();
            }

            return CortexResult<ApiDataInfo>.Fail(result.Error);
        }

        private async Task<CortexResult<ApiDataInfo>> LoginWithAuthenticationCodeAsync(string code)
        {
            UnityEngine.Debug.Log("AuthService: LoginWithAuthenticationCodeAsync(): code: " + code);
            var parameters = new JObject
            {
                ["clientId"] = _config.ClientId,
                ["clientSecret"] = _config.ClientSecret,
                ["authCode"] = code
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "loginWithAuthenticationCode",
                parameters: parameters,
                onProgress: null,
                timeout: null);
            
            // print result for debugging
            UnityEngine.Debug.Log($"AuthService: LoginWithAuthenticationCodeAsync() - loginWithAuthenticationCode response received. Success: {result.IsSuccess}, Data: {result.Data}, Error: {result.Error?.Message}");

            if (!result.IsSuccess)
            {
                var error = result.Error;
                error.Code = CortexErrorCode.AuthorizationFailed;
                return CortexResult<ApiDataInfo>.Fail(error);
            }

            return await InitAsync();
        }


        private void InitAuthentication(string clientId)
        {
#if UNITY_ANDROID || UNITY_IOS
            string server = "cerebrum.emotivcloud.com";
            string hash = Md5(clientId);
            string prefixRedirectUrl = "emotiv-" + hash;
            string redirectUrl = prefixRedirectUrl + "://authorize";
            string serverUrl = $"https://{server}";

            string authorizationUrl = $"https://{server}/api/oauth/authorize/?response_type=code" +
                        $"&client_id={Uri.EscapeDataString(clientId)}" +
                        $"&redirect_uri={redirectUrl}" + "&hide_signup=1&hide_social_signin=1";
            UniWebViewManager.Instance.Init(
                authorizationUrl,
                prefixRedirectUrl
            );
#else
// throw exception if not mobile
            throw new NotSupportedException("Authentication flow is only supported on Android and iOS platforms.");
#endif
        }

        private static readonly char[] HEX_ARRAY = "0123456789abcdef".ToCharArray();
        private string Md5(string s)
        {
            try
            {
                using (var md5 = MD5.Create())
                {
                    byte[] inputBytes = Encoding.UTF8.GetBytes(s);
                    byte[] hashBytes = md5.ComputeHash(inputBytes);
                    return BytesToHex(hashBytes);
                }
            }
            catch (Exception e)
            {
                Debug.LogError(e);
                return string.Empty;
            }
        }

        private string BytesToHex(byte[] bytes)
        {
            char[] hexChars = new char[bytes.Length * 2];
            for (int j = 0; j < bytes.Length; ++j)
            {
                int v = bytes[j] & 0xFF;
                hexChars[j * 2] = HEX_ARRAY[v >> 4];
                hexChars[j * 2 + 1] = HEX_ARRAY[v & 0x0F];
            }
            return new string(hexChars);
        }

        
    }
}
