using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BulletHellTemplate
{
    public static class WebsocketGMGiftsHandler
    {
        private static string Api(string path) => $"auth/{path}";

        public static async UniTask<RequestResult> SendMailAsync(
            WebSocketSqlBackendService backend,
            string title,
            string message,
            int expiresSeconds,
            List<GMGiftAttachmentDto> attachments,
            string audience = "ALL",      // "ALL" | "USER"
            int? targetUserId = null,
            bool requiresConfirm = true
        )
        {
            try
            {
                if (string.IsNullOrWhiteSpace(title))
                    title = "GM Gift";

                var payload = new Dictionary<string, object>
                {
                    ["audience"] = string.IsNullOrWhiteSpace(audience) ? "ALL" : audience,
                    ["targetUserId"] = (audience == "USER") ? (object)(targetUserId ?? 0) : null,
                    ["title"] = title,
                    ["body"] = message ?? string.Empty,
                    ["attachments"] = attachments ?? new List<GMGiftAttachmentDto>(),
                    ["requiresConfirm"] = requiresConfirm,
                    ["deliverStart"] = DateTime.UtcNow.ToString("o"),
                    ["deliverEnd"] = null,
                    ["expiresAt"] = DateTime.UtcNow.AddSeconds(Mathf.Max(1, expiresSeconds)).ToString("o")
                };

                var url = Api("gm/mail/send");
                string raw = await backend.Auth.Http.Request("POST", url, payload);

                if (!raw.TrimStart().StartsWith("{"))
                {
                    Debug.LogError($"[GM Gifts] bad response: {raw}");
                    return RequestResult.Fail("bad_response");
                }
                if (raw.Contains("\"ok\":true"))
                    return RequestResult.Ok();

                return RequestResult.Fail("server_error");
            }
            catch (Exception e)
            {
                Debug.LogError($"[GM Gifts] send mail failed: {e.Message}");
                return RequestResult.Fail("gm_mail_failed");
            }
        }
    }
}
