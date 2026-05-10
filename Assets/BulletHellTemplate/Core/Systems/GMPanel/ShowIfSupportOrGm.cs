using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace BulletHellTemplate
{
    /// <summary>
    /// Enables the attached GameObject only if the current user is Support or GM.
    /// Reads accountType from /auth/me (0=player, 1=support, 2=admin).
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class ShowIfSupportOrGm : MonoBehaviour
    {
        [Tooltip("Optional fallback: keep hidden if the check fails.")]
        public bool hideOnError = true;

        private async void OnEnable()
        {
            bool allowed = await BackendManager.Service.IsSupportOrGmAsync();
            gameObject.SetActive(allowed || !hideOnError);
        }
    }
}
