using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MagazineAmmoMenu : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private MagazineInventoryPresenter presenter;
    [SerializeField] private MagazinePackingController packingController;

    [Header("UI")]
    [SerializeField] private RectTransform popupRoot;
    [SerializeField] private RectTransform panel;
    [SerializeField] private Button insertButton;
    [SerializeField] private Button dismissButton;
    [SerializeField] private GameObject choicesRoot;
    [SerializeField] private Transform rowsRoot;
    [SerializeField] private GameObject emptyMessage;
    [SerializeField] private AmmoMenuRow rowPrefab;

    private AmmoMenuRow[] _rows;
    private MagazineItemView _targetView;
    private MagazineItemInstance _target;
    private int _targetIndex = -1;
    private bool _ready;

    private void Awake()
    {
        if (presenter == null ||
            presenter.Inventory == null ||
            packingController == null ||
            popupRoot == null ||
            panel == null ||
            insertButton == null ||
            dismissButton == null ||
            choicesRoot == null ||
            rowsRoot == null ||
            emptyMessage == null ||
            rowPrefab == null)
        {
            ReportMissingReferences();
            enabled = false;
            return;
        }

        MagazineInventory inventory = presenter.Inventory;
        inventory.EnsureInitialized();

        // 현재 인벤토리는 시작 시 배열 크기가 정해집니다.
        // 목록 버튼도 한 번만 만들고 계속 재사용합니다.
        _rows = new AmmoMenuRow[inventory.AmmoStackCount];

        for (int i = 0; i < _rows.Length; i++)
        {
            _rows[i] = Instantiate(rowPrefab, rowsRoot);
            _rows[i].gameObject.SetActive(false);
        }

        insertButton.onClick.AddListener(ShowAmmoChoices);
        dismissButton.onClick.AddListener(Close);

        _ready = true;
        Close();
    }

    public void Open(MagazineItemView targetView, Vector2 screenPosition, Camera eventCamera)
    {
        if (!_ready || !isActiveAndEnabled)
            return;

        Close();

        if (targetView == null || packingController.IsPacking || ItemDrag.CurrrentlyDraggedItem != null)
        {
            return;
        }

        for (int i = 0; i < presenter.BindingCount; i++)
        {
            if (!presenter.TryGetBoundItem(i, out MagazineItemInstance item,out MagazineItemView view, out ItemDrag drag))
            {
                continue;
            }

            if (view != targetView || drag.IsDragging || item.IsReserved || item.IsFull)
            {
                continue;
            }

            _targetView = view;
            _target = item;
            _targetIndex = i;
            break;
        }

        if (_target == null)
            return;

        popupRoot.gameObject.SetActive(true);
        choicesRoot.SetActive(false);
        emptyMessage.SetActive(false);
        insertButton.gameObject.SetActive(true);

        PositionPanel(screenPosition, eventCamera);
    }

    private void PositionPanel(Vector2 screenPosition, Camera eventCamera)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(popupRoot, screenPosition, eventCamera, out Vector2 localPoint))
        {
            Close();
            return;
        }

        // panel은 popupRoot의 직계 자식이며 Pivot=(0,1)입니다.
        Rect bounds = popupRoot.rect;
        Vector2 size = panel.rect.size;

        float maxX = Mathf.Max(bounds.xMin, bounds.xMax - size.x);
        float minY = Mathf.Min(bounds.yMax, bounds.yMin + size.y);

        float x = Mathf.Clamp(localPoint.x, bounds.xMin, maxX);
        float y = Mathf.Clamp(localPoint.y, minY, bounds.yMax);

        panel.localPosition = new Vector3(x, y, 0f);
    }

    private bool IsTargetValid()
    {
        if (presenter == null ||
            packingController == null ||
            packingController.IsPacking ||
            _target == null ||
            _target.IsFull ||
            _target.IsReserved ||
            _targetView == null ||
            !_targetView.isActiveAndEnabled)
        {
            return false;
        }

        return presenter.TryGetBoundItem(_targetIndex, out MagazineItemInstance current, out MagazineItemView view, out ItemDrag drag) &&
               ReferenceEquals(current, _target) &&
               view == _targetView &&
               !drag.IsDragging;
    }

    private void ShowAmmoChoices()
    {
        if (!IsTargetValid())
        {
            Close();
            return;
        }

        HideRows();

        MagazineInventory inventory = presenter.Inventory;
        int visibleCount = 0;

        choicesRoot.SetActive(true);

        for (int i = 0; i < inventory.AmmoStackCount; i++)
        {
            if (!inventory.IsCompatibleAmmoStack(i, _target) ||
                !inventory.TryGetAmmoStack(i, out LooseAmmoStack source) ||
                source.IsReserved)
            {
                continue;
            }

            AmmoMenuRow row = _rows[i];

            // 처음 활성화될 때 Awake가 실행된 후 Bind합니다.
            row.gameObject.SetActive(true);
            row.Bind(this, i, source);
            visibleCount++;
        }

        emptyMessage.SetActive(visibleCount == 0);
    }

    public void SelectAmmo(AmmoMenuRow row)
    {
        if (row == null || !row.isActiveAndEnabled || !IsTargetValid())
        {
            Close();
            return;
        }

        int ammoIndex = row.AmmoIndex;
        MagazineInventory inventory = presenter.Inventory;

        // 메뉴를 연 뒤 데이터가 바뀌었을 가능성까지 검사합니다.
        if (ammoIndex < 0 || 
            ammoIndex >= _rows.Length ||
            _rows[ammoIndex] != row || 
            !inventory.TryGetAmmoStack(ammoIndex, out LooseAmmoStack source) ||
            !ReferenceEquals(source, row.Source) ||
            source.IsReserved ||
            !inventory.IsCompatibleAmmoStack(ammoIndex, _target))
        {
            Close();
            return;
        }

        int magazineIndex = _targetIndex;

        // Close가 선택 정보를 비우므로 인덱스를 먼저 저장합니다.
        Close();

        // 드래그 방식과 동일한 작업을 호출합니다.
        packingController.TryStartPacking(magazineIndex, ammoIndex);
    }

    private void Update()
    {
        if (!_ready || !popupRoot.gameObject.activeSelf)
            return;

        if (Input.GetKeyDown(KeyCode.Escape) ||
            ItemDrag.CurrrentlyDraggedItem != null ||
            !IsTargetValid())
        {
            Close();
        }
    }

    public void Close()
    {
        _target = null;
        _targetView = null;
        _targetIndex = -1;

        HideRows();

        if (popupRoot != null)
            popupRoot.gameObject.SetActive(false);

        // 닫힌 메뉴 버튼에 키보드 선택이 남지 않게 합니다.
        EventSystem eventSystem = EventSystem.current;

        if (eventSystem != null &&
            eventSystem.currentSelectedGameObject != null &&
            popupRoot != null &&
            eventSystem.currentSelectedGameObject.transform.IsChildOf(popupRoot))
        {
            eventSystem.SetSelectedGameObject(null);
        }
    }

    private void HideRows()
    {
        if (_rows == null)
            return;

        for (int i = 0; i < _rows.Length; i++)
        {
            if (_rows[i] != null)
                _rows[i].gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        if (insertButton != null)
            insertButton.onClick.RemoveListener(ShowAmmoChoices);

        if (dismissButton != null)
            dismissButton.onClick.RemoveListener(Close);
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void ReportMissingReferences()
    {
        Debug.LogError(
            "MagazineAmmoMenu의 Inspector 연결을 확인하세요.",
            this);
    }
}