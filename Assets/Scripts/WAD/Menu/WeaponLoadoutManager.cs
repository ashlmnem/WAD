using System.Collections.Generic;
using UnityEngine;
using WAD.Weapons;
using WAD.Weapons.Attachments;

namespace WAD.Menu
{
    [System.Serializable]
    public class AttachmentSelection
    {
        public string railId;
        public AttachmentSO attachment;
    }

    /// <summary>
    /// Persistent storage (DontDestroyOnLoad) for the starting weapon and attachments
    /// selected in the main-menu loadout screen (now by rail ID instead of by
    /// attachment type; see the rail-system rework).
    /// </summary>
    public class WeaponLoadoutManager : MonoBehaviour
    {
        public static WeaponLoadoutManager Instance { get; private set; }

        public WeaponSO selectedWeapon;
        public List<AttachmentSelection> selectedAttachments = new List<AttachmentSelection>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public void SetAttachment(string railId, AttachmentSO attachment)
        {
            var existing = selectedAttachments.Find(a => a.railId == railId);
            if (existing != null) existing.attachment = attachment;
            else selectedAttachments.Add(new AttachmentSelection { railId = railId, attachment = attachment });
        }

        public AttachmentSO GetAttachment(string railId)
        {
            return selectedAttachments.Find(a => a.railId == railId)?.attachment;
        }

        /// <summary> Applies the saved selection to a freshly equipped weapon. </summary>
        public void ApplyTo(WeaponAttachmentManager manager)
        {
            if (manager == null) return;
            foreach (var sel in selectedAttachments)
            {
                if (sel.attachment != null) manager.EquipAttachment(sel.railId, sel.attachment);
            }
        }
    }
}