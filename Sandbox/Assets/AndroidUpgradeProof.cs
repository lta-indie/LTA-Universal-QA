using System;
using UnityEngine;
using UnityEngine.UI;

namespace LTA.UniversalQA.Sandbox
{
    [RequireComponent(typeof(Text))]
    public sealed class AndroidUpgradeProof : MonoBehaviour
    {
        const string SaveKey = "lta_sandbox_android_upgrade";

        void Start()
        {
            var token = PlayerPrefs.GetString(SaveKey);
            var label = GetComponent<Text>();
            if (Application.version == "1.0.0")
            {
                if (string.IsNullOrEmpty(token))
                {
                    token = Guid.NewGuid().ToString("N");
                    PlayerPrefs.SetString(SaveKey, token);
                    PlayerPrefs.Save();
                }
                label.text = "Sandbox v1\nSave created";
                Debug.Log("LTA_SANDBOX_UPGRADE_SEEDED " + token);
                return;
            }

            if (Guid.TryParseExact(token, "N", out _))
            {
                label.text = "Sandbox v2\nSave retained";
                Debug.Log("LTA_SANDBOX_UPGRADE_RETAINED " + token);
            }
            else
            {
                label.text = "Sandbox v2\nSave missing";
                Debug.Log("LTA_SANDBOX_UPGRADE_MISSING");
            }
        }
    }
}
