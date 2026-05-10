using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    public enum GMItemType { Currency, Icon, Frame, Character, InventoryItem }

    [Serializable]
    public class GMGiftAttachmentDto
    {
        public string type; 
        public string id;     
        public int amount;    
    }

    public class ItemGMEntry : MonoBehaviour
    {
        [Header("UI")]
        public Image itemIcon;
        public TextMeshProUGUI itemTitle;
        public Image selectedOverlay;
        public TMP_InputField itemAmount;
        public Button selectButton;

        private UIGMPanelController _owner;
        private GMItemType _type;
        private string _id;
        private bool _selected;

        public void Setup(
            UIGMPanelController owner,
            GMItemType type,
            string id,
            string title,
            Sprite icon,
            bool canSetAmount
        )
        {
            _owner = owner;
            _type = type;
            _id = id ?? "";

            if (itemTitle) itemTitle.text = title ?? _id;
            if (itemIcon) itemIcon.sprite = icon;

            if (itemAmount)
            {
                itemAmount.gameObject.SetActive(canSetAmount);
                itemAmount.interactable = canSetAmount;
                itemAmount.text = "1";
            }

            if (selectButton)
            {
                selectButton.onClick.AddListener(OnClickSelect);
            }

            SetSelected(false);
        }

        public void OnClickSelect()
        {
            SetSelected(!_selected);
            _owner?.OnGMItemClicked(this, _selected);
        }

        public void SetSelected(bool on)
        {
            _selected = on;
            if (selectedOverlay) selectedOverlay.enabled = on;
        }

        public GMGiftAttachmentDto ToDto()
        {
            int amt = 1;
            if (_type == GMItemType.Currency && itemAmount != null)
            {
                if (!int.TryParse(itemAmount.text, out amt) || amt < 1) amt = 1;
            }

            return new GMGiftAttachmentDto
            {
                type = _type.ToString(),
                id = _id,
                amount = amt
            };
        }
    }
}
