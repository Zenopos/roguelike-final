#if FIREBASE

using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Firebase.Auth;
using Firebase.Database;
using UnityEngine;

namespace BulletHellTemplate
{
    public static class FirebasePresenceHandler
    {
        private static DatabaseReference _statusRef;
        private static DatabaseReference _invitesRef;
        private static string _uid;
        private static string _playerName;
        private static bool _initialized;
        private static bool _listeningInvites;

        public static event Action<CoopInviteData> OnCoopInvite;

        public static async UniTask<RequestResult> SetOnlineAsync()
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();
                var auth = FirebaseAuthHandler.Auth;
                if (auth?.CurrentUser == null)
                    return RequestResult.Fail("invalid_credentials");

                _uid = auth.CurrentUser.UserId;
                _playerName = PlayerSave.GetPlayerName() ?? ("Player-" + _uid);

                var db = FirebaseDatabase.DefaultInstance;
                _statusRef = db.RootReference.Child("status").Child(_uid);

                // onDisconnect: mark offline
                await _statusRef.OnDisconnect().SetValue(new Dictionary<string, object>
                {
                    ["state"] = "offline",
                    ["lastOnline"] = ServerValue.Timestamp,
                    ["currentRoomId"] = "",
                    ["currentRoomType"] = ""
                });

                // now: online
                await _statusRef.SetValueAsync(new Dictionary<string, object>
                {
                    ["state"] = "online",
                    ["lastOnline"] = ServerValue.Timestamp,
                    ["currentRoomId"] = "",
                    ["currentRoomType"] = ""
                });

