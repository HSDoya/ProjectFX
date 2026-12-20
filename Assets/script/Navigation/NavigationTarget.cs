using UnityEngine;

/// <summary>
/// "지금 어디로 가야 하는가"의 단일 소유자.
///
/// 목표를 정하는 쪽이 여럿이다 — 지도에서 섬을 고르거나, 포탈 목록에서 고르거나,
/// 미션이 지정한다. 그 셋이 각자 화살표를 띄우면 동시에 두 개가 떠서 서로 다른 곳을
/// 가리키게 된다. 그래서 목표는 여기 하나만 두고, 화살표는 이 값만 읽는다.
///
/// 정적인 이유: 씬에 미리 놓아둘 오브젝트가 없어도 동작해야 한다. 지도도 포탈도
/// 미션도 "열어야 생기는" 것들이라 씬 참조로 묶으면 연결이 끊어진 채 조용히 안 뜬다.
/// </summary>
public static class NavigationTarget
{
    /// <summary>안내 중인 목표가 있는가.</summary>
    public static bool HasTarget { get; private set; }

    /// <summary>목표 월드 좌표.</summary>
    public static Vector2 Position { get; private set; }

    /// <summary>화살표 옆에 띄울 이름. 비어 있으면 거리만 보여준다.</summary>
    public static string Label { get; private set; } = string.Empty;

    /// <summary>목표가 바뀔 때마다 불린다. 화살표가 구독한다.</summary>
    public static event System.Action Changed;

    public static void Set(Vector2 worldPosition, string label)
    {
        HasTarget = true;
        Position = worldPosition;
        Label = label ?? string.Empty;

        // 화살표는 목표가 생길 때 만든다. 쓰지 않으면 존재하지도 않는다.
        NavigationArrow.Ensure();
        Changed?.Invoke();
    }

    public static void Clear()
    {
        HasTarget = false;
        Label = string.Empty;
        Changed?.Invoke();
    }

    /// <summary>
    /// 이미 그 자리를 안내 중이면 끄고, 아니면 켠다. 지도의 안내 버튼이 쓴다 —
    /// 같은 섬을 다시 누르면 꺼지는 쪽이 버튼 두 개를 두는 것보다 낫다.
    /// </summary>
    public static bool Toggle(Vector2 worldPosition, string label)
    {
        if (HasTarget && (Position - worldPosition).sqrMagnitude < 0.01f)
        {
            Clear();
            return false;
        }

        Set(worldPosition, label);
        return true;
    }
}
