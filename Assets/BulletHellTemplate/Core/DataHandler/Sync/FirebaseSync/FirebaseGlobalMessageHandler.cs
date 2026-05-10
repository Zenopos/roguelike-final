using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

#if FIREBASE
using Firebase.Firestore;
#endif

namespace BulletHellTemplate
{
    public static class FirebaseGlobalMessageHandler
    {
#if FIREBASE
        private const string AdminCollection = "Admin";
        private const string GlobalMessageDocId = "GlobalMessage";

        public static async UniTask<(bool hasMessage, string text, int remainingSeconds)> GetCurrentAsync()
        {
            var (has, _, text, remaining, _) = await FetchCurrentAsync();
            return (has, text, remaining);
        }

        public static async UniTask<(bool has, string title, string text, int remainingSeconds, int durationSeconds)>
            FetchCurrentAsync()
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();

                var db = FirebaseAuthHandler.Firestore;
                var docRef = db.Collection(AdminCollection).Document(GlobalMessageDocId);
                var snap = await docRef.GetSnapshotAsync().AsUniTask();

                if (!snap.Exists)
                    return (false, null, null, 0, 0);

                var data = snap.ToDictionary();

                string title = GetString(data, "title", "Announcement");
                string body = GetString(data, "body", string.Empty);
                int popupDuration = GetInt(data, "popupDuration", 5);

                if (!snap.TryGetValue("validUntil", out Timestamp validUntilTs))
                    return (false, null, null, 0, 0);

                var now = DateTime.UtcNow;
                var validUntil = validUntilTs.ToDateTime().ToUniversalTime();
                int remaining = (int)(validUntil - now).TotalSeconds;

                if (remaining <= 0)
                    return (false, null, null, 0, 0);

                return (true,
                        title,
                        body,
                        Math.Max(0, remaining),
                        Math.Max(1, popupDuration));
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGlobalMessage] FetchCurrentAsync failed: {e.Message}");
                return (false, null, null, 0, 0);
            }
        }

        public static async UniTask<RequestResult> SetAsync(
            string title,
            string text,
            int durationSeconds,
            int endsSeconds)
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();

                bool allowed = await FirebaseGlobalHandler.IsSupportOrGmAsync();
                if (!allowed)
                    return RequestResult.Fail("not_authorized");

                var db = FirebaseAuthHandler.Firestore;
                var docRef = db.Collection(AdminCollection).Document(GlobalMessageDocId);

                var now = DateTime.UtcNow;
                var validUntil = now.AddSeconds(Math.Max(1, endsSeconds));
                int popupDuration = Math.Max(1, durationSeconds);

                var payload = new Dictionary<string, object>
                {
                    ["title"] = string.IsNullOrWhiteSpace(title) ? "Global Announcement" : title,
                    ["body"] = text ?? string.Empty,
                    ["popupDuration"] = popupDuration,
                    ["validUntil"] = Timestamp.FromDateTime(DateTime.SpecifyKind(validUntil, DateTimeKind.Utc)),
                    ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                };

                await docRef.SetAsync(payload, SetOptions.MergeAll).AsUniTask();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGlobalMessage] SetAsync failed: {e.Message}");
                return RequestResult.Fail("global_message_send_failed");
            }
        }

        public static async UniTask<RequestResult> ClearAsync()
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();

                bool allowed = await FirebaseGlobalHandler.IsSupportOrGmAsync();
                if (!allowed)
                    return RequestResult.Fail("not_authorized");

                var db = FirebaseAuthHandler.Firestore;
                var docRef = db.Collection(AdminCollection).Document(GlobalMessageDocId);

                await docRef.DeleteAsync().AsUniTask();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGlobalMessage] ClearAsync failed: {e.Message}");
                return RequestResult.Fail("global_message_clear_failed");
            }
        }

        private static string GetString(IDictionary<string, object> data, string key, string fallback)
        {
            if (data != null && data.TryGetValue(key, out var raw) && raw != null)
                return raw.ToString();
            return fallback;
        }

        private static int GetInt(IDictionary<string, object> data, string key, int fallback)
        {
            if (data == null || !data.TryGetValue(key, out var raw) || raw == null)
                return fallback;

            switch (raw)
            {
                case int i: return i;
                case long l: return (int)l;
                case double d: return (int)d;
                case float f: return (int)f;
                case string s when int.TryParse(s, out var v): return v;
                default: return fallback;
            }
        }
#else
        public static UniTask<(bool hasMessage, string text, int remainingSeconds)> GetCurrentAsync() =>
            UniTask.FromResult((false, string.Empty, 0));

        public static UniTask<(bool has, string title, string text, int remainingSeconds, int durationSeconds)>
            FetchCurrentAsync() =>
            UniTask.FromResult((false, string.Empty, string.Empty, 0, 0));

        public static UniTask<RequestResult> SetAsync(string title, string text, int durationSeconds, int endsSeconds) =>
            UniTask.FromResult(RequestResult.Fail("firebase_not_available"));

        public static UniTask<RequestResult> ClearAsync() =>
            UniTask.FromResult(RequestResult.Fail("firebase_not_available"));
#endif
    }
}
