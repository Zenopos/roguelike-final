#if FIREBASE

using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Firebase.Auth;
using Firebase.Firestore;
using Firebase.Database;
using UnityEngine;

namespace BulletHellTemplate
{
    public static class FirebaseFriendsHandler
    {
        private const string FriendshipsCollection = "Friendships";
        private const string PlayersCollection = "Players";

        private static FirebaseFirestore Db => FirebaseAuthHandler.Firestore;
        private static FirebaseAuth Auth => FirebaseAuthHandler.Auth;

        private static readonly Dictionary<int, FriendSummaryData> Friends = new();
        private static readonly Dictionary<string, IDisposable> PresenceSubs = new();

        public static event Action<FriendSummaryData> OnFriendAddedOrChanged;
        public static event Action<int> OnFriendRemoved;
        public static event Action<int, int> OnPendingChanged;

        private static HashSet<int> _incoming = new();
        private static HashSet<int> _outgoing = new();
        private static HashSet<int> _blocked = new();
        /* UTIL */

        public static bool IsFriend(int userId) => Friends.ContainsKey(userId);

        public static bool IsPendingOutgoing(int userId) => _outgoing.Contains(userId);

        public static bool IsPendingIncoming(int userId) => _incoming.Contains(userId);

        public static bool IsBlocked(int userId) => _blocked.Contains(userId);
        private static async UniTask EnsureReadyAsync()
        {
            await FirebaseAuthHandler.EnsureInitializedAsync();
            if (Auth.CurrentUser == null)
                throw new Exception("Not authenticated.");
        }

        private static string BuildFriendshipId(string uidA, string uidB)
        {
            return string.CompareOrdinal(uidA, uidB) < 0
                ? $"{uidA}_{uidB}"
                : $"{uidB}_{uidA}";
        }

        public static async UniTask<string> ResolveUidByUserIdAsync(int userId)
        {
            var snap = await Db.Collection(PlayersCollection)
                .WhereEqualTo("userId", userId)
                .Limit(1)
                .GetSnapshotAsync().AsUniTask();

            var doc = snap.Documents.FirstOrDefault();
            return doc?.Id;
        }

        public static async UniTask<int> ResolveUserIdByUidAsync(string uid)
        {
            var doc = await Db.Collection(PlayersCollection).Document(uid)
                .GetSnapshotAsync().AsUniTask();
            if (!doc.Exists) return 0;

            if (doc.TryGetValue("userId", out int id)) return id;
            if (doc.TryGetValue("userId", out long lid)) return (int)lid;
            return 0;
        }

        private static async UniTask<Dictionary<string, DocumentSnapshot>> GetPlayerDocsAsync(IEnumerable<string> uids)
        {
            var map = new Dictionary<string, DocumentSnapshot>();
            var list = uids.Distinct().ToList();
            if (list.Count == 0) return map;

            var tasks = list.Select(uid =>
                Db.Collection(PlayersCollection).Document(uid).GetSnapshotAsync().AsUniTask());
            var snaps = await UniTask.WhenAll(tasks);
            for (int i = 0; i < list.Count; i++)
            {
                if (snaps[i].Exists)
                    map[list[i]] = snaps[i];
            }
            return map;
        }

