using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    public class MapEventGMEntry : MonoBehaviour
    {
        public TextMeshProUGUI eventMapName;
        public Image mapPreview;
        public Image selected;
        public Button selectMapButton;

        private MapInfoData _mapData;
        private Action<MapEventGMEntry> _onSelected;

        public MapInfoData Data => _mapData;

        public void Setup(MapInfoData mapInfo, Action<MapEventGMEntry> onSelected)
        {
            _mapData = mapInfo;
            _onSelected = onSelected;

            if (eventMapName)
                eventMapName.text = string.IsNullOrWhiteSpace(mapInfo.mapName) ? mapInfo.scene : mapInfo.mapName;

            if (mapPreview)
                mapPreview.sprite = mapInfo.mapPreviewImage;

            SetSelected(false);

            if (selectMapButton)
            {
                selectMapButton.onClick.RemoveAllListeners();
                selectMapButton.onClick.AddListener(OnClickSelect);
            }
        }

        public void OnClickSelect()
        {
            _onSelected?.Invoke(this);
        }

        public void SetSelected(bool on)
        {
            if (selected) selected.gameObject.SetActive(on);
        }
    }
}
