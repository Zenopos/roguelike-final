using System;
using System.Collections.Generic;

namespace BulletHellTemplate
{
    /// <summary>
    /// Summary information for a friend entry, used by friends list UI.
    /// </summary>
    [Serializable]
    public class FriendSummaryData
    {
        /// <summary>
        /// Numeric user id of this friend.
        /// </summary>
        public int userId;

        /// <summary>
        /// Display name / nickname.
        /// </summary>
        public string displayName;

        /// <summary>
        /// Equipped icon identifier.
        /// </summary>
        public string iconId;

        /// <summary>
        /// Equipped frame identifier.
        /// </summary>
        public string frameId;

        /// <summary>
        /// Favourite character id (for UI avatars).
        /// </summary>
        public int favouriteCharacterId;

        /// <summary>
        /// Online flag from presence.
        /// </summary>
        public bool isOnline;

        /// <summary>
        /// Current room id (if online and in a session).
        /// </summary>
        public string currentRoomId;

        /// <summary>
        /// Current room type (e.g. "lobby", "pvp", "coop|Map01").
        /// </summary>
        public string currentRoomType;
    }

    [Serializable]
    public class FriendSearchResult
    {
        public int userId;
        public string displayName;
        public string iconId;
        public string frameId;
        public int favouriteCharacterId;
        public bool isOnline;
        public string currentRoomId;
        public string currentRoomType;
    }

    [Serializable]
    public class FriendPendingPayload
    {
        public List<int> incoming;
        public List<int> outgoing;
    }
}
