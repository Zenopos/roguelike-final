using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Displays a single mail reward entry in the mailbox UI.
    /// It shows the icon, name, and amount of each attachment (currency, frame, character, or item).
    /// </summary>
    public class MailRewardEntry : MonoBehaviour
    {
        [Header("UI References")]
        public Image rewardIcon;
        public TextMeshProUGUI rewardTitle;
        public TextMeshProUGUI rewardAmount;

        /// <summary>
        /// Initializes the UI entry based on the provided mail attachment data.
        /// </summary>
        public void Setup(MailAttachmentDto att)
        {
            if (att == null)
                return;

            // Determine display name
            string name = att.type switch
            {
                "Currency" => GetCurrencyName(att.id),
                "Icon" => GetIconName(att.id),
                "Frame" => GetFrameName(att.id),
                "Character" => GetCharacterName(ParseIntSafe(att.id)),
                "InventoryItem" => GetInventoryItemName(att.id),
                _ => att.id
            };
            if (rewardTitle)
                rewardTitle.text = name;

            // Show amount only for currencies
            if (rewardAmount)
                rewardAmount.text = att.type == "Currency" ? $"+{Mathf.Max(1, att.amount)}" : string.Empty;

            // Get icon sprite
            if (rewardIcon)
                rewardIcon.sprite = UIIconLibrary.GetMailAttachmentIcon(att.type, att.id);
        }

        #region Helper Methods - Name Lookup

        public string GetCurrencyName(string currencyId)
        {
            foreach (Currency cur in GameInstance.Singleton.currencyData)
            {
                if (cur.coinID == currencyId)
                    return cur.coinName;
            }
            return "Unknown Currency";
        }

        public string GetIconName(string iconId)
        {
            foreach (IconItem icon in GameInstance.Singleton.iconItems)
            {
                if (icon.iconId == iconId)
                    return icon.iconName;
            }
            return "Unknown Icon";
        }

        public string GetFrameName(string frameId)
        {
            foreach (FrameItem frame in GameInstance.Singleton.frameItems)
            {
                if (frame.frameId == frameId)
                    return frame.frameName;
            }
            return "Unknown Frame";
        }

        public string GetCharacterName(int characterId)
        {
            foreach (CharacterData ch in GameInstance.Singleton.characterData)
            {
                if (ch.characterId == characterId)
                    return ch.characterName;
            }
            return "Unknown Character";
        }

        public string GetInventoryItemName(string itemId)
        {
            foreach (InventoryItem item in GameInstance.Singleton.inventoryItems)
            {
                if (item.itemId == itemId)
                    return item.title;
            }
            return "Unknown Item";
        }

        #endregion

        /// <summary>
        /// Converts a string to int safely; returns 0 if parsing fails.
        /// </summary>
        public static int ParseIntSafe(string value)
        {
            if (int.TryParse(value, out int result))
                return result;
            return 0;
        }
    }

    /// <summary>
    /// Provides lookup for mail attachment icons based on their type and ID.
    /// </summary>
    public static class UIIconLibrary
    {
        /// <summary>
        /// Returns a sprite associated with the given mail attachment.
        /// </summary>
        public static Sprite GetMailAttachmentIcon(string type, string id)
        {
            switch (type)
            {
                case "Currency":
                    foreach (Currency cur in GameInstance.Singleton.currencyData)
                        if (cur.coinID == id)
                            return cur.icon;
                    break;

                case "Icon":
                    foreach (IconItem icon in GameInstance.Singleton.iconItems)
                        if (icon.iconId == id)
                            return icon.icon;
                    break;

                case "Frame":
                    foreach (FrameItem frame in GameInstance.Singleton.frameItems)
                        if (frame.frameId == id)
                            return frame.icon;
                    break;

                case "Character":
                    foreach (CharacterData ch in GameInstance.Singleton.characterData)
                        if (ch.characterId == MailRewardEntry.ParseIntSafe(id))
                            return ch.icon;
                    break;

                case "InventoryItem":
                    foreach (InventoryItem item in GameInstance.Singleton.inventoryItems)
                        if (item.itemId == id)
                            return item.itemIcon;
                    break;
            }

            return null;
        }
      
    }
}
