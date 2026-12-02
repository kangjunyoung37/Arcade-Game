using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class AmmoSubmenuTrigger :
    MonoBehaviour,
    IPointerEnterHandler
{
    [SerializeField] private MagazineAmmoMenu menu;

    private Button _button;

    private void Awake()
    {
        _button = GetComponent<Button>();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!isActiveAndEnabled ||
            menu == null ||
            _button == null ||
            !_button.IsInteractable())
        {
            return;
        }

        menu.ShowAmmoChoices();
    }
}