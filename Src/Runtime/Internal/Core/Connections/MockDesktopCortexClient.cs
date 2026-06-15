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
    ///   // Cast the client or keep a reference before passing it to CortexApi:
    ///
    ///   var mock    = new MockDesktopCortexClient();
    ///   var api     = new CortexApi(mock);
    ///   var context = new CortexRuntimeContext();
    ///   var config  = new CortexRuntimeConfig { ClientId = "test", ClientSecret = "secret" };
    ///   var auth    = new AuthService(context, api, config);
    ///
    ///   // LoginWithAuthenticationCodeAsync will succeed without a real Cortex process.
    /// </summary>
    public sealed class MockDesktopCortexClient : ICortexClient
    {
        // ── ICortexClient events ──────────────────────────────────────────────

        public event EventHandler<JObject> MessageReceived;
        public event EventHandler<string>  LogReceived;
        public event EventHandler<bool>    Started;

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

            JObject result;

            switch (method)
            {
                case "loginWithAuthenticationCode":
                    string code = request["params"]?["code"]?.ToString();
                    CortexLog.Info("[MockDesktopCortexClient]", () => $"Received loginWithAuthenticationCode with code: {code}");
                    result = new JObject
                    {
                        ["emotivId"] = "jon.snow"
                    };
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
                            ["validFrom"]    = "2020-05-07T07:00:00.000+07:00",
                            ["validTo"]      = "2027-06-09T06:59:59.999+07:00"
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

            MessageReceived?.Invoke(this, new JObject
            {
                ["requestId"] = requestId,
                ["result"]    = result
            });
        }

        public void Close()   { }
        public void Dispose() { }
    }
}
