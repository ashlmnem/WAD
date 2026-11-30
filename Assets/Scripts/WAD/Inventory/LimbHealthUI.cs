using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WAD.Combat;
using WAD.Player;
using WAD.Weapons;

namespace WAD.Inventory
{
    /// <summary>
    /// Zeigt pro Koerperteil (Head, Thorax, Armen, Beine) einen Lebensbalken im
    /// Inventar-Panel an (Punkt 10: "Inventar zeigt ausgeruestete Waffen UND
    /// Gliedmassen-Gesundheit"). Liest den Zustand aus LimbHealthSystem des
    /// Spielers (PlayerHealth.limbHealthSystem) und aktualisiert sich bei jedem
    /// Treffer/Heilen. Das Panel wird prozedural im Canvas aufgebaut, damit es
    /// ohne manuelle Prefab-Verdrahtung sofort funktioniert.
    /// </summary>
    public class LimbHealthUI : MonoBehaviour
    {
        public Transform contentParent;
        public GameObject rowPrefab;

        [Header("Manuelle Verdrahtung (optional)")]
        [Tooltip("Wenn 6 Text-Elemente zugewiesen sind (Kopf, Brustkorb, linker Arm, rechter Arm, linkes Bein, rechtes Bein), werden DIESE an ihrer Stelle im Editor verwendet und NICHT prozedural positioniert. Leer = automatisch erzeugte Zeilen.")]
        public List<Text> manualLimbTexts = new List<Text>();
        [Tooltip("Optional eigene Text-Elemente fuer die Magazin-Anzeige. Leer = prozedural, passend zur Anzahl der Waffen/Magazine.")]
        public List<Text> manualMagazineTexts = new List<Text>();

        [Header("Schrift")]
        public Font overrideFont;
        [Tooltip("Leer = Unity-Builtin (LegacyRuntime).")]
        public int labelFontSize = 16;
        public TextAnchor labelAlignment = TextAnchor.UpperLeft;

        [Header("Layout (nur bei automatisch erzeugten Zeilen)")]
        public float rowHeight = 26f;
        public float firstRowTopOffset = -14f;
        public float rowSpacing = 28f;

        [Header("Farben")]
        public Color healthyColor = Color.white;
        public Color warnColor = new Color(1f, 0.8f, 0.2f);
        public Color lowColor = new Color(1f, 0.4f, 0.2f);
        public Color destroyedColor = new Color(0.8f, 0.15f, 0.1f);
        public float warnThreshold = 0.5f;
        public float lowThreshold = 0.25f;

        [Header("Beschriftung")]
        public string destroyedSuffix = " (zerstört)";
        [Tooltip("Label-Format. {name} und {percent} werden ersetzt. Beispiel: \"{name}: {percent}%\"")]
        public string labelFormat = "{name}: {percent}%";
        [Tooltip("Optional eigene Namen pro Koerperteil, in Reihenfolge Head..Rechtes Bein. Leer = deutscher Standard.")]
        public string[] limbCustomNames = new string[0];

        [Header("Magazine-Anzeige")]
        [Tooltip("Zusaetzlich die Magazine der ausgeruesteten Waffen anzeigen (Kaliber + geladene Patronen).")]
        public bool showMagazines = true;
        [Tooltip("Magazin-Zeilen-Format. {weapon}, {caliber}, {current}, {capacity} werden ersetzt.")]
        public string magazineLabelFormat = "{weapon} ({caliber}): {current}/{capacity}";
        [Tooltip("Optional: der PlayerWeaponHolder des Spielers (wird sonst automatisch gefunden).")]
        public WAD.Weapons.PlayerWeaponHolder weaponHolder;
        [Tooltip("Optional: der InventoryManager (wird sonst automatisch gefunden).")]
        public InventoryManager inventoryManager;

        private const string RowName = "LimbRow";
        private const string MagRowName = "MagRow";

