using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using System.Linq;


#if FIREBASE
using Firebase.Firestore;
#endif

namespace BulletHellTemplate
{
    public static class FirebaseGMPlayerHandler
    {
#if FIREBASE
        private const string PlayersCollection = "Players";

        public static async UniTask<(bool found, GMPlayerProfileDto profile, string error)>
     FindByNicknameAsync(string nickname)
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();

                if (!await FirebaseGlobalHandler.IsSupportOrGmAsync())
                    return (false, null, "not_authorized");

                if (string.IsNullOrWhiteSpace(nickname))
                    return (false, null, "empty_nickname");

                string trimmed = nickname.Trim();
                string lower = trimmed.ToLowerInvariant();

                var db = FirebaseAuthHandler.Firestore;

                // Try to find by PlayerNameLower first
                var query = db.Collection(PlayersCollection)
                    .WhereEqualTo("PlayerNameLower", lower)
                    .Limit(1);

                var snap = await query.GetSnapshotAsync().AsUniTask();
                var docs = snap.Documents.ToList();

                DocumentSnapshot doc = docs.Count > 0 ? docs[0] : null;

                // Fallback to exact PlayerName
                if (doc == null)
                {
                    query = db.Collection(PlayersCollection)
                        .WhereEqualTo("PlayerName", trimmed)
                        .Limit(1);

                    snap = await query.GetSnapshotAsync().AsUniTask();
                    docs = snap.Documents.ToList();
                    doc = docs.Count > 0 ? docs[0] : null;
                }

                if (doc == null || !doc.Exists)
                    return (false, null, "Player not found.");

                var data = doc.ToDictionary();
                string uid = doc.Id; 

                var profile = new GMPlayerProfileDto
                {
                    displayName = GetString(data, "PlayerName", uid),
                    iconId = GetString(data, "PlayerIcon", string.Empty),
                    frameId = GetString(data, "PlayerFrame", string.Empty),
                    favouriteCharacterId = GetInt(data, "PlayerCharacterFavourite", 0),
                    currentRoomId = string.Empty,
                    currentRoomType = string.Empty,
                    isOnline = false,
                    rank = new GMRankDto
                    {
                        rank = 0,
                        score = GetInt(data, "score", 0)
                    },
                    account = new GMAccountDto
                    {
                        status = GetBool(data, "isBanned") ? "BANNED" : "REGULAR"
                    }
                };

                var (rankPos, scoreValue) = await FirebaseRankingHandler.GetPlayerRankByUidAsync(uid);
                profile.rank = new GMRankDto
                {
                    rank = rankPos,
                    score = scoreValue
                };

                return (true, profile, null);
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGMPlayer] FindByNicknameAsync failed: {e.Message}");
                return (false, null, "server_error");
            }
        }


        public static UniTask<RequestResult> BanAsync(
            int targetUserId,
            bool permanent = true,
            string reason = null,
            DateTime? untilUtc = null)
        {
            return SetBanFlagAsync(targetUserId, true);
        }

        public static UniTask<RequestResult> UnbanAsync(int targetUserId)
        {
            return SetBanFlagAsync(targetUserId, false);
        }

        private static async UniTask<RequestResult> SetBanFlagAsync(int targetUserId, bool isBanned)
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();

                if (!await FirebaseGlobalHandler.IsSupportOrGmAsync())
                    return RequestResult.Fail("not_authorized");

                var db = FirebaseAuthHandler.Firestore;

                var query = db.Collection(PlayersCollection)
                    .WhereEqualTo("userId", targetUserId)
                    .Limit(1);

                var snap = await query.GetSnapshotAsync().AsUniTask();
                var docs = snap.Documents.ToList(); 
                if (docs.Count == 0)
                    return RequestResult.Fail("player_not_found");

                var docRef = docs[0].Reference;

                var update = new Dictionary<string, object>
                {
                    ["isBanned"] = isBanned
                };

                await docRef.SetAsync(update, SetOptions.MergeAll).AsUniTask();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGMPlayer] SetBanFlagAsync failed: {e.Message}");
                return RequestResult.Fail("gm_ban_failed");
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

        private static bool TryGetInt(IDictionary<string, object> data, string key, out int value)
        {
            value = 0;
            if (data == null || !data.TryGetValue(key, out var raw) || raw == null)
                return false;

            switch (raw)
            {
                case int i: value = i; return true;
                case long l: value = (int)l; return true;
                case double d: value = (int)d; return true;
                case float f: value = (int)f; return true;
                case string s when int.TryParse(s, out var v): value = v; return true;
                default: return false;
            }
        }

        private static bool GetBool(IDictionary<string, object> data, string key)
        {
            if (data == null || !data.TryGetValue(key, out var raw) || raw == null)
                return false;

            switch (raw)
            {
                case bool b: return b;
                case int i: return i != 0;
                case long l: return l != 0;
                case string s: return s == "true" || s == "1";
                default: return false;
            }
        }
#else
        public static UniTask<(bool found, GMPlayerProfileDto profile, string error)>
            FindByNicknameAsync(string nickname) =>
            UniTask.FromResult((false, default(GMPlayerProfileDto), "firebase_not_available"));

        public static UniTask<RequestResult> BanAsync(
            int targetUserId,
            bool permanent = true,
            string reason = null,
            DateTime? untilUtc = null) =>
            UniTask.FromResult(RequestResult.Fail("firebase_not_available"));

        public static UniTask<RequestResult> UnbanAsync(int targetUserId) =>
            UniTask.FromResult(RequestResult.Fail("firebase_not_available"));
#endif
    }
}
