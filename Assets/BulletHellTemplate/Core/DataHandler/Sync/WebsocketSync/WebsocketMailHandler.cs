using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using GameDevWare.Serialization;
using UnityEngine;

namespace BulletHellTemplate
{
    public static class WebsocketMailHandler
    {
        private static string Api(string path) => $"auth/mail/{path}";

        [Serializable] private class WrapList { public List<MailInboxItemDto> data; }
        [Serializable] private class WrapCount { public int count; public bool ok; }
        [Serializable] private class WrapOk { public bool ok; public bool already; public string error; }
        [Serializable] private class WrapDelete { public bool ok; public string reason; }
        [Serializable] private class Wrapper<T> { public bool ok; public T data; }

        /* ───────────── INBOX ───────────── */
        public static async UniTask<List<MailInboxItemDto>> ListInboxAsync(WebSocketSqlBackendService svc)
        {
            try
            {
                Debug.Log("[Mail] Requesting inbox list...");
                string raw = await svc.Auth.Http.Request("GET", Api("inbox"));
                Debug.Log($"[Mail] Inbox raw: {raw}");

                var wrap = JsonUtility.FromJson<Wrapper<WrapList>>(raw);
                if (wrap == null)
                {
                    Debug.LogError("[Mail] Inbox parse failed: wrapper is null");
                    return new List<MailInboxItemDto>();
                }

                if (wrap.data == null)
                {
                    Debug.LogError("[Mail] Inbox parse failed: data is null");
                    return new List<MailInboxItemDto>();
                }

                Debug.Log($"[Mail] Inbox ok: {wrap.ok}, count: {wrap.data.data?.Count ?? 0}");
                return wrap.data.data ?? new List<MailInboxItemDto>();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Mail] list inbox fail: {e}");
                return new List<MailInboxItemDto>();
            }
        }

