using BulletHellTemplate;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;

namespace BulletHellTemplate
{
    public class MainMenuMailController : MonoBehaviour
    {
        [Header("Badge")]
        public GameObject mailBadgeRoot;
        public TextMeshProUGUI mailBadgeText;

        private IBackendService _svc;

        private void OnEnable()
        {
            _svc = BackendManager.Service;
            if (_svc != null) _svc.Mail_OnBadgeChanged += OnBadgeChanged;

            RefreshBadgeAsync().Forget();
        }

        private void OnDisable()
        {
            if (_svc != null) _svc.Mail_OnBadgeChanged -= OnBadgeChanged;
        }

        private async UniTaskVoid RefreshBadgeAsync()
        {
            if (_svc == null) return;
            int count = await _svc.Mail_GetUnreadCountAsync();
            ApplyBadge(count);
        }

        private void OnBadgeChanged(int unread) => ApplyBadge(unread);

        private void ApplyBadge(int unread)
        {
            if (mailBadgeRoot) mailBadgeRoot.SetActive(unread > 0);
            if (mailBadgeText) mailBadgeText.text = Mathf.Max(0, unread).ToString();
        }
    }
}