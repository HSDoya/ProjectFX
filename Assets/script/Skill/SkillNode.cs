using UnityEngine;
using UnityEngine.UI;
using TMPro;

public enum NodeState { Locked, ReadyToUnlock, Unlocked }

public class SkillNode : MonoBehaviour
{
    public int X { get; private set; }
    public int Y { get; private set; }
    public NodeState State { get; private set; }
    public SkillData Data { get; private set; }

    [SerializeField] private Image nodeImage;
    [SerializeField] private Button nodeButton;
    // 프리팹에 아직 이름 표시용 텍스트 자식이 없다면 비워둬도 정상 동작함(이름만 안 보임)
    [SerializeField] private TextMeshProUGUI nameLabel;

    [Tooltip("스킬 아이콘을 그릴 Image. 비워두면 런타임에 자식으로 만든다.")]
    [SerializeField] private Image iconImage;

    [Tooltip("노드 테두리에서 아이콘까지의 여백(픽셀).")]
    [SerializeField] private float iconPadding = 12f;

    private SkillTreeManager manager;

    // 노드 초기화 (data가 null이면 스킬 없는 허브/시작 노드로 취급)
    public void Initialize(int x, int y, SkillTreeManager treeManager, SkillData data)
    {
        X = x;
        Y = y;
        manager = treeManager;
        Data = data;
        nodeButton.onClick.AddListener(OnNodeClicked);

        if (nameLabel != null)
            nameLabel.text = data != null ? data.displayName : "";

        EnsureIconImage();
        if (iconImage != null)
        {
            // 아이콘이 없는 스킬은 Image 자체를 꺼둔다. 빈 Image를 켜두면
            // 흰 사각형이 노드를 덮어 카테고리 색이 안 보인다.
            iconImage.sprite = data != null ? data.icon : null;
            iconImage.enabled = iconImage.sprite != null;
        }

        SetState(NodeState.Locked);
    }

    /// <summary>
    /// 아이콘을 그릴 Image를 확보한다. 프리팹에 꽂혀 있으면 그걸 쓰고, 없으면 자식으로 만든다.
    ///
    /// 프리팹을 고치지 않는 이유: 노드 프리팹은 손으로 만든 자산이라 코드에서 구조를 바꾸면
    /// 다음에 누가 프리팹을 다시 만들 때 조용히 사라진다. 비어 있을 때만 채우면
    /// 나중에 프리팹에 제대로 넣어도 그쪽이 그대로 이긴다.
    /// </summary>
    private void EnsureIconImage()
    {
        if (iconImage != null) return;

        var go = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(transform, false);

        // 노드 전체에 늘리되 여백을 남긴다. 아이콘이 테두리에 닿으면 상태 색이 안 보인다.
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(iconPadding, iconPadding);
        rt.offsetMax = new Vector2(-iconPadding, -iconPadding);

        iconImage = go.GetComponent<Image>();
        iconImage.preserveAspect = true;

        // 클릭은 노드 버튼이 받아야 한다. 아이콘이 레이캐스트를 먹으면 스킬을 찍을 수 없다.
        iconImage.raycastTarget = false;
    }

    // 상태 변경 및 UI 업데이트
    public void SetState(NodeState newState)
    {
        State = newState;
        UpdateVisual();
    }

    private void UpdateVisual()
    {
        switch (State)
        {
            case NodeState.Locked:
                nodeImage.color = new Color(0.3f, 0.3f, 0.3f, 0.5f); // 어두운 반투명
                nodeButton.interactable = false;
                break;
            case NodeState.ReadyToUnlock:
                nodeImage.color = new Color(1f, 1f, 1f, 0.8f); // 밝음 (클릭 가능)
                nodeButton.interactable = true;
                break;
            case NodeState.Unlocked:
                nodeImage.color = manager.GetNodeColor(Data); // 카테고리 색상
                nodeButton.interactable = false;
                break;
        }

        UpdateIconTint();
    }

    /// <summary>
    /// 아이콘도 상태를 따라간다. 배경만 어두워지고 아이콘이 쨍하게 남으면
    /// 잠긴 스킬이 오히려 더 눈에 띈다.
    /// </summary>
    private void UpdateIconTint()
    {
        if (iconImage == null || !iconImage.enabled) return;

        switch (State)
        {
            case NodeState.Locked:
                iconImage.color = new Color(0.35f, 0.35f, 0.35f, 0.65f);
                break;
            case NodeState.ReadyToUnlock:
                iconImage.color = new Color(1f, 1f, 1f, 0.9f);
                break;
            default:
                iconImage.color = Color.white;
                break;
        }
    }

    private void OnNodeClicked()
    {
        if (State == NodeState.ReadyToUnlock)
        {
            manager.TryUnlockNode(this);
        }
    }
}
