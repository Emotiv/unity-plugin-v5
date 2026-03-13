using System;
using System.Threading;
using System.Threading.Tasks;
using Emotiv.Cortex.SDK.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace EmotivUnityPlugin.Core.V5.Examples
{
    /// <summary>
    /// Demonstrates CortexAPI message routing and the Task-based CortexResult wrapper.
    ///
    /// Runs 4 deterministic scenarios without requiring a real Cortex connection:
    /// 1) Result
    /// 2) Error
    /// 3) Progress + Final Result
    /// 4) Unmatched/Orphan message
    /// </summary>
    public sealed class CortexV5CortexApiMessageDemo : MonoBehaviour
    {
        [SerializeField] private bool autoRunOnStart = true;

        private CancellationTokenSource? _cts;

        private void Awake()
        {
            _cts = new CancellationTokenSource();
        }

        private async void Start()
        {
            if (!autoRunOnStart) return;
            if (_cts == null) return;

            try
            {
                await RunAllAsync(_cts.Token);
            }
            catch (OperationCanceledException)
            {
                Debug.Log("[CortexV5CortexApiMessageDemo] Cancelled.");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }
        }

        private void OnDestroy()
        {
            try { _cts?.Cancel(); } catch { /* ignore */ }
            try { _cts?.Dispose(); } catch { /* ignore */ }
            _cts = null;
        }

        private static void WireLogs(CortexAPI api)
        {
            api.ProgressReceived += (_, msg) =>
            {
                Debug.Log($"[Demo] ProgressReceived requestId={msg["requestId"]} progress={OneLine(msg["progress"])} raw={OneLine(msg)}");
            };

            api.ResultReceived += (_, msg) =>
            {
                Debug.Log($"[Demo] ResultReceived requestId={msg["requestId"]} result={OneLine(msg["result"])} raw={OneLine(msg)}");
            };

            api.ErrorReceived += (_, msg) =>
            {
                var err = msg["error"];
                Debug.LogError($"[Demo] ErrorReceived requestId={msg["requestId"]} code={err?["code"]} message={err?["message"]} raw={OneLine(msg)}");
            };

            api.EventMessageReceived += (_, msg) =>
            {
                Debug.Log($"[Demo] EventMessageReceived eventCode={msg["eventCode"]} raw={OneLine(msg)}");
            };

            api.UnmatchedMessageReceived += (_, msg) =>
            {
                Debug.LogWarning($"[Demo] UnmatchedMessageReceived requestId={msg["requestId"]} eventCode={msg["eventCode"]} raw={OneLine(msg)}");
            };
        }

        private static string OneLine(JToken? token, int maxLen = 300)
        {
            if (token == null) return string.Empty;

            string text;
            if (token is JObject obj) text = obj.ToString(Formatting.None);
            else if (token is JArray arr) text = arr.ToString(Formatting.None);
            else text = token.ToString(Formatting.None);

            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.Length > maxLen) text = text.Substring(0, maxLen) + "...";

            return text
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

        private static void LogResult<T>(string label, CortexResult<T> result)
        {
            if (result.IsOk)
            {
                var dataText = result.Data is JToken jt ? OneLine(jt) : (result.Data?.ToString() ?? string.Empty);
                Debug.Log($"[Demo] {label} => OK data={dataText}");
            }
            else
            {
                Debug.LogError($"[Demo] {label} => FAIL code={result.Code} message={result.Message}");
            }
        }

        private async Task RunAllAsync(CancellationToken cancellationToken)
        {
            Debug.Log("[CortexV5CortexApiMessageDemo] Starting 4 scenarios...");

            await Scenario_Result(cancellationToken);
            await Scenario_Error(cancellationToken);
            await Scenario_ProgressThenResult(cancellationToken);
            await Scenario_UnmatchedOrphan(cancellationToken);

            Debug.Log("[CortexV5CortexApiMessageDemo] Done.");
        }

        private static async Task Scenario_Result(CancellationToken cancellationToken)
        {
            Debug.Log("\n===== Scenario 1: RESULT =====");

            using var client = new FakeCortexClient();
            using var api = new CortexAPI(client);
            WireLogs(api);

            client.OnSendAsync = async request =>
            {
                var rid = request["requestId"]?.ToString() ?? "0";
                await Task.Delay(50, cancellationToken);
                client.EmitMessage(new JObject
                {
                    ["requestId"] = rid,
                    ["result"] = new JObject
                    {
                        ["demo"] = "result",
                        ["ok"] = true
                    }
                });
            };

            client.Init();

            var res = await api.SendRequestResultAsync<JObject>("demo.result", new JObject { ["x"] = 1 }, timeout: TimeSpan.FromSeconds(2), cancellationToken);
            LogResult("SendRequestResultAsync<JObject>", res);
        }

        private static async Task Scenario_Error(CancellationToken cancellationToken)
        {
            Debug.Log("\n===== Scenario 2: ERROR =====");

            using var client = new FakeCortexClient();
            using var api = new CortexAPI(client);
            WireLogs(api);

            client.OnSendAsync = async request =>
            {
                var rid = request["requestId"]?.ToString() ?? "0";
                await Task.Delay(50, cancellationToken);
                client.EmitMessage(new JObject
                {
                    ["requestId"] = rid,
                    ["error"] = new JObject
                    {
                        ["code"] = -32000,
                        ["message"] = "Demo error from fake client"
                    }
                });
            };

            client.Init();

            var res = await api.SendRequestResultAsync<JObject>("demo.error", null, timeout: TimeSpan.FromSeconds(2), cancellationToken);
            LogResult("SendRequestResultAsync<JObject>", res);
        }

        private static async Task Scenario_ProgressThenResult(CancellationToken cancellationToken)
        {
            Debug.Log("\n===== Scenario 3: PROGRESS + RESULT =====");

            using var client = new FakeCortexClient();
            using var api = new CortexAPI(client);
            WireLogs(api);

            client.OnSendAsync = async request =>
            {
                var rid = request["requestId"]?.ToString() ?? "0";

                client.EmitMessage(new JObject
                {
                    ["requestId"] = rid,
                    ["progress"] = new JObject { ["percent"] = 10, ["stage"] = "starting" }
                });

                await Task.Delay(50, cancellationToken);
                client.EmitMessage(new JObject
                {
                    ["requestId"] = rid,
                    ["progress"] = new JObject { ["percent"] = 60, ["stage"] = "working" }
                });

                await Task.Delay(50, cancellationToken);
                client.EmitMessage(new JObject
                {
                    ["requestId"] = rid,
                    ["progress"] = new JObject { ["percent"] = 100, ["stage"] = "finishing" }
                });

                await Task.Delay(50, cancellationToken);
                client.EmitMessage(new JObject
                {
                    ["requestId"] = rid,
                    ["result"] = new JObject
                    {
                        ["demo"] = "progress_then_result",
                        ["ok"] = true
                    }
                });
            };

            client.Init();

            var res = await api.SendRequestResultAsync<JObject>("demo.progress", null, timeout: TimeSpan.FromSeconds(2), cancellationToken);
            LogResult("SendRequestResultAsync<JObject>", res);
        }

        private static async Task Scenario_UnmatchedOrphan(CancellationToken cancellationToken)
        {
            Debug.Log("\n===== Scenario 4: UNMATCHED / ORPHAN =====");

            using var client = new FakeCortexClient();
            using var api = new CortexAPI(client);
            WireLogs(api);

            client.Init();

            // Emit a message that references a requestId that was never sent (no pending request).
            client.EmitMessage(new JObject
            {
                ["requestId"] = "99999",
                ["result"] = new JObject { ["demo"] = "orphan_final" }
            });

            // Emit a progress update for a non-existent pending request.
            client.EmitMessage(new JObject
            {
                ["requestId"] = "99999",
                ["progress"] = new JObject { ["percent"] = 42 }
            });

            // Emit an event push (no requestId, has eventCode).
            client.EmitMessage(new JObject
            {
                ["eventCode"] = "demo.event",
                ["payload"] = new JObject { ["note"] = "event message" }
            });

            await Task.Delay(50, cancellationToken);
            Debug.Log("[Demo] Scenario 4 complete.");
        }
    }
}
