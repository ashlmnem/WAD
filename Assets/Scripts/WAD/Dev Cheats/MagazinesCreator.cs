using Cheats;
using UnityEngine;
using UnityEngine.InputSystem;
using WAD.UI;

namespace WAD.Weapons
{
    public class MagazinesCreator : MonoBehaviour
    {
        private WeaponController weapon;

        [Header("Magazine Data")]
        [Tooltip("Leave empty to automatically use the weapon's default magazine type (weaponData.DefaultMagazineType)")]
        public MagazineTypeSO overrideMagazineType;
        [Tooltip("-1 = full. Otherwise, the exact number of rounds in this cheat magazine.")]
        public int currentRounds = -1;

        void Start()
        {
            if (TryGetComponent<WeaponController>(out WeaponController weapon)) {
                this.weapon = weapon;
            }
            else
            {
                Debug.LogWarning("Cheat Magazine script is connected to non-weapon gameobject", gameObject);
                enabled = false;
            }
        }

        void OnEnable()
        {
            WadInputSystem.Instance.action_cheat_magazine_reference.action.performed += RequestCheatMagazine;
        }
        void OnDisable()
        {
            WadInputSystem.Instance.action_cheat_magazine_reference.action.performed -= RequestCheatMagazine;
        }

        private void RequestCheatMagazine(InputAction.CallbackContext context)
        {
            if (CheatManager.cheats_enabled) CheatMagazine();
            else Debug.Log($"Cheats are disabled, but caught a try to cheat magazine", gameObject);
        }


        public void CheatMagazine()
        {
            if (weapon != null && weapon.isEquipped && weapon.weaponData != null)
            {
                MagazineTypeSO type = overrideMagazineType != null ? overrideMagazineType : weapon.weaponData.DefaultMagazineType;
                if (type == null)
                {
                    Debug.LogWarning($"{gameObject.name}: Neither 'Override Magazine Type' nor a default magazine type is available on the weapon.", gameObject);
                    return;
                }

                var magazine = new Magazine(type, currentRounds);
                weapon.reserveMagazines.Add(magazine);
                Debug.Log($"Added 1 magazine to {gameObject.name}, now {weapon.reserveMagazines.Count} magazines", gameObject);
            }
        }
    }
}

