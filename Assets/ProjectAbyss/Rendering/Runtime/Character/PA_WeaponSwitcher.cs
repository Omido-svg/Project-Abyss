using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Clean 3-weapon switcher for Myeongseong (Baekwoo / Nakil / Jeokseol).
    /// Works in both Edit Mode (Inspector) and Play Mode (keys 1 / 2 / 3) and keeps
    /// Animator stance and CharacterShaderController MPB bindings synchronized.
    /// </summary>
    [ExecuteAlways]
    public sealed class PA_WeaponSwitcher : MonoBehaviour
    {
        public enum WeaponSlot
        {
            Baekwoo = 0,  // 백우 (양손 권총)
            Nakil = 1,    // 낙일 (양손 장검)
            Jeokseol = 2  // 적설 (편곤)
        }

        [Header("Active Weapon (Play Mode Keys: 1=Baekwoo, 2=Nakil, 3=Jeokseol)")]
        [SerializeField] private WeaponSlot activeWeapon = WeaponSlot.Baekwoo;
        [SerializeField] private bool enableNumberKeySwitch = true;

        [Header("Weapon Mesh References (3 Weapons Only)")]
        [SerializeField] private GameObject[] baekwooObjects;
        [SerializeField] private GameObject[] nakilObjects;
        [SerializeField] private GameObject[] jeokseolObjects;

        [Header("Animator State Names per Weapon")]
        [SerializeField] private string baekwooAnimState  = "MS_Idle_Baekwoo";
        [SerializeField] private string nakilAnimState    = "MS_Idle_Nakil";
        [SerializeField] private string jeokseolAnimState = "MS_Idle_Jeokseol";

        private WeaponSlot lastApplied = (WeaponSlot)(-1);
        private Animator cachedAnimator;
        private CharacterShaderController shaderController;

        public WeaponSlot ActiveWeapon
        {
            get => activeWeapon;
            set
            {
                activeWeapon = value;
                ApplyWeapon(force: true);
            }
        }

        public void SetWeaponSlot(int slot)
        {
            if (slot < (int)WeaponSlot.Baekwoo || slot > (int)WeaponSlot.Jeokseol)
                return;

            var weapon = (WeaponSlot)slot;
            if (activeWeapon != weapon)
                ActiveWeapon = weapon;
        }

        public void ConfigureWeapons(GameObject[] baekwoo, GameObject[] nakil, GameObject[] jeokseol, WeaponSlot initial = WeaponSlot.Baekwoo)
        {
            baekwooObjects  = baekwoo;
            nakilObjects    = nakil;
            jeokseolObjects = jeokseol;
            activeWeapon    = initial;
            ApplyWeapon(force: true);
        }

        private void OnEnable()
        {
            cachedAnimator = GetComponentInChildren<Animator>();
            shaderController = GetComponent<CharacterShaderController>();
            ApplyWeapon(force: true);
        }

        private void OnValidate()
        {
            // Defer SetActive to Update() to avoid Unity SendMessage warning during OnValidate
            lastApplied = (WeaponSlot)(-1);
        }

        private void Update()
        {
            if (Application.isPlaying && enableNumberKeySwitch)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) ActiveWeapon = WeaponSlot.Baekwoo;
                else if (Input.GetKeyDown(KeyCode.Alpha2)) ActiveWeapon = WeaponSlot.Nakil;
                else if (Input.GetKeyDown(KeyCode.Alpha3)) ActiveWeapon = WeaponSlot.Jeokseol;
            }

            if (lastApplied != activeWeapon)
            {
                ApplyWeapon(force: false);
            }
        }

        public void ApplyWeapon(bool force)
        {
            if (!force && lastApplied == activeWeapon) return;
            lastApplied = activeWeapon;

            SetGroupActive(baekwooObjects,  activeWeapon == WeaponSlot.Baekwoo);
            SetGroupActive(nakilObjects,    activeWeapon == WeaponSlot.Nakil);
            SetGroupActive(jeokseolObjects, activeWeapon == WeaponSlot.Jeokseol);

            if (Application.isPlaying)
            {
                if (cachedAnimator == null) cachedAnimator = GetComponentInChildren<Animator>();
                if (cachedAnimator != null && cachedAnimator.runtimeAnimatorController != null)
                {
                    string stateName = activeWeapon switch
                    {
                        WeaponSlot.Baekwoo  => baekwooAnimState,
                        WeaponSlot.Nakil    => nakilAnimState,
                        WeaponSlot.Jeokseol => jeokseolAnimState,
                        _ => baekwooAnimState
                    };
                    if (!string.IsNullOrEmpty(stateName))
                    {
                        cachedAnimator.CrossFadeInFixedTime(stateName, 0.15f, 0);
                    }
                }
            }

            if (shaderController == null) shaderController = GetComponent<CharacterShaderController>();
            if (shaderController != null)
            {
                shaderController.RefreshRenderers();
                shaderController.PushProperties();
            }
        }

        private static void SetGroupActive(GameObject[] objs, bool active)
        {
            if (objs == null) return;
            for (int i = 0; i < objs.Length; i++)
            {
                if (objs[i] != null && objs[i].activeSelf != active)
                    objs[i].SetActive(active);
            }
        }
    }
}
