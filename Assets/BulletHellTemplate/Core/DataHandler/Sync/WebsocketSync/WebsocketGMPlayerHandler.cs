using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using GameDevWare.Serialization;

namespace BulletHellTemplate
{
    public static class WebsocketGMPlayerHandler
    {
        private static string Api(string path) => $"auth/{path}";

        [Serializable] private class WrapProfile { public bool ok; public GMPlayerProfileDto data; public string error; }
        [Serializable] private class WrapOk { public bool ok; public string error; }

        public static async UniTask<(bool found, GMPlayerProfileDto profile, string error)>
            FindByNicknameAsync(WebSocketSqlBackendService backend, string nickname)
        {
            try
            {
                var url = Api($"gm/player/profile?nickname={Uri.EscapeDataString(nickname ?? string.Empty)}");
                var raw = await backend.Auth.Http.Request("GET", url);

                WrapProfile wrap = null;
                try { wrap = JsonUtility.FromJson<WrapProfile>(raw); }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[GMPlayer] Parse fail: {ex.Message}, raw={raw}");
                    // graceful fallback for minimal cases
                    if (!raw.Contains("\"ok\":true")) return (false, null, "parse_error");
                }

                if (wrap == null || !wrap.ok || wrap.data == null)
                {
                    var err = wrap?.error ?? "not_found";
                    return (false, null, err);
                }

                // normalize nullables for safety on UI
                wrap.data.displayName ??= string.Empty;
                wrap.data.iconId ??= string.Empty;
                wrap.data.frameId ??= string.Empty;
                wrap.data.currentRoomId ??= string.Empty;
                wrap.data.currentRoomType ??= string.Empty;
                wrap.data.rank ??= new GMRankDto();
                wrap.data.account ??= new GMAccountDto();

                return (true, wrap.data, null);
            }
            catch (Exception e)
            {
                Debug.LogError($"[GMPlayer] FindByNicknameAsync fail: {e}");
                return (false, null, "server_error");
            }
        }

        public static async UniTask<RequestResult> BanAsync(
            WebSocketSqlBackendService backend, int targetUserId,
            bool permanent = true, string reason = null, DateTime? untilUtc = null)
        {
            try
            {
                var url = Api("gm/ban");
                var payload = new Dictionary<string, object>
                {
                    ["targetUserId"] = targetUserId,
                    ["permanent"] = permanent,
                    ["reason"] = reason ?? "GM Panel"
                };
                if (!permanent)
                    payload["until"] = (untilUtc ?? DateTime.UtcNow.AddDays(7)).ToString("o");

                var raw = await backend.Auth.Http.Request("POST", url, payload);
                if (raw.Contains("\"ok\":true")) return RequestResult.Ok();
                return RequestResult.Fail("ban_failed");
            }
            catch (Exception e)
            {
                Debug.LogError($"[GMPlayer] BanAsync fail: {e}");
                return RequestResult.Fail("ban_failed");
            }
        }

        public static async UniTask<RequestResult> UnbanAsync(WebSocketSqlBackendService backend, int targetUserId)
        {
            try
            {
                var url = Api("gm/unban");
                var payload = new Dictionary<string, object> { ["targetUserId"] = targetUserId };
                var raw = await backend.Auth.Http.Request("POST", url, payload);
                if (raw.Contains("\"ok\":true")) return RequestResult.Ok();
                return RequestResult.Fail("unban_failed");
            }
            catch (Exception e)
            {
                Debug.LogError($"[GMPlayer] UnbanAsync fail: {e}");
                return RequestResult.Fail("unban_failed");
            }
        }
    }
}
