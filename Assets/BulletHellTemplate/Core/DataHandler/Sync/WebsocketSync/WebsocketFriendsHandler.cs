using System;
using System.Collections.Generic;
using System.Linq;
using Colyseus;
using Colyseus.Schema;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BulletHellTemplate
{
    /// <summary>
    /// Friends realtime + REST handler.
    /// - Initial full data comes from REST (/friends/list).
    /// - Realtime patches (FriendsRoom) only update presence fields:
    ///   isOnline, currentRoomId, currentRoomType.
    /// Designed to work on Colyseus SDKs where MapSchema does not expose
    /// foreach/OnAdd/OnChange/OnRemove.
    /// </summary>
    public static class WebsocketFriendsHandler
    {
        private static ColyseusRoom<FriendsRoomState> _room;
        private static WebSocketSqlBackendService _backend;

        // Local cache (authoritative for UI baseline).
        private static readonly Dictionary<int, FriendSummaryData> _friends = new();
        private static HashSet<int> _incoming = new();
        private static HashSet<int> _outgoing = new();
        private static HashSet<int> _blocked = new();

        public static event Action<FriendSummaryData> OnFriendAddedOrChanged;
        public static event Action<int> OnFriendRemoved;
        public static event Action<int, int> OnPendingChanged;

        private static bool _roomSnapshotSeen = false;
        private static DateTime _lastRebuildTime;
        public static event Action OnInitialSnapshot;
        public static bool RoomSnapshotSeen => _roomSnapshotSeen;

        private static string Api(string path) => $"auth/{path}";

        /// <summary>Seeds cache with the full list returned by REST.</summary>
        public static void SeedInitialList(IEnumerable<FriendSummaryData> list)
        {
            _friends.Clear();
            if (list == null) return;
            foreach (var f in list)
                _friends[f.userId] = f;
        }

        private static void RaisePendingChanged() =>
            OnPendingChanged?.Invoke(_incoming.Count, _outgoing.Count);

        /// <summary>Starts FriendsRoom and listens for room-level state patches.</summary>
        public static async UniTask<RequestResult> StartRealtimeAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                _roomSnapshotSeen = false;
                _backend = backend;
                var client = backend.Auth.Client;

                var joinOptions = new Dictionary<string, object> { { "userId", backend.Auth.UserId.ToString() } };
                _room = await client.JoinOrCreate<FriendsRoomState>("friends_room", joinOptions);

                RebuildPresenceFromState();
                _room.OnStateChange += (state, _isFirst) => { RebuildPresenceFromState(); };

                _room.OnMessage<FriendPendingPayload>("pending", payload =>
                {
                    // payload: { incoming: number[], outgoing: number[] }
                    _incoming = payload?.incoming != null ? payload.incoming.ToHashSet() : new HashSet<int>();
                    _outgoing = payload?.outgoing != null ? payload.outgoing.ToHashSet() : new HashSet<int>();
                    RaisePendingChanged();
                });

                var pending = await Friends_ListPendingAsync(backend);
                _incoming = pending.incoming.ToHashSet();
                _outgoing = pending.outgoing.ToHashSet();

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] StartRealtime failed: {e.Message}");
                return RequestResult.Fail("friends_realtime_failed");
            }
        }

        public static async UniTask<RequestResult> StopRealtimeAsync()
        {
            try
            {
                if (_room != null)
                {
                    await _room.Leave();
                    _room = null;
                }
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] StopRealtime failed: {e.Message}");
                return RequestResult.Fail("friends_stop_failed");
            }
        }


        /// <summary>
        /// Rebuilds local presence snapshot from the room state.
        /// Only updates presence fields for already-seeded friends.
        /// If a friend appears in state but not in cache, we upsert full data from state.
        /// </summary>
        private static void RebuildPresenceFromState()
        {
            if ((DateTime.UtcNow - _lastRebuildTime).TotalSeconds < 1)
                return;
            _lastRebuildTime = DateTime.UtcNow;

            if (_room?.State?.friends == null)
                return;

            var friendsMap = _room.State.friends;
            if (friendsMap.Count == 0)
            {
                // Ignore empty snapshots to avoid flicker
                return;
            }

            // Presence-only upsert
            foreach (var key in friendsMap.Keys)
            {
                FriendEntrySchema fe = null;
                try
                {
                    fe = (FriendEntrySchema)friendsMap.GetType().GetMethod("get_Item")?.Invoke(friendsMap, new object[] { key });
                }
                catch { /* swallow */ }
                if (fe == null) continue;

                var fromState = ToSummary(fe);

                if (_friends.TryGetValue(fromState.userId, out var cached))
                {
                    cached.isOnline = fromState.isOnline;
                    cached.currentRoomId = fromState.currentRoomId;
                    cached.currentRoomType = fromState.currentRoomType;
                    OnFriendAddedOrChanged?.Invoke(cached);
                }
                else
                {
                    _friends[fromState.userId] = fromState;
                    OnFriendAddedOrChanged?.Invoke(fromState);
                }
            }

            if (!_roomSnapshotSeen)
            {
                _roomSnapshotSeen = true;
                OnInitialSnapshot?.Invoke();
            }
        }

        private static FriendSummaryData ToSummary(FriendEntrySchema fe) => new()
        {
            userId = (int)fe.userId,
            displayName = fe.displayName ?? "",
            iconId = fe.iconId ?? "",
            frameId = fe.frameId ?? "",
            favouriteCharacterId = (int)fe.favouriteCharacterId,
            isOnline = fe.isOnline,
            currentRoomId = fe.currentRoomId ?? "",
            currentRoomType = fe.currentRoomType ?? "",
        };

        // ───────────────────────────── REST helpers ─────────────────────────────

        public static async UniTask<List<FriendSummaryData>> Friends_ListAsync(WebSocketSqlBackendService backend, int limit = 100, int offset = 0)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", Api($"friends/list?limit={limit}&offset={offset}"));
                var wrap = JsonUtility.FromJson<WrapperList<FriendSummaryData>>(raw);
                return wrap?.data ?? new List<FriendSummaryData>();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] list failed: {e.Message}");
                return new List<FriendSummaryData>();
            }
        }

        public static async UniTask<(List<int> incoming, List<int> outgoing)> Friends_ListPendingAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", Api("friends/pending"));
                var wrap = JsonUtility.FromJson<WrapperPending>(raw);
                _incoming = (wrap?.data?.incoming ?? new List<int>()).ToHashSet();
                _outgoing = (wrap?.data?.outgoing ?? new List<int>()).ToHashSet();
                RaisePendingChanged();
                return (wrap?.data?.incoming ?? new List<int>(), wrap?.data?.outgoing ?? new List<int>());
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] pending failed: {e.Message}");
                return (new List<int>(), new List<int>());
            }
        }

        public static async UniTask<List<FriendSearchResult>> Friends_SearchAsync(WebSocketSqlBackendService backend, string prefix)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", Api($"friends/search?q={Uri.EscapeDataString(prefix ?? string.Empty)}"));
                var wrap = JsonUtility.FromJson<WrapperList<FriendSearchResult>>(raw);
                return wrap?.data ?? new List<FriendSearchResult>();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] search failed: {e.Message}");
                return new List<FriendSearchResult>();
            }
        }

        public static async UniTask<List<FriendSummaryData>> Friends_GetUserSummariesAsync(WebSocketSqlBackendService backend, List<int> ids)
        {
            if (ids == null || ids.Count == 0) return new List<FriendSummaryData>();
            try
            {
                string raw = await backend.Auth.Http.Request("GET", Api($"friends/summaries?ids={string.Join(",", ids)}"));
                var wrap = JsonUtility.FromJson<WrapperList<FriendSummaryData>>(raw);
                return wrap?.data ?? new List<FriendSummaryData>();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] summaries failed: {e.Message}");
                return new List<FriendSummaryData>();
            }
        }

        public static async UniTask<RequestResult> Friends_SendRequestAsync(WebSocketSqlBackendService backend, int toUserId)
        {
            try
            {
                await backend.Auth.Http.Request("POST", Api("friends/request"),
                    new Dictionary<string, object> { { "toUserId", toUserId } });
                _outgoing.Add(toUserId);
                RaisePendingChanged();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] send request failed: {e.Message}");
                return RequestResult.Fail("request_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_AcceptAsync(WebSocketSqlBackendService backend, int fromUserId)
        {
            try
            {
                await backend.Auth.Http.Request("POST", Api("friends/accept"),
                    new Dictionary<string, object> { { "fromUserId", fromUserId } });
                _incoming.Remove(fromUserId);
                RaisePendingChanged();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] accept failed: {e.Message}");
                return RequestResult.Fail("accept_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_RejectAsync(WebSocketSqlBackendService backend, int fromUserId)
        {
            try
            {
                await backend.Auth.Http.Request("POST", Api("friends/reject"),
                    new Dictionary<string, object> { { "fromUserId", fromUserId } });
                _incoming.Remove(fromUserId);
                RaisePendingChanged();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] reject failed: {e.Message}");
                return RequestResult.Fail("reject_failed");
            }
        }


        public static async UniTask<RequestResult> Friends_RemoveAsync(WebSocketSqlBackendService backend, int friendUserId)
        {
            try
            {
                await backend.Auth.Http.Request("POST", Api("friends/remove"),
                    new Dictionary<string, object> { { "friendUserId", friendUserId } });
                _ = _room?.Send("remove", new Dictionary<string, object> { { "friendUserId", friendUserId } });
                _friends.Remove(friendUserId);
                OnFriendRemoved?.Invoke(friendUserId);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] remove failed: {e.Message}");
                return RequestResult.Fail("remove_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_BlockAsync(WebSocketSqlBackendService backend, int targetUserId)
        {
            try
            {
                await backend.Auth.Http.Request("POST", Api("friends/block"),
                    new Dictionary<string, object> { { "targetUserId", targetUserId } });
                _friends.Remove(targetUserId);
                _incoming.Remove(targetUserId);
                _outgoing.Remove(targetUserId);
                _blocked.Add(targetUserId);
                OnFriendRemoved?.Invoke(targetUserId);
                RaisePendingChanged();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] block failed: {e.Message}");
                return RequestResult.Fail("block_failed");
            }
        }

        public static async UniTask<RequestResult> Friends_UnblockAsync(WebSocketSqlBackendService backend, int targetUserId)
        {
            try
            {
                await backend.Auth.Http.Request("POST", Api("friends/unblock"),
                    new Dictionary<string, object> { { "targetUserId", targetUserId } });
                _blocked.Remove(targetUserId);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] unblock failed: {e.Message}");
                return RequestResult.Fail("unblock_failed");
            }
        }

        public static async UniTask<List<FriendSummaryData>> Friends_ListBlockedAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", Api("friends/blocked"));
                var wrap = JsonUtility.FromJson<WrapperList<FriendSummaryData>>(raw);
                var list = wrap?.data ?? new List<FriendSummaryData>();
                _blocked = list.Select(x => x.userId).ToHashSet();
                return list;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Friends] list blocked failed: {e.Message}");
                return new List<FriendSummaryData>();
            }
        }

        public static bool IsAlreadyFriend(int userId) => _friends.ContainsKey(userId);
        public static bool IsPendingOutgoing(int userId) => _outgoing.Contains(userId);
        public static bool IsPendingIncoming(int userId) => _incoming.Contains(userId);
        public static bool IsBlocked(int userId) => _blocked.Contains(userId);

        [Serializable] private class WrapperList<T> { public bool ok; public List<T> data; }
        [Serializable]
        private class WrapperPending
        {
            public bool ok;
            public PendingData data;
            [Serializable] public class PendingData { public List<int> incoming; public List<int> outgoing; }
        }
    }
}
