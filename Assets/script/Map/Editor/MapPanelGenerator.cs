using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// 탭 창에 Map 탭을 넣는다.
//
// 지도는 실제 지형을 그린 텍스처 한 장이다. 예전처럼 칸마다 버튼과 글자를 두지 않는다
// (격자가 커지면 오브젝트가 그만큼 늘고, 이미지 위에 겹치면 지형이 가려진다).
// 클릭은 MapClickRelay가 좌표로 환산해 넘긴다.
//
// "게임 UI 전체 생성"을 다시 돌리지 않는 것이 요점이다. 전체 생성은 모든 UI의 fileID를
// 새로 발급해서 씬 diff가 수백 줄로 불어나고, 손으로 맞춰둔 참조가 끊긴다.
public static class MapPanelGenerator
{
    private const string TabLabel = "Map";

    private static readonly Color PanelColor = new Color(0.16f, 0.16f, 0.18f);
    private static readonly Color LabelColor = new Color(0.92f, 0.9f, 0.84f);
    private static readonly Color SubColor = new Color(0.62f, 0.62f, 0.6f);
    private static readonly Color DimColor = new Color(0.05f, 0.05f, 0.06f, 0.94f);
    private static readonly Color BoxColor = new Color(0.2f, 0.2f, 0.23f);
    private static readonly Color BuyColor = new Color(0.3f, 0.45f, 0.55f);
    private static readonly Color GuideColor = new Color(0.42f, 0.38f, 0.22f);
    private static readonly Color SideColor = new Color(0.21f, 0.21f, 0.24f);

    // 콘텐츠 영역은 1360 x 758(창 1360x810 - 탭바 52)이다.
    private const float MapSize = 600f;

    [MenuItem("Tools/UI 다시 만들기/지도 탭만", false, 26)]
    public static void FillMapTab()
    {
        var window = UnityEngine.Object.FindFirstObjectByType<MenuWindow>(FindObjectsInactive.Include);
        if (window == null)
        {
            Debug.LogError("[MapPanelGenerator] 씬에 MenuWindow가 없습니다. " +
                           "Tools/게임 UI 전체 생성(Main)을 먼저 실행하세요.");
            return;
        }

        if (window.windowRoot == null)
        {
            Debug.LogError("[MapPanelGenerator] MenuWindow의 windowRoot가 비어 있습니다.");
            return;
        }

        var content = window.windowRoot.transform.Find("Content") as RectTransform;
        var tabBar = window.windowRoot.transform.Find("TabBar") as RectTransform;
        if (content == null || tabBar == null)
        {
            Debug.LogError("[MapPanelGenerator] 창 안에서 Content 또는 TabBar를 찾지 못했습니다.");
            return;
        }

        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Fill Map Tab");

        int index = window.tabs.FindIndex(t => t != null && t.label == TabLabel);

        // 이미 있으면 내용만 새로 만든다. 탭 버튼은 그대로 두어 순서가 바뀌지 않게 한다.
        if (index >= 0 && window.tabs[index].content != null)
            Undo.DestroyObjectImmediate(window.tabs[index].content);

        GameObject panel = Build(content);
        Undo.RegisterCreatedObjectUndo(panel, "Create MapPanel");
        panel.SetActive(false); // 창은 닫힌 상태로 시작한다

        if (index >= 0) window.tabs[index].content = panel;
        else window.tabs.Add(MenuWindowGenerator.MakeTab(tabBar, TabLabel, panel));

        EditorUtility.SetDirty(window);
        EditorSceneManager.MarkSceneDirty(window.gameObject.scene);
        Undo.CollapseUndoOperations(undoGroup);

        Debug.Log($"<color=green>성공!</color> Map 탭을 {(index >= 0 ? "다시 만들었습니다" : "추가했습니다")}.\n" +
                  "M키로 열립니다. 확인했으면 씬을 저장하세요. (되돌리려면 Ctrl+Z)");
    }

    // ───────────────────────── 패널 조립 ─────────────────────────

