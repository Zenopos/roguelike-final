using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace BulletHellTemplate
{
    public static class WebsocketGMEventsHandler
    {
        private static string Api(string path) => $"auth/{path}";

        public static async UniTask<RequestResult> StartMapEventAsync(
         WebSocketSqlBackendService backend,
         int mapId,
         string eventId,
         int durationSeconds,
         string name = null,
         string description = null)
        {
            try
            {
                if (mapId <= 0) return RequestResult.Fail("invalid_map");
                if (string.IsNullOrWhiteSpace(eventId)) return RequestResult.Fail("invalid_event_id");

                var payload = new Dictionary<string, object>
            {
                { "mapId", mapId },
                { "eventId", eventId.Trim() }, 
                { "durationSeconds", Mathf.Max(1, durationSeconds) }
            };
                if (!string.IsNullOrWhiteSpace(name)) payload["name"] = name;
                if (!string.IsNullOrWhiteSpace(description)) payload["description"] = description;

                var url = Api("gm/map-event/start");
                var res = await backend.Auth.Http.Request("POST", url, payload);
                Debug.Log($"[GMEvents] POST {url} OK -> {res}");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[GMEvents] start failed: {e.Message}");
                return RequestResult.Fail("map_event_start_failed");
            }
        }

        public static async UniTask<RequestResult> StopAllMapEventsAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                var url = Api("gm/map-event/stop-all");
                var res = await backend.Auth.Http.Request("POST", url);
                Debug.Log($"[GMEvents] POST {url} OK -> {res}");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[GMEvents] stop-all failed: {e.Message}");
                return RequestResult.Fail("map_event_stop_all_failed");
            }
        }

        public static async UniTask<List<ActiveMapEventDto>> GetActiveEventsAsync(WebSocketSqlBackendService backend)
        {
            try
            {
                var url = Api("global/active-map-events");
                var raw = await backend.Auth.Http.Request("GET", url);
                EventsWrap wrap = null;
                try
                {
                    wrap = JsonUtility.FromJson<EventsWrap>(raw);
                }
                catch (Exception je)
                {
                    Debug.LogError($"[GMEvents] JSON parse error: {je.Message}\nRaw: {raw}");
                    throw; 
                }

                var list = new List<ActiveMapEventDto>();

                if (wrap?.data != null)
                {
                    foreach (var it in wrap.data)
                    {
                        list.Add(new ActiveMapEventDto
                        {
                            eventId = it.eventId ?? "",
                            mapId = it.mapId,
                            name = it.name ?? "",
                            description = it.description ?? "",
                            remainingSeconds = Mathf.Max(0, it.remainingSeconds)
                        });
                    }
                }

                Debug.Log($"[GMEvents] GET {url} -> {list.Count} active");
                return list;
            }
            catch (Exception e)
            {
                Debug.LogError($"[GMEvents] get active failed: {e.Message}");
                return new List<ActiveMapEventDto>();
            }
        }

        [Serializable]
        private class EventsWrap
        {
            public bool ok;
            public EventItem[] data;
        }

        [Serializable]
        private class EventItem
        {
            public string eventId;
            public int mapId;
            public string name;
            public string description;
            public int remainingSeconds;
            public string endsAt;
        }

    }
}
