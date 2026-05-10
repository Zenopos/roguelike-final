using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Colyseus;
using Colyseus.Schema;
using System.Threading;

namespace BulletHellTemplate
{
    /// <summary>
    /// Handles player presence synchronization with Colyseus PresenceRoom.
    /// Responsible for online status, heartbeat, reconnection, and cooperative room/invite management.
    /// </summary>
    public static class WebsocketPresenceHandler
    {
        private static ColyseusRoom<PresenceRoomState> _presenceRoom;
        private static bool _isOnline;
        private static DateTime _lastHeartbeat;
        private static string _userId;
        private static string _username;
        private static WebSocketSqlBackendService _backend;
        private static CancellationTokenSource _hbCts;

        public static event Action<CoopInviteData> OnCoopInvite;
        public static event Action<string, int> OnGlobalMessage;
        public static event Action OnGlobalMessageClear;
        public static event Action<MapEventStartedData> OnMapEventStart;
        public static event Action OnMapEventsStopAll;
        public static event Action<int> OnMailBadge;
        private static bool _messagesWired = false;

        private static DateTime _lastAnnounce;
        static WebsocketPresenceHandler()
        {
            Application.quitting += async () =>
            {
                if (_isOnline)
                {
                    Debug.Log("<color=#00BFFF>[Presence]</color> Application quitting → sending offline...");
                    await SetOfflineAsync();
                }
            };
        }

        /*──────────────────────── CONNECT / DISCONNECT ────────────────────────*/
        public static async UniTask<RequestResult> SetOnlineAsync(WebSocketSqlBackendService backend)
        {
            _backend = backend;

            try
            {
                var client = backend.Auth.Client;
                _userId = backend.Auth.UserId.ToString();
                _username = PlayerSave.GetPlayerName();

                var joinOptions = new Dictionary<string, object>
                {
                    { "userId", _userId },
                    { "username", _username }
                };

                Debug.LogFormat("<color=#00FF88>[Presence]</color> Connecting to presence_room as <b>{0}</b> (ID {1})...", _username, _userId);

                _presenceRoom = await client.JoinOrCreate<PresenceRoomState>("presence_room", joinOptions);
                _isOnline = true;
                _lastHeartbeat = DateTime.UtcNow;

                Debug.LogFormat("<color=#00FF88>[Presence]</color> ✅ Connected to presence_room as {0} ({1})", _username, _userId);

                _hbCts?.Cancel();
                _hbCts = new CancellationTokenSource();
                StartHeartbeatLoop(_hbCts.Token).Forget();

                _presenceRoom.OnLeave += OnRoomDisconnected;
                WirePresenceMessages();

                //try
                //{
                //    var unread = await backend.Mail_GetUnreadCountAsync();
                //    OnMailBadge?.Invoke(unread);
                //}
                //catch (Exception ex)
                //{
                //    Debug.LogWarning($"[Presence] Mail badge fetch failed: {ex.Message}");
                //}

                return RequestResult.Ok();

            }
            catch (Exception ex)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ Connection failed: {ex.Message}");
                return RequestResult.Fail("presence_connection_failed");
            }
        }