    public static GameObject Build(RectTransform parent)
    {
        var panel = EditorUIBuilder.CreateChildRect("MapPanel", parent);
        EditorUIBuilder.StretchFull(panel);
        panel.gameObject.AddComponent<Image>().color = PanelColor;

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(40, 40, 20, 20);
        layout.spacing = 10;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        var ui = panel.gameObject.AddComponent<MapPanelUI>();

        var title = EditorUIBuilder.CreateChildText("Title", panel, "World Map", 24, LabelColor,
                                                     TextAlignmentOptions.MidlineLeft);
        title.fontStyle = FontStyles.Bold;
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;

        BuildBody(panel, ui);

        var status = EditorUIBuilder.CreateChildText("Status", panel, string.Empty, 17, SubColor,
                                                      TextAlignmentOptions.MidlineLeft);
        status.gameObject.AddComponent<LayoutElement>().preferredHeight = 26;
        ui.statusText = status;

        var hint = EditorUIBuilder.CreateChildText("Hint", panel,
            "Click an island to select it. Only islands next to your land can be bought.", 14,
            new Color(0.45f, 0.45f, 0.45f), TextAlignmentOptions.MidlineLeft);
        hint.gameObject.AddComponent<LayoutElement>().preferredHeight = 20;

        BuildConfirm(panel, ui);

        return panel.gameObject;
    }

    /// <summary>지도(왼쪽) + 선택 정보(오른쪽).</summary>
    private static void BuildBody(RectTransform parent, MapPanelUI ui)
    {
        var body = EditorUIBuilder.CreateChildRect("Body", parent);
        body.gameObject.AddComponent<LayoutElement>().preferredHeight = MapSize;

        var row = body.gameObject.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 24;
        row.childAlignment = TextAnchor.UpperLeft;
        row.childControlWidth = true;
        row.childControlHeight = true;
        row.childForceExpandWidth = false;
        row.childForceExpandHeight = true;

        // ── 지도 ──
        var mapRect = EditorUIBuilder.CreateChildRect("Map", body);
        var mapElement = mapRect.gameObject.AddComponent<LayoutElement>();
        mapElement.preferredWidth = MapSize;
        mapElement.flexibleWidth = 0;

        var raw = mapRect.gameObject.AddComponent<RawImage>();
        raw.color = Color.white;

        var relay = mapRect.gameObject.AddComponent<MapClickRelay>();
        relay.panel = ui;
        ui.mapImage = raw;

        // 선택 테두리와 플레이어 점은 지도의 자식이어야 좌표 계산이 맞는다.
        ui.selectionBox = MakeOutline("SelectionBox", mapRect, new Color(1f, 0.85f, 0.3f, 0.85f));
        ui.playerMarker = MakeDot("PlayerMarker", mapRect, new Color(1f, 0.3f, 0.3f), 12f);

        // ── 선택 정보 ──
        var side = EditorUIBuilder.CreateChildRect("Selection", body);
        side.gameObject.AddComponent<Image>().color = SideColor;
        side.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

        var sideLayout = side.gameObject.AddComponent<VerticalLayoutGroup>();
        sideLayout.padding = new RectOffset(22, 22, 22, 22);
        sideLayout.spacing = 12;
        sideLayout.childAlignment = TextAnchor.UpperLeft;
        sideLayout.childControlWidth = true;
        sideLayout.childControlHeight = true;
        sideLayout.childForceExpandWidth = true;
        sideLayout.childForceExpandHeight = false;

        var selTitle = EditorUIBuilder.CreateChildText("Name", side, "Select an island", 22, LabelColor,
                                                         TextAlignmentOptions.TopLeft);
        selTitle.fontStyle = FontStyles.Bold;
        selTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;
        ui.selectionTitleText = selTitle;

        var selBody = EditorUIBuilder.CreateChildText("Info", side, "Click the map.", 17, SubColor,
                                                        TextAlignmentOptions.TopLeft);
        selBody.gameObject.AddComponent<LayoutElement>().preferredHeight = 72;
        ui.selectionBodyText = selBody;

        var buy = MakeButton(side, "Buy", BuyColor, 200);
        buy.interactable = false;
        ui.buyButton = buy;
        ui.buyButtonLabel = buy.GetComponentInChildren<TextMeshProUGUI>();

        // 길 안내. 사는 것과 가는 것은 다른 일이라 버튼을 나눈다 —
        // 이미 산 섬으로 가는 길을 다시 보고 싶은 경우가 더 잦다.
        var guide = MakeButton(side, "Guide", GuideColor, 200);
        guide.interactable = false;
        ui.guideButton = guide;
        ui.guideButtonLabel = guide.GetComponentInChildren<TextMeshProUGUI>();

        var legend = EditorUIBuilder.CreateChildText("Legend", side,
            "Green = owned\nOlive = for sale\nDark = not reachable yet\nRed dot = you", 14,
            new Color(0.5f, 0.5f, 0.5f), TextAlignmentOptions.TopLeft);
        legend.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
    }

