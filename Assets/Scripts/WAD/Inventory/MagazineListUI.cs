using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Weapons;

namespace WAD.Inventory.UI
{
    /// <summary>
    /// Lists the magazines of all equipped weapons. One copy of 'lineTemplate'
    /// is created per magazine, so style the template to style every line.
    /// </summary>
    public class MagazineListUI : MonoBehaviour
    {
        [Tooltip("Inactive Text used as the model for every line. Its parent should have a Vertical Layout Group.")]
        public Text lineTemplate;
        [Tooltip("Found automatically if empty.")]
        public PlayerWeaponHolder weaponHolder;

        [Tooltip("{weapon}, {slot}, {caliber}, {current} and {capacity} are replaced.")]
        public string lineFormat = "{weapon} [{slot}]  {caliber}  {current}/{capacity}";
        public string loadedLabel = "Loaded";
        public string reserveLabel = "Reserve";
        public float refreshInterval = 0.25f;

        private readonly List<Text> lines = new List<Text>();
        private readonly List<string> labels = new List<string>();
        private float nextRefresh;

        private void OnEnable() => nextRefresh = 0f;

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + refreshInterval;
            Refresh();
        }

        private void Refresh()
        {
            if (lineTemplate == null) return;
            if (weaponHolder == null) weaponHolder = FindAnyObjectByType<PlayerWeaponHolder>();

            CollectLabels();

            while (lines.Count < labels.Count)
            {
                lines.Add(Instantiate(lineTemplate, lineTemplate.transform.parent));
            }

            for (int i = 0; i < lines.Count; i++)
            {
                bool used = i < labels.Count;
                lines[i].gameObject.SetActive(used);
                if (used) lines[i].text = labels[i];
            }
        }

        private void CollectLabels()
        {
            labels.Clear();
            if (weaponHolder == null || weaponHolder.equippedWeapons == null) return;

            foreach (var weapon in weaponHolder.equippedWeapons)
            {
                if (weapon == null || weapon.weaponData == null) continue;

                string weaponName = weapon.weaponData.displayName;
                if (string.IsNullOrEmpty(weaponName)) weaponName = weapon.gameObject.name;

                if (weapon.loadedMagazine != null) Add(weaponName, loadedLabel, weapon.loadedMagazine);

                if (weapon.reserveMagazines == null) continue;
                for (int i = 0; i < weapon.reserveMagazines.Count; i++)
                {
                    var magazine = weapon.reserveMagazines[i];
                    if (magazine != null) Add(weaponName, $"{reserveLabel} {i + 1}", magazine);
                }
            }
        }

        private void Add(string weaponName, string slot, Magazine magazine)
        {
            var ammo = magazine.magazineType != null && magazine.magazineType.ammoType != null
                ? magazine.magazineType.ammoType
                : magazine.ammoType;

            labels.Add(lineFormat
                .Replace("{weapon}", weaponName)
                .Replace("{slot}", slot)
                .Replace("{caliber}", ammo != null ? ammo.displayName : "?")
                .Replace("{current}", magazine.currentRounds.ToString())
                .Replace("{capacity}", magazine.capacity.ToString()));
        }
    }
}