        private static FriendSummaryData ToFriendSummary(
              string otherUid,
              DocumentSnapshot playerDoc,
              bool isOnline,
              string roomId,
              string roomType)
        {
            var data = playerDoc.ToDictionary();

            int userId = 0;
            if (playerDoc.TryGetValue("userId", out int u1)) userId = u1;
            else if (playerDoc.TryGetValue("userId", out long u2)) userId = (int)u2;

            if (userId == 0)
                userId = HashUidToInt(otherUid); // fallback, should not happen in your setup

            string name =
                GetString(data, "PlayerName") ??
                GetString(data, "displayName") ??
                $"U{userId}";

            string icon =
                GetString(data, "PlayerIcon") ??
                GetString(data, "IconId") ??
                string.Empty;

            string frame =
                GetString(data, "PlayerFrame") ??
                GetString(data, "FrameId") ??
                string.Empty;

            int fav = GetInt(data, "PlayerCharacterFavourite",
                      GetInt(data, "FavouriteCharacterId", 0));

            return new FriendSummaryData
            {
                userId = userId,
                displayName = name,
                iconId = icon,
                frameId = frame,
                favouriteCharacterId = fav,
                isOnline = isOnline,
                currentRoomId = roomId ?? string.Empty,
                currentRoomType = roomType ?? string.Empty
            };
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            return d != null && d.TryGetValue(key, out var v) && v != null
                ? v.ToString()
                : null;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback = 0)
        {
            if (d == null || !d.TryGetValue(key, out var v) || v == null)
                return fallback;

            switch (v)
            {
                case int i: return i;
                case long l: return (int)l;
                case double dd: return (int)dd;
                case string s when int.TryParse(s, out var n): return n;
                default: return fallback;
            }
        }

        private static int HashUidToInt(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return 0;
            unchecked
            {
                int h = 17;
                foreach (var c in uid)
                    h = h * 31 + c;
                return Math.Abs(h);
            }
        }

        /* LIST FRIENDS */


        public static async UniTask<List<FriendSummaryData>> Friends_ListAsync(int limit = 100, int offset = 0)
        {
            var results = new List<FriendSummaryData>();

            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;

                var query = Db.Collection(FriendshipsCollection)
                    .WhereArrayContains("users", myUid)
                    .WhereEqualTo("state", "ACCEPTED")
                    .Limit(limit + offset);

                var snap = await query.GetSnapshotAsync().AsUniTask();

                var docs = snap.Documents
                    .OrderBy(d =>
                    {
                        if (d.TryGetValue("updatedAt", out Timestamp ts))
                            return ts.ToDateTime();
                        if (d.TryGetValue("createdAt", out Timestamp cs))
                            return cs.ToDateTime();
                        return DateTime.MinValue;
                    })
                    .Skip(offset)
                    .Take(limit)
                    .ToList();

                var others = new List<string>();
                foreach (var d in docs)
                {
                    var users = d.GetValue<List<string>>("users");
                    if (users == null || users.Count != 2) continue;
                    var otherUid = users[0] == myUid ? users[1] : users[0];
                    others.Add(otherUid);
                }

                var playerDocs = await GetPlayerDocsAsync(others);

                foreach (var d in docs)
                {
                    var users = d.GetValue<List<string>>("users");
                    if (users == null || users.Count != 2) continue;
                    var otherUid = users[0] == myUid ? users[1] : users[0];
                    if (!playerDocs.TryGetValue(otherUid, out var pdoc)) continue;

                    var (isOnline, roomId, roomType) = await ReadPresenceAsync(otherUid);
                    var fs = ToFriendSummary(otherUid, pdoc, isOnline, roomId, roomType);
                    Friends[fs.userId] = fs;
                    results.Add(fs);
                    OnFriendAddedOrChanged?.Invoke(fs);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_ListAsync failed: {e.Message}");
            }

            return results;
        }

        /* PENDING REQUESTS */

        public static async UniTask<(List<int> incoming, List<int> outgoing)> Friends_ListPendingAsync()
        {
            var incoming = new List<int>();
            var outgoing = new List<int>();

            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;

                var snap = await Db.Collection(FriendshipsCollection)
                    .WhereArrayContains("users", myUid)
                    .WhereEqualTo("state", "PENDING")
                    .GetSnapshotAsync().AsUniTask();

                foreach (var d in snap.Documents)
                {
                    var users = d.GetValue<List<string>>("users");
                    var requestedBy = d.GetValue<string>("requestedBy");
                    if (users == null || users.Count != 2 || string.IsNullOrEmpty(requestedBy))
                        continue;

                    var otherUid = users[0] == myUid ? users[1] : users[0];
                    var otherId = await ResolveUserIdByUidAsync(otherUid);
                    if (otherId == 0) continue;

                    if (requestedBy == myUid)
                        outgoing.Add(otherId);
                    else
                        incoming.Add(otherId);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_ListPendingAsync failed: {e.Message}");
            }

            _incoming = incoming.ToHashSet();
            _outgoing = outgoing.ToHashSet();
            OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);

