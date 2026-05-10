using System;

namespace BulletHellTemplate
{
    [Serializable]
    public class GMRankDto
    {
        public int rank;       // nullable in backend -> default 0 if absent
        public long score;     // nullable in backend -> default 0 if absent
    }

    [Serializable]
    public class GMAccountDto
    {
        public bool banned;
        public string status;        // "REGULAR" | "BANNED"
        public string banReason;     // can be null
        public string bannedUntil;   // ISO, can be null
    }

    [Serializable]
    public class GMPlayerProfileDto
    {
        public int userId;
        public string displayName;
        public string iconId;
        public string frameId;
        public int favouriteCharacterId;
        public bool isOnline;
        public string currentRoomId;
        public string currentRoomType;

        public GMRankDto rank;
        public GMAccountDto account;
    }

    [Serializable]
    public class FirebaseGMPlayerProfileDto
    {
        public string userUid;       
        public string displayName;
        public string iconId;
        public string frameId;
        public int favouriteCharacterId;
        public bool isOnline;
        public string currentRoomId;
        public string currentRoomType;

        public GMRankDto rank;
        public GMAccountDto account;
    }
}
