using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BulletHellTemplate
{
    public static class WebsocketGlobalHandler
    {
        private static string Api(string path) => $"auth/{path}";

        public static async UniTask<(bool hasMessage, string text, int remainingSeconds)>
            GetCurrentAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", Api("global/global-message/current"));
                var wrap = JsonUtility.FromJson<CurrentWrap>(raw);
                if (wrap?.data == null) return (false, null, 0);
                return (true, wrap.data.text ?? "", Mathf.Max(0, wrap.data.remainingSeconds));
            }
            catch (Exception e)
            {
                Debug.LogError($"[Global] get current failed: {e.Message}");
                return (false, null, 0);
            }
        }

        public static async UniTask<RequestResult> SetAsync(
           WebSocketSqlBackendService backend,
           string title,
           string text,
           int durationSeconds,
           int endsSeconds)
        {
            try
            {
                var payload = new Dictionary<string, object>
                {
                    { "title", title ?? "Global Announcement" },
                    { "body", text ?? "" },
                    { "duration", Mathf.Max(1, durationSeconds) },
                    { "endsSeconds", Mathf.Max(1, endsSeconds) }
                };

                var url = Api("gm/announce");
                var res = await backend.Auth.Http.Request("POST", url, payload);
                Debug.Log($"[GM] POST {url} -> {res}");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[GM] send failed: {e.Message}");
                return RequestResult.Fail("global_message_send_failed");
            }
        }

        public static async UniTask<RequestResult> ClearAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                var url = Api("gm/global-message");
                var res = await backend.Auth.Http.Request("DELETE", url);
                Debug.Log($"[GM] DELETE {url} -> {res}");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[GM] clear failed: {e.Message}");
                return RequestResult.Fail("global_message_clear_failed");
            }
        }

        public static async UniTask<bool> IsSupportOrGmAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", "auth/role/me");
                var wrap = JsonUtility.FromJson<RoleWrap>(raw);
                int role = wrap?.data?.accountType ?? 0;
                return role >= 1;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Global] role check on auth/role/me failed: {e.Message}");
            }

            try
            {
                string raw = await backend.Auth.Http.Request("GET", "auth/me");
                if (string.IsNullOrEmpty(raw))
                {
                    Debug.LogWarning("[Global] /auth/me returned empty");
                    return false;
                }

                var m = Regex.Match(raw, @"account[_]?type\""\s*:\s*(\d+)", RegexOptions.IgnoreCase);
                if (m.Success && int.TryParse(m.Groups[1].Value, out var n))
                    return n >= 1;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Global] role check on auth/me failed: {e.Message}");
                // WebGL fix: prevent abort
                await UniTask.Yield(PlayerLoopTiming.Update);
            }

            return false;
        }

        [Serializable] private class CurrentWrap { public bool ok; public CurrentData data; }
        [Serializable] private class CurrentData { public string text; public int remainingSeconds; }

        [Serializable] private class RoleWrap { public bool ok; public RoleData data; }
        [Serializable] private class RoleData { public int id; public string email; public int accountType; }

        public static async UniTask<(bool has, string title, string text, int remaining, int duration)> FetchCurrentAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string url = Api("global/global-message/current");
                string raw = await backend.Auth.Http.Request("GET", url);

                var wrap = JsonUtility.FromJson<WrapExt>(raw);
                if (wrap?.data == null) return (false, null, null, 0, 0);

                return (true,
                        wrap.data.title ?? "Announcement",
                        wrap.data.text ?? "",
                        Mathf.Max(0, wrap.data.remainingSeconds),
                        Mathf.Max(1, wrap.data.durationSeconds));
            }
            catch (Exception e)
            {
                Debug.LogError($"[Global] FetchCurrent failed: {e.Message}");
                return (false, null, null, 0, 0);
            }
        }

        [Serializable] private class WrapExt { public bool ok; public DataExt data; }
        [Serializable] private class DataExt { public string title; public string text; public int remainingSeconds; public int durationSeconds; }
    }
}
