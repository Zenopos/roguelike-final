using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using System.Linq;


#if FIREBASE
using Firebase.Auth;
using Firebase.Firestore;
#endif

namespace BulletHellTemplate
{
    /// <summary>
    /// Firebase-backed mailbox synchronization for player inbox.
    /// Reads GM mails from Admin/Mailbox and caches per-player state
    /// under Players/{uid}/Mailbox/{mailId}.
    /// </summary>
    public static class FirebaseMailHandler
    {
#if FIREBASE
        private const string AdminCollection = "Admin";
        private const string MailboxDocument = "Mailbox";
        private const string MailsRootField = "mails";

        private const string PlayersCollection = "Players";
        private const string PlayerMailboxCollection = "Mailbox";

        /// <summary>
        /// Synchronizes Admin/Mailbox into Players/{uid}/Mailbox and returns the current inbox.
        /// </summary>
        public static async UniTask<List<MailInboxItemDto>> ListInboxAsync()
        {
            var list = new List<MailInboxItemDto>();

            try
            {
                var uid = GetCurrentUserId();
                if (string.IsNullOrEmpty(uid))
                {
                    Debug.LogWarning("[FirebaseMail] ListInboxAsync: no signed-in user.");
                    return list;
                }

                var firestore = FirebaseFirestore.DefaultInstance;

                // Load global mails
                var adminSnap = await firestore
                    .Collection(AdminCollection)
                    .Document(MailboxDocument)
                    .GetSnapshotAsync()
                    .AsUniTask();

                if (!adminSnap.Exists ||
                    !adminSnap.TryGetValue(MailsRootField, out Dictionary<string, object> mailsRoot) ||
                    mailsRoot == null ||
                    mailsRoot.Count == 0)
                {
                    return list;
                }

                // Load player mailbox docs
                var playerMailboxRef = firestore
                    .Collection(PlayersCollection)
                    .Document(uid)
                    .Collection(PlayerMailboxCollection);

                var playerSnap = await playerMailboxRef.GetSnapshotAsync().AsUniTask();
                var playerDocs = new Dictionary<long, Dictionary<string, object>>();

                foreach (var d in playerSnap.Documents)
                {
                    if (long.TryParse(d.Id, out var mid))
                        playerDocs[mid] = d.ToDictionary();
                }

                var nowUtc = DateTime.UtcNow;
                string nowIso = nowUtc.ToString("o");

                var batch = firestore.StartBatch();
                bool hasWrites = false;

                // Build from global mails
                foreach (var kv in mailsRoot)
                {
                    if (kv.Value is not IDictionary<string, object> mail)
                        continue;

                    long mailId = GetLong(mail, "mailId");
                    if (mailId <= 0)
                        continue;

                    string audience = GetString(mail, "audience").ToUpperInvariant();
                    string targetUid = GetString(mail, "targetUid");

                    var deliverStart = GetTimestamp(mail, "deliverStart");
                    var deliverEnd = GetTimestamp(mail, "deliverEnd");
                    var expiresAt = GetTimestamp(mail, "expiresAt");

                    // Time windows
                    if (deliverStart != null && nowUtc < deliverStart.Value.ToDateTime().ToUniversalTime())
                        continue;
                    if (deliverEnd != null && nowUtc > deliverEnd.Value.ToDateTime().ToUniversalTime())
                        continue;
                    if (expiresAt != null && nowUtc > expiresAt.Value.ToDateTime().ToUniversalTime())
                        continue;

                    // Target filter
                    bool isTarget = audience == "ALL"
                        || (audience == "USER"
                            && !string.IsNullOrEmpty(targetUid)
                            && string.Equals(targetUid, uid, StringComparison.Ordinal));

                    if (!isTarget)
                        continue;

                    // Global mail content
                    string title = GetString(mail, "title");
                    string body = GetString(mail, "body");
                    var attachments = ParseAttachments(mail);

                    string senderName = GetString(mail, "senderName");
                    if (string.IsNullOrWhiteSpace(senderName)) senderName = "GM";

                    string senderRole = GetString(mail, "senderRole");
                    if (string.IsNullOrWhiteSpace(senderRole)) senderRole = "GM";

                    long senderId = GetLong(mail, "senderId", 0);

                    string expiresIso = expiresAt != null
                        ? expiresAt.Value.ToDateTime().ToUniversalTime().ToString("o")
                        : string.Empty;

                    var docId = mailId.ToString();

                    Dictionary<string, object> pData;
                    bool hasPlayerDoc = playerDocs.TryGetValue(mailId, out pData) && pData != null;

                    if (!hasPlayerDoc)
                    {
                        // New mail for this player
                        var init = new Dictionary<string, object>
                        {
                            { "mailId", mailId },
                            { "status", "UNREAD" },
                            { "receivedAt", nowIso },
                            { "readAt", "" },
                            { "claimedAt", "" },
                            { "isDeleted", false },
                            { "title", title },
                            { "body", body },
                            { "attachments", ToAttachmentMaps(attachments) },
                            { "expiresAt", expiresIso },
                            { "senderName", senderName },
                            { "senderRole", senderRole },
                            { "senderId", senderId }
                        };

                        batch.Set(playerMailboxRef.Document(docId), init, SetOptions.MergeAll);
                        hasWrites = true;

                        list.Add(BuildDtoFromPlayerData(mailId, init));
                    }
                    else
                    {
                        bool isDeleted = GetBool(pData, "isDeleted");
                        if (isDeleted)
                            continue;

                        // Keep status/timestamps, refresh content if GM edited
                        var patch = new Dictionary<string, object>
                        {
                            { "title", title },
                            { "body", body },
                            { "attachments", ToAttachmentMaps(attachments) },
                            { "expiresAt", expiresIso },
                            { "senderName", string.IsNullOrWhiteSpace(GetString(pData, "senderName")) ? senderName : GetString(pData, "senderName") },
                            { "senderRole", string.IsNullOrWhiteSpace(GetString(pData, "senderRole")) ? senderRole : GetString(pData, "senderRole") },
                            { "senderId", GetLong(pData, "senderId", senderId) }
                        };

                        batch.Set(playerMailboxRef.Document(docId), patch, SetOptions.MergeAll);
                        hasWrites = true;

                        // Merge view data for DTO
                        var merged = new Dictionary<string, object>(pData);
                        foreach (var kvPatch in patch)
                            merged[kvPatch.Key] = kvPatch.Value;

                        list.Add(BuildDtoFromPlayerData(mailId, merged));
                    }
                }

                if (hasWrites)
                    await batch.CommitAsync().AsUniTask();

                // Sort optional: newest first
                list.Sort((a, b) => string.CompareOrdinal(b.receivedAt, a.receivedAt));

                Debug.Log($"[FirebaseMail] Inbox synced: {list.Count} mails.");
                return list;
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseMail] ListInboxAsync failed: {e.Message}");
                return list;
            }
        }