    private static RectTransform MakeDot(string name, RectTransform parent, Color color, float size)
    {
        var rect = EditorUIBuilder.CreateChildRect(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);

        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;

        // 표식이 클릭을 가로채면 그 자리의 섬을 고를 수 없다.
        image.raycastTarget = false;

        return rect;
    }

    /// <summary>속이 빈 사각 테두리. Image 네 개로 만든다(선 전용 컴포넌트가 없다).</summary>
    private static RectTransform MakeOutline(string name, RectTransform parent, Color color)
    {
        var rect = EditorUIBuilder.CreateChildRect(name, parent);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(100f, 100f);

        const float thickness = 3f;
        AddEdge(rect, "Top", color, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, thickness));
        AddEdge(rect, "Bottom", color, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, thickness));
        AddEdge(rect, "Left", color, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(thickness, 0f));
        AddEdge(rect, "Right", color, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(thickness, 0f));

        rect.gameObject.SetActive(false);
        return rect;
    }

    private static void AddEdge(RectTransform parent, string name, Color color,
                                Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta)
    {
        var edge = EditorUIBuilder.CreateChildRect(name, parent);
        edge.anchorMin = anchorMin;
        edge.anchorMax = anchorMax;
        edge.pivot = new Vector2(0.5f, 0.5f);
        edge.sizeDelta = sizeDelta;
        edge.anchoredPosition = Vector2.zero;

        var image = edge.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    // 확인 창. 패널 전체를 덮어서 뒤쪽 클릭을 막는다.
    //
    // LayoutElement.ignoreLayout이 꼭 필요하다. 부모가 VerticalLayoutGroup이라
    // 그냥 두면 덮개가 지도 아래에 한 칸으로 끼어들고, 켜고 끌 때마다 패널이 출렁인다.
    private static void BuildConfirm(RectTransform parent, MapPanelUI ui)
    {
        var dim = EditorUIBuilder.CreateChildRect("Confirm", parent);
        dim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        EditorUIBuilder.StretchFull(dim);
        dim.gameObject.AddComponent<Image>().color = DimColor;

        var box = EditorUIBuilder.CreateChildRect("Box", dim);
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(720f, 240f);
        box.anchoredPosition = Vector2.zero;
        box.gameObject.AddComponent<Image>().color = BoxColor;

        var boxLayout = box.gameObject.AddComponent<VerticalLayoutGroup>();
        boxLayout.padding = new RectOffset(28, 28, 28, 24);
        boxLayout.spacing = 20;
        boxLayout.childAlignment = TextAnchor.MiddleCenter;
        boxLayout.childControlWidth = true;
        boxLayout.childControlHeight = true;
        boxLayout.childForceExpandWidth = true;
        boxLayout.childForceExpandHeight = false;

        var message = EditorUIBuilder.CreateChildText("Message", box, string.Empty, 19, LabelColor,
                                                       TextAlignmentOptions.Center);
        message.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;

        var buttons = EditorUIBuilder.CreateChildRect("Buttons", box);
        buttons.gameObject.AddComponent<LayoutElement>().preferredHeight = 48;
        var buttonLayout = buttons.gameObject.AddComponent<HorizontalLayoutGroup>();
        buttonLayout.spacing = 16;
        buttonLayout.childAlignment = TextAnchor.MiddleCenter;
        buttonLayout.childControlWidth = true;
        buttonLayout.childControlHeight = true;
        buttonLayout.childForceExpandWidth = false;
        buttonLayout.childForceExpandHeight = true;

        ui.confirmRoot = dim.gameObject;
        ui.confirmText = message;
        ui.confirmYesButton = MakeButton(buttons, "Buy", BuyColor, 150);
        ui.confirmNoButton = MakeButton(buttons, "Cancel", new Color(0.35f, 0.35f, 0.38f), 150);

        dim.gameObject.SetActive(false);
    }

    private static Button MakeButton(RectTransform parent, string label, Color color, float width)
    {
        var image = EditorUIBuilder.CreateChildImage("Btn_" + label, parent, color, fixedWidth: width);

        var layoutElement = image.gameObject.AddComponent<LayoutElement>();
        layoutElement.preferredWidth = width;
        layoutElement.preferredHeight = 44;
        layoutElement.flexibleWidth = 0;

        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;

        var text = EditorUIBuilder.CreateChildText("Label", image.transform, label, 17, Color.white,
                                                    TextAlignmentOptions.Center);
        EditorUIBuilder.StretchFull(text.rectTransform);

        // 글자가 클릭을 가로채면 버튼이 안 눌린다.
        text.raycastTarget = false;

        return button;
    }
}