        private readonly List<RectTransform> spawnedRows = new List<RectTransform>();
        private readonly List<RectTransform> spawnedMagRows = new List<RectTransform>();
        private LimbHealthSystem limbSystem;
        private Transform rootParent;
        private bool built;
        private int lastAmmoSignature = -1;

        private void Start()
        {
            if (contentParent != null) rootParent = contentParent;
            else
            {
                // Kein Content-Parent vorgegeben: erstes Canvas nutzen und unter
                // der (oberen) linken Ecke einfuegen, um dem Inventar nicht im Weg zu sein.
                var canvas = FindAnyObjectByType<Canvas>();
                if (canvas != null) { contentParent = canvas.transform; rootParent = canvas.transform; }
            }

            var playerHealth = FindFirstObjectByType<PlayerHealth>();
            if (playerHealth != null) limbSystem = playerHealth.limbHealthSystem;
            limbSystem ??= FindFirstObjectByType<LimbHealthSystem>();

            if (limbSystem != null)
            {
                limbSystem.OnLimbDamaged += OnLimbDamaged;
                limbSystem.OnLimbDestroyed += OnLimbChanged;
                limbSystem.OnHealed += OnHealed;
            }

            // Magazine-Quelle aufloesen.
            if (weaponHolder == null)
            {
                var inv = FindFirstObjectByType<InventoryManager>();
                if (inv != null) weaponHolder = inv.weaponHolder;
            }
            weaponHolder ??= FindFirstObjectByType<PlayerWeaponHolder>();
            if (inventoryManager == null) inventoryManager = FindFirstObjectByType<InventoryManager>();
            if (inventoryManager != null) inventoryManager.OnInventoryChanged += OnLimbChangedAmmo;

            BuildIfNeeded();
            Refresh();
        }

        private void OnDestroy()
        {
            if (limbSystem != null)
            {
                limbSystem.OnLimbDamaged -= OnLimbDamaged;
                limbSystem.OnLimbDestroyed -= OnLimbChanged;
                limbSystem.OnHealed -= OnHealed;
            }
            if (inventoryManager != null) inventoryManager.OnInventoryChanged -= OnLimbChangedAmmo;
        }

        private void OnLimbDamaged(LimbType _, float __) => Refresh();
        private void OnLimbChanged(LimbType _) => Refresh();
        private void OnHealed(float _) => Refresh();
        private void OnLimbChangedAmmo() => RefreshMagazineRows();

        private void BuildIfNeeded()
        {
            if (built || rootParent == null) return;

            var limbs = new List<LimbType>
            {
                LimbType.Head, LimbType.Thorax,
                LimbType.LeftArm, LimbType.RightArm,
                LimbType.LeftLeg, LimbType.RightLeg
            };

            foreach (var limb in limbs)
            {
                RectTransform row = null;

                // Manuell platzierte Text-Elemente: DIESE Zeile steht genau dort, wo
                // der Benutzer sie im Editor hingelegt hat - nichts wird (um)positioniert.
                int idx = (int)limb;
                if (manualLimbTexts != null && idx < manualLimbTexts.Count && manualLimbTexts[idx] != null)
                {
                    row = (RectTransform)manualLimbTexts[idx].transform;
                }
                else if (rowPrefab != null)
                {
                    var go = Instantiate(rowPrefab, rootParent);
                    row = (RectTransform)go.transform;
                }
                else
                {
                    row = CreateRow(limb);
                }

                if (row == null) continue;
                row.name = $"{RowName}_{limb}";
                spawnedRows.Add(row);
            }

            if (showMagazines) BuildMagazineRows();

            built = true;
        }

