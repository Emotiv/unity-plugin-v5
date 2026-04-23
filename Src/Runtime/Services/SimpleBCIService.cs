using Emotiv.Cortex.API;
using Emotiv.Cortex.API.Models;
using Newtonsoft.Json.Linq;
using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using Emotiv.Cortex.Internal;

namespace Emotiv.Cortex.Services
{
    /// <summary>
    /// Manages BCI training workflows for single-player games after an active headset session is established.
    /// Internally manages the concept of a profile tied to headset type - users do not need to manage profiles.
    /// </summary>
    internal class SimpleBCIService : ISimpleBCIService
    {
        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;
        private string _loadedProfileId = String.Empty;
        private string _connectedHeadsetId = String.Empty;

        public SimpleBCIService(CortexRuntimeContext context, CortexApi cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
        }

        // ========== PUBLIC METHODS ==========

        public async Task<CortexResponse> LoadProfileAsync(string headsetId)
        {
            _connectedHeadsetId = headsetId;
            var profileName = HeadsetIdToProfileName(headsetId);
            if (profileName == null)
            {
                throw new ArgumentException($"Unrecognised headset type for headset ID: {headsetId}", nameof(headsetId));
            }

            var parameters = new JObject
            {
                ["name"] = profileName
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bciProfile.list",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: LoadProfileAsync() bciProfile.list error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            UnityEngine.Debug.Log($"SimpleBCIService: LoadProfileAsync() bciProfile.list success - result.Data: {result.Data?.ToString(Newtonsoft.Json.Formatting.Indented)}");

            // Convert profiles array to List<TrainingProfile>
            var profilesArray = result.Data?["profiles"] as JArray;
            var profiles = profilesArray?.ToObject<List<TrainingProfile>>();

            // Check if a profile with matching name exists
            var existingProfile = profiles?.Find(p => string.Equals(p.Name, profileName, StringComparison.Ordinal));

            if (existingProfile != null)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: LoadProfileAsync() - Found existing profile: {profileName}");
                // Load the existing profile
                return await LoadTrainingProfileAsync(headsetId, existingProfile.ProfileId);
            }
            else
            {
                UnityEngine.Debug.Log($"SimpleBCIService: LoadProfileAsync() - No profile found with name {profileName}, creating new profile");
                
                // Call bciProfile.create API
                var createParameters = new JObject
                {
                    ["name"] = profileName,
                    ["headsetId"] = headsetId
                };

                var createResult = await _cortexApi.SendRequestResultAsync(
                    method: "bciProfile.create",
                    parameters: createParameters);

                if (!createResult.IsSuccess)
                {
                    UnityEngine.Debug.Log($"SimpleBCIService: LoadProfileAsync() bciProfile.create error - code={createResult.Error.CortexCode} message={createResult.Error.Message}");
                    return CortexResponse.Fail(createResult.Error);
                }

                var createdProfile = createResult.Data?.ToObject<TrainingProfile>();
                UnityEngine.Debug.Log($"SimpleBCIService: LoadProfileAsync() bciProfile.create success - profile: {createdProfile?.ProfileId}");

                // Load the newly created profile
                return await LoadTrainingProfileAsync(headsetId, createdProfile?.ProfileId);
            }
        }

        public MentalCommandInfo GetMentalCommandInfo()
        {
            return _context.GetMentalCommandInfo(_connectedHeadsetId);
        }

