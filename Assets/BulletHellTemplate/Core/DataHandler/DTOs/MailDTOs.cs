using System;
using System.Collections.Generic;

namespace BulletHellTemplate
{
    [Serializable]
    public class MailAttachmentDto
    {
        public string type;   // "Currency","Icon","Frame","Character","InventoryItem"
        public string id;
        public int amount;    // Currency
    }

    [Serializable]
    public class MailMessageDto
    {
        public long id;
        public string title;
        public string body;
        public List<MailAttachmentDto> attachments = new();
        public string expiresAt;
        public string senderName;
        public string senderRole; // "Support" | "GM" | "Player"
    }

    [Serializable]
    public class MailInboxItemDto
    {
        public long inboxId;
        public string status;     // UNREAD | READ | CLAIMED
        public string receivedAt;
        public string readAt;
        public string claimedAt;
        public MailMessageDto message;
        public MailSenderDto sender;
    }

    [Serializable]
    public class MailSenderDto
    {
        public long userId;
        public string nickname;
        public string role; // "PLAYER", "SUPPORT", "GM"
    }

}
