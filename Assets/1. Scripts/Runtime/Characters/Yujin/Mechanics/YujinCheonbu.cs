using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 천명 결투 「천부(天賦)」 무기별 지속 효과(규칙서 18.4 · 12-16 구현 대기 14번).
/// - 적설 「사슬」 — 첫 번째 · 두 번째 조준을 묶는다. 한쪽 체력 피해 × 공유 비율(버림) → 다른 쪽 고정 피해.
///   왕복 없음 · 한쪽 파괴 · 처치면 끊김 · 한 번에 하나(새로 걸면 이전 것 사라짐) · 전투 끝까지
/// - 낙일 「사형 선고」 — 조준 부위 현재 체력 ≤ 최대 × 문턱이 되는 순간(누구의 피해든, 피해 처리 직후) 즉시 처형.
///   승패 무관 · 무기를 바꿔도 남음 · 부위 파괴 시 사라짐 · 같은 부위는 높은 문턱으로 덮어씀 · 부위마다 따로
/// 백우(묶음당 위력)는 지속 상태가 없어 런타임 바인딩에서 바로 처리한다.
/// </summary>
public sealed class YujinCheonbu
{
    // 묶음당 값 · 상한 — 규칙서 18.4 표(② 강화 = 백우 3 · 적설 25% · 낙일 12%)
    public const int BaekuPowerPerBundle = 2;
    public const int BaekuPowerPerBundleUpgraded = 3;
    public const float ChainRatePerBundle = 0.20f;
    public const float ChainRatePerBundleUpgraded = 0.25f;
    public const float ChainRateCap = 0.60f;
    public const float SentencePerBundle = 0.10f;
    public const float SentencePerBundleUpgraded = 0.12f;
    public const float SentenceCap = 0.40f;

    public static int BaekuPower(int bundles, int level) =>
        Mathf.Max(0, bundles) * (level >= 2 ? BaekuPowerPerBundleUpgraded : BaekuPowerPerBundle);

    public static float ChainRate(int bundles, int level) =>
        Mathf.Min(ChainRateCap, Mathf.Max(0, bundles) * (level >= 2 ? ChainRatePerBundleUpgraded : ChainRatePerBundle));

    public static float SentenceThreshold(int bundles, int level) =>
        Mathf.Min(SentenceCap, Mathf.Max(0, bundles) * (level >= 2 ? SentencePerBundleUpgraded : SentencePerBundle));

    // ── 사슬 ──
    public bool HasChain { get; private set; }
    public TargetPoint ChainA { get; private set; }
    public TargetPoint ChainB { get; private set; }
    public float ChainRateValue { get; private set; }
    private bool transferring;

    // ── 사형 선고 ──
    private readonly Dictionary<BodyPart, float> sentences = new();
    public IReadOnlyDictionary<BodyPart, float> Sentences => sentences;
    private bool executing;

    public void SetChain(TargetPoint a, TargetPoint b, float rate)
    {
        if (!a.IsValid || !b.IsValid || rate <= 0f ||
            (a.Character == b.Character && a.Part == b.Part))
        {
            return;
        }
        HasChain = true;   // 한 번에 하나 — 이전 사슬은 덮어쓴다
        ChainA = a;
        ChainB = b;
        ChainRateValue = rate;
    }

    public void ClearChain()
    {
        HasChain = false;
        ChainA = default;
        ChainB = default;
        ChainRateValue = 0f;
    }

    public bool SetSentence(BodyPart part, float threshold)
    {
        if (part == null || part.IsBroken || threshold <= 0f)
            return false;
        // 같은 부위는 높은 문턱으로 덮어쓴다(더하지 않는다)
        if (!sentences.TryGetValue(part, out float current) || threshold > current)
            sentences[part] = threshold;
        return true;
    }

    public void Reset()
    {
        ClearChain();
        sentences.Clear();
        transferring = false;
        executing = false;
    }

    public void OnPartBroken(BodyPart part)
    {
        if (part == null)
            return;
        sentences.Remove(part);
        if (HasChain && (ChainA.Part == part || ChainB.Part == part))
            ClearChain();
    }

    public void OnKilled(Character victim)
    {
        if (victim == null)
            return;
        if (HasChain && (ChainA.Character == victim || ChainB.Character == victim))
            ClearChain();
        var dead = new List<BodyPart>();
        foreach (var pair in sentences)
            if (pair.Key?.Owner == victim)
                dead.Add(pair.Key);
        foreach (var part in dead)
            sentences.Remove(part);
    }

    private static bool Matches(TargetPoint anchor, Character target, BodyPart part) =>
        anchor.Character == target && anchor.Part == part;

    /// <summary>사슬로 넘길 곳과 양(없으면 false). 사슬로 넘어간 피해는 다시 사슬을 타지 않는다.</summary>
    public bool TryGetChainTransfer(Character target, BodyPart part, int hpDamage,
        out TargetPoint other, out int amount)
    {
        other = default;
        amount = 0;
        if (!HasChain || transferring || hpDamage <= 0 || target == null)
            return false;

        if (Matches(ChainA, target, part))
            other = ChainB;
        else if (Matches(ChainB, target, part))
            other = ChainA;
        else
            return false;

        if (other.Character == null || other.Character.IsDead || other.Part?.IsBroken == true)
        {
            ClearChain();
            return false;
        }

        amount = Mathf.FloorToInt(hpDamage * ChainRateValue);
        return amount > 0;
    }

    public void BeginTransfer() => transferring = true;
    public void EndTransfer() => transferring = false;

    /// <summary>피해 처리 직후 — 사형 선고 문턱 이하가 된 부위(없으면 null).</summary>
    public BodyPart FindSentenceToExecute(BodyPart damagedPart)
    {
        if (executing || damagedPart == null || damagedPart.IsBroken ||
            !sentences.TryGetValue(damagedPart, out float threshold))
        {
            return null;
        }
        return damagedPart.PartHP <= damagedPart.MaxPartHP * threshold ? damagedPart : null;
    }

    public void BeginExecution() => executing = true;
    public void EndExecution() => executing = false;
}