        /// <summary>
        /// Configures mental command settings for the currently loaded profile.
        /// </summary>
        public async Task<CortexResponse<MentalCommandInfo>> ConfigureMentalCommandAsync(Dictionary<string, int> actionSensitivities = null, List<string> activeActions = null)
        {
            var parameters = new JObject
            {
                ["headsetId"] = _connectedHeadsetId
            };

            if (actionSensitivities != null && actionSensitivities.Count > 0)
            {
                var sensitivityObj = new JObject();
                foreach (var kvp in actionSensitivities)
                {
                    sensitivityObj[kvp.Key] = kvp.Value;
                }
                parameters["actionSensitivities"] = sensitivityObj;
            }

            if (activeActions != null && activeActions.Count > 0)
            {
                parameters["activeActions"] = JArray.FromObject(activeActions);
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.configureMentalCommand",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: ConfigureMentalCommandAsync() bci.configureMentalCommand error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MentalCommandInfo>.Fail(result.Error);
            }
            UnityEngine.Debug.Log($"SimpleBCIService: ConfigureMentalCommandAsync() bci.configureMentalCommand success for headsetId: {_connectedHeadsetId}");

            // Fetch and update the mental command info in context
            var mentalCommandInfoResponse = await GetMentalCommandInfoAsync();
            return mentalCommandInfoResponse;
        }

