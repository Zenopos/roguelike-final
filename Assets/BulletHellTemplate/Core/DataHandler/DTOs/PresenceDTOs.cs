using System;

namespace BulletHellTemplate
{
    /// <summary>
    /// Presence information for a player, used by both WebSocket and Firebase backends.
    /// </summary>
    [Serializable]
    public class PlayerPresenceData
    {
        /// <summary>
        /// String identifier, used for compatibility with WebSocket presence APIs (can be UID or user-id as string).
        /// </summary>
        public string userId;

        /// <summary>
        /// Numeric user id when available (used by Firebase/SQL-based systems and GM tools).
        /// </summary>
        public int numericUserId;

        /// <summary>
        /// Display name or account name, if available.
        /// </summary>
        public string username;

        /// <summary>
        /// True if the player is currently online.
        /// </summary>
        public bool isOnline;

        /// <summary>
        /// Last time the player was seen online (epoch ms or seconds depending on backend; consumer should treat as opaque).
        /// </summary>
        public double lastOnline;

        /// <summary>
        /// Last login time (epoch).
        /// </summary>
        public double lastLogin;

        /// <summary>
        /// Total accumulated online seconds (best-effort, backend-specific).
        /// </summary>
        public double totalOnlineSeconds;

        /// <summary>
        /// Current room/session identifier (lobby/match/etc.).
        /// </summary>
        public string currentRoomId;

        /// <summary>
        /// Current room type or packed type (e.g. "lobby", "coop|Map01").
        /// </summary>
        public string currentRoomType;

        /// <summary>
        /// Unread mail count for UI badge, if provided by backend (optional).
        /// </summary>
        public int unreadMailCount;
    }

    [Serializable]
    public struct CoopInviteData
    {
        public int fromUserId;
        public string fromUsername;
        public string roomId;
        public string mapName;
        public int capacity;
    }

    // Payloads

    [Serializable]
    public class CoopInvitePayload
    {
        public string fromUserId;
        public string fromUsername;
        public string roomId;
        public string mapName;
        public int capacity;
    }

    [Serializable] public class GlobalMessagePayload { public string text; public int durationSeconds; }

    [Serializable]
    public class MapEventStartedPayload
    {
        public string eventId;
        public int mapId;
        public string name;
        public string description;
        public int durationSeconds;
    }

    public sealed class MapEventStartedData
    {
        public string eventId;
        public int mapId;
        public string name;
        public string description;
        public int durationSeconds;
    }

    [Serializable]
    public class GlobalAnnounceWire
    {
        public string title;
        public string text;
        public int durationSeconds;
    }

    [Serializable]
    class MailBadgePayload { public int unread; }
}