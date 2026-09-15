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

        /// <summary>
        /// Builds the OAuth authorization URL to load into an embedded 3D web view (e.g. a Vuplex webview shown in VR)
        /// and records the CSRF state to be validated when the redirect is captured.
        /// </summary>
        /// <returns>The authorization URL to load in the web view.</returns>
        string GetWebViewAuthorizationUrl();

        /// <summary>
        /// Checks whether the given navigated URL (e.g. from a web view's URL-changed event) matches the OAuth redirect URI,
        /// indicating that the login flow has completed and the URL should be passed to <see cref="LoginWithWebViewRedirectAsync"/>.
        /// </summary>
        /// <param name="url">The URL the web view navigated to.</param>
        bool IsWebViewRedirectUrl(string url);

        /// <summary>
        /// Completes the login flow using the redirect URL captured by an embedded web view (e.g. Vuplex) after the user
        /// authorizes the application. Must be called after <see cref="GetWebViewAuthorizationUrl"/>.
        /// </summary>
        /// <param name="redirectUrl">The full redirect URL captured from the web view, including the OAuth query parameters.</param>
        /// <returns>
        /// A <see cref="CortexResponse{T}"/> containing the resulting <see cref="AppAccessInfo"/> or error.
        /// </returns>
        Task<CortexResponse<AppAccessInfo>> LoginWithWebViewRedirectAsync(string redirectUrl);
    }
}
