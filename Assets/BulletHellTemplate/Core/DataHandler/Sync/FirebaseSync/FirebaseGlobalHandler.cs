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
    /// Firebase helpers for global operations such as GM/Support permission checks.
    /// </summary>
    public static class FirebaseGlobalHandler
    {
#if FIREBASE
        private const string AdminCollection = "Admin";
        private const string AdminDocument = "Admin";
        private const string GmField = "gm";
        private const string SupportField = "support";

        /// <summary>
        /// Returns true if the current Firebase user UID exists in either "gm" or "support"
        /// arrays under Admin/Admin document.
        /// 
        /// Expected structure:
        /// Collection: Admin
        ///   Document: Admin
        ///     gm:      [ "uid_1", "uid_2", ... ]
        ///     support: [ "uid_3", "uid_4", ... ]
        /// </summary>
        public static async UniTask<bool> IsSupportOrGmAsync()
        {
            try
            {
                var auth = FirebaseAuth.DefaultInstance;
                var user = auth?.CurrentUser;

                if (user == null)
                {
                    Debug.LogWarning("[FirebaseGM] IsSupportOrGmAsync called but there is no signed-in user.");
                    return false;
                }

                string userId = user.UserId;
                if (string.IsNullOrEmpty(userId))
                {
                    Debug.LogWarning("[FirebaseGM] Current user has no valid UserId.");
                    return false;
                }

                Debug.Log($"[FirebaseGM] Checking GM/Support for UID: {userId}");

                var firestore = FirebaseFirestore.DefaultInstance;
                var docRef = firestore
                    .Collection(AdminCollection)
                    .Document(AdminDocument);

                var snapshot = await docRef.GetSnapshotAsync().AsUniTask();

                if (!snapshot.Exists)
                {
                    Debug.LogWarning("[FirebaseGM] Admin/Admin document not found.");
                    return false;
                }

                bool isSupport = IsIdInStringArray(snapshot, SupportField, userId);
                bool isGm = IsIdInStringArray(snapshot, GmField, userId);

                Debug.Log($"[FirebaseGM] Result for UID {userId} => Support: {isSupport}, GM: {isGm}");

                return isSupport || isGm;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[FirebaseGM] IsSupportOrGmAsync failed: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Checks if the given userId exists inside a string array field in the snapshot.
        /// Logs diagnostics about field presence, entry count and match result.
        /// </summary>
        private static bool IsIdInStringArray(DocumentSnapshot snapshot, string field, string userId)
        {
            if (!snapshot.ContainsField(field))
            {
                Debug.Log($"[FirebaseGM] Field '{field}' not found in Admin/Admin.");
                return false;
            }

            // Try string list first
            try
            {
                if (snapshot.TryGetValue(field, out List<string> list) && list != null)
                {
                    Debug.Log($"[FirebaseGM] Field '{field}' contains {list.Count} entries (string list).");
                    bool contains = list.Contains(userId);
                    Debug.Log($"[FirebaseGM] UID {userId} {(contains ? "FOUND" : "NOT FOUND")} in '{field}' (string list).");
                    return contains;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseGM] Failed to read '{field}' as List<string>: {ex.Message}");
            }

            // Fallback: generic object list
            try
            {
                if (snapshot.TryGetValue(field, out List<object> rawList) && rawList != null)
                {
                    Debug.Log($"[FirebaseGM] Field '{field}' contains {rawList.Count} entries (object list).");

                    for (int i = 0; i < rawList.Count; i++)
                    {
                        var entry = rawList[i];
                        string asString = entry?.ToString();

                        if (!string.IsNullOrEmpty(asString) &&
                            string.Equals(asString, userId, StringComparison.Ordinal))
                        {
                            Debug.Log($"[FirebaseGM] UID {userId} FOUND in '{field}' (object list index {i}).");
                            return true;
                        }
                    }

                    Debug.Log($"[FirebaseGM] UID {userId} NOT FOUND in '{field}' (object list).");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseGM] Failed to read '{field}' as List<object>: {ex.Message}");
            }

            return false;
        }
#else
        /// <summary>
        /// Stub implementation when Firebase is not enabled. Always returns false.
        /// </summary>
        public static UniTask<bool> IsSupportOrGmAsync()
        {
            Debug.LogWarning("[FirebaseGM] IsSupportOrGmAsync called but FIREBASE symbol is not defined.");
            return UniTask.FromResult(false);
        }
#endif
    }
}