        public static async UniTask<RequestResult> SetOfflineAsync()
        {
            try
            {
                if (_presenceRoom != null)
                {
                    await _presenceRoom.Leave();
                    _presenceRoom = null;
                }

                _hbCts?.Cancel();
                _hbCts = null;
                _isOnline = false;

                Debug.Log("<color=#00BFFF>[Presence]</color>  Disconnected from presence_room.");
                return RequestResult.Ok();
            }
            catch (Exception ex)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ Disconnect failed: {ex.Message}");
                return RequestResult.Fail("presence_disconnect_failed");
            }
        }

        /*──────────────────────── HEARTBEAT LOOP ────────────────────────*/
        private static async UniTaskVoid StartHeartbeatLoop(CancellationToken ct, int intervalSeconds = 30)
        {
            while (_isOnline && !ct.IsCancellationRequested)
            {
                try
                {
                    await UniTask.Delay(intervalSeconds * 1000, cancellationToken: ct);
                    if (ct.IsCancellationRequested) break;

                    if (_presenceRoom == null)
                    {
                        await TryReconnectAsync();
                        continue;
                    }

                    await _presenceRoom.Send("heartbeat", new Dictionary<string, object> { { "ts", DateTime.UtcNow.Ticks } });
                    _lastHeartbeat = DateTime.UtcNow;
                }
                catch (OperationCanceledException) { break; }
                catch
                {
                    await TryReconnectAsync();
                }
            }
        }

        /*──────────────────────── RECONNECT ────────────────────────*/
        private static async UniTask TryReconnectAsync()
        {
            if (!_isOnline || _backend == null) return;

            try
            {
                Debug.Log("<color=#FFD700>[Presence]</color> Attempting to reconnect...");
                await SetOnlineAsync(_backend);
                Debug.Log("<color=#00FF88>[Presence]</color> 🔁 Reconnected successfully!");
            }
            catch (Exception ex)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> Reconnection failed: {ex.Message}");
            }
        }

        private static void OnRoomDisconnected(int code)
        {
            Debug.LogWarning($"<color=#FFD700>[Presence]</color> ⚠️ Room disconnected (code {code}), trying to reconnect...");
            _messagesWired = false;
            _presenceRoom = null;
            _ = TryReconnectAsync();
        }

        /*──────────────────────── DATA RETRIEVAL ────────────────────────*/
        public static async UniTask<List<PlayerPresenceData>> GetOnlinePlayersAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string raw = await backend.Auth.Http.Request("GET", "presence/online");
                return JsonUtilityWrapper<List<PlayerPresenceData>>(raw);
            }
            catch (Exception e)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ GetOnlinePlayers failed: {e.Message}");
                return new List<PlayerPresenceData>();
            }
        }

        public static async UniTask<PlayerPresenceData> GetOwnPresenceAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                string userId = backend.Auth.UserId.ToString();
                string raw = await backend.Auth.Http.Request("GET", $"presence/{userId}");
                return JsonUtilityWrapper<PlayerPresenceData>(raw);
            }
            catch (Exception e)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ GetOwnPresence failed: {e.Message}");
                return null;
            }
        }

        /*──────────────────────── COOP & ROOM MANAGEMENT ────────────────────────*/

        /// <summary>
        /// Sets the player's current room and type. Optionally includes map name.
        /// </summary>
        public static async UniTask<RequestResult> SetRoomAsync(string roomId, string roomType, string mapName = null)
        {
            if (_presenceRoom == null)
                return RequestResult.Fail("presence_room_not_connected");

            try
            {
                var packedType = string.IsNullOrWhiteSpace(mapName) ? roomType : $"{roomType}|{mapName}";
                await _presenceRoom.Send("set_room", new Dictionary<string, object>
                {
                    { "roomId", roomId },
                    { "roomType", packedType }
                });

                return RequestResult.Ok();
            }
            catch (Exception ex)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ SetRoom failed: {ex.Message}");
                return RequestResult.Fail("presence_set_room_failed");
            }
        }

        /// <summary>
        /// Clears the player's room information in the presence room.
        /// </summary>
        public static async UniTask<RequestResult> ClearRoomAsync()
        {
            if (_presenceRoom == null)
                return RequestResult.Fail("presence_room_not_connected");

            try
            {
                await _presenceRoom.Send("clear_room", new Dictionary<string, object>());
                return RequestResult.Ok();
            }
            catch (Exception ex)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ ClearRoom failed: {ex.Message}");
                return RequestResult.Fail("presence_clear_room_failed");
            }
        }

        /// <summary>
        /// Sends a cooperative invite to another player.
        /// </summary>
        public static async UniTask<RequestResult> SendCoopInviteAsync(string toUserId, string roomId, string mapName, int capacity)
        {
            if (_presenceRoom == null)
                return RequestResult.Fail("presence_room_not_connected");

            try
            {
                await _presenceRoom.Send("invite_coop", new Dictionary<string, object>
                {
                    { "toUserId", toUserId },
                    { "roomId", roomId },
                    { "mapName", mapName ?? string.Empty },
                    { "capacity", capacity }
                });
                return RequestResult.Ok();
            }
            catch (Exception ex)
            {
                Debug.LogError($"<color=#FF5555>[Presence]</color> ❌ SendCoopInvite failed: {ex.Message}");
                return RequestResult.Fail("presence_invite_failed");
            }
        }

        private static void WirePresenceMessages()
        {
            if (_presenceRoom == null || _messagesWired) return;
            _messagesWired = true;

            _presenceRoom.OnMessage<CoopInvitePayload>("invite_coop", payload =>
            {
                var data = new CoopInviteData
                {
                    fromUserId = int.TryParse(payload.fromUserId, out var n) ? n : 0,
                    fromUsername = payload.fromUsername,
                    roomId = payload.roomId,
                    mapName = payload.mapName,
                    capacity = payload.capacity
                };
                OnCoopInvite?.Invoke(data);
            });

            _presenceRoom.OnMessage<GlobalAnnounceWire>("global_announce", msg =>
            {
                Debug.Log($"[Presence] Received global_announce: {msg.title} ({msg.durationSeconds}s)");
                var text = string.IsNullOrWhiteSpace(msg.text) ? (msg.title ?? "") : msg.text;
                OnGlobalMessage?.Invoke(text, Mathf.Max(1, msg.durationSeconds));
            });

            // hides immediately
            _presenceRoom.OnMessage<object>("global_message_clear", _ =>
            {
                OnGlobalMessageClear?.Invoke();
            });

            _presenceRoom.OnMessage<MapEventStartedPayload>("map_event_start", payload =>
            {
                var data = new MapEventStartedData
                {
                    eventId = payload.eventId,
                    mapId = payload.mapId,
                    name = payload.name,
                    description = payload.description,
                    durationSeconds = Mathf.Max(1, payload.durationSeconds)
                };
                OnMapEventStart?.Invoke(data);
            });

            _presenceRoom.OnMessage<object>("map_event_stop_all", _ =>
            {
                OnMapEventsStopAll?.Invoke();
            });

            _presenceRoom.OnMessage<MailBadgePayload>("mail_badge", payload =>
            {
                Debug.Log($"[Presence] mail_badge → unread={payload.unread}");
                OnMailBadge?.Invoke(Mathf.Max(0, payload.unread));
            });
        }

        /*──────────────────────── HELPERS ────────────────────────*/
        private static T JsonUtilityWrapper<T>(string raw)
        {
            try { return JsonUtility.FromJson<Wrapper<T>>(raw).data; }
            catch { return default; }
        }

        [Serializable] private class Wrapper<T> { public T data; }
    }

    // ────────────────────────────────────────────────────────────────────────
    // Schema definitions (match server)
    // ────────────────────────────────────────────────────────────────────────

    [System.Serializable]
    public class PresenceRoomState : Schema
    {
        // TS: class PresenceState { @type({ map: PlayerPresence }) players = new MapSchema<PlayerPresence>(); }
        [Colyseus.Schema.Type(0, "map", typeof(MapSchema<PlayerPresenceSchema>))]
        public MapSchema<PlayerPresenceSchema> players = new();
    }



    [System.Serializable]
    public class PlayerPresenceSchema : Schema
    {
        // Must match the server order!
        // 0 userId, 1 username, 2 isOnline, 3 lastOnline, 4 lastLogin,
        // 5 totalOnlineSeconds, 6 currentRoomId, 7 currentRoomType, 8 unreadMailCount
        [Colyseus.Schema.Type(0, "string")] public string userId;
        [Colyseus.Schema.Type(1, "string")] public string username;
        [Colyseus.Schema.Type(2, "boolean")] public bool isOnline;
        [Colyseus.Schema.Type(3, "number")] public double lastOnline;
        [Colyseus.Schema.Type(4, "number")] public double lastLogin;
        [Colyseus.Schema.Type(5, "number")] public double totalOnlineSeconds;
        [Colyseus.Schema.Type(6, "string")] public string currentRoomId = "";
        [Colyseus.Schema.Type(7, "string")] public string currentRoomType = "";
        [Colyseus.Schema.Type(8, "number")] public double unreadMailCount; // NEW
    }
}
