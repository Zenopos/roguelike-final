using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

#if FIREBASE
using Firebase.Firestore;
#endif

namespace BulletHellTemplate
{
    /// <summary>
    /// Handles GM mail creation for Firebase backend.
    /// Writes mail definitions into Admin/Mailbox document.
    /// Player-specific state is tracked under Players/{uid}/Mailbox.
    /// </summary>
    public static class FirebaseGMGiftsHandler
    {
#if FIREBASE
        private const string AdminCollection = "Admin";
        private const string MailboxDocument = "Mailbox";
        private const string MailsRootField = "mails";

        public static async UniTask<RequestResult> SendMailAsync(
            string title,
            string message,
            int expiresSeconds,
            List<GMGiftAttachmentDto> attachments,
            string audience = "ALL",
            int? targetUserId = null,
            bool requiresConfirm = true)
        {
            try
            {
                // Only GM/Support can create GM mails
                if (!await FirebaseGlobalHandler.IsSupportOrGmAsync())
                {
                    Debug.LogWarning("[FirebaseGMGifts] SendMailAsync denied: not GM/Support.");
                    return RequestResult.Fail("not_authorized");
                }

                if (string.IsNullOrWhiteSpace(title))
                    title = "GM Gift";

                var nowUtc = DateTime.UtcNow;
                var expiresUtc = nowUtc.AddSeconds(Mathf.Max(1, expiresSeconds));

                string normalizedAudience = string.IsNullOrWhiteSpace(audience)
                    ? "ALL"
                    : audience.ToUpperInvariant();

                string targetUid = null;
                if (normalizedAudience == "USER" && targetUserId.HasValue)
                    targetUid = targetUserId.Value.ToString();

                long mailId = GenerateMailId(nowUtc);
                string key = mailId.ToString();

                var firestore = FirebaseFirestore.DefaultInstance;
                var docRef = firestore.Collection(AdminCollection).Document(MailboxDocument);
                var snapshot = await docRef.GetSnapshotAsync().AsUniTask();

                Dictionary<string, object> mailsRoot;
                if (!snapshot.TryGetValue(MailsRootField, out mailsRoot) || mailsRoot == null)
                    mailsRoot = new Dictionary<string, object>();

                var attachmentMaps = BuildAttachmentMaps(attachments);

                var mailData = new Dictionary<string, object>
                {
                    { "mailId", mailId },
                    { "audience", normalizedAudience },  // "ALL" | "USER"
                    { "targetUid", targetUid },          // optional for USER
                    { "title", title },
                    { "body", message ?? string.Empty },
                    { "attachments", attachmentMaps },
                    { "requiresConfirm", requiresConfirm },
                    { "deliverStart", Timestamp.FromDateTime(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)) },
                    { "deliverEnd", null },
                    { "expiresAt", Timestamp.FromDateTime(DateTime.SpecifyKind(expiresUtc, DateTimeKind.Utc)) },
                    { "senderName", "GM" },
                    { "senderRole", "GM" },
                    { "senderId", 0L }
                };

                mailsRoot[key] = mailData;

                var update = new Dictionary<string, object>
                {
                    { MailsRootField, mailsRoot }
                };

                await docRef.SetAsync(update, SetOptions.MergeAll).AsUniTask();

                Debug.Log($"[FirebaseGMGifts] Mail {mailId} stored. Audience={normalizedAudience}, Target={targetUid ?? "ALL"}");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGMGifts] SendMailAsync failed: {e.Message}");
                return RequestResult.Fail("gm_mail_failed");
            }
        }

        private static long GenerateMailId(DateTime nowUtc)
        {
            // Simple unique-ish id based on ticks + random salt
            long ticks = nowUtc.Ticks;
            int rand = UnityEngine.Random.Range(1000, 9999);
            return ticks ^ rand;
        }

        private static List<Dictionary<string, object>> BuildAttachmentMaps(List<GMGiftAttachmentDto> attachments)
        {
            var list = new List<Dictionary<string, object>>();
            if (attachments == null)
                return list;

            foreach (var a in attachments)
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
#else
        public static UniTask<RequestResult> SendMailAsync(
            string title,
            string message,
            int expiresSeconds,
            List<GMGiftAttachmentDto> attachments,
            string audience = "ALL",
            int? targetUserId = null,
            bool requiresConfirm = true)
        {
            Debug.LogWarning("[FirebaseGMGifts] FIREBASE symbol not defined.");
            return UniTask.FromResult(RequestResult.Fail("firebase_not_available"));
        }
#endif
    }
}
