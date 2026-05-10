// PresenceLifecycleHook.cs
using UnityEngine;

namespace BulletHellTemplate
{
    /// <summary>
    /// Ensures presence is turned offline when the app quits or pauses.
    /// </summary>
    public sealed class PresenceLifecycleHook : MonoBehaviour
    {
        private async void OnApplicationQuit()
        {
            await WebsocketPresenceHandler.SetOfflineAsync();
        }

        private async void OnDisable()
        {
            // As a fallback when exiting Play Mode in Editor
            if (!Application.isPlaying) return;
            await WebsocketPresenceHandler.SetOfflineAsync();
        }

        private async void OnApplicationPause(bool pause)
        {
            if (pause) await WebsocketPresenceHandler.SetOfflineAsync();
        }
    }
}
