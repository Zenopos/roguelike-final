using System;
using UnityEngine;
using Cysharp.Threading.Tasks;
#if FUSION2
using Fusion;
#endif

namespace BulletHellTemplate
{
    public static class BotFactory
    {
        public static string BuildBotName(BotData data)
        {
            string prefix = data.botPrefix.Trim();
            string nick = Pick(data.botNicknames, "Nova");
            return $"{prefix}{nick}";
        }

        private static string Pick(string[] arr, string defVal)
            => (arr == null || arr.Length == 0) ? defVal : arr[UnityEngine.Random.Range(0, arr.Length)];
        private static int Pick(int[] arr, int defVal)
            => (arr == null || arr.Length == 0) ? defVal : arr[UnityEngine.Random.Range(0, arr.Length)];
        private static byte ParseByte(string s)
        {
            if (byte.TryParse(s, out var b)) return b;
            if (int.TryParse(s, out var i)) return (byte)Mathf.Clamp(i, 0, 255);
            return 0;
        }

#if FUSION2
        public static async UniTask<CharacterEntity> SpawnBotOnline(
            NetworkRunner runner, GameObject prefab, BotData data,
            Vector3 pos, Quaternion rot, byte teamId = 0)
        {
            byte cid = ParseByte(Pick(data.botCharacterIds, "0"));
            int skin = Mathf.Max(0, Pick(data.botCharacterSkin, 0));
            string nickname = BuildBotName(data);

            CharacterEntity result = null;

            await runner.SpawnAsync(
                prefab, pos, rot, inputAuthority: null,
                onBeforeSpawned: (r, obj) =>
                {
                    var ce = obj.GetComponent<CharacterEntity>();
                    if (!ce) return;

                    ce.SetInitialNetworkData(cid, (byte)skin, nickname, teamId);

                    var brain = obj.GetComponent<BotBrainComponent>();
                    if (brain) brain.enabledAI = false;

                    result = ce;
                });

            return result;
        }

        public static async UniTask<CharacterEntity> SpawnBotOnline(
            NetworkRunner runner, NetworkPrefabRef prefabRef, BotData data,
            Vector3 pos, Quaternion rot, byte teamId = 0)
        {
            byte cid = ParseByte(Pick(data.botCharacterIds, "0"));
            int skin = Mathf.Max(0, Pick(data.botCharacterSkin, 0));
            string nickname = BuildBotName(data);

            CharacterEntity result = null;

            await runner.SpawnAsync(
                prefabRef, pos, rot, inputAuthority: null,
                onBeforeSpawned: (r, obj) =>
                {
                    var ce = obj.GetComponent<CharacterEntity>();
                    if (!ce) return;

                    ce.SetInitialNetworkData(cid, (byte)skin, nickname, teamId);

                    var brain = obj.GetComponent<BotBrainComponent>();
                    if (brain) brain.enabledAI = false;

                    result = ce;
                });

            return result;
        }

        public static void SetBotBrainEnabled(CharacterEntity ce, bool enabled)
        {
            if (!ce) return;
            var brain = ce.GetComponent<BotBrainComponent>();
            if (brain) brain.SetAIEnabled(enabled); 
        }
#endif
    }
}
