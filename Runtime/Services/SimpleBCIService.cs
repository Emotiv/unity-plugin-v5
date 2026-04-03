using Emotiv.Cortex.Core;
using Emotiv.Cortex.Models;
using Emotiv.Cortex.Utils;
using Newtonsoft.Json.Linq;
using System;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Emotiv.Cortex.Service
{
    /// <summary>
    /// Manages BCI training workflows for single-player games after an active headset session is established.
    /// Internally manages the concept of a profile tied to headset type - users do not need to manage profiles.
    /// </summary>
    internal class SimpleBCIService : ISimpleBCIService
    {
        private readonly CortexRuntimeContext _context;
        private readonly CortexApi _cortexApi;
        private string _loadedProfileId;

        public SimpleBCIService(CortexRuntimeContext context, CortexApi cortexApi)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _cortexApi = cortexApi ?? throw new ArgumentNullException(nameof(cortexApi));
        }

        public async Task<CortexResponse> LoadProfileAsync(string headsetId)
        {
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

        public MentalCommandInfo GetMentalCommandInfo(string headsetId)
        {
            return _context.GetMentalCommandInfo(headsetId);
        }

        /// <summary>
        /// Returns information about the mental command detection of a BCI profile.
        /// Requires a profile to have been successfully loaded via LoadProfileAsync.
        /// </summary>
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
            UnityEngine.Debug.Log($"SimpleBCIService: GetMentalCommandInfoAsync() bci.mentalCommandInfo success - result: {string.Join(", ", mentalCommandInfo.PossibleActions)}");
            return CortexResponse<MentalCommandInfo>.Success(mentalCommandInfo);
        }

        public void Dispose()
        {
            // TODO: Implement cleanup if needed
        }

        /// <summary>
        /// Configures mental command settings for the currently loaded profile.
        /// </summary>
        public async Task<CortexResponse<MentalCommandInfo>> ConfigureMentalCommandAsync(string headsetId, Dictionary<string, int> actionSensitivities = null, List<string> activeActions = null)
        {
            // throw exception if no profile is loaded
            if (string.IsNullOrEmpty(_loadedProfileId))
            {
                throw new InvalidOperationException("No BCI profile is currently loaded. Please call LoadProfileAsync() successfully before calling ConfigureMentalCommandAsync().");
            }

            var parameters = new JObject
            {
                ["headsetId"] = headsetId
            };

            // Add activeActions if provided
            if (activeActions != null && activeActions.Count > 0)
            {
                parameters["activeActions"] = JArray.FromObject(activeActions);
            }

            // Add actionSensitivities if provided
            if (actionSensitivities != null && actionSensitivities.Count > 0)
            {
                parameters["actionSensitivities"] = JObject.FromObject(actionSensitivities);
            }

            var result = await _cortexApi.SendRequestResultAsync(
                method: "bci.configureMentalCommand",
                parameters: parameters);

            if (!result.IsSuccess)
            {
                UnityEngine.Debug.Log($"SimpleBCIService: ConfigureMentalCommandAsync() bci.configureMentalCommand error - code={result.Error.CortexCode} message={result.Error.Message}");
                return CortexResponse<MentalCommandInfo>.Fail(result.Error);
            }

            var mentalCommandInfo = result.Data?.ToObject<MentalCommandInfo>();
            
            // Save to context
            _context.SetMentalCommandInfo(headsetId, mentalCommandInfo);
            UnityEngine.Debug.Log($"SimpleBCIService: ConfigureMentalCommandAsync() bci.configureMentalCommand success - saved MentalCommandInfo for headsetId: {headsetId}");
            
            return CortexResponse<MentalCommandInfo>.Success(mentalCommandInfo);
        }
    }
}