        /// <summary>
        /// Counts mails with status UNREAD and not deleted.
        /// </summary>
        public static async UniTask<int> GetUnreadCountAsync()
        {
            var inbox = await ListInboxAsync();
            int c = 0;
            foreach (var m in inbox)
            {
                if (!string.Equals(m.status, "CLAIMED", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(m.status, "READ", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(m.status, "DELETED", StringComparison.OrdinalIgnoreCase))
                {
                    // For safety: treat anything not READ/CLAIMED/DELETED as unread
                    c++;
                }
                else if (string.Equals(m.status, "UNREAD", StringComparison.OrdinalIgnoreCase))
                {
                    c++;
                }
            }
            return c;
        }

        /// <summary>
        /// Marks a mail as READ for the current player.
        /// </summary>
        public static async UniTask<RequestResult> MarkReadAsync(long inboxId)
        {
            try
            {
                var uid = GetCurrentUserId();
                if (string.IsNullOrEmpty(uid))
                    return RequestResult.Fail("not_signed_in");

                if (inboxId <= 0)
                    return RequestResult.Fail("invalid_mail_id");

                var docRef = FirebaseFirestore.DefaultInstance
                    .Collection(PlayersCollection).Document(uid)
                    .Collection(PlayerMailboxCollection).Document(inboxId.ToString());

                var snap = await docRef.GetSnapshotAsync().AsUniTask();
                if (!snap.Exists)
                    return RequestResult.Fail("mail_not_found");

                var data = snap.ToDictionary();
                bool isDeleted = GetBool(data, "isDeleted");
                if (isDeleted)
                    return RequestResult.Fail("mail_deleted");

                string status = GetString(data, "status");
                string nowIso = DateTime.UtcNow.ToString("o");

                var update = new Dictionary<string, object>
                {
                    { "status", string.Equals(status, "CLAIMED", StringComparison.OrdinalIgnoreCase) ? "CLAIMED" : "READ" },
                };

                if (string.IsNullOrEmpty(GetString(data, "readAt")))
                    update["readAt"] = nowIso;

                await docRef.UpdateAsync(update).AsUniTask();

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseMail] MarkReadAsync failed: {e.Message}");
                return RequestResult.Fail("mail_read_failed");
            }
        }

        /// <summary>
        /// Claims mail attachments if not claimed yet and marks as CLAIMED.
        /// </summary>
        public static async UniTask<RequestResult> ClaimAsync(MailInboxItemDto item)
        {
            if (item == null || item.message == null)
                return RequestResult.Fail("bad_mail");

            long inboxId = item.inboxId;
            if (inboxId <= 0)
                return RequestResult.Fail("invalid_mail_id");

            try
            {
                var uid = GetCurrentUserId();
                if (string.IsNullOrEmpty(uid))
                    return RequestResult.Fail("not_signed_in");

                var db = FirebaseAuthHandler.Firestore ?? FirebaseFirestore.DefaultInstance;

                var docRef = db.Collection(PlayersCollection).Document(uid)
                               .Collection(PlayerMailboxCollection).Document(inboxId.ToString());

                var snap = await docRef.GetSnapshotAsync().AsUniTask();
                if (!snap.Exists)
                    return RequestResult.Fail("mail_not_found");

                var data = snap.ToDictionary();
                if (GetBool(data, "isDeleted"))
                    return RequestResult.Fail("mail_deleted");

                string status = GetString(data, "status");
                bool alreadyClaimed = string.Equals(status, "CLAIMED", StringComparison.OrdinalIgnoreCase);

                var attachments = (item.message.attachments != null && item.message.attachments.Count > 0)
                    ? item.message.attachments
                    : ParseAttachments(data);

                if (!alreadyClaimed)
                {
                    await ApplyAttachmentsWithCloudSaveAsync(uid, attachments);
                }

                string nowIso = DateTime.UtcNow.ToString("o");

                var update = new Dictionary<string, object>
        {
            { "status", "CLAIMED" },
            { "isDeleted", false },
            { "claimedAt", nowIso }
        };

                if (string.IsNullOrEmpty(GetString(data, "readAt")))
                    update["readAt"] = nowIso;

                await docRef.UpdateAsync(update).AsUniTask();

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseMail] ClaimAsync failed: {e.Message}");
                return RequestResult.Fail("mail_claim_failed");
            }
        }

