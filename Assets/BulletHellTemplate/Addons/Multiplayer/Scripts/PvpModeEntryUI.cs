using TMPro;
using UnityEngine;
using UnityEngine.UI;
using BulletHellTemplate.PVP;

namespace BulletHellTemplate
{
    /// <summary>
    /// Represents a single selectable PVP mode entry in the UI.
    /// Shows icon, title, and selection highlight.
    /// </summary>
    public class PvpModeEntryUI : MonoBehaviour
    {
        [Header("UI References")]
        public Image icon;
        public TextMeshProUGUI title;
        public Button selectButton;
        public Image selectedOverlay;

        private PvpModeData _data;
        private System.Action<PvpModeData> _onSelected;

        /// <summary>
        /// Initializes the entry with its data and selection callback.
        /// </summary>
        /// <param name="data">The PVP mode data represented by this entry.</param>
        /// <param name="onSelected">Callback invoked when this entry is selected.</param>
        /// <param name="currentSelectedMode">Currently active PVP mode to highlight selection.</param>
        public void Setup(PvpModeData data, System.Action<PvpModeData> onSelected, PvpModeData currentSelectedMode)
        {
            _data = data;
            _onSelected = onSelected;

            // Toggle highlight only if this entry represents the selected mode
            if (selectedOverlay)
                selectedOverlay.gameObject.SetActive(currentSelectedMode == _data);

            if (icon)
                icon.sprite = data.iconPreview;

            if (title)
                title.text = data.battleName;

            if (selectButton)
            {
                selectButton.onClick.RemoveAllListeners();
                selectButton.onClick.AddListener(() =>
                {
                    _onSelected?.Invoke(_data);
                });
            }
        }

        /// <summary>
        /// Updates the selection highlight based on the current selected mode.
        /// </summary>
        public void RefreshSelection(PvpModeData currentSelectedMode)
        {
            if (selectedOverlay)
                selectedOverlay.gameObject.SetActive(currentSelectedMode == _data);
        }
    }
}