            return (incoming, outgoing);
        }

        /* SEND REQUEST */

        public static async UniTask<RequestResult> Friends_SendRequestAsync(int toUserId)
        {
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;
                var targetUid = await ResolveUidByUserIdAsync(toUserId);
                if (string.IsNullOrEmpty(targetUid) || targetUid == myUid)
                    return RequestResult.Fail("invalid_target");

                var docId = BuildFriendshipId(myUid, targetUid);
                var docRef = Db.Collection(FriendshipsCollection).Document(docId);
                var snap = await docRef.GetSnapshotAsync().AsUniTask();

                var now = DateTime.UtcNow;
                if (!snap.Exists)
                {
                    var data = new Dictionary<string, object>
                    {
                        ["users"] = new[] { myUid, targetUid },
                        ["requestedBy"] = myUid,
                        ["state"] = "PENDING",
                        ["createdAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc)),
                        ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                    };
                    await docRef.SetAsync(data).AsUniTask();
                    _outgoing.Add(toUserId);
                    OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);
                    return RequestResult.Ok();
                }

                var cur = snap.ToDictionary();
                var state = cur.TryGetValue("state", out var s) ? s?.ToString() : "";
                var requestedBy = cur.TryGetValue("requestedBy", out var r) ? r?.ToString() : "";

                if (state == "ACCEPTED")
                    return RequestResult.Ok();

                if (state == "PENDING" && requestedBy == targetUid)
                {
                    await docRef.UpdateAsync(new Dictionary<string, object>
                    {
                        ["state"] = "ACCEPTED",
                        ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                    }).AsUniTask();
                    _incoming.Remove(toUserId);
                    _outgoing.Remove(toUserId);
                    OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);
                    return RequestResult.Ok();
                }

                if (state != null && state.StartsWith("BLOCKED_"))
                    return RequestResult.Fail("blocked");

                await docRef.UpdateAsync(new Dictionary<string, object>
                {
                    ["state"] = "PENDING",
                    ["requestedBy"] = myUid,
                    ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                }).AsUniTask();

