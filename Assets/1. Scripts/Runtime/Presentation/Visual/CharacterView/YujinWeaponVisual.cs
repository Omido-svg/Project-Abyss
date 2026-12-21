using UnityEngine.Events;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Yujin))]
public sealed class YujinWeaponVisual : MonoBehaviour
{
    [SerializeField] private UnityEvent<int> onWeaponSlotChanged = new();

    private Yujin character;
    private YujinMechanic mechanic;

    private void OnEnable()
    {
        character = GetComponent<Yujin>();
        RefreshBinding();
    }

    private void LateUpdate() => RefreshBinding();

    private void OnDisable()
    {
        if (mechanic != null)
            mechanic.WeaponChanged -= OnWeaponChanged;

        mechanic = null;
    }

    private void RefreshBinding()
    {
        var current = character.YujinMechanic;
        if (current == mechanic)
            return;

        if (mechanic != null)
            mechanic.WeaponChanged -= OnWeaponChanged;

        mechanic = current;
        if (mechanic == null)
            return;

        mechanic.WeaponChanged += OnWeaponChanged;
        ShowWeapon(mechanic.CurrentWeapon);
    }

    private void OnWeaponChanged(YujinWeaponType previous, YujinWeaponType current) => ShowWeapon(current);

    private void ShowWeapon(YujinWeaponType weapon)
    {

        var slot = weapon switch
        {
            YujinWeaponType.Nakil => 1,
            YujinWeaponType.Jeokseol => 2,
            _ => 0
        };

        onWeaponSlotChanged.Invoke(slot);
    }
}

