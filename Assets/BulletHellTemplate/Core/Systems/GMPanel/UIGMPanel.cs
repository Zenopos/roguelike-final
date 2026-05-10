using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    public class UIGMPanel : MonoBehaviour
    {
        [Header("Panels")]
        public GameObject globalPlayersPanel;
        public GameObject searchPlayersPanel;
        public GameObject eventPanel;
        public GameObject globalMessagePanel;

        [Header("Toggles")]
        public Toggle openGlobalPlayersPanel;
        public Toggle openSearchPlayersPanel;
        public Toggle openEventPanel;
        public Toggle openGlobalMessagePanel;

        [Header("Global Players UI")]
        public Transform itemGMEntryContainer;
        public ItemGMEntry itemGMEntryPrefab;
        public TMP_InputField gmMailTitleInput;
        public TMP_InputField gmMailMessageInput;
        public TMP_InputField gmMailDurationInput;
        public TMP_Dropdown gmMailDurationType;
        public Button sendGmMailButton;
        public Button removeAllGmMailButton;
        public TextMeshProUGUI statusSendGift;

        [Header("Search Players UI")]
        public TMP_InputField playerNickInput;
        public Button searchProfileButton;
        public Transform playerSearchCharacterContainer;
        public GameObject playerProfileObj;
        public Image playerIcon;
        public Image playerFrame;
        public TextMeshProUGUI playerNickname;
        public TextMeshProUGUI playerRanking;
        public TextMeshProUGUI playerId;
        public TextMeshProUGUI playerPresenceStatus;
        public TextMeshProUGUI playerActivity;
        public TextMeshProUGUI playerAccountStatus;
        public TextMeshProUGUI statusPlayerAccountChange;
        public Button openPlayerMailButton;
        public Button banPlayerButton;           
        public Button unbanPlayerButton;                

        [Header("Selected Player Mail UI")]
        public GameObject playerMailPanel;
        public Transform itemGMPlayerEntryContainer;
        public TMP_InputField playerMailTitleInput;
        public TMP_InputField playerMailMessageInput;
        public TMP_InputField playerMailDurationInput;
        public TMP_Dropdown playerMailDurationType;
        public Button sendPlayerMailButton;
        public Button removeAllPlayerMailButton;
        public TextMeshProUGUI statusPlayerMailSend;

        [Header("Map Events UI")]
        public Transform mapEventGMEntryContainer;
        public MapEventGMEntry mapEventGMEntryPrefab;
        public TMP_InputField eventDurationInput;
        public TMP_Dropdown eventDurationType;
        public Button startMapEventButton;
        public Button stopAllMapEventsButton;
        public TextMeshProUGUI statusMapEvent;

        [Header("Global Message UI")]
        public TMP_InputField newTitleMessageInput;
        public TMP_InputField newGlobalMessageInput;
        public TMP_InputField messageDurationInput;
        public TMP_InputField messageEndsInput;
        public TMP_Dropdown messageEndsDurationType;
        public TextMeshProUGUI currentGlobalMessage;
        public Button sendGlobalMessageButton;
        public Button removeGlobalMessageButton;
        public TextMeshProUGUI statusSendGlobalMessage;

        public UnityEvent OnShow;
        public UnityEvent OnHide;

        private void OnEnable()
        {
            OnShow.Invoke();
        }

        private void OnDisable()
        {
            OnHide.Invoke();
        }

    }

    public enum DurationType
    {
        Seconds,
        Minutes,
        Hours,
        Days,
        Months
    }
}