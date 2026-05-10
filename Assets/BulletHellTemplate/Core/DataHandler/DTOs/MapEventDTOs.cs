using System;

namespace BulletHellTemplate
{
    public sealed class ActiveMapEventDto
    {
        public string eventId;
        public int mapId;
        public string name;
        public string description;
        public int remainingSeconds;
    }

    [Serializable]
    public class EventItem
    {
        public string eventId;
        public int mapId;
        public string name;
        public string description;
        public int remainingSeconds;
    }
}