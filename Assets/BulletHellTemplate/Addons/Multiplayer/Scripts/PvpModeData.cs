using UnityEngine;

namespace BulletHellTemplate.PVP
{
    public enum PvpModeType { TeamDeathmatch, Arena, BattleRoyale }
    public abstract class PvpModeData : ScriptableObject
    {
        [Header("Identity")]
        public string battleName;
        public Sprite iconPreview;

        [Header("Scene")]
        public string sceneName;

        [SerializeField] protected PvpModeType modeType;
        public float playerDamageTakenMultiplier = 0.1f;

        [Header("Bot Settings")]
        public bool canAddBots;
        public int maxBots;
        public float delayToAddBots;
        public float delayBetweenBotAdd;

        [Header("Key / Uniqueness")]
        [Tooltip("Optional unique key. If empty, a stable key is generated as 'Type:Scene:Capacity'.")]
        [SerializeField] private string modeKeyOverride;

        public PvpModeType ModeType => modeType;

        public abstract int GetMaxPlayers();
        public abstract int GetTeamCount();
        public abstract int GetPlayersPerTeam();

        /// <summary>
        /// Returns a stable and unique key for this mode. By default it's "Type:Scene:Capacity".
        /// You can override it in the inspector when necessary.
        /// </summary>
        public virtual string GetModeKey()
        {
            if (!string.IsNullOrWhiteSpace(modeKeyOverride))
                return modeKeyOverride.Trim();

            var scene = string.IsNullOrWhiteSpace(sceneName) ? "?" : sceneName.Trim();
            return $"{modeType}:{scene}:{GetMaxPlayers()}";
        }
    }
}
