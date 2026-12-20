using System.Collections.Generic;
using UnityEngine;

// 설계도를 땅에 설치하면 생기는 건설 현장. 재료를 다 받으면 완공된다.
//
// 필요 재료와 완성 외형은 CSV가 아니라 이 컴포넌트(= 프리팹)가 들고 있다.
// PlaceableFurniture.footprintSize와 같은 방침이다 - 설치/건설 전용 정보는 프리팹이 소유한다.
// (건물 종류가 많아지면 그때 CSV + 베이커로 옮기면 된다.)
public class BuildingSite : MonoBehaviour
{
    [System.Serializable]
    public class Requirement
    {
        public string itemID;
        public int amount = 1;
        [System.NonSerialized] public int deposited;
    }

    [Header("건물 정보")]
    public string buildingName = "움집";

    [Header("필요 재료")]
    public List<Requirement> requirements = new List<Requirement>();

    [Header("완성 외형")]
    [Tooltip("비어 있으면 코드로 만든 플레이스홀더를 쓴다. 실제 아트가 생기면 여기에 넣으면 된다.")]
    public Sprite completedSprite;
    [Tooltip("건설 중 외형의 불투명도")]
    [Range(0f, 1f)] public float underConstructionAlpha = 0.45f;

    [Header("철거 환급")]
    [Range(0f, 1f)] public float refundRate = 1f;

    public bool IsComplete { get; private set; }

    // 아직 현장에 남아 있는 투입 재료가 있는지. 회수할 때 이게 true면 현장을 없애면 안 된다.
    public bool HasDeposited
    {
        get
        {
            foreach (var req in requirements)
                if (req != null && req.deposited > 0) return true;
            return false;
        }
    }

    // UI 제목에 쓸 이름. TMP 기본 폰트에 한글 글리프가 없어서(IngredientRowUI 주석 참고)
    // buildingName("움집")을 그대로 띄우면 글자가 깨진다. 그래서 설치에 쓴 아이템의 영문 itemID를
    // 우선 쓰고, 한글 폰트가 들어오면 여기만 buildingName으로 바꾸면 된다.
    public string UiLabel
    {
        get
        {
            var placeable = GetComponent<PlaceableFurniture>();
            if (placeable != null && placeable.sourceItem != null) return placeable.sourceItem.itemID;
            return buildingName;
        }
    }

    // ───────────────────────── 현장 목록 ─────────────────────────

    // 살아 있는 건설 현장 전부. "가장 가까운 현장"을 R키(재료 투입)와 UI가 각자 찾으면 서로 다른
    // 현장을 가리킬 수 있으므로, 목록과 탐색을 여기 한 곳에서만 소유한다.
    // 매 프레임 Physics2D로 훑지 않아도 되니 UI가 상시 갱신해도 부담이 없다.
    private static readonly List<BuildingSite> activeSites = new List<BuildingSite>();

    private void OnEnable()
    {
        if (!activeSites.Contains(this)) activeSites.Add(this);
    }

    private void OnDisable()
    {
        activeSites.Remove(this);
    }

    /// <summary>
    /// from에서 range 안에 있는 가장 가까운 건설 현장. 없으면 null.
    /// </summary>
    public static BuildingSite FindNearest(Vector2 from, float range, bool excludeComplete = true)
    {
        BuildingSite closest = null;
        float minDist = range;

        foreach (var site in activeSites)
        {
            if (site == null) continue;
            if (excludeComplete && site.IsComplete) continue;

            float dist = Vector2.Distance(from, site.transform.position);
            if (dist <= minDist)
            {
                closest = site;
                minDist = dist;
            }
        }

        return closest;
    }

    private SpriteRenderer spriteRenderer;
    private Sprite placeholderSite;
    private Sprite placeholderDone;

    // 지금 외형이 코드로 만든 플레이스홀더인가. 플레이스홀더는 1x1 유닛이라 footprint에 맞춰
    // 스케일로 늘려야 하지만, 실제 아트는 임포트 설정(PPU/피벗)이 크기를 정하므로 스케일을
    // 건드리면 안 된다. 이 둘을 구분하지 않으면 완공 때 늘려둔 스케일이 그대로 남아,
    // 실제 아트가 footprint 배수만큼 커지고 납작해진다.
    private bool usingPlaceholder;

    // FitTo가 받아둔 footprint. 완공으로 외형이 바뀌면 스케일과 콜라이더를 다시 계산해야 해서
    // 설치 시점의 값을 들고 있는다.
    private Vector2 fittedFootprint;
    private bool hasFootprint;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();

