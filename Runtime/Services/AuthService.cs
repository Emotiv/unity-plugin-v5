using System;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;
using Newtonsoft.Json.Linq;
using EmotivUnityPlugin.Core;

namespace Emotiv.Cortex.Service
{
    internal class AuthService : IAuthService
    {
        
        private readonly CortexRuntimeContext _context;
        private readonly CortexAPI _cortexApi;
        public AuthService(CortexRuntimeContext context, CortexAPI cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
        }
        
        public async Task<CortexResult<ApiDataInfo>> GetApiInfoAsync()
        {
            while (!_context.IsConnected)
            {
                // Wait until Cortex connection is established before proceeding with API calls
                await Task.Delay(1000);
            }

            
            var result = await _cortexApi.SendRequestResultAsync<JObject>(
                method: "api.info",
                parameters: null,
                onProgress: null,
                timeout: null);

            if (!result.IsSuccess)
            {
                return CortexResult<ApiDataInfo>.Fail(result.Error);
            }

            try
            {
                var apiInfo = result.Data.ToObject<ApiDataInfo>();
                if (apiInfo == null)
                {
                    return CortexResult<ApiDataInfo>.Fail(
                        CortexErrorMapper.FromErrorCode(CortexErrorCode.UnknownError));
                }

                _context.SetApiInfo(apiInfo);
                return CortexResult<ApiDataInfo>.Success(apiInfo);
            }
            catch (Exception ex)
            {
                return CortexResult<ApiDataInfo>.Fail(
                    new CortexError(CortexErrorCode.UnknownError, ex.Message));
            }
        }
        public Task<CortexResult<ApiDataInfo>> InitAsync()
        {
            // TODO: implement auth service initialization.
            throw new NotImplementedException();
        }

        public Task<CortexResult<ApiDataInfo>> LoginAsync()
        {
            // TODO: implement auth service login flow.
            throw new NotImplementedException();
        }

        public void Logout()
        {
            // TODO: implement auth service logout.
            throw new NotImplementedException();
        }
    }
}
