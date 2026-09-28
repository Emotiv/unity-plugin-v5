using System.Threading.Tasks;
using Emotiv.Cortex.API.Models;

namespace Emotiv.Cortex.API
{
    public interface IAuthService
    {
        /// <summary>
        /// Gets a value indicating whether the Cortex connection is ready for operations.
        /// </summary>
        bool IsCortexReady { get; }

        /// <summary>
        /// Gets the cached API access info from the runtime context.
        /// </summary>
        /// <param name="appAccessInfo">The cached <see cref="AppAccessInfo"/> value.</param>
        /// <returns>
        /// <c>true</c> when the API is initialized and the cached app access info has a user and <c>InitDone</c> is <c>true</c>; otherwise, <c>false</c>.
        /// </returns>
        bool TryGetInitializedAppAccessInfo(out AppAccessInfo appAccessInfo);

        /// <summary>
        /// Get some basic information about Cortex, the client application, the user, and the license
        /// </summary>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the resulting <see cref="AppAccessInfo"/> or error.
        /// </returns>
        Task<CortexResponse<AppAccessInfo>> GetApiInfoAsync();

        /// <summary>
        /// To init authorization, the API should be called after GetApiInfoAsync. 
        /// If the user is already logged in, this will complete authorization and return user info. Otherwise, it will return an error indicating that no user is logged in.
        /// </summary>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the resulting <see cref="AppAccessInfo"/> or error.
        /// </returns>
        Task<CortexResponse<AppAccessInfo>> InitAsync();

        /// <summary>
        /// Sets whether the current user accepted the latest AI acknowledgement.
        /// </summary>
        /// <param name="accepted">Whether the AI acknowledgement was accepted.</param>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the resulting <see cref="AiAcknowledgement"/> or error.
        /// </returns>
        Task<CortexResponse<AiAcknowledgement>> SetAiAcknowledgementAsync(bool accepted);

        /// <summary>
        /// Gets the current user's AI acknowledgement preference.
        /// </summary>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the <see cref="AiAcknowledgement"/> or error.
        /// </returns>
        Task<CortexResponse<AiAcknowledgement>> GetAiAcknowledgementAsync();

        /// <summary>
        /// Starts the interactive login flow and attempts authorization. The API should be called after GetApiInfoAsync and the result indicates that no user is logged in.
        /// The Login will open an embedded browser window for the user to login and authorize the application. 
        /// After the user completes the flow, the method will return the result of the authorization attempt.
        /// </summary>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the resulting <see cref="AppAccessInfo"/> or error.
        /// </returns>
        Task<CortexResponse<AppAccessInfo>> LoginAsync();

        /// <summary>
        /// Logs out the current user and clears local auth state.
        /// </summary>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the resulting <see cref="AppAccessInfo"/> or error.
        /// </returns>
        Task<CortexResponse<AppAccessInfo>> LogoutAsync();
    }
}
