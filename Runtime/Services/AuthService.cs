using System;
using System.Threading.Tasks;
using Emotiv.Cortex.Models;

namespace Emotiv.Cortex.Service
{
    internal class AuthService : IAuthService
    {
        public Task<CortexResult<UserDataInfo>> GetApiInfoAsync()
        {
            // TODO: implement auth service API info retrieval.
            throw new NotImplementedException();
        }

        public Task<CortexResult<UserDataInfo>> InitAsync()
        {
            // TODO: implement auth service initialization.
            throw new NotImplementedException();
        }

        public Task<CortexResult<UserDataInfo>> LoginAsync()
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
