using Colyseus.Schema;

namespace BulletHellTemplate
{
    [System.Serializable]
    public class FriendsRoomState : Schema
    {
        [Type(0, "map", typeof(MapSchema<FriendEntrySchema>))]
        public MapSchema<FriendEntrySchema> friends = new();
    }

    [System.Serializable]
    public class FriendEntrySchema : Schema
    {
        [Type(0, "number")] public double userId;
        [Type(1, "string")] public string displayName = "";
        [Type(2, "string")] public string iconId = "";
        [Type(3, "string")] public string frameId = "";
        [Type(4, "number")] public double favouriteCharacterId;
        [Type(5, "boolean")] public bool isOnline;
        [Type(6, "string")] public string currentRoomId = "";
        [Type(7, "string")] public string currentRoomType = "";
    }
}
