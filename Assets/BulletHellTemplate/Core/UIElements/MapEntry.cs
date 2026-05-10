using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System;

namespace BulletHellTemplate
{
    public class MapEntry : MonoBehaviour
    {
        [Header("UI Elements")]
        public Image needCurrencyIcon;
        public TextMeshProUGUI needCurrencyValue;
        [Tooltip("GameObject for standard map display")]
        public GameObject normalMap;
        [Tooltip("GameObject for currency-required map display")]
        public GameObject needCurrencyMap;

        [Header("Visual Elements")]
        [Tooltip("Preview image of the map")]
        public Image mapPreviewImage;
        [Tooltip("Locked state overlay image")]
        public Image lockedMapImage;
        [Tooltip("Text component for map name")]
        public TextMeshProUGUI mapNameText;
        [Tooltip("Text component for map description")]
        public TextMeshProUGUI mapDescriptionText;
        [Tooltip("Text component for difficulty rating")]
        public TextMeshProUGUI mapDifficultyText;
        [Tooltip("Interaction button for map selection")]
        public Button mapSelectButton;

        [Header("Visual States")]
        [Tooltip("Color when map is unlocked")]
        public Color unlockedColor = Color.white;
        [Tooltip("Color when map is locked")]
        public Color lockedColor = Color.gray;

        private MapInfoData _mapData;

        public void Setup(MapInfoData mapData, string _mapName, string _mapDescription, string difficulty, bool isUnlocked)
        {
            _mapData = mapData;
            if (_mapData == null)
            {
                Debug.LogError("[MapEntry] Setup mapData == null");
                return;
            }

            if (mapNameText) mapNameText.text = _mapName ?? "";
            if (mapDescriptionText) mapDescriptionText.text = _mapDescription ?? "";
            if (mapDifficultyText) mapDifficultyText.text = $"{difficulty} {_mapData.difficultyRating}/5";

            if (mapPreviewImage) mapPreviewImage.sprite = _mapData.mapPreviewImage;

            if (_mapData.isNeedCurrency)
            {
                var hasCurrency = _mapData.currency != null;

                if (needCurrencyIcon && hasCurrency && MonetizationManager.Singleton != null)
                {
                    try
                    {
                        needCurrencyIcon.sprite = MonetizationManager.Singleton.GetCurrencyIcon(_mapData.currency.coinID);
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"[MapEntry] fail to get currency icon: {e.Message}");
                    }
                }
                else
                {
                    if (MonetizationManager.Singleton == null) Debug.LogWarning("[MapEntry] MonetizationManager.Singleton is null.");
                }

                if (needCurrencyValue)
                    needCurrencyValue.text = _mapData.amount.ToString();
            }

            if (normalMap) normalMap.SetActive(!_mapData.isNeedCurrency);
            if (needCurrencyMap) needCurrencyMap.SetActive(_mapData.isNeedCurrency);

            if (mapSelectButton) mapSelectButton.interactable = isUnlocked;

            if (mapPreviewImage) mapPreviewImage.color = isUnlocked ? unlockedColor : lockedColor;            

            if (lockedMapImage) lockedMapImage.gameObject.SetActive(!isUnlocked);
            
        }

        public void OnMapSelected()
        {
            if (!CheckMapAccess()) return;

            if (GameManager.Singleton != null)
            {
                GameManager.Singleton.StartGame(_mapData.mapId);
            }
        }

        private bool CheckMapAccess()
        {
            if (_mapData.isNeedCurrency)
            {
                int currentBalance = MonetizationManager.GetCurrency(_mapData.currency.coinID);
                if (currentBalance < _mapData.amount)
                {
                    StartCoroutine(UIMapsMenu.Singleton.ShowErrorMessage(1f));
                    return false;
                }

                int newBalance = currentBalance - _mapData.amount;
                MonetizationManager.SetCurrency(_mapData.currency.coinID, newBalance);
            }
            return true;
        }
    }
}