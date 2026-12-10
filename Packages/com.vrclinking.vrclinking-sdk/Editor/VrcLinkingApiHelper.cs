using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRCLinking.Editor.Models;
using VRCLinking.Editor.Modules.AreaTracking;
using VRCLinking.Modules.Posters;
using VRCLinkingAPI.Api;
using VRCLinkingAPI.Client;
using VRCLinkingAPI.Model;

namespace VRCLinking.Editor
{
    public class VrcLinkingApiHelper
    {
        const string OauthBaseUrl = "https://vrclinking.com/";
        const string TokenEditorPrefKey = "VRCLinking_ApiToken";
        const string AuthModeHeader = "X-VRCLinking-SDK-Auth";
        
        TokenAuthApi _tokenAuthApi;
        UsersApi _usersApi;
        GuildsApi _guildsApi;
        WorldsApi _worldsApi;
        UnityPosterApi _unityPosterApi;
        VrcLinkingWorldTrackingApi _worldTrackingApi;
        VrcLinkingWorldMapApi _worldMapApi;
        
        public VrcLinkingApiHelper()
        {
            CreateNewApi();
        }
        
        void CreateNewApi()
        {
            var config = GetConfiguration();
            
            _tokenAuthApi = new TokenAuthApi(GetConfiguration(includeToken: false));
            _usersApi = new UsersApi(config);
            _guildsApi = new GuildsApi(config);
            _worldsApi = new WorldsApi(config);
            _unityPosterApi = new UnityPosterApi(config);
            _worldTrackingApi = new VrcLinkingWorldTrackingApi(config);
            _worldMapApi = new VrcLinkingWorldMapApi(config);
        }

        public void SetToken(string token)
        {
            EditorPrefs.SetString(TokenEditorPrefKey, token);
            CreateNewApi();
        }
        
        public async Task<List<LimitedGuild>> GetAvailableGuilds()
        {
            var guilds = await _guildsApi.GetGuildListAsync();
            return guilds.Guilds;
        }
        
        public async Task<Guild> GetGuild(string guildId)
        {
            return await _guildsApi.GetGuildAsync(guildId);
        }
        
        public async Task<List<WorldSettingsDto>> GetWorldSettingsList(string guildId)
        {
            var settings = await _worldsApi.GetGuildWorldsAsync(guildId);
            return settings.Worlds;
        }
        
        public async Task<WorldSettingsDto> GetWorldSettings(string guildId, Guid worldId)
        {
            var settings = await _worldsApi.GetGuildWorldAsync(guildId, worldId);
            return settings;
        }
        
        public async Task<User> GetCurrentUser()
        {
            return await _usersApi.GetUserAsync();
        }
        
        public async Task<bool> IsUserLoggedIn()
        {
            try
            {
                if (string.IsNullOrEmpty(GetToken()))
                {
                    return false;
                }

                var user = await GetCurrentUser();
                if (string.IsNullOrEmpty(user.Id) || user.Id == "0")
                {
                    return false;
                }
                
                return true;
            }
            catch (ApiException)
            {
                return false;
            }
        }
        
        public async Task<string> GetAuthToken()
        {
            var token = await _tokenAuthApi.GetSdkLoginTokenAsync();
            return token.Token;
        }

        public string GetAuthTokenUrl(string token)
        {
            return $"{OauthBaseUrl}sdk-oauth?token={token}";
        }

        public async Task<(AuthStatus, SdkLoginResponse)> TryLogin(string token)
        {
            var response = await _tokenAuthApi.SdkLoginWithHttpInfoAsync(new SdkLoginRequest(token));
            
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var status = response.Data.Status;
                switch (status)
                {
                    case TokenAuthStatus.Ok:
                        return (AuthStatus.Ok, response.Data);
                    case TokenAuthStatus.TokenNotAuthorizedYet:
                        return (AuthStatus.Retry, null);
                }
            }

            return (AuthStatus.Failed, null);
        }
        
        public void Logout()
        {
            EditorPrefs.DeleteKey(TokenEditorPrefKey);
            CreateNewApi();
        }