        private void BuildMagazineRows()
        {
            foreach (var row in spawnedMagRows) if (row != null) Destroy(row.gameObject);
            spawnedMagRows.Clear();

            var labels = CollectMagazineLabels();

            // Manuelle Magazine-Textfelder verwenden, wenn zugewiesen - der Spieler
            // positioniert sie selbst; unbenutzte Felder werden ausgeblendet.
            if (manualMagazineTexts != null && manualMagazineTexts.Count > 0)
            {
                for (int i = 0; i < manualMagazineTexts.Count; i++)
                {
                    var t = manualMagazineTexts[i];
                    if (t == null) continue;
                    t.gameObject.SetActive(i < labels.Count);
                    if (i >= labels.Count) continue;
                    var rt = (RectTransform)t.transform;
                    rt.name = $"{MagRowName}_{i}";
                    spawnedMagRows.Add(rt);
                }
                return;
            }

            int offset = spawnedRows.Count; // Magazine kommen unterhalb der Gliedmassen-Zeilen.
            for (int i = 0; i < labels.Count; i++)
            {
                string name = $"Mag{offset + i}";
                RectTransform row = CreateTextRow(name, firstRowTopOffset - (offset + i) * rowSpacing);
                if (row == null) continue;
                row.name = $"{MagRowName}_{name}";
                spawnedMagRows.Add(row);
            }
        }

        private RectTransform CreateTextRow(string objectName, float yOffset)
        {
            var go = new GameObject(objectName, typeof(RectTransform), typeof(Text));
            var rt = (RectTransform)go.transform;
            if (rootParent != null) rt.SetParent(rootParent, false);

            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, rowHeight);
            rt.anchoredPosition = new Vector2(0f, yOffset);

            Font font = overrideFont != null ? overrideFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = labelFontSize;
            text.alignment = labelAlignment;
            text.color = healthyColor;
            text.text = "";
            return rt;
        }

        private List<string> CollectMagazineLabels()
        {
            var labels = new List<string>();
            if (weaponHolder == null || weaponHolder.equippedWeapons == null) return labels;

            foreach (var weapon in weaponHolder.equippedWeapons)
            {
                if (weapon == null || weapon.weaponData == null) continue;
                string wname = weapon.weaponData.displayName;
                if (string.IsNullOrEmpty(wname)) wname = weapon.gameObject.name;

                if (weapon.loadedMagazine != null)
                    labels.Add(FormatMagazine(wname, weapon.loadedMagazine, "Geladen"));
                if (weapon.reserveMagazines != null)
                    for (int i = 0; i < weapon.reserveMagazines.Count; i++)
                        labels.Add(FormatMagazine(wname, weapon.reserveMagazines[i], $"Reserve {i + 1}"));
            }
            return labels;
        }

        private string FormatMagazine(string weaponName, WAD.Weapons.Magazine mag, string slot)
        {
            string caliber = mag != null && mag.magazineType != null && mag.magazineType.ammoType != null
                ? mag.magazineType.ammoType.displayName
                : (mag != null && mag.ammoType != null ? mag.ammoType.displayName : "?");
            int cur = mag != null ? mag.currentRounds : 0;
            int cap = mag != null ? mag.capacity : 0;
            string fmt = string.IsNullOrEmpty(magazineLabelFormat) ? "{weapon} ({caliber}): {current}/{capacity}" : magazineLabelFormat;
            return fmt.Replace("{weapon}", $"{weaponName} [{slot}]")
                     .Replace("{caliber}", caliber)
                     .Replace("{current}", cur.ToString())
                     .Replace("{capacity}", cap.ToString());
        }

        private int AmmoSignature()
        {
            if (weaponHolder == null || weaponHolder.equippedWeapons == null) return 0;
            unchecked
            {
                int sig = 17;
                foreach (var weapon in weaponHolder.equippedWeapons)
                {
                    if (weapon == null || weapon.weaponData == null) continue;
                    sig = sig * 31 + weapon.loadedMagazine?.currentRounds ?? 0;
                    if (weapon.reserveMagazines != null)
                        foreach (var m in weapon.reserveMagazines)
                            sig = sig * 31 + (m != null ? m.currentRounds : 0);
                }
                return sig;
            }
        }

