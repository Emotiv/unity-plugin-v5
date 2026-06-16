using System;
using Newtonsoft.Json.Linq;

namespace Emotiv.Cortex.Internal
{
    /// <summary>
    /// A fake <see cref="ICortexClient"/> for editor tests.
    /// Returned by <see cref="CortexClientFactory.Create"/> when running in the Unity Editor.
    ///
    /// Usage:
    ///   // CortexClientFactory.Create() returns this automatically in the Editor.
    ///   // Cast the client or keep a reference before passing it to CortexApi
    ///
    /// </summary>
    internal sealed class MockDesktopCortexClient : ICortexClient
    {
        // ── ICortexClient events ──────────────────────────────────────────────

        public event EventHandler<JObject> MessageReceived;
        public event EventHandler<string>  LogReceived;
        public event EventHandler<bool>    Started;

        // internal error code for testing error handling in AuthService; not a real Cortex error code
        private const int InternalErrorCode = 399;

        // ── ICortexClient implementation ──────────────────────────────────────

        /// <summary>
        /// Fires <see cref="Started"/> with <c>true</c> so <see cref="CortexApi"/> becomes ready
        /// immediately, without a real native bridge.
        /// </summary>
        public bool Init()
        {
            Started?.Invoke(this, true);
            return true;
        }

        /// <summary>
        /// Intercepts every Cortex request and replies synchronously with a success envelope.
        /// The <c>result</c> payload varies by method so that response-parsing code in
        /// <c>AuthService</c> does not throw.
        /// </summary>
        public void Send(JObject request)
        {
            string requestId = request["requestId"]?.ToString();
            string method    = request["method"]?.ToString();

            JObject result = null;
            JObject error = null;

            switch (method)
            {
                case "loginWithAuthenticationCode":
                    string code = request["params"]?["code"]?.ToString();
                    if (string.IsNullOrEmpty(code))
                    {
                        CortexLog.Warn("[MockDesktopCortexClient]", () => "Received loginWithAuthenticationCode with empty authentication code");
                        error = new JObject
                        {
                            ["message"] = "Invalid authentication code",
                            ["label"]   = "InvalidAuthenticationCode",
                            ["code"]    = InternalErrorCode
                        };
                    }
                    else {
                        CortexLog.Info("[MockDesktopCortexClient]", () => "Received loginWithAuthenticationCode with valid authentication code");
                        result = new JObject
                        {
                            ["emotivId"] = "jon.snow"
                        };
                    }
                    break;

                case "api.init":
                    result = new JObject
                    {
                        ["application"] = new JObject
                        {
                            ["applicationId"] = "com.jon.snow.the-app-id",
                            ["clientId"]      = "xxx-yyyy"
                        },
                        ["initDone"] = true,
                        ["license"] = new JObject
                        {
                            ["applications"] = new JArray { "com.emotiv.test" },
                            ["expired"]      = false,
                            ["validFrom"]    = DateTime.UtcNow.AddDays(-1).ToString("o"),
                            ["validTo"]      = DateTime.UtcNow.AddYears(3).ToString("o")
                            
                        },
                        ["user"] = new JObject
                        {
                            ["emotivId"]      = "jon.snow",
                            ["eulaAccepted"]  = true
                        }
                    };
                    break;

                default:
                    result = new JObject();
                    break;
            }

            var response = new JObject
            {
                ["requestId"] = requestId,
                ["method"] = method
            };

            if (error != null)
            {
                response["error"] = error;
            }
            else
            {
                response["result"] = result;
            }

            MessageReceived?.Invoke(this, response);
        }

        public void Close()   { }
        public void Dispose() { }
    }
}
