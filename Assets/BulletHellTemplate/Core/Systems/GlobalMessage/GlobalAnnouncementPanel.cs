using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Threading;
using System;

namespace BulletHellTemplate
{
    /// <summary>
    /// Displays persistent global announcements for all players.
    /// Fetches active announcement from backend and shows it automatically when entering the main menu.
    /// </summary>
    public sealed class GlobalAnnouncementPanel : MonoBehaviour
    {
        [Header("UI")]
        public GameObject root;
        public TextMeshProUGUI titleText;
        public TextMeshProUGUI bodyText;
        public Button closeButton;

        private CancellationTokenSource _cts;

        private void Awake()
        {
            if (root) root.SetActive(false);
            if (closeButton)
                closeButton.onClick.AddListener(HideNow);
        }

        private void OnEnable()
        {
            Refresh().Forget();
        }

        /// <summary>
        /// Fetches the current global announcement and shows it if active.
        /// </summary>
        private async UniTaskVoid Refresh()
        {
            var svc = BackendManager.Service;
            if (svc == null || root == null)
                return;

            var cur = await svc.GlobalMessage_FetchCurrentAsync();
            if (!cur.has || cur.remainingSeconds <= 0)
            {
                HideNow();
                return;
            }

            string title = string.IsNullOrWhiteSpace(cur.title) ? "Announcement" : cur.title;
            string body = string.IsNullOrWhiteSpace(cur.text) ? "" : cur.text;
            int seconds = Mathf.Min(cur.remainingSeconds, cur.durationSeconds);

            ShowAnnouncement(title, body, seconds);
        }

        /// <summary>
        /// Shows the announcement for the given duration.
        /// </summary>
        public void ShowAnnouncement(string title, string body, int durationSeconds)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();

            if (titleText) titleText.text = title ?? "";
            if (bodyText) bodyText.text = body ?? "";

            if (root) root.SetActive(true);

            _ = AutoHide(durationSeconds, _cts.Token);
        }

        /// <summary>
        /// Hides immediately, canceling any timers.
        /// </summary>
        public void HideNow()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            if (root) root.SetActive(false);
        }

        private async UniTaskVoid AutoHide(int seconds, CancellationToken ct)
        {
            try
            {
                await UniTask.Delay(
                    TimeSpan.FromSeconds(Mathf.Max(0, seconds)),
                    DelayType.UnscaledDeltaTime,        
                    PlayerLoopTiming.Update,
                    ct
                );
            }
            catch { /* cancelled */ }

            if (!ct.IsCancellationRequested && root)
                root.SetActive(false);
        }
    }
}