        private void RefreshMagazineRows()
        {
            if (!showMagazines || built == false) return;
            int sig = AmmoSignature();
            if (sig == lastAmmoSignature && spawnedMagRows.Count > 0) return;
            lastAmmoSignature = sig;

            var labels = CollectMagazineLabels();
            if (labels.Count != spawnedMagRows.Count) BuildMagazineRows();

            for (int i = 0; i < spawnedMagRows.Count && i < labels.Count; i++)
            {
                var row = spawnedMagRows[i];
                if (row == null) continue;
                var text = row.GetComponentInChildren<Text>(true);
                if (text == null) continue;
                text.text = labels[i];
                text.color = warnColor;
            }
        }

        private RectTransform CreateRow(LimbType limb)
        {
            // Nur als Fallback, wenn kein rowPrefab zugewiesen ist: einfache
            // Textzeile "Brustkorb: 85%" - ausreichend, sofort nutzbar.
            var go = new GameObject("LimbRow", typeof(RectTransform), typeof(Text));
            var rt = (RectTransform)go.transform;
            if (rootParent != null) rt.SetParent(rootParent, false);

            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(0f, rowHeight);
            rt.anchoredPosition = new Vector2(0f, firstRowTopOffset - spawnedRows.Count * rowSpacing);

            Font font = overrideFont != null ? overrideFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = labelFontSize;
            text.alignment = labelAlignment;
            text.color = healthyColor;
            text.text = Combine(limb, 1f);
            return rt;
        }

        private string Combine(LimbType limb, float percent)
        {
            int rounded = Mathf.RoundToInt(percent * 100f);
            string name = LimbDisplayName(limb);
            string format = string.IsNullOrEmpty(labelFormat) ? "{name}: {percent}%" : labelFormat;
            return format.Replace("{name}", name).Replace("{percent}", rounded.ToString());
        }

        private string LimbDisplayName(LimbType limb)
        {
            int idx = (int)limb;
            if (limbCustomNames != null && idx >= 0 && idx < limbCustomNames.Length && !string.IsNullOrEmpty(limbCustomNames[idx]))
                return limbCustomNames[idx];

            switch (limb)
            {
                case LimbType.Head: return "Kopf";
                case LimbType.Thorax: return "Brustkorb";
                case LimbType.LeftArm: return "Linker Arm";
                case LimbType.RightArm: return "Rechter Arm";
                case LimbType.LeftLeg: return "Linkes Bein";
                case LimbType.RightLeg: return "Rechtes Bein";
                default: return limb.ToString();
            }
        }

        private void Refresh()
        {
            if (limbSystem == null) return;

            foreach (var rowRT in spawnedRows)
            {
                if (rowRT == null) continue;
                string limbName = rowRT.name;
                LimbType? limb = ParseLimbFromName(limbName);
                if (limb == null) continue;

                float percent = limbSystem.GetLimbHealthPercent(limb.Value);
                bool destroyed = limbSystem.IsLimbDestroyed(limb.Value);

                var text = rowRT.GetComponentInChildren<Text>(true);
                if (text == null) continue;

                text.text = Combine(limb.Value, percent)
                            + (destroyed ? destroyedSuffix : "");
                text.color = destroyed ? destroyedColor
                    : percent > warnThreshold ? healthyColor
                    : percent > lowThreshold ? warnColor
                    : lowColor;
            }

            RefreshMagazineRows();
        }

        private static LimbType? ParseLimbFromName(string name)
        {
            foreach (LimbType t in System.Enum.GetValues(typeof(LimbType)))
            {
                if (name.EndsWith($"_{t}")) return t;
            }
            return null;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (limbSystem == null) limbSystem = FindFirstObjectByType<LimbHealthSystem>();
        }

        [ContextMenu("Zeilen neu aufbauen")]
        public void RebuildUI()
        {
            built = false;
            foreach (var row in spawnedRows) if (row != null) DestroyImmediate(row);
            spawnedRows.Clear();
            BuildIfNeeded();
            Refresh();
        }
#endif
    }
}