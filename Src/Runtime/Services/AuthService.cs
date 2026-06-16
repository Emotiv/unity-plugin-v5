using System;
using System.Threading;
using System.Threading.Tasks;
using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Emotiv.Cortex.Internal;
using Newtonsoft.Json.Linq;
using System.Security.Cryptography;
using UnityEngine;
using System.Text;

namespace Emotiv.Cortex.Services
{
    internal class AuthService : IAuthService
    {
        private const string Tag = "[AuthService]";
        private const string DefaultCloudServerAddress = "cerebrum.emotivcloud.com";

        public bool IsCortexReady => _context.IsCortexReady;

        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;
        private readonly CortexRuntimeConfig _config;

        public AuthService(CortexRuntimeContext context, CortexApi cortexApi, CortexRuntimeConfig config)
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
#if UNITY_ANDROID || UNITY_IOS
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
            throw new NotSupportedException("Login is only supported on Android and iOS platforms");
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

#if UNITY_ANDROID || UNITY_IOS
        private void InitUniWebview(string clientId)
        {

            string server = LoadCloudServerAddress();
            string hash = Md5(clientId);
            
            if (string.IsNullOrEmpty(hash))
            {
                // log error and return early if hash generation fails
                CortexLog.Error(Tag, () => "InitUniWebview(): Failed to generate hash from clientId. Check if clientId is valid.");
                return;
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

        private static string LoadCloudServerAddress()
        {
            try
            {
                var asset = Resources.Load<TextAsset>("EmotivSDKConfig");
                if (asset == null)
                    return DefaultCloudServerAddress;

                var json = JObject.Parse(asset.text);
                var value = json.Value<string>("cloudServerAddress");
                return !string.IsNullOrEmpty(value) ? value : DefaultCloudServerAddress;
            }
            catch
            {
                return DefaultCloudServerAddress;
            }
        }
    }
}
