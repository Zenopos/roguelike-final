using UnityEngine;

namespace BulletHellTemplate
{
    public enum BackendOption { Offline, WebSocketSql, Firebase }

    [CreateAssetMenu(menuName = "TurnBasedArena/Backend/Backend Settings")]
    public sealed class BackendSettings : ScriptableObject
    {
        [Header("Selection")]
        public BackendOption option = BackendOption.Offline;

        [Header("WebSocket")]
        [Tooltip("Colyseus URL, ex: ws://127.0.0.1:2567")]
        public string serverUrl = "ws://127.0.0.1:2567";
        public string authRoomName = "auth";
        public string presenceRoomName = "presence";

        [Header("Admin Config Export (HTTP)")]
        [Tooltip("HTTP base do servidor (não ws). Ex: http://127.0.0.1:2567")]
        public string adminHttpBase = "http://127.0.0.1:2567";
        [Tooltip("API key de admin (NÃO vá em builds!).")]
        public string adminApiKey = "changeme";
        [Tooltip("Pasta local para exports de arquivo (relativa ao projeto).")]
        public string localExportFolder = "Exports/GameConfig";

        [Header("Large Catalog Export")]
        [Tooltip("Se verdadeiro, separa personagens/itens em arquivos NDJSON e compacta em ZIP.")]
        public bool splitLargeCatalogs = true;
        [Tooltip("Máximo de linhas por shard NDJSON.")]
        public int jsonlShardLines = 2000;
    }
}