        // 아트가 아직 없어서 스프라이트가 비어 있으면 코드로 만들어 쓴다
        // (프로젝트에 이미 PlayerMove가 커서 스프라이트를 이렇게 만들고 있다).
        if (spriteRenderer != null)
        {
            if (spriteRenderer.sprite == null)
            {
                placeholderSite = BuildPlaceholder(new Color(0.75f, 0.68f, 0.45f), true);
                spriteRenderer.sprite = placeholderSite;
                usingPlaceholder = true;
            }
            ApplyConstructionLook();
        }
    }

    // ───────────────────────── 재료 투입 ─────────────────────────

    /// <summary>
    /// 인벤토리에서 아직 모자란 재료를 있는 만큼 가져온다. 실제로 하나라도 넣었으면 true.
    /// </summary>
    public bool DepositFromInventory()
    {
        if (IsComplete || Inventory.instance == null) return false;

        bool any = false;
        foreach (var req in requirements)
        {
            if (req == null || string.IsNullOrEmpty(req.itemID)) continue;

            int need = req.amount - req.deposited;
            if (need <= 0) continue;

            int have = Inventory.instance.GetItemCount(req.itemID);
            int take = Mathf.Min(need, have);
            if (take <= 0) continue;

            // 실제로 빠졌을 때만 적립한다. 먼저 적립하면 소모에 실패했을 때 재료가 공짜로 들어간다.
            if (Inventory.instance.TryConsumeItems(req.itemID, take))
            {
                req.deposited += take;
                any = true;
            }
        }

        if (any)
        {
            GameLog.Log($"[{buildingName}] {ProgressText()}");
            if (IsSatisfied()) Complete();
        }
        else if (!IsSatisfied())
        {
            GameLog.Log($"[{buildingName}] 넣을 재료가 없습니다. {ProgressText()}");
        }

        return any;
    }

    public bool IsSatisfied()
    {
        foreach (var req in requirements)
            if (req != null && req.deposited < req.amount) return false;
        return true;
    }

    public string ProgressText()
    {
        var parts = new List<string>();
        foreach (var req in requirements)
        {
            if (req == null || string.IsNullOrEmpty(req.itemID)) continue;
            parts.Add($"{req.itemID} {req.deposited}/{req.amount}");
        }
        return parts.Count > 0 ? string.Join(" · ", parts) : "재료 없음";
    }

    // ───────────────────────── 완공 ─────────────────────────

    private void Complete()
    {
        if (IsComplete) return;
        IsComplete = true;

        ApplyCompletedLook();

        GameLog.Log($"[{buildingName}] 완공되었습니다!");
    }

    // 완공 외형만 적용한다. 세이브를 불러올 때도 같은 처리가 필요한데, 그때는
    // "완공되었습니다" 로그가 뜨면 방금 지은 것처럼 보이므로 로그와 분리했다.
    private void ApplyCompletedLook()
    {
        if (spriteRenderer != null)
        {
            if (completedSprite != null)
            {
                spriteRenderer.sprite = completedSprite;
                usingPlaceholder = false;
            }
            else
            {
                placeholderDone = BuildPlaceholder(new Color(0.55f, 0.38f, 0.24f), false);
                spriteRenderer.sprite = placeholderDone;
                usingPlaceholder = true;
            }
            spriteRenderer.color = Color.white;

            // 외형이 바뀌면 크기를 정하는 주체도 바뀐다(플레이스홀더=스케일, 실제 아트=임포트 설정).
            // 다시 계산하지 않으면 플레이스홀더용으로 늘려둔 스케일이 실제 아트에 그대로 적용된다.
            ApplyFootprint();
        }
    }

    // ───────────────────────── 저장 / 불러오기 ─────────────────────────

    /// <summary>투입된 재료를 itemID와 수량 두 배열로 내보낸다. 0개인 재료는 담지 않는다.</summary>
    public void CaptureDeposits(out string[] itemIDs, out int[] counts)
    {
        var ids = new List<string>();
        var amounts = new List<int>();

        foreach (var req in requirements)
        {
            if (req == null || string.IsNullOrEmpty(req.itemID) || req.deposited <= 0) continue;

            ids.Add(req.itemID);
            amounts.Add(req.deposited);
        }

        itemIDs = ids.ToArray();
        counts = amounts.ToArray();
    }

    /// <summary>
    /// 저장된 투입량과 완공 여부를 되돌린다.
    ///
    /// 짝을 순서가 아니라 itemID로 찾는다. 프리팹의 재료 목록을 손보면 순서가 바뀌는데,
    /// 순서로 맞추면 엉뚱한 재료에 수량이 들어간다.
    ///
    /// 완공이면 외형까지 바로 적용한다. 그러지 않으면 다 지은 건물이 반투명한
    /// 건설 중 모습으로 남는다.
    /// </summary>
    public void RestoreState(string[] itemIDs, int[] counts, bool complete)
    {
        foreach (var req in requirements)
            if (req != null) req.deposited = 0;

        if (itemIDs != null && counts != null)
        {
            int n = Mathf.Min(itemIDs.Length, counts.Length);
            for (int i = 0; i < n; i++)
            {
                Requirement req = FindRequirement(itemIDs[i]);
                if (req == null) continue;

                // 프리팹의 요구량이 줄었을 수도 있다. 넘치는 값을 그대로 넣으면 영구 초과 상태가 된다.
                req.deposited = Mathf.Clamp(counts[i], 0, req.amount);
            }
        }

        if (!complete) return;

        IsComplete = true;
        ApplyCompletedLook();
    }

    private Requirement FindRequirement(string itemID)
    {
        if (string.IsNullOrEmpty(itemID)) return null;

        string key = itemID.Trim();
        foreach (var req in requirements)
            if (req != null && req.itemID != null && req.itemID.Trim() == key) return req;

        return null;
    }

    private void ApplyConstructionLook()
    {
        Color c = spriteRenderer.color;
        c.a = underConstructionAlpha;
        spriteRenderer.color = c;
    }

    // ───────────────────────── 철거 ─────────────────────────

    /// <summary>
    /// 투입된 재료를 환급한다. 인벤토리에 못 넣으면 그만큼은 현장에 남겨둔다(증발 방지).
    /// </summary>
    public void RefundDeposited()
    {
        if (Inventory.instance == null || ItemDataManager.instance == null) return;

        foreach (var req in requirements)
        {
            if (req == null || req.deposited <= 0) continue;

            int give = Mathf.FloorToInt(req.deposited * refundRate);
            if (give <= 0) { req.deposited = 0; continue; }

            ItemData data = ItemDataManager.instance.GetItemDataByID(req.itemID.Trim());
            if (data == null) continue;

            // 전부 들어갈 수 있을 때만 넣는다 - AddItem은 일부만 넣고 false를 반환할 수 있다.
            if (!Inventory.instance.CanAcceptItem(data, give))
            {
                GameLog.Log($"[{buildingName}] 인벤토리가 가득 차서 {data.displayName} {give}개를 환급하지 못했습니다.");
                continue;
            }

            Inventory.instance.AddItem(new Item(data, give));
            req.deposited = 0;
        }
    }

    // ───────────────────────── 플레이스홀더 외형 ─────────────────────────

    // 실제 아트가 없는 동안 쓸 임시 스프라이트. 건설 중이면 테두리만, 완공이면 꽉 채운 모양.
    // 보트 등 다른 플레이스홀더와 같은 모양을 쓰도록 PlaceholderSprite로 옮겼다.
    // 1 유닛 = 32픽셀. 스프라이트 크기는 ApplyFootprint가 스케일로 맞춘다.
    private Sprite BuildPlaceholder(Color color, bool outlineOnly)
        => PlaceholderSprite.Make(color, outlineOnly);

    // 설치하는 쪽에서 footprint를 알려주면 외형과 콜라이더를 그 크기에 맞춘다.
    public void FitTo(Vector2 footprint)
    {
        fittedFootprint = footprint;
        hasFootprint = true;
        ApplyFootprint();
    }

    // 현재 외형 기준으로 스케일과 콜라이더를 다시 맞춘다. 설치할 때와 완공할 때 모두 부른다.
    private void ApplyFootprint()
    {
        if (!hasFootprint) return;

        // 스케일로 늘리는 건 1x1 플레이스홀더뿐이다. 실제 아트는 PPU와 피벗이 이미 월드 크기를
        // 정해놨으므로 1배로 되돌린다.
        transform.localScale = usingPlaceholder
            ? new Vector3(fittedFootprint.x, fittedFootprint.y, 1f)
            : Vector3.one;

        var box = GetComponent<BoxCollider2D>();
        if (box != null)
        {
            // 콜라이더는 로컬 크기이므로 스케일을 되돌려 적용한다. 스케일만 1로 돌리고 여기를
            // 다시 계산하지 않으면, 로컬 1x1이던 콜라이더가 월드에서도 1x1로 쪼그라든다.
            Vector3 s = transform.localScale;
            box.size = new Vector2(
                fittedFootprint.x / Mathf.Max(0.0001f, s.x),
                fittedFootprint.y / Mathf.Max(0.0001f, s.y));
        }
    }
}