        public async Task<List<EncodeRole>> GetAllEncodeRoles(string guildId)
        {
            var guild = await _guildsApi.GetGuildAsync(guildId);
            var roles = guild.EncRoleList;
            foreach (var alwaysEncRole in guild.AlwaysEncRoles)
            {
                if (roles.All(r => r.Id != alwaysEncRole.Id))
                {
                    roles.Add(alwaysEncRole);
                }
            }
            
            return roles;
        }

        public async Task SyncPosters(string guildId, Guid worldId, List<VrcLinkingPoster> posters)
        {
            
            // Slot IDs identify server content, not individual physical displays.
            // Include complete playlists/group pools and send each content ID once.
            var request = new SyncPostersRequest(posters.SelectMany(p => p.GetSlotIds().Select(id => new UnityPosterData
            {
                SlotId = id,
                SlotName = p.group != null ? p.group.slotName : p.slotName
            })).GroupBy(p => p.SlotId).Select(g => g.First()).OrderBy(p => p.SlotId).ToList());
            
            await _unityPosterApi.SyncPostersAsync(guildId, worldId, request);
        }

        internal Task<WorldTrackingAreasResponse> GetWorldTrackingAreas(string guildId, Guid worldId) =>
            _worldTrackingApi.GetAsync(guildId, worldId);

        internal Task<WorldTrackingAreasResponse> SyncWorldTrackingAreas(
            string guildId, Guid worldId, SyncWorldTrackingAreasRequest request) =>
            _worldTrackingApi.PutAsync(guildId, worldId, request);

        internal Task<WorldMapCapabilities> GetWorldMapCapabilities(string guildId, Guid worldId,
            CancellationToken cancellationToken = default) =>
            _worldMapApi.GetCapabilitiesAsync(guildId, worldId, cancellationToken);

        internal Task<List<WorldMapSummary>> GetWorldMaps(string guildId, Guid worldId,
            CancellationToken cancellationToken = default) =>
            _worldMapApi.GetMapsAsync(guildId, worldId, cancellationToken);

        internal Task<WorldMapUploadSession> CreateWorldMapUpload(string guildId, Guid worldId,
            CreateWorldMapSnapshotUploadRequest request, CancellationToken cancellationToken = default) =>
            _worldMapApi.CreateUploadAsync(guildId, worldId, request, cancellationToken);

        internal Task UploadWorldMapPart(string guildId, Guid worldId, Guid sessionId, string partId,
            byte[] data, CancellationToken cancellationToken = default) =>
            _worldMapApi.UploadPartAsync(guildId, worldId, sessionId, partId, data, cancellationToken);

        internal Task<WorldMapUploadSession> FinalizeWorldMapUpload(string guildId, Guid worldId,
            Guid sessionId, string manifestSha256, CancellationToken cancellationToken = default) =>
            _worldMapApi.FinalizeAsync(guildId, worldId, sessionId, manifestSha256, cancellationToken);

        internal Task<WorldMapUploadSession> GetWorldMapUpload(string guildId, Guid worldId,
            Guid sessionId, CancellationToken cancellationToken = default) =>
            _worldMapApi.GetUploadAsync(guildId, worldId, sessionId, cancellationToken);

        internal Task CancelWorldMapUpload(string guildId, Guid worldId, Guid sessionId,
            CancellationToken cancellationToken = default) =>
            _worldMapApi.CancelAsync(guildId, worldId, sessionId, cancellationToken);
        
        static Configuration GetConfiguration(bool includeToken = true)
        {
            var config = new Configuration();
            config.DefaultHeaders[AuthModeHeader] = "bearer";
            var token = includeToken ? GetToken() : null;
            if (!string.IsNullOrEmpty(token))
            {
                config.ApiKey["Authorization"] = token;
                config.ApiKeyPrefix["Authorization"] = "Bearer";
            }

            return config;
        }

        static string GetToken() => EditorPrefs.GetString(TokenEditorPrefKey, "");
    }
}
