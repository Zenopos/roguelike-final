using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    public class UIMailbox : MonoBehaviour
    {
        [Header("Mailbox UI")]
        public Transform mailEntryContainer;
        public MailEntry mailEntryPrefab;

        [Header("Email pop-up opened")]
        public GameObject mailPopup;
        public TextMeshProUGUI mailTitle;
        public TextMeshProUGUI mailMessage;
        public Transform mailRewardEntryContainer;
        public MailRewardEntry mailRewardEntryPrefab;
        public Button claimMailButton;
        public Button deleteMailButton;
        public Button closeMailPopup;
        public TextMeshProUGUI statusMessage;

        private IBackendService _svc;
        private readonly List<MailEntry> _spawned = new();
        private MailInboxItemDto _selected;

        private void Awake()
        {
            _svc = BackendManager.Service;
            if (closeMailPopup) closeMailPopup.onClick.AddListener(HidePopup);
            if (claimMailButton) claimMailButton.onClick.AddListener(OnClickClaim);
            if (deleteMailButton) deleteMailButton.onClick.AddListener(OnClickDelete);
            HidePopup();
        }

        private void OnEnable()
        {
            LoadMailsAsync().Forget();
        }

        private void ClearList()
        {
            foreach (var e in _spawned) if (e) Destroy(e.gameObject);
            _spawned.Clear();
        }

        private async UniTaskVoid LoadMailsAsync()
        {
            if (_svc == null || mailEntryPrefab == null || mailEntryContainer == null) return;

            ClearList();
            var inbox = await _svc.Mail_ListInboxAsync();
            foreach (var item in inbox)
            {
                if (item.status == "DELETED")
                    continue; // never show deleted mails

                var entry = Instantiate(mailEntryPrefab, mailEntryContainer);
                entry.Setup(item, OnEntryClicked);
                _spawned.Add(entry);
            }
        }

        private void OnEntryClicked(MailInboxItemDto item, MailEntry entry)
        {
            _selected = item;
            OpenPopup(item).Forget();
        }

        private async UniTask OpenPopup(MailInboxItemDto item)
        {
            if (item == null) return;

            // mark read server-side
            if (item.status == "UNREAD" && _svc != null)
            {
                await _svc.Mail_MarkReadAsync(item.inboxId);
                item.status = "READ";
            }

            // Fill popup
            mailTitle.text = item.message?.title ?? "(sem título)";
            mailMessage.text = item.message?.body ?? "";

            foreach (Transform t in mailRewardEntryContainer) Destroy(t.gameObject);
            var atts = item.message?.attachments ?? new List<MailAttachmentDto>();
            foreach (var a in atts)
            {
                var r = Instantiate(mailRewardEntryPrefab, mailRewardEntryContainer);
                r.Setup(a);
            }

            // Buttons
            var hasRewards = (atts?.Count ?? 0) > 0;
            if (claimMailButton) claimMailButton.interactable = hasRewards && item.status != "CLAIMED";
            if (deleteMailButton) deleteMailButton.interactable = item.status == "CLAIMED" || !hasRewards;

            mailPopup.SetActive(true);
        }

        private void HidePopup()
        {
            mailPopup?.SetActive(false);
            _selected = null;
        }

        private async void OnClickClaim()
        {
            if (_svc == null || _selected == null) return;
            var res = await _svc.Mail_ClaimAsync(_selected);
            if (!res.Success)
            {
                await ShowMessageAsync("Claim failed!", 2f);
                return;
            }

            _selected.status = "CLAIMED";
            if (claimMailButton) claimMailButton.interactable = false;
            if (deleteMailButton) deleteMailButton.interactable = true;

            var e = _spawned.Find(x => x != null && x.InboxId == _selected.inboxId);
            if (e) e.RefreshIcons(_selected.status);

            await ShowMessageAsync("Rewards claimed!", 2f);
        }

        private async void OnClickDelete()
        {
            if (_svc == null || _selected == null) return;
            var res = await _svc.Mail_DeleteAsync(_selected.inboxId);
            if (!res.Success)
            {
                await ShowMessageAsync("Cannot delete this mail.", 2f);
                return;
            }

            var e = _spawned.Find(x => x != null && x.InboxId == _selected.inboxId);
            if (e) { _spawned.Remove(e); Destroy(e.gameObject); }

            await ShowMessageAsync("Mail deleted!", 1.5f);
            HidePopup();
        }

        private async UniTask ShowMessageAsync(string message, float seconds = 2f)
        {
            statusMessage.text = message;
            await UniTask.Delay((int)(seconds * 1000));
            statusMessage.text = "";
        }
    }
}