        /// <summary>
        /// Applies attachments locally (PlayerSave/MonetizationManager/OfflinePurchasesHandler)
        /// and persists the relevant changes in Firestore,
        /// using the same pattern as FirebasePurchasesHandler.
        /// </summary>
        private static async UniTask ApplyAttachmentsWithCloudSaveAsync(string uid, List<MailAttachmentDto> atts)
        {
            if (string.IsNullOrEmpty(uid) || atts == null || atts.Count == 0)
                return;

            var db = FirebaseAuthHandler.Firestore ?? FirebaseFirestore.DefaultInstance;

            var currencyChanges = new Dictionary<string, int>();
            bool compatChanged = false;

            // Snapshot
            var beforeInvGuids = PlayerSave.GetInventoryItems()
                .Select(i => i.uniqueItemGuid)
                .ToHashSet();

            foreach (var a in atts)
            {
                if (a == null) continue;

                var type = a.type?.Trim();
                var id = a.id?.Trim();
                var amount = Mathf.Max(1, a.amount);

                if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(id))
                    continue;

                switch (type)
                {
                    case "Currency":
                        {
                            int cur = MonetizationManager.GetCurrency(id);
                            int next = cur + amount;
                            MonetizationManager.SetCurrency(id, next);
                            currencyChanges[id] = next;
                            break;
                        }

                    case "Icon":
                        compatChanged |= OfflinePurchasesHandler.TryUnlockIcon(id);
                        break;

                    case "Frame":
                        compatChanged |= OfflinePurchasesHandler.TryUnlockFrame(id);
                        break;

                    case "Character":
                        {
                            if (int.TryParse(id, out var charId))
                            {
                                compatChanged |= OfflinePurchasesHandler.TryUnlockCharacter(charId.ToString());
                            }
                            else
                            {
                                Debug.LogWarning($"[FirebaseMail] Character attachment id '{id}' is not a valid int.");
                            }
                            break;
                        }

                    case "InventoryItem":
                        OfflinePurchasesHandler.TryUnlockInventoryItem(id);
                        break;

                    default:
                        Debug.LogWarning($"[FirebaseMail] Unknown attachment type '{type}'");
                        break;
                }
            }

