using System.Collections.Generic;
using UnityEngine;

namespace WAD.Weapons
{
    /// <summary>
    /// Central catalog of all magazine types in the game, grouped by caliber.
    /// Used by loot spawners and the inspect window (V).
    ///
    /// To add a new magazine: create a MagazineTypeSO asset and
    /// drag it into this list. It then becomes catalog, loot, and UI
    /// content automatically. No code is needed.
    ///
    /// Create it in the Editor via: Assets > Create > WAD > Magazine Catalog
    /// </summary>
    [CreateAssetMenu(fileName = "MagazineCatalog", menuName = "WAD/Magazine Catalog")]
    public class MagazineCatalogSO : ScriptableObject
    {
        [Tooltip("Alle Magazin-Typen im Spiel. Kaliber wird aus dem AmmoTypeSO des jeweiligen Magazins gelesen.")]
        public List<MagazineTypeSO> allMagazineTypes = new List<MagazineTypeSO>();

        /// <summary>
        /// Most recently loaded catalog. ScriptableObjects are not
        /// scene objects, so they cannot be found with FindFirstObjectByType.
        /// This reference lets systems such as the loot spawner access it
        /// without manual wiring.
        /// </summary>
        public static MagazineCatalogSO Instance { get; private set; }

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary> All magazines that fit this caliber. </summary>
        public List<MagazineTypeSO> GetMagazinesForCaliber(AmmoTypeSO ammoType)
        {
            var result = new List<MagazineTypeSO>();
            if (ammoType == null) return result;

            foreach (var mag in allMagazineTypes)
            {
                if (mag != null && mag.ammoType == ammoType) result.Add(mag);
            }
            return result;
        }

        /// <summary> All magazines this weapon can load (all weapon calibers). </summary>
        public List<MagazineTypeSO> GetMagazinesForWeapon(WeaponSO weapon)
        {
            var result = new List<MagazineTypeSO>();
            if (weapon == null) return result;

            foreach (var mag in allMagazineTypes)
            {
                if (mag != null && weapon.AcceptsMagazine(mag) && !result.Contains(mag)) result.Add(mag);
            }
            return result;
        }

        /// <summary> All magazines of a broad class (for example, drum magazines only). </summary>
        public List<MagazineTypeSO> GetMagazinesOfClass(MagazineClass magazineClass)
        {
            var result = new List<MagazineTypeSO>();
            foreach (var mag in allMagazineTypes)
            {
                if (mag != null && mag.magazineClass == magazineClass) result.Add(mag);
            }
            return result;
        }

        /// <summary> All calibers present in the catalog (for filter dropdowns). </summary>
        public List<AmmoTypeSO> GetAllCalibers()
        {
            var result = new List<AmmoTypeSO>();
            foreach (var mag in allMagazineTypes)
            {
                if (mag != null && mag.ammoType != null && !result.Contains(mag.ammoType)) result.Add(mag.ammoType);
            }
            return result;
        }

        /// <summary> Random magazine, optionally restricted to a caliber (for loot). </summary>
        public MagazineTypeSO GetRandomMagazine(AmmoTypeSO ammoTypeFilter = null, MagazineClass? classFilter = null)
        {
            var pool = new List<MagazineTypeSO>();
            foreach (var mag in allMagazineTypes)
            {
                if (mag == null) continue;
                if (ammoTypeFilter != null && mag.ammoType != ammoTypeFilter) continue;
                if (classFilter.HasValue && mag.magazineClass != classFilter.Value) continue;
                pool.Add(mag);
            }

            if (pool.Count == 0) return null;
            return pool[Random.Range(0, pool.Count)];
        }
    }
}