        /// <summary>
        /// Accepts the last training for the specified detection type.
        /// </summary>
        /// <param name="detection">The detection type: "mentalCommand" or "facialExpression".</param>
        /// <returns>Success or fail with error.</returns>
        public async Task<CortexResponse> AcceptTrainingAsync(string detection)
        {

            var parameters = new JObject
            {
                ["headsetId"] = _connectedHeadsetId,
                ["detection"] = detection
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.acceptTraining",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: AcceptTrainingAsync() bci.acceptTraining error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            UnityEngine.Debug.Log($"SimpleBCIService: AcceptTrainingAsync() bci.acceptTraining success for detection: {detection}");
            return CortexResponse.Success();
        }

        /// <summary>
        /// Cancels the training that is in progress, or rejects the last training that was completed and not yet accepted.
        /// </summary>
        /// <param name="detection">The detection type: "mentalCommand" or "facialExpression".</param>
        /// <returns>Success or fail with error.</returns>
        public async Task<CortexResponse> CancelTrainingAsync(string detection)
        {

            var parameters = new JObject
            {
                ["headsetId"] = _connectedHeadsetId,
                ["detection"] = detection
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.cancelTraining",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: CancelTrainingAsync() bci.cancelTraining error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            UnityEngine.Debug.Log($"SimpleBCIService: CancelTrainingAsync() bci.cancelTraining success for detection: {detection}");
            return CortexResponse.Success();
        }

        /// <summary>
        /// Deletes all the training for a specific action of the profile.
        /// </summary>
        /// <param name="detection">The detection type: "mentalCommand" or "facialExpression".</param>
        /// <param name="action">The name of the action to erase (e.g., "push", "pull", "smile").</param>
        /// <returns>Success or fail with error.</returns>
        public async Task<CortexResponse> EraseTrainingAsync(string detection, string action)
        {

            var parameters = new JObject
            {
                ["headsetId"] = _connectedHeadsetId,
                ["detection"] = detection,
                ["action"] = action
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.eraseTrainingData",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: EraseTrainingAsync() bci.eraseTrainingData error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            UnityEngine.Debug.Log($"SimpleBCIService: EraseTrainingAsync() bci.eraseTrainingData success for detection: {detection}, action: {action}");
            return CortexResponse.Success();
        }

        /// <summary>
        /// Starts training a mental command or facial expression.
        /// Requires a connected headset and a loaded profile.
        /// </summary>
        /// <param name="detection">The detection type: "mentalCommand" or "facialExpression".</param>
        /// <param name="action">The name of the action to train (e.g., "push", "pull", "smile").</param>
        /// <param name="autoAccept">Optional. Whether to automatically accept the training result if training succeeds. Default is true.</param>
        /// <returns>Success with TrainingResult or fail with error.</returns>
        public async Task<CortexResponse<TrainingResult>> StartTrainingAsync(string detection, string action, bool autoAccept = true)
        {
            var parameters = new JObject
            {
                ["headsetId"] = _connectedHeadsetId,
                ["detection"] = detection,
                ["action"] = action
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.startTraining",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: StartTrainingAsync() bci.startTraining error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<TrainingResult>.Fail(result.Error);
            }

            //get TrainingResult from result.Data and log the training score and whether training succeeded
            var trainingResult = result.Data?.ToObject<TrainingResult>();
            if (trainingResult != null && trainingResult.TrainingSucceeded )
            {
                // If autoAccept is true, automatically accept the training
                if (autoAccept)
                {
                    var acceptResult = await AcceptTrainingAsync(detection);
                    if (!acceptResult.IsSuccess)
                    {
                        UnityEngine.Debug.LogWarning($"SimpleBCIService: StartTrainingAsync() auto-accept failed for action: {action}");
                        return CortexResponse<TrainingResult>.Fail(acceptResult.Error);
                    }
                    trainingResult.IsCompleted = true;
                    UnityEngine.Debug.Log($"SimpleBCIService: StartTrainingAsync() auto-accept successful for action: {action}");
                }
                
            }
            return CortexResponse<TrainingResult>.Success(trainingResult);
        }

        public void Dispose()
        {
            // clear data
            _loadedProfileId = null;
            _connectedHeadsetId = null;
        }

        // ========== PRIVATE METHODS ==========

        private async Task<CortexResponse> LoadTrainingProfileAsync(string headsetId, string profileId)
        {
            var parameters = new JObject
            {
                ["headsetId"] = headsetId,
                ["profileId"] = profileId
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.loadProfile",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: LoadTrainingProfileAsync() bci.loadProfile error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse.Fail(result.Error);
            }

            _loadedProfileId = profileId;
            UnityEngine.Debug.Log($"SimpleBCIService: LoadTrainingProfileAsync() bci.loadProfile success - profileId: {profileId}");

            var mentalCommandInfoResponse = await GetMentalCommandInfoAsync();
            if (mentalCommandInfoResponse.IsSuccess)
            {
                _context.SetMentalCommandInfo(headsetId, mentalCommandInfoResponse.Data);
                UnityEngine.Debug.Log($"SimpleBCIService: LoadTrainingProfileAsync() saved MentalCommandInfo for headsetId: {headsetId}");
            }

            return CortexResponse.Success();
        }

        /// <summary>
        /// Converts a headset ID to a profile name.
        /// The profile name is derived from the headset type and has the format "{HeadsetTypeStr}_Profile".
        /// Returns null if the headset type is unrecognised.
        /// </summary>
        private static string HeadsetIdToProfileName(string headsetId)
        {
            var headsetType = HeadsetUtils.GetHeadsetTypeFromId(headsetId);

            string headsetTypeStr;
            if (HeadsetUtils.IsInsightType(headsetType))
                headsetTypeStr = "Insight";
            else if (HeadsetUtils.IsEpocType(headsetType))
                headsetTypeStr = "Epoc";
            else if (HeadsetUtils.IsTwoEEGChannelsType(headsetType))
                headsetTypeStr = "TwoEEGChannels";
            else
                return null;

            return $"{headsetTypeStr}_Profile";
        }

        private async Task<CortexResponse<MentalCommandInfo>> GetMentalCommandInfoAsync()
        {
            // throw exception if no profile is loaded
            if (string.IsNullOrEmpty(_loadedProfileId))
            {
                throw new InvalidOperationException("No BCI profile is currently loaded. Please call LoadProfileAsync() successfully before calling GetMentalCommandInfoAsync().");
            }
            
            var parameters = new JObject
            {
                ["profileId"] = _loadedProfileId
            };

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.mentalCommandInfo",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: GetMentalCommandInfoAsync() bci.mentalCommandInfo error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MentalCommandInfo>.Fail(result.Error);
            }

            var mentalCommandInfo = result.Data?.ToObject<MentalCommandInfo>();
            _context.SetMentalCommandInfo(_connectedHeadsetId, mentalCommandInfo);
            UnityEngine.Debug.Log($"SimpleBCIService: GetMentalCommandInfoAsync() bci.mentalCommandInfo success - result: {string.Join(", ", mentalCommandInfo.PossibleActions)}"); // TODO (someone): should remove before release, just for testing if deserialization works
            return CortexResponse<MentalCommandInfo>.Success(mentalCommandInfo);
        }
    }
}