            var allInv = PlayerSave.GetInventoryItems();
            var newItems = allInv
                .Where(i => !beforeInvGuids.Contains(i.uniqueItemGuid))
                .ToList();

            if (currencyChanges.Count == 0 && !compatChanged && newItems.Count == 0)
                return;

            var batch = db.StartBatch();

            // (/Players/{uid}/Currencies/{coinId})
            foreach (var kv in currencyChanges)
            {
                var coinDoc = db.Collection("Players").Document(uid)
                               .Collection("Currencies").Document(kv.Key);

                batch.Set(
                    coinDoc,
                    new Dictionary<string, object> { { "amount", kv.Value } },
                    SetOptions.MergeAll
                );
            }

            if (compatChanged)
            {
                FirebasePurchasesHandler.InvokeEnqueuePurchasedItemsCompat(batch, uid);
            }

            if (newItems.Count > 0)
            {
                FirebasePurchasesHandler.InvokeEnqueueNewInventoryItems(batch, uid, newItems);
            }

            await batch.CommitAsync().AsUniTask();
        }

        /// <summary>
        /// Soft delete: marks isDeleted = true and keeps document to prevent re-claim.
        /// </summary>
        public static async UniTask<RequestResult> DeleteAsync(long inboxId)
        {
            try
            {
                var uid = GetCurrentUserId();
                if (string.IsNullOrEmpty(uid))
                    return RequestResult.Fail("not_signed_in");

                if (inboxId <= 0)
                    return RequestResult.Fail("invalid_mail_id");

                var docRef = FirebaseFirestore.DefaultInstance
                    .Collection(PlayersCollection).Document(uid)
                    .Collection(PlayerMailboxCollection).Document(inboxId.ToString());

                var snap = await docRef.GetSnapshotAsync().AsUniTask();
                if (!snap.Exists)
                    return RequestResult.Fail("mail_not_found");

                var update = new Dictionary<string, object>
                {
                    { "isDeleted", true }
                };

                await docRef.UpdateAsync(update).AsUniTask();

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseMail] DeleteAsync failed: {e.Message}");
                return RequestResult.Fail("mail_delete_failed");
            }
        }

        /* ───────────── Helpers ───────────── */

        private static string GetCurrentUserId()
        {
            var auth = FirebaseAuth.DefaultInstance;
            return auth?.CurrentUser?.UserId;
        }

        private static string GetString(IDictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out var raw) && raw != null)
                return raw.ToString();
            return string.Empty;
        }

        private static long GetLong(IDictionary<string, object> dict, string key, long fallback = 0)
        {
            if (dict == null || !dict.TryGetValue(key, out var raw) || raw == null)
                return fallback;

            return raw switch
            {
                long l => l,
                int i => i,
                double d => (long)d,
                float f => (long)f,
                string s when long.TryParse(s, out var v) => v,
                _ => fallback
            };
        }

        private static bool GetBool(IDictionary<string, object> dict, string key, bool fallback = false)
        {
            if (dict == null || !dict.TryGetValue(key, out var raw) || raw == null)
                return fallback;

            return raw switch
            {
                bool b => b,
                int i => i != 0,
                long l => l != 0,
                string s when bool.TryParse(s, out var v) => v,
                _ => fallback
            };
        }

        private static Timestamp? GetTimestamp(IDictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.TryGetValue(key, out var raw) || raw == null)
                return null;

            if (raw is Timestamp ts)
                return ts;
           
            return null;
        }


        private static List<MailAttachmentDto> ParseAttachments(IDictionary<string, object> data)
        {
            var result = new List<MailAttachmentDto>();

            if (data == null || !data.TryGetValue("attachments", out var raw) || raw == null)
                return result;

            if (raw is IEnumerable<object> arr)
            {
                foreach (var entry in arr)
                {
                    if (entry is IDictionary<string, object> m)
                    {
                        var dto = new MailAttachmentDto
                        {
                            type = GetString(m, "type"),
                            id = GetString(m, "id"),
                            amount = (int)GetLong(m, "amount", 1)
                        };

                        if (!string.IsNullOrEmpty(dto.type) && !string.IsNullOrEmpty(dto.id))
                            result.Add(dto);
                    }
                }
            }

            return result;
        }

        private static List<Dictionary<string, object>> ToAttachmentMaps(List<MailAttachmentDto> atts)
        {
            var list = new List<Dictionary<string, object>>();
            if (atts == null) return list;

            foreach (var a in atts)
            {
                if (a == null) continue;
                list.Add(new Dictionary<string, object>
                {
                    { "type", a.type ?? string.Empty },
                    { "id", a.id ?? string.Empty },
                    { "amount", Mathf.Max(1, a.amount) }
                });
            }

            return list;
        }

        private static MailInboxItemDto BuildDtoFromPlayerData(long mailId, IDictionary<string, object> p)
        {
            bool isDeleted = GetBool(p, "isDeleted");
            if (isDeleted) return null;

            string status = GetString(p, "status");
            if (string.IsNullOrEmpty(status)) status = "UNREAD";

            string receivedAt = GetString(p, "receivedAt");
            string readAt = GetString(p, "readAt");
            string claimedAt = GetString(p, "claimedAt");
            string expiresAt = GetString(p, "expiresAt");

            string title = GetString(p, "title");
            string body = GetString(p, "body");
            var attachments = ParseAttachments(p);

            string senderName = GetString(p, "senderName");
            if (string.IsNullOrWhiteSpace(senderName)) senderName = "GM";

            string senderRole = GetString(p, "senderRole");
            if (string.IsNullOrWhiteSpace(senderRole)) senderRole = "GM";

            long senderId = GetLong(p, "senderId", 0);

            var msg = new MailMessageDto
            {
                id = mailId,
                title = title,
                body = body,
                attachments = attachments,
                expiresAt = expiresAt,
                senderName = senderName,
                senderRole = senderRole
            };

            var sender = new MailSenderDto
            {
                userId = senderId,
                nickname = senderName,
                role = senderRole.ToUpperInvariant()
            };

            return new MailInboxItemDto
            {
                inboxId = mailId,
                status = status,
                receivedAt = receivedAt,
                readAt = readAt,
                claimedAt = claimedAt,
                message = msg,
                sender = sender
            };
        }

        private static void ApplyAttachmentsLocally(List<MailAttachmentDto> atts)
        {
            if (atts == null) return;

            foreach (var a in atts)
            {
                if (a == null) continue;

                var t = a.type?.Trim();
                var id = a.id?.Trim();
                int amount = Mathf.Max(1, a.amount);

                if (string.IsNullOrEmpty(t) || string.IsNullOrEmpty(id))
                    continue;

                switch (t)
                {
                    case "Currency":
                        {
                            int cur = MonetizationManager.GetCurrency(id);
                            MonetizationManager.SetCurrency(id, cur + amount);
                            break;
                        }
                    case "Icon":
                        PlayerSave.AddIcon(new PurchasedIcon { iconId = id });
                        break;
                    case "Frame":
                        PlayerSave.AddFrame(new PurchasedFrame { frameId = id });
                        break;
                    case "Character":                        
                            PlayerSave.AddCharacter(new PurchasedCharacter { characterId = id });                        
                        break;
                    case "InventoryItem":
                        {
                            var guid = Guid.NewGuid().ToString("N").Substring(0, 8);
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
                        Debug.LogWarning($"[FirebaseMail] Unknown attachment type '{t}'.");
                        break;
                }
            }
        }
#else
        public static UniTask<List<MailInboxItemDto>> ListInboxAsync()
            => UniTask.FromResult(new List<MailInboxItemDto>());

        public static UniTask<int> GetUnreadCountAsync()
            => UniTask.FromResult(0);

        public static UniTask<RequestResult> MarkReadAsync(long inboxId)
            => UniTask.FromResult(RequestResult.Fail("firebase_not_available"));

        public static UniTask<RequestResult> ClaimAsync(MailInboxItemDto item)
            => UniTask.FromResult(RequestResult.Fail("firebase_not_available"));

        public static UniTask<RequestResult> DeleteAsync(long inboxId)
            => UniTask.FromResult(RequestResult.Fail("firebase_not_available"));
#endif
    }
}
