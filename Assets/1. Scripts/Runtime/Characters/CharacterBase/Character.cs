using System.Collections.Generic;
using UnityEngine;

public abstract class Character : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private CharacterData data;
    public CharacterData Data => data;

    [System.NonSerialized]
    private CharacterCombatLoadout authoringCombatLoadoutOverride;

    public CharacterCombatLoadout CombatLoadoutSource =>
        authoringCombatLoadoutOverride != null
            ? authoringCombatLoadoutOverride
            : data?.CombatLoadout;

    /// <summary>
    /// Bundle이 Initialize 이전에 CharacterData, 최신 CombatLoadout,
    /// Item, Passive/Augment를 한 번에 적용하는 진입점이다.
    /// </summary>
    public void ConfigureAuthoringCore(
        CharacterData characterData,
        CharacterCombatLoadout combatLoadout,
        IReadOnlyList<CharacterItem> items = null,
        IReadOnlyList<CharacterAugment> augments = null)
    {
        if (characterData != null)
            data = characterData;

        authoringCombatLoadoutOverride = combatLoadout;

        if (items != null)
        {
            equippedItems ??= new List<CharacterItem>();
            equippedItems.Clear();

            for (int i = 0; i < items.Count; i++)
            {
                CharacterItem item = items[i];

                if (item != null && !equippedItems.Contains(item))
                    equippedItems.Add(item);
            }
        }

        if (augments != null)
        {
            equippedAugments ??= new List<CharacterAugment>();
            equippedAugments.Clear();

            for (int i = 0; i < augments.Count; i++)
            {
                CharacterAugment augment = augments[i];

                if (augment != null && !equippedAugments.Contains(augment))
                    equippedAugments.Add(augment);
            }
        }
    }

    public BattleContext BattleContext => battleContext;

    public BattleEvent BattleEvent
    {
        get
        {
            if (battleContext == null)
                return null;

            return battleContext._battleEvent;
        }
    }

    private CharacterDamageController damageController;
    private CharacterBodyPartController bodyPartController;
    private CharacterStatusController statusController;
    private CharacterBuildController buildController;
    private CharacterResourceController resourceController;
    private CharacterLifeController lifeController;
    private CharacterMechanicController mechanicController;

    private readonly CharacterCombatState combatState = new();
    private readonly CharacterEventBinder eventBinder = new();
    private readonly List<Skill> characterSkills = new();
    private CharacterCombatRulesRuntime combatRulesRuntime;

    private CharacterTargetModel targetModel;

    public CharacterCombatState CombatState => combatState;

    public bool IsInitialized =>
        combatState.IsInitialized;

    public DamageContext ActiveDamageContext =>
        combatState.ActiveDamageContext;

    public bool IsDamageResolutionInProgress =>
        combatState.IsDamageResolutionInProgress;

    public int CurrentHP
    {
        get
        {
            if (RuntimeStatus == null)
                return 0;

            return RuntimeStatus.currentHP;
        }
    }

    public IReadOnlyList<StatusEffect> StatusEffects
    {
        get
        {
            if (statusController == null)
                return System.Array.Empty<StatusEffect>();

            return statusController.CharacterStatuses;
        }
    }

    public IReadOnlyList<CombatMechanic> Mechanics
    {
        get
        {
            if (mechanicController == null)
                return System.Array.Empty<CombatMechanic>();

            return mechanicController.Mechanics;
        }
    }

    /// <summary>
    /// UI, 도감, 전투 상세 화면에서 현재 런타임에 초기화된 전체 스킬을
    /// 안전하게 읽기 위한 읽기 전용 노출입니다.
    /// </summary>
    public IReadOnlyList<Skill> RuntimeSkills => characterSkills;

    //--------------------------------
    // Body Parts
    //--------------------------------

    public abstract IReadOnlyList<BodyPart> BodyParts { get; }

    public BodyPart GetBodyPart(
        PartType type)
    {
        if (BodyParts == null)
            return null;

        foreach (BodyPart part in BodyParts)
        {
            if (part != null &&
                part.Type == type)
            {
                return part;
            }
        }

        return null;
    }

    // 타깃 검증 계층에 ICombatTargetModel을 노출한다.
    public ICombatTargetModel TargetModel =>
        targetModel?.Model;

    public CharacterTargetModel Targeting =>
        targetModel;

    public bool UsesBodyParts =>
        targetModel?.UsesBodyParts ??
        (BodyParts != null && BodyParts.Count > 0);

    public bool IsSingleHpTarget =>
        targetModel != null &&
        !targetModel.UsesBodyParts;

    public int MaxCombatHP
    {
        get
        {
            int baseMaximum =
                targetModel != null
                    ? targetModel.GetMaxHp(this)
                    : Mathf.Max(1, CurrentHP);

            // C-39 Health Shop / run-growth axis: Whole Max HP bonus only.
            // Enemy/part Max HP에는 섞지 않는다.
            int runBonus =
                battleContext?.Player == this
                    ? battleContext.RunProgression?.TotalMaximumHpBonus ?? 0
                    : 0;

            return Mathf.Max(1, baseMaximum + Mathf.Max(0, runBonus));
        }
    }

    //------------------------------------------------
    // 1029 DMG-06: 흐트러짐 최대치
    //------------------------------------------------

    /// <summary>
    /// 현재 부위/대상 모델에서 유효한 흐트러짐 최대치를 계산한다.
    /// 0은 '미확정(Unset)'이며 게이지를 생성하지 않는다는 뜻이다.
    /// </summary>
    public int ResolveMaxStaggerGauge()
    {
        return StaggerGaugeMaximumResolver.Resolve(
            Data,
            UsesBodyParts,
            BodyParts);
    }

    /// <summary>
    /// 1029 DMG-06: 런 중 부위 최대 HP가 변했을 때(성장/스테이지 이동/개체 교체)
    /// 흐트러짐 최대치를 다시 계산한다.
    /// 호출 시점 계약은 '명시적 갱신'이며, 현재 게이지는 값 그대로 새 최대치에 clamp한다.
    /// </summary>
    public bool RefreshMaxStaggerGauge()
    {
        StaggerGaugeMechanic gauge =
            GetMechanic<StaggerGaugeMechanic>();

        if (gauge == null)
            return false;

        int maximum = ResolveMaxStaggerGauge();

        if (maximum <= 0)
            return false;

        gauge.RecalculateMaximum(maximum);
        return true;
    }

    //--------------------------------
    // Status
    //--------------------------------

    public CurrentStatus CurrentStatus { get; protected set; }

    public RuntimeStatus RuntimeStatus { get; protected set; }

    protected BattleContext battleContext;

    public CombatResourceBank Resources
    {
        get
        {
            if (resourceController == null)
                return null;

            return resourceController.Resources;
        }
    }

    public int CurrentEnergy =>
        resourceController?.CurrentEnergy ?? 0;

    public int MaxEnergy =>
        resourceController?.MaxEnergy ??
        CurrentStatus?.maxEnergy ??
        Data?.maxEnergy ?? 0;

    public int TurnClashPowerBonus =>
        combatState?.TurnClashPowerBonus ?? 0;

    public CharacterCombatRulesRuntime CombatRulesRuntime => combatRulesRuntime;

    public virtual bool SupportsLastStand =>
        Data != null &&
        (Data.CombatantTier == CombatantTier.Player ||
         Data.CombatantTier == CombatantTier.EliteEnemy ||
         Data.CombatantTier == CombatantTier.Boss);

    public bool IsDead
    {
        get
        {
            if (lifeController == null)
                return false;

            return lifeController.IsDead;
        }
    }

    public void TransferPartStatusesToCharacter(BodyPart part)
    {
        if (statusController == null)
            return;

        statusController.TransferPartStatusesToCharacter(
            part);
    }

    //--------------------------------

    protected BattleEvent battleEvent;

    //------------------------------------------------

    // 아이템과 증강들
    [SerializeField] private List<CharacterItem> equippedItems = new();
    [SerializeField] private List<CharacterAugment> equippedAugments = new();

    public IReadOnlyList<CharacterItem> EquippedItems
    {
        get
        {
            if (buildController == null)
                return equippedItems;

            return buildController.EquippedItems;
        }
    }

    public IReadOnlyList<CharacterAugment> EquippedAugments
    {
        get
        {
            if (buildController == null)
                return equippedAugments;

            return buildController.EquippedAugments;
        }
    }


    public virtual void Initialize(BattleContext context)
    {
        if (context == null)
        {
            Debug.LogWarning(
                $"{GetType().Name} Initialize 실패 : BattleContext가 null입니다.");
            return;
        }

        // 같은 GameObject를 전투 재시작에서 다시 사용할 수 있으므로
        // 이전 Skill/Mechanic/Status 구독을 먼저 완전히 해제한다.
        ShutdownRuntime(clearBattleReferences: true);
        combatState.BeginInitialization();

        battleContext = context;
        battleEvent = context._battleEvent;

        try
        {
            resourceController ??=
                new CharacterResourceController(this);
            resourceController.Reset();

            mechanicController ??=
                new CharacterMechanicController(this);
            mechanicController.Reset();

            buildController =
                new CharacterBuildController(
                    this,
                    equippedItems,
                    equippedAugments);

            //--------------------------------
            // 1. 부위와 스킬 런타임 객체 생성
            //--------------------------------
            BuildBodyParts();

            if (BodyParts != null)
            {
                foreach (BodyPart part in BodyParts)
                {
                    part?.Initialize(this);
                }
            }

            //--------------------------------
            // 2. 스탯과 타겟 모델 구성
            //--------------------------------
            RecalculateStatus();

            CurrentStatus ??=
                new CurrentStatus(data);

            buildController.ApplyStatusModifiers(
                CurrentStatus);

            resourceController.ConfigureEnergy(
                CurrentStatus?.maxEnergy ?? data?.maxEnergy ?? 0,
                fillToMaximum: true);

            buildController.ApplyBodyPartModifiers(
                BodyParts);

            targetModel =
                new CharacterTargetModel(
                    CreateCombatTargetModel());

            RuntimeStatus =
                new RuntimeStatus(CurrentStatus);

            RuntimeStatus.currentHP =
                CalculateInitialHP();

            //--------------------------------
            // 3. 런타임 컨트롤러 구성
            //--------------------------------
            bodyPartController =
                new CharacterBodyPartController(this);

            statusController =
                new CharacterStatusController(this);

            damageController =
                new CharacterDamageController(
                    this,
                    bodyPartController);

            lifeController =
                new CharacterLifeController(
                    this,
                    mechanicController,
                    combatState);

            lifeController.Reset();

            //--------------------------------
            // 4. 캐릭터별 슬롯 / 장착 스킬 / 보스 페이즈 런타임
            //--------------------------------
            combatRulesRuntime =
                new CharacterCombatRulesRuntime(this);

            // 미래 보스 페이즈 Skill의 전역 이벤트 구독 여부를 결정하기 전에
            // 현재 페이즈를 먼저 확정한다.
            combatRulesRuntime.EvaluateBossPhase(
                battleContext,
                battleContext?.Services?.TurnManager?.CurrentTurn ?? 1);

            //--------------------------------
            // 5. 런타임 Skill 초기화 + 현재 활성 Skill 이벤트 구독
            //--------------------------------
            characterSkills.Clear();

            foreach (Skill skill in combatRulesRuntime.CreateRuntimeSkills())
            {
                AddRuntimeSkillIfUnique(
                    characterSkills,
                    skill);
            }

            eventBinder.BindSkills(
                this,
                battleEvent,
                characterSkills,
                ShouldActivateRuntimeSkillEvents);

            BindCombatRuleActivationEvents();

            //--------------------------------
            // 6. 메커닉 생성 및 구독
            //--------------------------------
            BuildMechanics();

            if (Data?.EnableStaggerGauge == true)
            {
                // 1029 DMG-06: 부위형은 '부위 1개의 최대 체력', 단일 HP형은 100.
                // OverrideMaxStaggerGauge는 정본의 명시적 예외로만 사용한다.
                int maximumStagger =
                    ResolveMaxStaggerGauge();

                // 부위 데이터가 아직 확정되지 않은 경우(Unset=0)에는
                // 임의 기본값으로 게이지를 만들지 않는다.
                if (maximumStagger > 0)
                    AddMechanic(new StaggerGaugeMechanic(maximumStagger));
            }

            foreach (CombatMechanic mechanic
                     in buildController.CreateMechanics())
            {
                AddMechanic(mechanic);
            }

            mechanicController.InitializeAndRegisterAll(
                battleContext);

            RuntimeStatus.Clamp(
                CurrentStatus,
                MaxCombatHP);

            combatState.CompleteInitialization();
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, this);
            ShutdownRuntime(clearBattleReferences: true);
            combatState.FailInitialization();
        }
    }

    private bool ShouldActivateRuntimeSkillEvents(
        Skill skill)
    {
        return combatRulesRuntime?.IsSkillActiveForEvents(skill) ?? true;
    }

    private void BindCombatRuleActivationEvents()
    {
        if (combatRulesRuntime == null)
            return;

        combatRulesRuntime.LoadoutChanged +=
            HandleRuntimeSkillActivationChanged;
        combatRulesRuntime.BossPhaseChanged +=
            HandleRuntimeBossPhaseChanged;
    }

    private void UnbindCombatRuleActivationEvents()
    {
        if (combatRulesRuntime == null)
            return;

        combatRulesRuntime.LoadoutChanged -=
            HandleRuntimeSkillActivationChanged;
        combatRulesRuntime.BossPhaseChanged -=
            HandleRuntimeBossPhaseChanged;
    }

    private void HandleRuntimeSkillActivationChanged()
    {
        eventBinder.RefreshActiveBindings();
    }

    private void HandleRuntimeBossPhaseChanged(
        BossPhaseData _,
        BossPhaseData __)
    {
        eventBinder.RefreshActiveBindings();
    }

    private void ShutdownRuntime(
        bool clearBattleReferences)
    {
        UnbindCombatRuleActivationEvents();
        eventBinder.UnbindAll();
        SkillUsageLedger.ClearOwner(this);
        mechanicController?.Reset();

        statusController?.ClearAll(
            StatusEffectRemoveReason.Cleared,
            raiseEvents: false);

        // StatusController가 아직 없던 초기화 실패도 안전하게 정리한다.
        if (statusController == null &&
            BodyParts != null)
        {
            foreach (BodyPart part in BodyParts)
            {
                part?.ClearStatusEffects();
            }
        }

        characterSkills.Clear();
        combatRulesRuntime = null;
        combatState.ClearDamageResolution();

        damageController = null;
        bodyPartController = null;
        statusController = null;
        buildController = null;
        lifeController = null;
        targetModel = null;
        CurrentStatus = null;
        RuntimeStatus = null;

        if (!clearBattleReferences)
            return;

        battleEvent = null;
        battleContext = null;
    }

    public virtual void DisposeRuntime()
    {
        ShutdownRuntime(clearBattleReferences: true);
        combatState.Dispose();
    }

    protected virtual void OnDestroy()
    {
        DisposeRuntime();
    }

    public virtual void UnregisterMechanics()
    {
        mechanicController?.UnregisterAll();
    }

    protected abstract void BuildBodyParts();

    /// <summary>
    /// Modern CharacterCombatLoadout의 SkillDefinition을 캐릭터 고유 RuntimeSkill로
    /// 변환하는 확장점이다. 기본은 Definition 팩토리를 사용하고, Olaf처럼
    /// 고유 Duel/Preparation Adapter가 필요한 캐릭터가 오버라이드한다.
    /// </summary>
    public virtual Skill CreateRuntimeSkillForLoadout(
        SkillDefinition definition)
    {
        return definition?.CreateRuntimeSkill();
    }

    protected virtual ICombatTargetModel CreateCombatTargetModel()
    {
        return CharacterTargetModel.CreateDefault(
            this,
            data);
    }

    /// <summary>
    /// Loadout/slot/phase가 같은 SkillDefinition을 여러 번 제공하더라도
    /// RuntimeSkill을 한 번만 등록한다.
    /// 참조 동일성뿐 아니라 SkillId도 비교해 중복 이벤트 구독을 차단한다.
    /// </summary>
    private static void AddRuntimeSkillIfUnique(
        ICollection<Skill> destination,
        Skill candidate)
    {
        if (destination == null || candidate == null)
            return;

        SkillDefinition candidateDefinition =
            candidate.Definition;

        foreach (Skill existing in destination)
        {
            if (ReferenceEquals(existing, candidate))
                return;

            SkillDefinition existingDefinition =
                existing?.Definition;

            if (candidateDefinition == null ||
                existingDefinition == null)
            {
                continue;
            }

            if (ReferenceEquals(
                    existingDefinition,
                    candidateDefinition))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(
                    candidateDefinition.SkillId) &&
                string.Equals(
                    existingDefinition.SkillId,
                    candidateDefinition.SkillId,
                    System.StringComparison.Ordinal))
            {
                return;
            }
        }

        destination.Add(candidate);
    }

    protected virtual void BuildMechanics()
    {
    }

    public bool IsValidTargetPart(
        BodyPart part,
        bool allowBrokenPart = false)
    {
        return targetModel != null &&
               targetModel.IsValidTargetPart(
                   this,
                   part,
                   allowBrokenPart);
    }

    public IReadOnlyList<TargetPoint> GetTargetPoints(
        bool includeBrokenParts = false)
    {
        return targetModel?.GetTargetPoints(
                   this,
                   includeBrokenParts) ??
               System.Array.Empty<TargetPoint>();
    }

    protected void AddMechanic(CombatMechanic mechanic)
    {
        if (mechanicController == null)
            return;

        mechanicController.AddMechanic(mechanic);
    }

    public void AddRuntimeMechanic(CombatMechanic mechanic)
    {
        if (mechanicController == null || mechanic == null)
            return;
        mechanicController.AddMechanic(mechanic);
        if (IsInitialized)
            mechanicController.RegisterMechanic(mechanic, battleContext);
    }

    //------------------------------------------------

    public virtual int GetMaxActionSlots()
    {
        int configured =
            combatRulesRuntime?.GetActiveSlotCount() ?? 0;

        if (configured > 0)
        {
            return ApplyRulebreakerTotalSlotAdjustment(
                configured,
                combatOnly: false);
        }

        // 기존 계약 보존: structured rule이 없는 파생 Character는
        // GetMaxCombatActionSlots() override(NormalEnemy/EliteEnemy)를 그대로 사용한다.
        // 여기서 base 3을 직접 반환하면 일반몹 1-slot 계약이 깨진다.
        return GetMaxCombatActionSlots();
    }

    public virtual int GetMaxCombatActionSlots()
    {
        int baseLimit =
            combatRulesRuntime?.GetActiveCombatSlotCount() ?? 0;

        if (baseLimit <= 0)
            baseLimit = 3;

        return ApplyRulebreakerTotalSlotAdjustment(
            baseLimit,
            combatOnly: true);
    }

    public virtual int GetMaxActionSlotsForPart(BodyPart part)
    {
        if (part == null)
        {
            int globalConfigured = combatRulesRuntime?.GetSlotCountForPart(null) ?? 0;
            if (globalConfigured > 0)
                return globalConfigured;
            return IsSingleHpTarget ? 1 : 0;
        }

        EmotionRulebreakerService rulebreakers =
            battleContext?.Services?.EmotionRulebreakerService;

        if (rulebreakers?.ArePartSlotsSuppressed(this, part) == true)
            return 0;

        bool preservedBrokenSlot =
            rulebreakers?.IsBrokenPartSlotPreserved(this, part) == true;

        if (part.IsBroken && !preservedBrokenSlot)
            return 0;

        int baseSlots = GetBaseActionSlotCountForPart(part);
        int additional =
            rulebreakers?.GetAdditionalSlotCount(this, part) ?? 0;

        return Mathf.Max(0, baseSlots + additional);
    }

    private int GetBaseActionSlotCountForPart(BodyPart part)
    {
        if (part == null)
            return IsSingleHpTarget ? 1 : 0;

        int configured =
            combatRulesRuntime?.GetSlotCountForPart(part) ?? 0;

        if (combatRulesRuntime?.HasStructuredRules == true)
            return Mathf.Max(0, configured);

        if (configured > 0)
            return configured;

        ActionSlotPolicyContext context = new ActionSlotPolicyContext
        {
            Owner = this,
            Part = part,
            MaxSlots = 1
        };
        mechanicController?.ModifyActionSlotPolicy(context);
        return Mathf.Max(0, context.MaxSlots);
    }

    private int ApplyRulebreakerTotalSlotAdjustment(
        int baseLimit,
        bool combatOnly)
    {
        EmotionRulebreakerService rulebreakers =
            battleContext?.Services?.EmotionRulebreakerService;

        if (rulebreakers == null || BodyParts == null)
            return Mathf.Max(0, baseLimit);

        int result = Mathf.Max(0, baseLimit);

        foreach (BodyPart part in BodyParts)
        {
            if (part == null)
                continue;

            bool isCombatPart =
                part.SlotRole == BodyPartSlotRole.Attack ||
                part.SlotRole == BodyPartSlotRole.Hybrid;

            if (combatOnly && !isCombatPart)
                continue;

            int basePartSlots =
                GetBaseActionSlotCountForPart(part);

            if (rulebreakers.ArePartSlotsSuppressed(this, part))
                result -= basePartSlots;

            if (!part.IsBroken ||
                rulebreakers.IsBrokenPartSlotPreserved(this, part))
            {
                result += rulebreakers.GetAdditionalSlotCount(this, part);
            }
        }

        return Mathf.Max(0, result);
    }

    public void ConfigureActionSlot(ActionSlot slot)
    {
        if (slot == null || slot.Owner != this)
            return;

        CharacterSlotConfig config =
            combatRulesRuntime?.GetSlotConfig(slot.Part, slot.ActionIndex);

        slot.SlotConfig = config;
        slot.SlotId = config?.SlotId ??
                      $"RUNTIME_{slot.Part?.Type.ToString() ?? "CHARACTER"}_{slot.ActionIndex:00}";

        // Speed는 ActionSlot 개별 속성이 아니라 BodyPart의 턴 속도를 복사한 값이다.
        // 같은 부위의 ActionIndex 0/1/2...는 반드시 하나의 SpeedManager 굴림을 공유한다.
        // CharacterSlotConfig의 속도 Override도 SpeedManager에서 "부위 단위"로만 해석한다.
        // 여기서 개별 슬롯을 다시 굴리면 같은 머리의 두 슬롯 속도가 달라지는 문제가 생긴다.
    }

    public bool CanUseActionSlot(ActionSlot slot)
    {
        if (slot == null || slot.Owner != this)
            return false;

        ConfigureActionSlot(slot);

        EmotionRulebreakerService rulebreakers =
            battleContext?.Services?.EmotionRulebreakerService;

        if (slot.Part != null &&
            rulebreakers?.ArePartSlotsSuppressed(this, slot.Part) == true)
        {
            return false;
        }

        if (slot.Part?.IsBroken == true &&
            rulebreakers?.IsBrokenPartSlotPreserved(this, slot.Part) != true)
        {
            return false;
        }

        if (slot.SlotConfig != null &&
            !slot.SlotConfig.Enabled)
        {
            return false;
        }

        // 부위형 캐릭터는 과거 CharacterSlotConfig의 AllowedActionTypes보다
        // 현재 게임의 부위별 스킬 카테고리 계약을 최우선한다.
        if (slot.Skill != null &&
            slot.Part != null &&
            !BodyPartSkillAccessPolicy.Allows(
                slot.Part,
                slot.Skill.ActionType))
        {
            return false;
        }

        return true;
    }

    public IReadOnlyList<Skill> GetSelectableSkills(
        BodyPart part,
        int actionIndex = 0)
    {
        if (combatRulesRuntime?.HasStructuredRules != true)
            return System.Array.Empty<Skill>();

        ActionSlot probe = new ActionSlot
        {
            Owner = this,
            Part = part,
            ActionIndex = Mathf.Max(0, actionIndex)
        };

        ConfigureActionSlot(probe);

        IReadOnlyList<Skill> selectable =
            combatRulesRuntime.GetAvailableSkillsForSlot(
                probe,
                characterSkills);

        var filtered = BodyPartSkillAccessPolicy.Filter(part, selectable);
        return battleContext?.TemporaryCards.ForSlot(this, part, filtered) ?? filtered;
    }

    public IReadOnlyList<Skill> GetSelectablePrestigeSkills()
    {
        return combatRulesRuntime?.GetSelectablePrestigeSkills(characterSkills) ??
               System.Array.Empty<Skill>();
    }

    public T GetStatus<T>() where T : StatusEffect
    {
        if (statusController == null)
            return null;

        return statusController.GetStatus<T>();
    }

    public BodyPart GetRandomUsablePart()
    {
        List<BodyPart> candidates = new();

        if (BodyParts == null)
            return null;

        foreach (BodyPart part in BodyParts)
        {
            if (part == null)
                continue;

            if (part.IsBroken)
                continue;

            candidates.Add(part);
        }

        if (candidates.Count == 0)
            return null;

        return candidates[
            UnityEngine.Random.Range(0, candidates.Count)];
    }

    private int CalculateInitialHP()
    {
        if (targetModel != null)
        {
            return Mathf.Max(
                0,
                targetModel.CalculateInitialHp(this));
        }

        int hp = 0;

        if (BodyParts == null)
            return hp;

        foreach (BodyPart part in BodyParts)
        {
            if (part == null ||
                part.IsBroken)
            {
                continue;
            }

            hp += Mathf.Max(
                0,
                Mathf.RoundToInt(part.PartHP));
        }

        return hp;
    }

    //------------------------------------------------

    public virtual void RecalculateStatus()
    {
        CurrentStatus = new CurrentStatus(Data);

        // TODO
        // 장비
        // 패시브
        // 영구버프
    }

    //------------------------------------------------

    /// <summary>
    /// BattleEvent.OnTurnStart를 발행하기 전에 현재 보스 페이즈와
    /// 활성 Skill 이벤트 구독 집합을 먼저 확정한다.
    /// </summary>
    public void PrepareTurnStart(
        int currentTurn)
    {
        if (!IsInitialized || IsDead)
            return;

        int safeTurn = Mathf.Max(1, currentTurn);

        // F09: owner 단위 usage ledger는 활성 Skill 각각이 아니라
        // 턴 준비 단계에서 Character당 한 번만 reset한다.
        SkillUsageLedger.BeginTurn(
            this,
            safeTurn);

        combatRulesRuntime?.EvaluateBossPhase(
            battleContext,
            safeTurn);
    }

    public virtual void TurnStart()
    {
        if (!IsInitialized || IsDead)
            return;

        battleContext?.TurnStartEffects.Drain();

        // 도사림의 그 턴 한정 합 보정은 다음 턴 시작 전에 초기화한다.
        combatState?.ClearTurnModifiers();

        // TurnManager 경로에서는 OnTurnStart 이벤트 전에 이미 호출된다.
        // 직접 TurnStart를 호출하는 테스트/도구 경로도 현재 페이즈를 놓치지 않게 유지한다.
        PrepareTurnStart(
            battleContext?.Services?.TurnManager?.CurrentTurn ?? 1);

        TurnStartEnergyPolicy energyPolicy =
            Data?.TurnStartEnergyPolicy ?? TurnStartEnergyPolicy.GlobalGain;

        switch (energyPolicy)
        {
            case TurnStartEnergyPolicy.RefillToMaximum:
                // R7-8: only natural gain is blocked; existing light stays.
                resourceController?.AddEnergy(
                    EnemyStageOneEffect.AdjustNaturalTurnRefill(
                        this,Mathf.Max(0,MaxEnergy-CurrentEnergy)),
                    CombatResourceChangeReason.TurnRefill);
                break;

            case TurnStartEnergyPolicy.GainFlat:
                resourceController?.AddEnergy(
                    EnemyStageOneEffect.AdjustNaturalTurnRefill(
                        this,Data?.TurnStartEnergyAmount??0),
                    CombatResourceChangeReason.TurnRefill);
                break;

            case TurnStartEnergyPolicy.None:
                EnemyStageOneEffect.AdjustNaturalTurnRefill(this,0);
                break;

            default:
                resourceController?.AddEnergy(
                    EnemyStageOneEffect.AdjustNaturalTurnRefill(
                        this,battleContext?.Rules?.Energy?.TurnStartGain??1),
                    CombatResourceChangeReason.TurnRefill);
                break;
        }

        statusController?.OnTurnStart();
    }

    public virtual void TurnEnd()
    {
        if (!IsInitialized || IsDead)
            return;

        // 1029 DMG-03/04: 턴 종료 정산 트랜잭션.
        // 도트 → 회복 순서를 강제하고, 정산 중 음수 HP와 사망 판정 보류를 허용한다.
        using (BeginTurnEndSettlement())
        {
            statusController?.OnTurnEnd();
        }

        CommitTurnEndSettlement();

        // 0915 C-23: 방어도는 턴 종료에 지워지지 않는다.
        // 전투 종료 시 TurnManager.EndBattle에서만 초기화한다.
    }

    //--------------------------------
    // 1029 DMG-04: 턴 종료 정산 범위
    //--------------------------------

    private int turnEndSettlementDepth;

    public bool IsTurnEndSettlementActive =>
        turnEndSettlementDepth > 0;

    public TurnEndSettlementScope BeginTurnEndSettlement()
    {
        turnEndSettlementDepth++;
        return new TurnEndSettlementScope(this);
    }

    internal void EndTurnEndSettlement()
    {
        if (turnEndSettlementDepth > 0)
            turnEndSettlementDepth--;
    }

    /// <summary>
    /// 정산 종료 시 최종 HP를 정규화하고 사망 판정을 한 번만 수행한다.
    /// </summary>
    public void CommitTurnEndSettlement()
    {
        if (RuntimeStatus != null &&
            RuntimeStatus.currentHP < 0)
        {
            RuntimeStatus.currentHP = 0;
        }

        CheckDead();
    }

    internal void BeginDamageResolution(
        DamageContext context)
    {
        combatState.BeginDamageResolution(context);
    }

    internal void EndDamageResolution(
        DamageContext context)
    {
        combatState.EndDamageResolution(context);
    }

    //------------------------------------------------
    // Damage
    //------------------------------------------------

    public void TakeDamage(
        BodyPart targetPart,
        int damage,
        bool canBreakPart,
        PartBreakMode breakMode = PartBreakMode.None)
    {
        if (damageController == null)
            return;

        damageController.TakeDamage(
            targetPart,
            damage,
            canBreakPart,
            breakMode);
    }

    //------------------------------------------------

    public void ReduceCurrentHP(int damage)
    {
        if (RuntimeStatus == null)
            return;

        int safeDamage =
            Mathf.Max(0, damage);

        // 1029 DMG-04: 턴 종료 정산 범위에서만 음수 HP를 허용한다.
        // 정산 종료 시 CommitTurnEndSettlement가 0으로 정규화한다.
        if (IsTurnEndSettlementActive)
        {
            RuntimeStatus.currentHP -= safeDamage;
            return;
        }

        RuntimeStatus.currentHP =
            Mathf.Max(
                RuntimeStatus.currentHP - safeDamage,
                0);
    }

    public int ModifyHealingAmount(int amount)
    {
        int canonical=CommonStatusAlgebra.ApplyHealingModifiers(StatusEffects,amount);
        return Mathf.Max(0,BattleContext?.Abilities.Modifiers.Apply(ProjectAbyss.Abilities.CombatModifierStage.Healing,this,canonical)??canonical);
    }

    public void RestoreCurrentHP(int amount)
    {
        RestoreCurrentHP(amount, null);
    }

    /// <summary>
    /// 1117: 카드/도사림은 사용 부위, 재생은 부여된 부위를 전달한다.
    /// 출처가 없거나 파괴됐으면 최저 체력 생존 부위를 선택한다.
    /// 전신/부위의 회복량은 나누지 않으며 약화·파괴 상태를 해제하지 않는다.
    /// </summary>
    public void RestoreCurrentHP(int amount, BodyPart preferredPart)
    {
        if (RuntimeStatus == null || amount <= 0)
            return;

        int modified =
            ModifyHealingAmount(amount);

        modified =
            EmotionAugmentRuntimeHooks.ModifyHealing(
                this,
                modified);

        if (modified <= 0)
            return;

        int wholeHpBefore =
            RuntimeStatus.currentHP;

        BodyPart recoveryPart = ResolveHealingPart(preferredPart);

        // 전체 체력과 선택한 부위에 동일한 보정 후 회복량을 각각 적용한다.
        RuntimeStatus.currentHP =
            Mathf.Min(
                RuntimeStatus.currentHP + modified,
                MaxCombatHP);

        int appliedWholeHp =
            Mathf.Max(
                0,
                RuntimeStatus.currentHP - wholeHpBefore);

        int appliedPartHp = recoveryPart?.RestoreHpPreserveState(modified) ?? 0;

        EmotionAugmentRuntimeHooks.NotifyHealingResolved(
            this,
            new CanonicalHealingResult
            {
                RequestedAmount = amount,
                ModifiedAmount = modified,
                AppliedWholeHp = appliedWholeHp,
                TargetPart = recoveryPart,
                AppliedPartHp = appliedPartHp,
                OverhealAmount =
                    Mathf.Max(
                        0,
                        modified - appliedWholeHp)
            });
    }

    public BodyPart ResolveHealingPart(BodyPart preferredPart = null)
    {
        if (BodyParts == null || BodyParts.Count == 0)
            return null;

        // 다른 캐릭터의 출처 부위를 대상의 회복 부위로 사용할 수 없다.
        if (preferredPart != null && !preferredPart.IsBroken)
        {
            for (int i = 0; i < BodyParts.Count; i++)
                if (BodyParts[i] == preferredPart)
                    return preferredPart;
        }

        BodyPart selected = null;
        float lowestHp = float.MaxValue;
        int selectedIndex = int.MaxValue;
        bool selectedIsHead = false;

        for (int i = 0; i < BodyParts.Count; i++)
        {
            BodyPart part = BodyParts[i];
            if (part == null || part.IsBroken)
                continue;

            bool isHead = part.Type == PartType.HEAD;
            float hp = part.PartHP;

            bool lower = hp < lowestHp - 0.0001f;
            bool tied = Mathf.Abs(hp - lowestHp) <= 0.0001f;
            bool winsTie = tied &&
                           ((selectedIsHead && !isHead) ||
                            (selectedIsHead == isHead && i < selectedIndex));

            if (!lower && !winsTie)
                continue;

            selected = part;
            lowestHp = hp;
            selectedIndex = i;
            selectedIsHead = isHead;
        }

        return selected;
    }

    public bool SetMaxCombatHpForDebug(
        int maxHp,
        bool preserveCurrentHpRatio = false)
    {
        if (targetModel == null ||
            targetModel.UsesBodyParts)
        {
            return false;
        }

        int oldMax =
            Mathf.Max(
                1,
                MaxCombatHP);

        int oldCurrent =
            RuntimeStatus?.currentHP ?? 0;

        if (!targetModel.TrySetMaxHpForDebug(
                this,
                maxHp))
        {
            return false;
        }

        if (RuntimeStatus == null)
            return true;

        int newMax =
            Mathf.Max(
                1,
                MaxCombatHP);

        if (preserveCurrentHpRatio)
        {
            float ratio =
                Mathf.Clamp01(
                    (float)oldCurrent /
                    oldMax);

            RuntimeStatus.currentHP =
                Mathf.Clamp(
                    Mathf.RoundToInt(
                        newMax * ratio),
                    0,
                    newMax);
        }
        else
        {
            RuntimeStatus.currentHP =
                Mathf.Clamp(
                    oldCurrent,
                    0,
                    newMax);
        }

        return true;
    }

    public bool SetBodyPartStateForDebug(
        BodyPart part,
        float currentHp,
        float maxHp,
        BodyPartState state,
        bool clearNonStructuralStatuses = true)
    {
        if (part == null ||
            BodyParts == null ||
            (part.Owner != null &&
             part.Owner != this))
        {
            return false;
        }

        bool ownsPart = false;

        foreach (BodyPart ownedPart
                 in BodyParts)
        {
            if (!ReferenceEquals(
                    ownedPart,
                    part))
            {
                continue;
            }

            ownsPart = true;
            break;
        }

        if (!ownsPart)
            return false;

        List<StatusEffect> partEffects =
            new(
                part.StatusEffects);

        foreach (StatusEffect effect
                 in partEffects)
        {
            if (effect == null)
                continue;

            if (!clearNonStructuralStatuses &&
                effect is not PartDisabledStatus)
            {
                continue;
            }

            RemovePartStatus(
                part,
                effect,
                StatusEffectRemoveReason.Cleared);
        }

        RemoveBrokenStatusForPart(
            part);

        part.SetDebugState(
            currentHp,
            maxHp,
            state == BodyPartState.Weakened,
            state == BodyPartState.Broken);

        switch (state)
        {
            case BodyPartState.Weakened:
                ApplyDisabledStatusForPart(
                    part);
                break;

            case BodyPartState.Broken:
                if (!clearNonStructuralStatuses)
                {
                    TransferPartStatusesToCharacter(
                        part);
                }

                OnBodyPartBroken(
                    part,
                    null);
                break;
        }

        return true;
    }

    public void RecoverPart(BodyPart part)
    {
        if (bodyPartController == null)
            return;

        bodyPartController.RecoverPart(part);
    }

    public bool BreakPartIgnoringDeathResistance(
        BodyPart part,
        Character source = null,
        BattleAction sourceAction = null) =>
        bodyPartController != null &&
        bodyPartController.BreakPartIgnoringDeathResistance(
            part,
            source ?? this,
            sourceAction);

    public bool RegenerateBrokenPartAsWeakened(BodyPart part) =>
        bodyPartController != null &&
        bodyPartController.RegenerateBrokenPartAsWeakened(part);

    public bool RecoverPartAtMaintenance(BodyPart part) =>
        bodyPartController != null &&
        bodyPartController.RecoverPartAtMaintenance(part);

    /// <summary>
    /// C-39 stage clear: HP pools만 전부 채우며 Weakened/Broken 상태 자체는 해제하지 않는다.
    /// </summary>
    public void RestoreAllRunHealthPreservePartStates()
    {
        if (RuntimeStatus == null)
            return;

        RuntimeStatus.currentHP = Mathf.Max(1, MaxCombatHP);

        if (BodyParts == null)
            return;

        foreach (BodyPart part in BodyParts)
        {
            if (part == null || part.IsBroken)
                continue;

            part.RestoreHpPreserveState(int.MaxValue);
        }
    }

    /// <summary>
    /// C-35 revive hook. 사망 이벤트가 발행되기 전 LifeController가 호출한다.
    /// </summary>
    public bool RestoreFromRulebreakerRevive(
        float hpRatio,
        bool weakenAllParts)
    {
        if (RuntimeStatus == null)
            return false;

        int restoredHp =
            Mathf.Max(
                1,
                Mathf.FloorToInt(
                    MaxCombatHP *
                    Mathf.Clamp01(hpRatio)));

        RuntimeStatus.currentHP =
            Mathf.Clamp(
                restoredHp,
                1,
                Mathf.Max(1, MaxCombatHP));

        if (weakenAllParts && BodyParts != null)
        {
            foreach (BodyPart part in BodyParts)
            {
                if (part == null)
                    continue;

                RemoveAllPartStatuses(
                    part,
                    StatusEffectRemoveReason.PartRecovered);

                RemoveBrokenStatusForPart(part);
                part.RegenerateAsWeakened();
                ApplyDisabledStatusForPart(part);
            }
        }

        return true;
    }

    public void RestoreTemporaryWeakenedPart(
        BodyPart part,
        float hpBeforeTemporaryWeaken)
    {
        bodyPartController?.RestoreTemporaryWeakenedPart(
            part,
            hpBeforeTemporaryWeaken);
    }

    //------------------------------------------------

    public void ForceRecalculateHP()
    {
        if (RuntimeStatus == null)
            return;

        RuntimeStatus.currentHP =
            Mathf.Clamp(
                CalculateInitialHP(),
                0,
                MaxCombatHP);
    }

    public void WeakenPart(
        BodyPart part,
        Character source = null,
        BattleAction sourceAction = null)
    {
        bodyPartController?.WeakenPart(
            part,
            source ?? this,
            sourceAction);
    }

    public void AddTurnClashPowerBonus(int amount)
    {
        if (amount == 0)
            return;

        combatState?.AddTurnClashPowerBonus(amount);

        Debug.Log(
            $"{Data?.CharacterName ?? name} 이번 턴 합 위력 " +
            $"{amount:+#;-#;0} / 누적 {TurnClashPowerBonus:+#;-#;0}");
    }

    public bool TryBreakWeakenedPart(BodyPart part)
    {
        return TryBreakWeakenedPart(
            part,
            ActiveDamageContext?.Attacker,
            ActiveDamageContext?.Action);
    }

    public bool TryBreakWeakenedPart(
        BodyPart part,
        Character source,
        BattleAction sourceAction = null)
    {
        if (bodyPartController == null)
            return false;

        return bodyPartController.TryBreakWeakenedPart(
            part,
            source,
            sourceAction);
    }

    //------------------------------------------------

    public virtual void TakeDirectDamage(
        int damage,
        Character source = null,
        BattleAction sourceAction = null)
    {
        if (damageController == null)
            return;

        damageController.TakeDirectDamage(
            damage,
            source,
            sourceAction);
    }

    //------------------------------------------------

    public virtual void TakeTrueDamage(
        int damage,
        StatusEffect sourceEffect)
    {
        if (damageController == null)
            return;

        damageController.TakeTrueDamage(
            damage,
            sourceEffect);
    }

    //------------------------------------------------

    public virtual void CheckDead()
    {
        CheckDead(
            ActiveDamageContext?.Attacker,
            ActiveDamageContext?.Action);
    }

    public virtual void CheckDead(
        Character killer,
        BattleAction sourceAction = null)
    {
        if (lifeController == null)
            return;

        // 1029 DMG-04: 턴 종료 정산 중에는 사망 판정과 부활 소모를 보류한다.
        // 최종 판정은 CommitTurnEndSettlement에서 한 번만 수행한다.
        if (IsTurnEndSettlementActive)
            return;

        lifeController.CheckDead(
            killer,
            sourceAction);
    }

    //------------------------------------------------

    protected virtual bool CanDie()
    {
        if (lifeController == null)
            return false;

        return lifeController.CanDie();
    }

    //------------------------------------------------

    public virtual void Die()
    {
        Die(
            null,
            null,
            ActiveDamageContext);
    }

    public virtual void Die(
        Character killer,
        BattleAction sourceAction = null,
        DamageContext damageContext = null)
    {
        if (lifeController == null)
            return;

        lifeController.Die(
            killer,
            sourceAction,
            damageContext);
    }

    //------------------------------------------------
    // Disabled / Weakened
    //------------------------------------------------

    protected virtual void OnBodyPartDisabled(BodyPart part)
    {
        StatusEffect effect =
            CreateDisabledDebuff(part);

        if (effect == null)
            return;

        statusController?.AddStatus(
            effect,
            this,
            part);
    }

    public void ApplyDisabledStatusForPart(BodyPart part)
    {
        if (part == null || part.IsBroken)
            return;

        OnBodyPartDisabled(part);
    }

    protected virtual StatusEffect CreateDisabledDebuff(
        BodyPart part)
    {
        return null;
    }
    //------------------------------------------------
    // 고유 파괴 루트용
    // 올라프 혈상 3스택, 유진 처형, 김삿갓 뼈 스택 등에서 사용
    //------------------------------------------------

    public void ForceBreakPart(BodyPart part)
    {
        ForceBreakPart(
            part,
            this,
            null);
    }

    public void ForceBreakPart(
        BodyPart part,
        Character source,
        BattleAction sourceAction = null)
    {
        if (bodyPartController == null)
            return;

        bodyPartController.ForceBreakPart(
            part,
            source,
            sourceAction);
    }

    //------------------------------------------------

    public virtual void OnBodyPartBroken(
        BodyPart part,
        StatusEffect disabledDebuff)
    {
        statusController?.RemoveStatusesFromSourcePart(
            part,
            StatusEffectRemoveReason.PartBroken);

        StatusEffect broken = CreateBrokenPartStatus(part);
        if (broken != null)
        {
            statusController?.AddStatus(
                broken,
                this,
                part);
        }
    }

    protected virtual StatusEffect CreateBrokenPartStatus(
        BodyPart part)
    {
        if (part == null)
            return null;

        return part.Type switch
        {
            PartType.HEAD => new BrokenHead(),
            PartType.LEFT_HAND => new BrokenArm(PartType.LEFT_HAND),
            PartType.RIGHT_HAND => new BrokenArm(PartType.RIGHT_HAND),
            PartType.LEGS => new BrokenLegs(),
            _ => null
        };
    }

    //------------------------------------------------
    // Character Status
    //------------------------------------------------

    public void AddStatus(StatusEffect effect, Character source)
    {
        statusController?.AddStatus(effect, source);
    }

    public void AddStatus(
        StatusEffect effect,
        Character source,
        BodyPart sourcePart)
    {
        statusController?.AddStatus(effect, source, sourcePart);
    }

    public StatusEffectApplyResult ApplyStatus(
        StatusEffect effect,
        Character source,
        BodyPart sourcePart,
        BattleAction sourceAction,
        int sourceExchangeIndex,
        SkillEffectTiming sourceEffectTiming,
        bool hasSourceEffectTiming)
    {
        return statusController?.AddStatus(
            effect,
            source,
            sourcePart,
            sourceAction,
            sourceExchangeIndex,
            sourceEffectTiming,
            hasSourceEffectTiming);
    }

    public void RemoveStatus(StatusEffect effect)
    {
        RemoveStatus(
            effect,
            StatusEffectRemoveReason.Manual);
    }

    public void RemoveStatus(
        StatusEffect effect,
        StatusEffectRemoveReason reason)
    {
        if (statusController == null)
            return;

        statusController.RemoveStatus(
            effect,
            reason);
    }

    public void RemoveAllPartStatuses(
        BodyPart part,
        StatusEffectRemoveReason reason)
    {
        statusController?.RemoveAllPartStatuses(
            part,
            reason);
    }

    public void RemoveBrokenStatusForPart(BodyPart part)
    {
        statusController?.RemoveBrokenStatusForPart(part);
        statusController?.RemoveStatusesFromSourcePart(
            part,
            StatusEffectRemoveReason.PartRecovered);
    }

    public void RemoveDisabledStatusForPart(BodyPart part)
    {
        statusController?.RemoveDisabledStatusForPart(part);
    }

    //------------------------------------------------

    public int AdjustPrestige(int delta)
    {
        if (resourceController == null)
            return 0;

        return resourceController.AdjustPrestige(
            delta);
    }

    public void AddPrestige(int amount)
    {
        if (resourceController == null)
            return;

        resourceController.AddPrestige(amount);
    }

    public int GetCustomResource(string key)
    {
        return resourceController?.GetResource(key) ?? 0;
    }

    public void SetCustomResource(
        string key,
        int value,
        int max = int.MaxValue)
    {
        resourceController?.SetResource(
            key,
            value,
            max);
    }

    public void AddCustomResource(
        string key,
        int amount,
        int max = int.MaxValue)
    {
        resourceController?.AddResource(
            key,
            amount,
            max);
    }

    public bool TryConsumeCustomResource(
        string key,
        int amount)
    {
        return resourceController != null &&
               resourceController.TryConsumeResource(
                   key,
                   amount);
    }

    public bool CanAffordEnergy(int amount)
    {
        return resourceController != null &&
               resourceController.CanAffordEnergy(amount);
    }

    public bool TryConsumeEnergy(
        int amount,
        BattleAction sourceAction = null,
        Skill sourceSkill = null)
    {
        return resourceController != null &&
               resourceController.TryConsumeEnergy(
                   amount,
                   sourceAction,
                   sourceSkill);
    }

    public void AddEnergy(
        int amount,
        CombatResourceChangeReason reason =
            CombatResourceChangeReason.SkillEffect,
        BattleAction sourceAction = null,
        Skill sourceSkill = null)
    {
        resourceController?.AddEnergy(
            amount,
            reason,
            sourceAction,
            sourceSkill);
    }

    public void IncreaseEnergyMaximum(int amount, bool fillToMaximum = true)
    {
        resourceController?.IncreaseEnergyMaximum(amount, fillToMaximum);
    }

    public void AdjustEnergyMaximum(int delta, bool fillToMaximum = false)
    {
        resourceController?.AdjustEnergyMaximum(delta, fillToMaximum);
    }

    public CharacterRuntimeSnapshot CaptureRuntimeSnapshot()
    {
        return CharacterRuntimeSnapshot.Capture(this);
    }

    //------------------------------------------------

    public int ModifyRoll(
        BattleAction action,
        int roll)
    {
        return
            roll +
            ResolveRollModification(
                action,
                roll).TotalModifier;
    }

    /// <summary>
    /// 1029 정본 DMG-01: 피해 기준 위력.
    /// 굴림 자체를 바꾸는 보정만 반영하며, 합 판정 전용 보정은 제외한다.
    /// </summary>
    public int ModifyDamageRoll(
        BattleAction action,
        int roll)
    {
        return
            roll +
            ResolveRollModification(
                action,
                roll).RollPowerModifier;
    }

    /// <summary>
    /// 굴림 보정을 굴림 자체(피해 기준)와 합 판정 전용으로 분류해 반환한다.
    /// 기존 ModifyRoll의 최종값은 두 축의 합과 동일하다.
    /// </summary>
    public RollModification ResolveRollModification(
        BattleAction action,
        int roll)
    {
        int rulebreakerBonus = action?.RulebreakerFlatPowerBonus ?? 0;

        // 0915 O-05에서 요구한 공통 훅. 현재 0916 올라프 확정 카드에는
        // modifier 면역을 사용하는 카드가 없으므로 SO에서 명시적으로 켠 경우에만 동작한다.
        if (action?.Skill?.IgnoresOwnerRollModifiers(action) == true)
        {
            int forcedPower =
                Mathf.Max(
                    1,
                    roll + rulebreakerBonus);

            return new RollModification(
                forcedPower - roll,
                0);
        }

        int value = roll + rulebreakerBonus;
        int commonShift = 0;
        int commonMaxReduction = 0;

        int fearPenalty =
            CommonStatusAlgebra.GetFearRollPenalty(
                StatusEffects);

        if (action?.OwnerPart != null)
        {
            fearPenalty =
                Mathf.Max(
                    fearPenalty,
                    CommonStatusAlgebra.GetFearRollPenalty(
                        action.OwnerPart.StatusEffects));
        }

        ApplyRollStatusList(
            StatusEffects,
            action,
            ref value,
            ref commonShift,
            ref commonMaxReduction);

        if (action?.OwnerPart != null)
        {
            ApplyRollStatusList(
                action.OwnerPart.StatusEffects,
                action,
                ref value,
                ref commonShift,
                ref commonMaxReduction);
        }

        if (mechanicController != null)
        {
            value =
                mechanicController.ModifyRoll(
                    action,
                    value);
        }

        // 0915 C-19: 직전 턴을 짓눌림으로 끝낸 보상은 다음 턴의
        // 모든 판정값 +1이다. 현재 Momentum band와 섞지 않는다.
        // 정본 DMG-01: 이 보상은 합 판정 전용이며 피해 위력에는 들어가지 않는다.
        int judgmentOnlyModifier = 0;

        if (battleContext?.Services?.MomentumManager?
                .HasLastStandJudgmentBonus(this) == true)
        {
            judgmentOnlyModifier = 1;
        }

        // 공용 상태이상은 "범위 전체 이동"과 "최댓값 절단"을 별도 누산한다.
        // 따라서 힘 +1 & 골절 1은 상쇄되지 않고 바닥 +1 / 천장 유지가 된다.
        int nonCommonDelta = value - roll;

        // 0922: Strength/Weakness는 Numeric 합산축,
        // Fear는 presence 여부에 따른 fixed -1 추가축이다.
        value += commonShift - fearPenalty;

        if (commonMaxReduction > 0 && action?.Skill != null)
        {
            int shiftedMaximum = Mathf.Max(
                1,
                action.Skill.MaxPower +
                nonCommonDelta +
                commonShift -
                fearPenalty -
                commonMaxReduction);

            value = Mathf.Min(value, shiftedMaximum);
        }

        // 힘/쇠약/공포/부위파괴/광기 등은 모두 굴림 자체를 바꾸는 보정이다.
        // 합 전용 보상은 위에서 분리했으므로 여기서는 피해 축만 남는다.
        return new RollModification(
            value - roll,
            judgmentOnlyModifier);
    }

    private static void ApplyRollStatusList(
        IReadOnlyList<StatusEffect> statuses,
        BattleAction action,
        ref int value,
        ref int commonShift,
        ref int commonMaxReduction)
    {
        if (statuses == null)
            return;

        foreach (StatusEffect effect in statuses)
        {
            if (effect == null)
                continue;

            // Fear는 아래 fixed presence axis에서 한 번만 처리한다.
            if (effect is OlafFearStatus)
                continue;

            if (effect is ICommonRollShiftStatus shiftStatus)
            {
                commonShift += shiftStatus.GetRollShift(action);
                continue;
            }

            if (effect is ICommonRollMaxReductionStatus maxStatus)
            {
                commonMaxReduction += Mathf.Max(
                    0,
                    maxStatus.GetMaxReduction(action));
                continue;
            }

            value = effect.ModifyRoll(action, value);
        }
    }

    public int ModifyExchangeRollCount(
        BattleAction action,
        int rollCount)
    {
        int value = Mathf.Max(1, rollCount);

        foreach (StatusEffect effect in StatusEffects)
        {
            if (effect != null)
            {
                value = Mathf.Max(
                    1,
                    effect.ModifyExchangeRollCount(
                        action,
                        value));
            }
        }

        if (action?.OwnerPart != null)
        {
            foreach (StatusEffect effect
                     in action.OwnerPart.StatusEffects)
            {
                if (effect != null)
                {
                    value = Mathf.Max(
                        1,
                        effect.ModifyExchangeRollCount(
                            action,
                            value));
                }
            }
        }

        return mechanicController == null
            ? value
            : mechanicController.ModifyExchangeRollCount(
                action,
                value);
    }

    public bool TryRequestExchangeReroll(
        ExchangeRerollContext context)
    {
        return mechanicController != null &&
               mechanicController.TryRequestExchangeReroll(
                   context);
    }

    public bool CanBreakPart(
        BodyPart part,
        BattleAction sourceAction)
    {
        return mechanicController == null ||
               mechanicController.CanBreakOwnerPart(
                   part,
                   sourceAction);
    }

    public bool CanUseSkill(
        BodyPart part,
        Skill skill)
    {
        if (battleContext?.TemporaryCards.IsBlocked(skill) == true) return false;
        if (skill == null)
            return false;

        if (part != null &&
            !BodyPartSkillAccessPolicy.Allows(
                part,
                skill.ActionType))
        {
            return false;
        }

        if (part == null)
        {
            bool hasGlobalStructuredSlots =
                combatRulesRuntime?.GetSlotCountForPart(null) > 0;
            if (!IsSingleHpTarget && !hasGlobalStructuredSlots)
                return false;
        }
        else if ((part.Owner != null && part.Owner != this) ||
                 part.IsBroken)
        {
            return false;
        }

        foreach (StatusEffect effect in StatusEffects)
        {
            if (effect == null)
                continue;

            if (!effect.CanUseSkill(part, skill))
                return false;
        }

        if (part != null)
        {
            foreach (StatusEffect effect in part.StatusEffects)
            {
                if (effect == null)
                    continue;

                if (!effect.CanUseSkill(part, skill))
                    return false;
            }
        }

        if (mechanicController != null &&
            !mechanicController.CanUseSkill(part, skill))
        {
            return false;
        }

        if (!skill.CanUseByResource(this))
            return false;

        return true;
    }

    public void NotifyBodyPartBreakBeforeDeath(
        BodyPartBreakEventContext context)
    {
        mechanicController?
            .NotifyBodyPartBreakBeforeDeath(
                context);
    }

    public T GetMechanic<T>() where T : CombatMechanic
    {
        if (mechanicController == null)
            return null;

        return mechanicController.GetMechanic<T>();
    }

    public virtual bool CanAIUse(
        Character owner,
        BodyPart part,
        BattleContext context)
    {
        return true;
    }

    public void AddItem(CharacterItem item)
    {
        if (buildController == null)
        {
            if (item == null)
                return;

            if (equippedItems.Contains(item))
                return;

            equippedItems.Add(item);
            return;
        }

        buildController.AddItem(item);
    }

    public void AddAugment(CharacterAugment augment)
    {
        if (buildController == null)
        {
            if (augment == null)
                return;

            if (equippedAugments.Contains(augment))
                return;

            equippedAugments.Add(augment);
            return;
        }

        buildController.AddAugment(augment);
    }

    public void AddBlock(int amount)
    {
        if (resourceController == null || amount <= 0)
            return;

        int modified =
            EmotionAugmentRuntimeHooks.ModifyBlockGain(
                this,
                amount);

        if (modified <= 0)
            return;

        resourceController.AddBlock(modified);

        EmotionAugmentRuntimeHooks.NotifyBlockGainResolved(
            this,
            amount,
            modified);
    }

    public void RemoveBlock(int amount)
    {
        resourceController?.RemoveBlock(amount);
    }

    public void ClearBlock()
    {
        if (resourceController == null)
            return;

        resourceController.ClearBlock();
    }

    public void AddPartStatus(
        BodyPart part,
        StatusEffect effect,
        Character source)
    {
        if (statusController == null)
            return;

        statusController.AddPartStatus(part, effect, source);
    }

    public StatusEffectApplyResult ApplyPartStatus(
        BodyPart part,
        StatusEffect effect,
        Character source,
        BattleAction sourceAction,
        int sourceExchangeIndex,
        SkillEffectTiming sourceEffectTiming,
        bool hasSourceEffectTiming)
    {
        if (statusController == null)
            return null;

        return statusController.AddPartStatus(
            part,
            effect,
            source,
            sourceAction,
            sourceExchangeIndex,
            sourceEffectTiming,
            hasSourceEffectTiming);
    }

    public void RemovePartStatus(
        BodyPart part,
        StatusEffect effect)
    {
        RemovePartStatus(
            part,
            effect,
            StatusEffectRemoveReason.Manual);
    }

    public void RemovePartStatus(
        BodyPart part,
        StatusEffect effect,
        StatusEffectRemoveReason reason)
    {
        if (statusController == null)
            return;

        statusController.RemovePartStatus(
            part,
            effect,
            reason);
    }

    public T GetPartStatus<T>(BodyPart part) where T : StatusEffect
    {
        if (statusController == null)
            return null;

        return statusController.GetPartStatus<T>(
            part);
    }

    public bool HasStatus<T>() where T : StatusEffect
    {
        if (statusController == null)
            return false;

        return statusController.HasStatus<T>();
    }

    public bool HasPartStatus<T>(BodyPart part) where T : StatusEffect
    {
        if (statusController == null)
            return false;

        return statusController.HasPartStatus<T>(
            part);
    }

    public void TakeStatusPartDamage(
        BodyPart targetPart,
        int damage,
        StatusEffect sourceEffect)
    {
        if (damageController == null)
            return;

        damageController.TakeStatusPartDamage(
            targetPart,
            damage,
            sourceEffect);
    }
}
