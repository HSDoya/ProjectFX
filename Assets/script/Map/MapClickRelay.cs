using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 지도 이미지의 클릭을 받아 좌표를 0~1 비율로 바꿔 MapPanelUI에 넘긴다.
///
/// 칸마다 Button을 두지 않는 이유: 격자가 커지면 버튼이 그만큼 늘고, 이미지 위에 겹쳐
/// 놓으면 지형이 가려진다. 클릭 한 번을 좌표로 환산하는 편이 싸고 정확하다.
///
/// 파일을 따로 두는 이유: Unity는 파일 이름과 다른 이름의 MonoBehaviour를 스크립트 에셋에
/// 연결하지 못한다. MapPanelUI.cs 안에 두면 에디터에서 붙일 때 Missing으로 뜬다.
/// </summary>
[RequireComponent(typeof(RawImage))]
public class MapClickRelay : MonoBehaviour, IPointerClickHandler
{
    public MapPanelUI panel;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (panel == null) return;

        var rect = (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rect, eventData.position, eventData.pressEventCamera, out Vector2 local))
            return;

        // local은 피벗 기준이다. rect.xMin/yMin을 빼서 왼쪽아래 기준 0~1로 바꾼다.
        Rect r = rect.rect;
        var uv = new Vector2((local.x - r.xMin) / r.width, (local.y - r.yMin) / r.height);

        if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) return;

        panel.OnMapClicked(uv);
    }
}