        /* ───────────── UNREAD COUNT ───────────── */
        public static async UniTask<int> GetUnreadCountAsync(WebSocketSqlBackendService svc)
        {
            try
            {
                Debug.Log("[Mail] Requesting unread count...");
                string raw = await svc.Auth.Http.Request("GET", Api("unread-count"));
                Debug.Log($"[Mail] Unread raw: {raw}");

                var wrap = JsonUtility.FromJson<WrapCount>(raw);
                if (wrap == null)
                {
                    Debug.LogError("[Mail] Unread-count parse failed: null wrap");
                    return 0;
                }

                Debug.Log($"[Mail] Unread ok={wrap.ok} count={wrap.count}");
                return wrap.ok ? Mathf.Max(0, wrap.count) : 0;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Mail] unread-count fail: {e}");
                return 0;
            }
        }

        /* ───────────── MARK READ ───────────── */
        public static async UniTask<RequestResult> MarkReadAsync(WebSocketSqlBackendService svc, long inboxId)
        {
            try
            {
                Debug.Log($"[Mail] Marking inbox {inboxId} as read...");
                var payload = new Dictionary<string, object> { ["inboxId"] = inboxId };
                string raw = await svc.Auth.Http.Request("POST", Api("read"), payload);
                Debug.Log($"[Mail] MarkRead raw: {raw}");

                if (raw.Contains("\"ok\":true"))
                {
                    Debug.Log("[Mail] Mark read success");
                    return RequestResult.Ok();
                }

                Debug.LogWarning("[Mail] Mark read failed: no ok:true");
                return RequestResult.Fail("mail_read_failed");
            }
            catch (Exception e)
            {
                Debug.LogError($"[Mail] mark read fail: {e}");
                return RequestResult.Fail("mail_read_failed");
            }
        }

        /* ───────────── CLAIM ───────────── */
        public static async UniTask<RequestResult> ClaimAsync(WebSocketSqlBackendService svc, MailInboxItemDto item)
        {
            if (item == null || item.message == null)
            {
                Debug.LogError("[Mail] Claim failed: null item or message");
                return RequestResult.Fail("bad_mail");
            }

            try
            {
                Debug.Log($"[Mail] Claiming inbox {item.inboxId}...");
                var payload = new Dictionary<string, object> { ["inboxId"] = item.inboxId };
                string raw = await svc.Auth.Http.Request("POST", Api("claim"), payload);
                Debug.Log($"[Mail] Claim raw: {raw}");

                WrapOk resp;
                try
                {
                    resp = Json.Deserialize<WrapOk>(raw);
                    Debug.Log($"[Mail] Claim parsed ok={resp.ok}, already={resp.already}, err={resp.error}");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Mail] Claim parse failed ({ex.Message}), fallback to contains check");
                    resp = new WrapOk { ok = raw.Contains("\"ok\":true") };
                }

                if (resp == null || !resp.ok)
                {
                    Debug.LogError($"[Mail] Claim failed: resp null or not ok, error={resp?.error}");
                    return RequestResult.Fail(resp?.error ?? "mail_claim_failed");
                }

                if (!resp.already)
                {
                    Debug.Log("[Mail] Applying attachments locally...");
                    ApplyAttachmentsLocally(item.message.attachments);
                }
                else
                {
                    Debug.Log("[Mail] Mail already claimed, skipping attachments");
                }

                Debug.Log("[Mail] Claim complete");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Mail] claim fail: {e}");
                return RequestResult.Fail("mail_claim_failed");
            }
        }

        /* ───────────── DELETE ───────────── */
        public static async UniTask<RequestResult> DeleteAsync(WebSocketSqlBackendService svc, long inboxId)
        {
            try
            {
                Debug.Log($"[Mail] Deleting inbox {inboxId}...");
                var payload = new Dictionary<string, object> { ["inboxId"] = inboxId };
                string raw = await svc.Auth.Http.Request("POST", Api("delete"), payload);
                Debug.Log($"[Mail] Delete raw: {raw}");

                WrapDelete r;
                try { r = Json.Deserialize<WrapDelete>(raw); }
                catch { r = new WrapDelete { ok = raw.Contains("\"ok\":true") }; }

                Debug.Log($"[Mail] Delete ok={r.ok}, reason={r.reason}");
                if (!r.ok) return RequestResult.Fail(r.reason ?? "mail_delete_failed");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Mail] delete fail: {e}");
                return RequestResult.Fail("mail_delete_failed");
            }
        }

        /* ───────────── APPLY ATTACHMENTS ───────────── */
        private static void ApplyAttachmentsLocally(List<MailAttachmentDto> atts)
        {
            if (atts == null)
            {
                Debug.LogWarning("[Mail] ApplyAttachmentsLocally called with null list");
                return;
            }

            Debug.Log($"[Mail] Applying {atts.Count} attachments locally...");

            foreach (var a in atts)
            {
                if (a == null)
                {
                    Debug.LogWarning("[Mail] Null attachment skipped");
                    continue;
                }

                var t = a?.type?.Trim();
                var id = a?.id?.Trim();

                Debug.Log($"[Mail] Attachment -> type={t}, id={id}, amount={a.amount}");

                if (string.IsNullOrEmpty(t) || string.IsNullOrEmpty(id))
                {
                    Debug.LogWarning("[Mail] Invalid attachment (empty type/id)");
                    continue;
                }

                switch (t)
                {
                    case "Currency":
                        {
                            int cur = MonetizationManager.GetCurrency(id);
                            int add = Mathf.Max(1, a.amount);
                            Debug.Log($"[Mail] Adding Currency {id}: +{add} (before={cur})");
                            MonetizationManager.SetCurrency(id, cur + add);
                            break;
                        }
                    case "Icon":
                        Debug.Log($"[Mail] Adding Icon {id}");
                        PlayerSave.AddIcon(new PurchasedIcon { iconId = id });
                        break;
                    case "Frame":
                        Debug.Log($"[Mail] Adding Frame {id}");
                        PlayerSave.AddFrame(new PurchasedFrame { frameId = id });
                        break;
                    case "Character":
                        Debug.Log($"[Mail] Adding Character {id}");
                        PlayerSave.AddCharacter(new PurchasedCharacter { characterId = id });
                        break;
                    case "InventoryItem":
                        {
                            var guid = Guid.NewGuid().ToString("N").Substring(0, 8);
                            Debug.Log($"[Mail] Adding InventoryItem {id} (guid={guid})");
                            PlayerSave.AddInventoryItem(new PurchasedInventoryItem
                            {
                                uniqueItemGuid = guid,
                                itemId = id,
                                itemLevel = 0,
                                upgrades = new Dictionary<int, int>()
                            });
                            break;
                        }
                    default:
                        Debug.LogWarning($"[Mail] Unknown attachment type: {t}");
                        break;
                }
            }

            Debug.Log("[Mail] Attachment application complete.");
        }
    }
}