                _initialized = true;
                StartInviteListener();
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] SetOnlineAsync failed: {e.Message}");
                return RequestResult.Fail("presence_online_failed");
            }
        }

        public static async UniTask<RequestResult> SetOfflineAsync()
        {
            try
            {
                if (_statusRef != null)
                {
                    await _statusRef.SetValueAsync(new Dictionary<string, object>
                    {
                        ["state"] = "offline",
                        ["lastOnline"] = ServerValue.Timestamp,
                        ["currentRoomId"] = "",
                        ["currentRoomType"] = ""
                    });
                }

                _initialized = false;
                StopInviteListener();

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] SetOfflineAsync failed: {e.Message}");
                return RequestResult.Fail("presence_offline_failed");
            }
        }

        public static async UniTask<RequestResult> SetRoomAsync(string roomId, string roomType, string mapName = null)
        {
            if (!_initialized || _statusRef == null)
                return RequestResult.Fail("presence_not_initialized");

            try
            {
                var packedType = string.IsNullOrWhiteSpace(mapName)
                    ? (roomType ?? string.Empty)
                    : $"{roomType}|{mapName}";

                await _statusRef.UpdateChildrenAsync(new Dictionary<string, object>
                {
                    ["currentRoomId"] = roomId ?? string.Empty,
                    ["currentRoomType"] = packedType ?? string.Empty
                });

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] SetRoomAsync failed: {e.Message}");
                return RequestResult.Fail("presence_set_room_failed");
            }
        }

        public static async UniTask<RequestResult> ClearRoomAsync()
        {
            if (!_initialized || _statusRef == null)
                return RequestResult.Fail("presence_not_initialized");

            try
            {
                await _statusRef.UpdateChildrenAsync(new Dictionary<string, object>
                {
                    ["currentRoomId"] = "",
                    ["currentRoomType"] = ""
                });

                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] ClearRoomAsync failed: {e.Message}");
                return RequestResult.Fail("presence_clear_room_failed");
            }
        }

        public static async UniTask<RequestResult> SendCoopInviteAsync(
            int toUserId,
            string roomId,
            string mapName,
            int capacity)
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();
                var auth = FirebaseAuthHandler.Auth;
                if (auth?.CurrentUser == null)
                    return RequestResult.Fail("invalid_credentials");

                var fromUid = auth.CurrentUser.UserId;
                var fromName = PlayerSave.GetPlayerName() ?? ("Player-" + fromUid);
                var fromUserId = await FirebaseFriendsHandler.ResolveUserIdByUidAsync(fromUid);

                var targetUid = await FirebaseFriendsHandler.ResolveUidByUserIdAsync(toUserId);
                if (string.IsNullOrEmpty(targetUid))
                    return RequestResult.Fail("target_not_found");

                var db = FirebaseDatabase.DefaultInstance;
                var invitesRef = db.RootReference.Child("invites").Child(targetUid);
                var newRef = invitesRef.Push();

                var payload = new Dictionary<string, object>
                {
                    ["fromUid"] = fromUid,
                    ["fromUserId"] = fromUserId,
                    ["fromName"] = fromName,
                    ["roomId"] = roomId ?? string.Empty,
                    ["mapName"] = mapName ?? string.Empty,
                    ["capacity"] = capacity,
                    ["createdAt"] = ServerValue.Timestamp
                };

                await newRef.SetValueAsync(payload);
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] SendCoopInviteAsync failed: {e.Message}");
                return RequestResult.Fail("presence_invite_failed");
            }
        }

        public static async UniTask<PlayerPresenceData> GetOwnPresenceAsync()
        {
            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();
                var auth = FirebaseAuthHandler.Auth;
                if (auth?.CurrentUser == null)
                    return null;

                var uid = auth.CurrentUser.UserId;
                var db = FirebaseDatabase.DefaultInstance;
                var snap = await db.RootReference.Child("status").Child(uid).GetValueAsync();
                if (!snap.Exists)
                    return null;

                if (snap.Value is not Dictionary<string, object> dict)
                    return null;

                return await BuildPresenceDataAsync(uid, dict);
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] GetOwnPresenceAsync failed: {e.Message}");
                return null;
            }
        }

        public static async UniTask<List<PlayerPresenceData>> GetOnlinePlayersAsync()
        {
            var result = new List<PlayerPresenceData>();

            try
            {
                await FirebaseAuthHandler.EnsureInitializedAsync();
                var db = FirebaseDatabase.DefaultInstance;
                var snap = await db.RootReference.Child("status").GetValueAsync();
                if (!snap.Exists || !snap.HasChildren)
                    return result;

                foreach (var child in snap.Children)
                {
                    if (child.Value is not Dictionary<string, object> dict)
                        continue;

                    var state = dict.TryGetValue("state", out var s) ? s?.ToString() : string.Empty;
                    if (!string.Equals(state, "online", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var presence = await BuildPresenceDataAsync(child.Key, dict);
                    if (presence != null)
                        result.Add(presence);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] GetOnlinePlayersAsync failed: {e.Message}");
            }

            return result;
        }

        private static async UniTask<PlayerPresenceData> BuildPresenceDataAsync(string uid, Dictionary<string, object> dict)
        {
            var state = dict.TryGetValue("state", out var s) ? s?.ToString() : string.Empty;
            var isOnline = string.Equals(state, "online", StringComparison.OrdinalIgnoreCase);

            var roomId = ToString(dict, "currentRoomId");
            var roomType = ToString(dict, "currentRoomType");

            var userId = await FirebaseFriendsHandler.ResolveUserIdByUidAsync(uid);

            return new PlayerPresenceData
            {
                userId = userId.ToString(),
                username = string.Empty,
                isOnline = isOnline,
                currentRoomId = roomId,
                currentRoomType = roomType
            };
        }

        private static void StartInviteListener()
        {
            if (_listeningInvites || string.IsNullOrEmpty(_uid))
                return;

            var db = FirebaseDatabase.DefaultInstance;
            _invitesRef = db.RootReference.Child("invites").Child(_uid);

            _invitesRef.ChildAdded += OnInviteAdded;
            _listeningInvites = true;
        }

        private static void StopInviteListener()
        {
            if (!_listeningInvites || _invitesRef == null)
                return;

            _invitesRef.ChildAdded -= OnInviteAdded;
            _listeningInvites = false;
        }

        private static async void OnInviteAdded(object sender, ChildChangedEventArgs args)
        {
            try
            {
                if (args.DatabaseError != null) return;
                var snap = args.Snapshot;
                if (snap == null || !snap.Exists) return;

                var dict = snap.Value as Dictionary<string, object>;
                if (dict == null) return;

                var data = new CoopInviteData
                {
                    fromUserId = ToInt(dict, "fromUserId"),
                    fromUsername = ToString(dict, "fromName"),
                    roomId = ToString(dict, "roomId"),
                    mapName = ToString(dict, "mapName"),
                    capacity = ToInt(dict, "capacity")
                };

                OnCoopInvite?.Invoke(data);

                // Best-effort cleanup
                await snap.Reference.RemoveValueAsync();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebasePresence] OnInviteAdded error: {e.Message}");
            }
        }

        private static string ToString(Dictionary<string, object> d, string k) =>
            d != null && d.TryGetValue(k, out var v) && v != null ? v.ToString() : string.Empty;

        private static int ToInt(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.TryGetValue(k, out var v) || v == null) return 0;
            switch (v)
            {
                case long l: return (int)l;
                case int i: return i;
                case double d2: return (int)d2;
                case string s when int.TryParse(s, out var n): return n;
                default: return 0;
            }
        }
    }
}

#endif
