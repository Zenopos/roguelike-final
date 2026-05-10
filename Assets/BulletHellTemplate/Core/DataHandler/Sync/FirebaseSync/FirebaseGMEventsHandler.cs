using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

#if FIREBASE
using Firebase.Auth;
using Firebase.Firestore;
#endif

namespace BulletHellTemplate
{
    /// <summary>
    /// Firebase-based map events handler.
    /// Stores active events under Admin/Events in a nested "events" map.
    /// </summary>
    public static class FirebaseGMEventsHandler
    {
#if FIREBASE
        private const string AdminCollection = "Admin";
        private const string EventsDocument = "Events";
        private const string EventsRootField = "events";

        /// <summary>
        /// Starts or updates a map event entry under Admin/Events.
        /// Only GM/Support (based on Admin/Admin gm/support arrays) should be allowed.
        /// Structure:
        ///   Admin/Events {
        ///     events: {
        ///       "{mapId}:{eventId}": {
        ///         eventId, mapId, name, description, startsAt, endsAt
        ///       }
        ///     }
        ///   }
        /// </summary>
        public static async UniTask<RequestResult> StartMapEventAsync(
            int mapId,
            string eventId,
            int durationSeconds,
            string name = null,
            string description = null)
        {
            try
            {
                if (mapId <= 0)
                    return RequestResult.Fail("invalid_map");

                if (string.IsNullOrWhiteSpace(eventId))
                    return RequestResult.Fail("invalid_event_id");

                bool allowed = await FirebaseGlobalHandler.IsSupportOrGmAsync();
                if (!allowed)
                {
                    Debug.LogWarning("[FirebaseGMEvents] StartMapEventAsync denied: current user is not GM/Support.");
                    return RequestResult.Fail("not_authorized");
                }

                var trimmedEventId = eventId.Trim();
                var nowUtc = DateTime.UtcNow;
                var endsUtc = nowUtc.AddSeconds(Mathf.Max(1, durationSeconds));

                var firestore = FirebaseFirestore.DefaultInstance;
                var docRef = firestore
                    .Collection(AdminCollection)
                    .Document(EventsDocument);

                // Load current events map (if any)
                Dictionary<string, object> eventsRoot;
                var snapshot = await docRef.GetSnapshotAsync().AsUniTask();
                if (!snapshot.TryGetValue(EventsRootField, out eventsRoot) || eventsRoot == null)
                    eventsRoot = new Dictionary<string, object>();

                string key = BuildKey(mapId, trimmedEventId);

                var eventData = new Dictionary<string, object>
                {
                    { "eventId", trimmedEventId },
                    { "mapId", mapId },
                    { "name", name ?? string.Empty },
                    { "description", description ?? string.Empty },
                    { "startsAt", Timestamp.FromDateTime(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)) },
                    { "endsAt", Timestamp.FromDateTime(DateTime.SpecifyKind(endsUtc, DateTimeKind.Utc)) }
                };

                // Upsert this event into the events map
                eventsRoot[key] = eventData;

                var update = new Dictionary<string, object>
                {
                    { EventsRootField, eventsRoot }
                };

                await docRef.SetAsync(update, SetOptions.MergeAll).AsUniTask();

                Debug.Log($"[FirebaseGMEvents] Started event '{trimmedEventId}' for map {mapId} (duration: {durationSeconds}s, key: {key}).");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGMEvents] StartMapEventAsync failed: {e.Message}");
                return RequestResult.Fail("map_event_start_failed");
            }
        }

        /// <summary>
        /// Clears all active events under Admin/Events.
        /// Only GM/Support should be allowed.
        /// </summary>
        public static async UniTask<RequestResult> StopAllMapEventsAsync()
        {
            try
            {
                bool allowed = await FirebaseGlobalHandler.IsSupportOrGmAsync();
                if (!allowed)
                {
                    Debug.LogWarning("[FirebaseGMEvents] StopAllMapEventsAsync denied: current user is not GM/Support.");
                    return RequestResult.Fail("not_authorized");
                }

                var firestore = FirebaseFirestore.DefaultInstance;
                var docRef = firestore
                    .Collection(AdminCollection)
                    .Document(EventsDocument);

                var update = new Dictionary<string, object>
                {
                    { EventsRootField, new Dictionary<string, object>() }
                };

                await docRef.SetAsync(update, SetOptions.MergeAll).AsUniTask();

                Debug.Log("[FirebaseGMEvents] All map events cleared.");
                return RequestResult.Ok();
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGMEvents] StopAllMapEventsAsync failed: {e.Message}");
                return RequestResult.Fail("map_event_stop_all_failed");
            }
        }

        /// <summary>
        /// Reads Admin/Events and returns only active events (endsAt &gt; now).
        /// Used by UIMapsMenu to decide which event maps are visible.
        /// </summary>
        public static async UniTask<List<ActiveMapEventDto>> GetActiveEventsAsync()
        {
            var result = new List<ActiveMapEventDto>();

            try
            {
                var firestore = FirebaseFirestore.DefaultInstance;
                var docRef = firestore
                    .Collection(AdminCollection)
                    .Document(EventsDocument);

                var snapshot = await docRef.GetSnapshotAsync().AsUniTask();

                if (!snapshot.Exists)
                {
                    Debug.Log("[FirebaseGMEvents] Admin/Events document does not exist. No active events.");
                    return result;
                }

                if (!snapshot.TryGetValue(EventsRootField, out Dictionary<string, object> eventsRoot) ||
                    eventsRoot == null ||
                    eventsRoot.Count == 0)
                {
                    Debug.Log("[FirebaseGMEvents] Admin/Events has no 'events' map or it is empty.");
                    return result;
                }

                var nowUtc = DateTime.UtcNow;
                Debug.Log($"[FirebaseGMEvents] Parsing {eventsRoot.Count} event entries from Admin/Events.");

                foreach (var kvp in eventsRoot)
                {
                    if (kvp.Value is IDictionary<string, object> ev)
                    {
                        string eventId = GetString(ev, "eventId");
                        int mapId = GetInt(ev, "mapId");
                        string name = GetString(ev, "name");
                        string description = GetString(ev, "description");
                        var endsAt = GetTimestamp(ev, "endsAt");

                        if (string.IsNullOrWhiteSpace(eventId) || mapId <= 0 || endsAt == null)
                            continue;

                        var endUtc = endsAt.Value.ToDateTime().ToUniversalTime();
                        int remaining = (int)(endUtc - nowUtc).TotalSeconds;

                        if (remaining <= 0)
                            continue;

                        result.Add(new ActiveMapEventDto
                        {
                            eventId = eventId.Trim(),
                            mapId = mapId,
                            name = name ?? string.Empty,
                            description = description ?? string.Empty,
                            remainingSeconds = remaining
                        });
                    }
                    else
                    {
                        Debug.LogWarning($"[FirebaseGMEvents] Unexpected event entry type for key '{kvp.Key}'.");
                    }
                }

                Debug.Log($"[FirebaseGMEvents] Active events resolved: {result.Count}.");
                return result;
            }
            catch (Exception e)
            {
                Debug.LogError($"[FirebaseGMEvents] GetActiveEventsAsync failed: {e.Message}");
                return result;
            }
        }

        private static string BuildKey(int mapId, string eventId)
        {
            return $"{mapId}:{eventId}";
        }

        private static string GetString(IDictionary<string, object> dict, string key)
        {
            if (dict != null && dict.TryGetValue(key, out var raw) && raw != null)
                return raw.ToString();
            return string.Empty;
        }

        private static int GetInt(IDictionary<string, object> dict, string key, int fallback = 0)
        {
            if (dict == null || !dict.TryGetValue(key, out var raw) || raw == null)
                return fallback;

            return raw switch
            {
                int i => i,
                long l => (int)l,
                double d => (int)d,
                float f => (int)f,
                string s when int.TryParse(s, out var v) => v,
                _ => fallback
            };
        }

        private static Timestamp? GetTimestamp(IDictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.TryGetValue(key, out var raw) || raw == null)
                return null;

            if (raw is Timestamp ts)
                return ts;

            return null;
        }
#else
        public static UniTask<RequestResult> StartMapEventAsync(
            int mapId,
            string eventId,
            int durationSeconds,
            string name = null,
            string description = null)
        {
            Debug.LogWarning("[FirebaseGMEvents] StartMapEventAsync called but FIREBASE symbol is not defined.");
            return UniTask.FromResult(RequestResult.Fail("firebase_not_available"));
        }

        public static UniTask<RequestResult> StopAllMapEventsAsync()
        {
            Debug.LogWarning("[FirebaseGMEvents] StopAllMapEventsAsync called but FIREBASE symbol is not defined.");
            return UniTask.FromResult(RequestResult.Fail("firebase_not_available"));
        }

        public static UniTask<List<ActiveMapEventDto>> GetActiveEventsAsync()
        {
            Debug.LogWarning("[FirebaseGMEvents] GetActiveEventsAsync called but FIREBASE symbol is not defined.");
            return UniTask.FromResult(new List<ActiveMapEventDto>());
        }
#endif
    }
}
