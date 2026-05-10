using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    public class MailEntry : MonoBehaviour
    {
        [Header("UI")]
        public TextMeshProUGUI mailTitle;
        public TextMeshProUGUI senderRule; // Support , GM
        public TextMeshProUGUI senderNickname;
        public TextMeshProUGUI expireDate;

        [Header("Icons")]
        public GameObject unreadMail;
        public GameObject readMail;
        public GameObject claimedMail;

        public Button openMailPopupButton;

        public long InboxId { get; private set; }
        private MailInboxItemDto _data;
        private Action<MailInboxItemDto, MailEntry> _onClick;

        public void Setup(MailInboxItemDto data, Action<MailInboxItemDto, MailEntry> onClick)
        {
            _data = data;
            _onClick = onClick;
            InboxId = data.inboxId;

            if (mailTitle) mailTitle.text = data.message?.title ?? "(title_mail)";
            if (data.sender != null)
            {
                if (senderNickname)
                    senderNickname.text = !string.IsNullOrEmpty(data.sender.nickname)
                        ? data.sender.nickname
                        : "System";

                if (senderRule)
                    senderRule.text = !string.IsNullOrEmpty(data.sender.role)
                        ? data.sender.role
                        : "Player";
            }
            else
            {
                if (senderNickname) senderNickname.text = "System";
                if (senderRule) senderRule.text = "Player";
            }

            if (expireDate)
            {
                var txt = "";
                if (!string.IsNullOrEmpty(data.message?.expiresAt))
                {
                    if (DateTime.TryParse(data.message.expiresAt, out var dt))
                        txt = $"Expires: {dt.ToLocalTime():dd/MM HH:mm}";
                }
                expireDate.text = txt;
            }

            RefreshIcons(data.status);

            if (openMailPopupButton)
            {
                openMailPopupButton.onClick.RemoveAllListeners();
                openMailPopupButton.onClick.AddListener(OnClickOpenMailPopup);
            }
        }

        public void RefreshIcons(string status)
        {
            if (unreadMail) unreadMail.SetActive(status == "UNREAD");
            if (readMail) readMail.SetActive(status == "READ");
            if (claimedMail) claimedMail.SetActive(status == "CLAIMED");
        }

        public void OnClickOpenMailPopup()
        {
            _onClick?.Invoke(_data, this);
        }
    }
}