                _outgoing.Add(toUserId);
                OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_SendRequestAsync failed: {e.Message}");
                return RequestResult.Fail("request_failed");
            }
        }

        /* ACCEPT / REJECT */

        public static async UniTask<RequestResult> Friends_AcceptAsync(int fromUserId)
        {
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;
                var fromUid = await ResolveUidByUserIdAsync(fromUserId);
                if (string.IsNullOrEmpty(fromUid))
                    return RequestResult.Fail("not_found");

                var docId = BuildFriendshipId(myUid, fromUid);
                var docRef = Db.Collection(FriendshipsCollection).Document(docId);
                var snap = await docRef.GetSnapshotAsync().AsUniTask();
                if (!snap.Exists)
                    return RequestResult.Fail("not_found");

                var data = snap.ToDictionary();
                var state = data["state"]?.ToString();
                var requestedBy = data["requestedBy"]?.ToString();

                if (state != "PENDING" || requestedBy != fromUid)
                    return RequestResult.Fail("invalid_state");

                var now = DateTime.UtcNow;
                await docRef.UpdateAsync(new Dictionary<string, object>
                {
                    ["state"] = "ACCEPTED",
                    ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                });

                _incoming.Remove(fromUserId);
                OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_AcceptAsync failed: {e.Message}");
                return RequestResult.Fail("accept_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_RejectAsync(int fromUserId)
        {
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;
                var fromUid = await ResolveUidByUserIdAsync(fromUserId);
                if (string.IsNullOrEmpty(fromUid))
                    return RequestResult.Fail("not_found");

                var docId = BuildFriendshipId(myUid, fromUid);
                var docRef = Db.Collection(FriendshipsCollection).Document(docId);
                await docRef.DeleteAsync().AsUniTask();

                _incoming.Remove(fromUserId);
                OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_RejectAsync failed: {e.Message}");
                return RequestResult.Fail("reject_failed");
            }
        }

        /* REMOVE / BLOCK / UNBLOCK */

        public static async UniTask<RequestResult> Friends_RemoveAsync(int friendUserId)
        {
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;
                var friendUid = await ResolveUidByUserIdAsync(friendUserId);
                if (string.IsNullOrEmpty(friendUid))
                    return RequestResult.Fail("not_found");

                var docId = BuildFriendshipId(myUid, friendUid);
                var docRef = Db.Collection(FriendshipsCollection).Document(docId);
                await docRef.DeleteAsync().AsUniTask();

                Friends.Remove(friendUserId);
                OnFriendRemoved?.Invoke(friendUserId);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_RemoveAsync failed: {e.Message}");
                return RequestResult.Fail("remove_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_BlockAsync(int targetUserId)
        {
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;
                var targetUid = await ResolveUidByUserIdAsync(targetUserId);
                if (string.IsNullOrEmpty(targetUid) || targetUid == myUid)
                    return RequestResult.Fail("invalid_target");

                var docId = BuildFriendshipId(myUid, targetUid);
                var docRef = Db.Collection(FriendshipsCollection).Document(docId);
                var snap = await docRef.GetSnapshotAsync().AsUniTask();

                var now = DateTime.UtcNow;
                string blockedState;

                if (string.CompareOrdinal(myUid, targetUid) < 0)
                    blockedState = "BLOCKED_0";
                else
                    blockedState = "BLOCKED_1";

                if (!snap.Exists)
                {
                    var data = new Dictionary<string, object>
                    {
                        ["users"] = new[] { myUid, targetUid }.OrderBy(x => x).ToArray(),
                        ["requestedBy"] = myUid,
                        ["state"] = blockedState,
                        ["createdAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc)),
                        ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                    };
                    await docRef.SetAsync(data).AsUniTask();
                }
                else
                {
                    await docRef.UpdateAsync(new Dictionary<string, object>
                    {
                        ["state"] = blockedState,
                        ["updatedAt"] = Timestamp.FromDateTime(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                    }).AsUniTask();
                }

                Friends.Remove(targetUserId);
                OnFriendRemoved?.Invoke(targetUserId);
                _incoming.Remove(targetUserId);
                _outgoing.Remove(targetUserId);
                OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);

                _blocked.Add(targetUserId);

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_BlockAsync failed: {e.Message}");
                return RequestResult.Fail("block_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_UnblockAsync(int targetUserId)
        {
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;
                var targetUid = await ResolveUidByUserIdAsync(targetUserId);
                if (string.IsNullOrEmpty(targetUid))
                    return RequestResult.Fail("not_found");

                var docId = BuildFriendshipId(myUid, targetUid);
                var docRef = Db.Collection(FriendshipsCollection).Document(docId);

                // Simplest: delete friendship doc when unblocking.
                await docRef.DeleteAsync().AsUniTask();
                _blocked.Remove(targetUserId);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_UnblockAsync failed: {e.Message}");
                return RequestResult.Fail("unblock_failed");
            }
        }

        public static async UniTask<List<FriendSummaryData>> Friends_ListBlockedAsync()
        {
            var result = new List<FriendSummaryData>();
            try
            {
                await EnsureReadyAsync();
                var myUid = Auth.CurrentUser.UserId;

                var snap = await Db.Collection(FriendshipsCollection)
                    .WhereArrayContains("users", myUid)
                    .GetSnapshotAsync().AsUniTask();

                var blockedUids = new List<string>();

                foreach (var d in snap.Documents)
                {
                    var state = d.GetValue<string>("state");
                    var users = d.GetValue<List<string>>("users");
                    if (users == null || users.Count != 2) continue;

                    if (state == "BLOCKED_0" && users[0] == myUid)
                        blockedUids.Add(users[1]);
                    else if (state == "BLOCKED_1" && users[1] == myUid)
                        blockedUids.Add(users[0]);
                }

                var playerDocs = await GetPlayerDocsAsync(blockedUids);
                foreach (var kv in playerDocs)
                {
                    (bool isOnline, string roomId, string roomType) = await ReadPresenceAsync(kv.Key);
                    var fs = ToFriendSummary(kv.Key, kv.Value, isOnline, roomId, roomType);
                    result.Add(fs);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_ListBlockedAsync failed: {e.Message}");
            }

            _blocked = result.Select(x => x.userId).ToHashSet();
            return result;
        }



        /* PRESENCE LOOKUP (RTDB) */

        private static async UniTask<(bool isOnline, string roomId, string roomType)> ReadPresenceAsync(string uid)
        {
            try
            {
                var db = FirebaseDatabase.DefaultInstance;
                var snap = await db.RootReference.Child("status").Child(uid).GetValueAsync();
                if (!snap.Exists) return (false, "", "");

                var dict = snap.Value as Dictionary<string, object>;
                if (dict == null) return (false, "", "");

                var state = dict.TryGetValue("state", out var s) ? s?.ToString() : "";
                bool online = state == "online";
                string roomId = dict.TryGetValue("currentRoomId", out var r) ? r?.ToString() : "";
                string roomType = dict.TryGetValue("currentRoomType", out var t) ? t?.ToString() : "";
                return (online, roomId, roomType);
            }
            catch
            {
                return (false, "", "");
            }
        }

        public static async UniTask<List<FriendSearchResult>> Friends_SearchByNameAsync(string prefix, int limit = 20)
        {
            var results = new List<FriendSearchResult>();

            try
            {
                await EnsureReadyAsync();
                if (string.IsNullOrWhiteSpace(prefix))
                    return results;

                var q = prefix.Trim().ToLowerInvariant();
                var end = q + "\uf8ff";

                var snap = await Db.Collection(PlayersCollection)
                    .WhereGreaterThanOrEqualTo("PlayerNameLower", q)
                    .WhereLessThanOrEqualTo("PlayerNameLower", end)
                    .Limit(limit)
                    .GetSnapshotAsync().AsUniTask();

                foreach (var doc in snap.Documents)
                {
                    var data = doc.ToDictionary();

                    int userId = 0;
                    if (doc.TryGetValue("userId", out int u1)) userId = u1;
                    else if (doc.TryGetValue("userId", out long u2)) userId = (int)u2;

                    if (userId == 0)
                        continue;

                    string name =
                        GetString(data, "PlayerName") ??
                        GetString(data, "displayName") ??
                        $"U{userId}";

                    string icon =
                        GetString(data, "PlayerIcon") ??
                        GetString(data, "IconId") ??
                        string.Empty;

                    string frame =
                        GetString(data, "PlayerFrame") ??
                        GetString(data, "FrameId") ??
                        string.Empty;

                    int fav = GetInt(data, "PlayerCharacterFavourite",
                              GetInt(data, "FavouriteCharacterId", 0));

                    var (isOnline, roomId, roomType) = await ReadPresenceAsync(doc.Id);

                    results.Add(new FriendSearchResult
                    {
                        userId = userId,
                        displayName = name,
                        iconId = icon,
                        frameId = frame,
                        favouriteCharacterId = fav,
                        isOnline = isOnline,
                        currentRoomId = roomId,
                        currentRoomType = roomType
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_SearchByNameAsync failed: {e.Message}");
            }

            return results;
        }

        public static async UniTask<List<FriendSummaryData>> Friends_GetUserSummariesAsync(List<int> ids)
        {
            var result = new List<FriendSummaryData>();
            try
            {
                await EnsureReadyAsync();
                if (ids == null || ids.Count == 0)
                    return result;

                // Firestore WhereIn supports up to 10 elements; for safety, chunk.
                var chunks = ids.Distinct().Chunk(10);
                foreach (var chunk in chunks)
                {
                    var snap = await Db.Collection(PlayersCollection)
                        .WhereIn("userId", chunk.Cast<object>().ToList())
                        .GetSnapshotAsync().AsUniTask();

                    foreach (var doc in snap.Documents)
                    {
                        (bool isOnline, string roomId, string roomType) = await ReadPresenceAsync(doc.Id);
                        var fs = ToFriendSummary(doc.Id, doc, isOnline, roomId, roomType);
                        result.Add(fs);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_GetUserSummariesAsync failed: {e.Message}");
            }

            return result;
        }

        private sealed class PresenceSubscription : IDisposable
        {
            private readonly DatabaseReference _reference;
            private readonly EventHandler<ValueChangedEventArgs> _handler;
            private bool _disposed;

            public PresenceSubscription(DatabaseReference reference, EventHandler<ValueChangedEventArgs> handler)
            {
                _reference = reference;
                _handler = handler;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _reference.ValueChanged -= _handler;
            }
        }

        private static async UniTask AttachPresenceListenersForFriends(List<FriendSummaryData> friends)
        {
            var db = FirebaseDatabase.DefaultInstance;

            foreach (var f in friends)
            {
                if (f == null || f.userId <= 0)
                    continue;

                var uid = await ResolveUidByUserIdAsync(f.userId);
                if (string.IsNullOrEmpty(uid))
                    continue;

                if (PresenceSubs.ContainsKey(uid))
                    continue;

                var statusRef = db.RootReference.Child("status").Child(uid);

                EventHandler<ValueChangedEventArgs> handler = (sender, args) =>
                {
                    try
                    {
                        if (args.DatabaseError != null)
                            return;

                        var snap = args.Snapshot;
                        if (snap == null || !snap.Exists)
                            return;

                        if (snap.Value is not Dictionary<string, object> dict)
                            return;

                        var state = dict.TryGetValue("state", out var s) ? s?.ToString() : string.Empty;
                        var isOnline = string.Equals(state, "online", StringComparison.OrdinalIgnoreCase);
                        var roomId = dict.TryGetValue("currentRoomId", out var r) ? r?.ToString() : string.Empty;
                        var roomType = dict.TryGetValue("currentRoomType", out var t) ? t?.ToString() : string.Empty;

                        if (!Friends.TryGetValue(f.userId, out var summary))
                        {
                            summary = new FriendSummaryData
                            {
                                userId = f.userId,
                                displayName = f.displayName
                            };
                        }

                        summary.isOnline = isOnline;
                        summary.currentRoomId = roomId;
                        summary.currentRoomType = roomType;
                        Friends[f.userId] = summary;

                        OnFriendAddedOrChanged?.Invoke(summary);
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[FirebaseFriends] Presence listener error: {e.Message}");
                    }
                };

                statusRef.ValueChanged += handler;
                PresenceSubs[uid] = new PresenceSubscription(statusRef, handler);
            }
        }

        private static void DetachAllPresenceListeners()
        {
            foreach (var sub in PresenceSubs.Values)
            {
                try { sub.Dispose(); }
                catch { }
            }
            PresenceSubs.Clear();
        }

        public static async UniTask<RequestResult> Friends_StartRealtimeAsync()
        {
            try
            {
                await EnsureReadyAsync();
                var list = await Friends_ListAsync(200, 0);
                await AttachPresenceListenersForFriends(list);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_StartRealtimeAsync failed: {e.Message}");
                return RequestResult.Fail("friends_realtime_failed");
            }
        }

        public static UniTask<RequestResult> Friends_StopRealtimeAsync()
        {
            try
            {
                DetachAllPresenceListeners();
                return UniTask.FromResult(RequestResult.Ok());
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseFriends] Friends_StopRealtimeAsync failed: {e.Message}");
                return UniTask.FromResult(RequestResult.Fail("friends_realtime_stop_failed"));
            }
        }
    }
    public static class LinqChunkExtension
    {
        public static IEnumerable<List<T>> Chunk<T>(this IEnumerable<T> source, int size)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            if (size <= 0)
                throw new ArgumentOutOfRangeException(nameof(size), "Chunk size must be greater than zero.");

            var bucket = new List<T>(size);

            foreach (var item in source)
            {
                bucket.Add(item);
                if (bucket.Count == size)
                {
                    yield return new List<T>(bucket);
                    bucket.Clear();
                }
            }

            if (bucket.Count > 0)
                yield return bucket;
        }
    }
}

#endif
