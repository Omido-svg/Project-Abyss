using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BattleManager : MonoBehaviour
{
    [Header("Battle Roster")]
    [SerializeField] private BattleRosterController rosterController;
    [SerializeField] private bool autoInitializeOnAwake = true;
    [SerializeField] private bool autoStartBattle = true;

    [Header("Battle Rules")]
    [SerializeField]
    private BattleRuleSettings battleRuleSettings = new();

    [Header("Battle UI")]
    [SerializeField] private BattleUIManager battleUIManager;

    [Header("Gameplay v5 Run Context (optional)")]
    [SerializeField] private bool hasConfiguredEmotion;
    [SerializeField] private EmotionType configuredEmotion = EmotionType.Awe;
    [SerializeField] private EmotionAugmentCatalog emotionAugmentCatalog;
    private RunProgressionState configuredRunProgression;

    [Header("Animation")]
    [SerializeField] private BattleAnimationDirector battleAnimationDirector;

    public BattleContext BattleContext { get; private set; }
    public Character SelectedCharacter { get; set; }

    public TurnManager TurnManager { get; private set; }
    public ActionManager ActionManager { get; private set; }
    public MomentumManager MomentumManager { get; private set; }
    public BattleLogger BattleLogger { get; private set; }
    public SpeedManager SpeedManager { get; private set; }
    public DamageManager DamageManager { get; private set; }
    public ClashManager ClashManager { get; private set; }
    public ActionResolver ActionResolver { get; private set; }
    public ClashBuilder ClashBuilder { get; private set; }
    public AIManager AIManager { get; private set; }

    public BattleRosterController RosterController => rosterController;
    public BattleUIManager BattleUIManager => battleUIManager;
    public BattleRuleSettings BattleRules => battleRuleSettings;
    public EmotionType? ConfiguredEmotion =>
        hasConfiguredEmotion ? configuredEmotion : null;
    public EmotionAugmentCatalog EmotionAugmentCatalog => emotionAugmentCatalog;
    public RunProgressionState ConfiguredRunProgression => configuredRunProgression;

    public bool IsInitialized => initializedSuccessfully;
    public bool IsEndingOrEnded => endingOrEnded;

    public event Action<BattleContext> BattlePrepared;

    private readonly BattleLifecycleGuard lifecycleGuard = new();

    private bool initializationStarted;
    private bool charactersCleanedUp;
    private bool initializedSuccessfully;
    private bool endingOrEnded;
    private bool destroyed;

    private void Awake()
    {
        BattlePlaybackSpeedController.EnsureInstalled(this);
        ResolveSceneReferences();

        if (autoInitializeOnAwake)
            InitializeBattle();
    }

    private IEnumerator Start()
    {
        yield return null;

        if (!autoStartBattle ||
            !initializedSuccessfully ||
            endingOrEnded ||
            destroyed)
        {
            yield break;
        }

        Debug.Log("===== Battle Start =====");
        StartBattle();
    }

    public bool InitializeBattle()
    {
        if (initializedSuccessfully)
            return true;

        if (initializationStarted ||
            endingOrEnded ||
            destroyed)
        {
            return false;
        }

        initializationStarted = true;

        try
        {
            ResolveSceneReferences();

            if (!TryResolveRoster(
                    out Character player,
                    out List<Character> enemies))
            {
                throw new InvalidOperationException(
                    "Battle Roster를 구성하지 못했습니다.");
            }

            ValidateRoster(player, enemies);
            InitializeContext(player, enemies);
            CreateManagers();
            InitializeCharacters();
            // R6 production stepwise is enabled after character mechanics register.
            ProductionReactionActivation.Activate(BattleContext);

            battleUIManager?.BuildParticipantButtons(
                BattleContext);

            SelectedCharacter = BattleContext.Player;

            if (!lifecycleGuard.MarkReady())
            {
                throw new InvalidOperationException(
                    "BattleLifecycleGuard를 Ready 상태로 전환하지 못했습니다.");
            }

            initializedSuccessfully = true;

            BattlePrepared?.Invoke(BattleContext);

            Debug.Log("===== Battle Ready =====");
            return true;
        }
        catch (Exception exception)
        {
            HandleInitializationFailure(exception);
            return false;
        }
    }

    public bool ConfigureRoster(
        Character playerSource,
        IReadOnlyList<Character> enemySources,
        bool instantiateCopies = true)
    {
        if (initializationStarted || initializedSuccessfully)
        {
            Debug.LogWarning(
                "[BattleManager] Roster는 InitializeBattle 이전에만 변경할 수 있습니다.");

            return false;
        }

        if (rosterController == null)
        {
            rosterController =
                GetComponent<BattleRosterController>();

            if (rosterController == null)
                rosterController = gameObject.AddComponent<BattleRosterController>();
        }

        rosterController.ConfigureSources(
            playerSource,
            enemySources,
            instantiateCopies);

        return true;
    }

    public void AssignRosterController(
        BattleRosterController controller)
    {
        if (initializationStarted)
            return;

        rosterController = controller;
    }


    public void SetAutoLifecycle(
        bool initializeOnAwake,
        bool startAutomatically)
    {
        if (initializationStarted)
            return;

        autoInitializeOnAwake = initializeOnAwake;
        autoStartBattle = startAutomatically;
    }

    private bool TryResolveRoster(
        out Character player,
        out List<Character> enemies)
    {
        player = null;
        enemies = new List<Character>();

        if (rosterController != null &&
            rosterController.HasConfiguredPlayer)
        {
            if (!rosterController.TryBuildRoster(
                    out BattleRosterSnapshot snapshot))
            {
                return false;
            }

            player = snapshot.Player;
            enemies.AddRange(snapshot.Enemies);
            return true;
        }

        Debug.LogError(
            "[BattleManager] BattleRosterController에 Player/Enemy Roster가 구성되어 있지 않습니다. " +
            "구형 Scene 직렬화 Roster fallback은 제거되었습니다.");

        return false;
    }

    private static void ValidateRoster(
        Character player,
        IReadOnlyList<Character> enemies)
    {
        if (player == null)
            throw new InvalidOperationException("Player가 없습니다.");

        if (enemies == null || enemies.Count == 0)
            throw new InvalidOperationException("Enemy가 하나도 없습니다.");

        HashSet<Character> unique = new() { player };

        foreach (Character enemy in enemies)
        {
            if (enemy == null)
            {
                throw new InvalidOperationException(
                    "Enemy 목록에 null이 포함되어 있습니다.");
            }

            if (!unique.Add(enemy))
            {
                throw new InvalidOperationException(
                    "같은 Character Instance가 여러 전투 슬롯에 중복 등록되었습니다.");
            }
        }
    }

    private void ResolveSceneReferences()
    {
        if (rosterController == null)
            rosterController = GetComponent<BattleRosterController>();

        if (battleUIManager == null)
            battleUIManager = FindFirstObjectByType<BattleUIManager>();
    }

    private void InitializeContext(
        Character player,
        List<Character> enemies)
    {
        battleRuleSettings ??=
            new BattleRuleSettings();
        battleRuleSettings.Normalize();

        BattleContext =
            new BattleContext
            {
                Player = player,
                Enemies = enemies,
                Rules = battleRuleSettings,
                SelectedEmotion =
                    hasConfiguredEmotion
                        ? configuredEmotion
                        : null,
                EmotionAugmentCatalog = emotionAugmentCatalog,
                RunProgression = configuredRunProgression,
                SkillUpgrades = configuredRunProgression?.SkillUpgrades ??
                                new SkillUpgradeState()
            };

        // 12-01 사본 모델 — 장착 단계 창구(EquippedSource)는 플레이어 로드아웃이 생긴 뒤
        // InitializeCharacters에서 묶는다(여기선 아직 CombatRulesRuntime이 없다). 지난 전투의 묶음은 먼저 푼다.
        BattleContext.SkillUpgrades.EquippedSource = null;

        BattleContext.EffectResolver =
            new BattleEffectResolver(BattleContext);
    }

    private void CreateManagers()
    {
        BattleRuntimeComposition runtimeComposition =
            BattleRuntimeFactory.Create(
                BattleContext,
                this,
                battleAnimationDirector,
                lifecycleGuard,
                HandleTurnFatalError);

        BattleLogger = runtimeComposition.BattleLogger;
        ActionManager = runtimeComposition.ActionManager;
        MomentumManager = runtimeComposition.MomentumManager;
        SpeedManager = runtimeComposition.SpeedManager;
        DamageManager = runtimeComposition.DamageManager;
        ClashManager = runtimeComposition.ClashManager;
        ActionResolver = runtimeComposition.ActionResolver;
        ClashBuilder = runtimeComposition.ClashBuilder;
        AIManager = runtimeComposition.AIManager;
        TurnManager = runtimeComposition.TurnManager;
    }

    private void InitializeCharacters()
    {
        Character player = BattleContext?.Player;

        if (player != null)
        {
            player.Initialize(BattleContext);
            RestoreRunSkillLoadout(player);
            player.ForceRecalculateHP();

            // 12-01 사본 모델 — 장착한 스킬의 강화 단계는 플레이어 로드아웃의 사본이 정한다.
            // 런이 SkillUpgradeState를 전투마다 공유하므로 매 전투 묶음을 갱신한다.
            BattleContext.SkillUpgrades.EquippedSource =
                player.CombatRulesRuntime?.Loadout;
        }

        if (BattleContext?.Enemies == null)
            return;

        foreach (Character enemy in BattleContext.Enemies)
        {
            if (enemy == null)
                continue;

            enemy.Initialize(BattleContext);
            enemy.ForceRecalculateHP();
        }
    }

    /// <summary>
    /// 런이 들고 온 스킬 보유 풀 · 장착 상태를 플레이어 로드아웃에 복원한다(13b).
    /// 런 상태가 없거나 복원에 실패하면 캐릭터 에셋의 시작 로드아웃을 그대로 쓴다.
    /// </summary>
    private void RestoreRunSkillLoadout(Character player)
    {
        CharacterSkillLoadoutState state =
            BattleContext?.RunProgression?.PlayerSkillLoadout;
        CharacterSkillLoadoutRuntime loadout =
            player?.CombatRulesRuntime?.Loadout;

        if (state == null || loadout == null)
            return;

        if (!loadout.TryRestoreState(state, out string reason))
        {
            Debug.LogWarning(
                "[BattleManager] 런 스킬 로드아웃 복원 실패 — 에셋 시작 로드아웃으로 진행합니다: " + reason,
                this);
        }
    }

    /// <summary>
    /// Phase C run state를 전투에 공유합니다. 전투 초기화 이후에는 변경하지 않습니다.
    /// </summary>
    public bool ConfigureRunProgression(
        RunProgressionState runProgression)
    {
        if (initializationStarted || initializedSuccessfully)
        {
            Debug.LogWarning(
                "[BattleManager] 전투 초기화 후에는 Run Progression을 변경할 수 없습니다.",
                this);
            return false;
        }

        configuredRunProgression = runProgression;
        return true;
    }

    /// <summary>
    /// Run/테스트 Composition Root가 전투 초기화 전에 감정과 증강 Catalog를 주입한다.
    /// 이미 전투가 초기화된 뒤 감정을 바꾸면 기존 증강 상태와 충돌할 수 있으므로 거부한다.
    /// </summary>
    public bool ConfigureEmotionProgression(
        EmotionType? emotion,
        EmotionAugmentCatalog catalog)
    {
        if (initializationStarted || initializedSuccessfully)
        {
            Debug.LogWarning(
                "[BattleManager] 전투 초기화 후에는 감정 Progression 설정을 변경할 수 없습니다.",
                this);
            return false;
        }

        // 감정이 선택된 전투는 열광 레벨업 시 반드시 증강 Catalog가 필요하다.
        // null 주입이 들어왔더라도 이미 Scene/Composition Root가 유효한 Catalog를
        // 구성해 둔 상태라면 그 참조를 보존한다.
        if (emotion.HasValue && catalog == null)
        {
            if (emotionAugmentCatalog != null)
            {
                Debug.LogWarning(
                    "[BattleManager][EMOTION_CATALOG_WIRING] null Catalog 주입을 거부하고 " +
                    "기존 EmotionAugmentCatalog 참조를 보존합니다.",
                    this);

                catalog = emotionAugmentCatalog;
            }
            else
            {
                Debug.LogError(
                    "[BattleManager][EMOTION_CATALOG_WIRING] 감정이 선택되었지만 " +
                    "EmotionAugmentCatalog가 없습니다. 열광 증강 제안을 만들 수 없어 " +
                    "감정 Progression 구성을 거부합니다.",
                    this);
                return false;
            }
        }

        hasConfiguredEmotion = emotion.HasValue;

        if (emotion.HasValue)
            configuredEmotion = emotion.Value;

        emotionAugmentCatalog = catalog;
        return true;
    }

    public void StartBattle()
    {
        if (!initializedSuccessfully &&
            !InitializeBattle())
        {
            return;
        }

        if (endingOrEnded || destroyed)
        {
            Debug.LogWarning(
                "[BattleManager] 종료되었거나 파괴된 전투는 시작할 수 없습니다.");

            return;
        }

        if (TurnManager == null)
        {
            Debug.LogWarning(
                "BattleManager : TurnManager가 없습니다.");

            return;
        }

        BattleEvent battleEvent = BattleContext?._battleEvent;

        if (battleEvent == null || battleEvent.IsDisposed)
        {
            Debug.LogWarning(
                "[BattleManager] BattleEvent가 없거나 이미 Dispose되었습니다.");

            return;
        }

        charactersCleanedUp = false;

        TurnManager.StartBattle();

        if (TurnManager.IsBattleRunning)
            battleUIManager?.RefreshAllBodyPartButtons();
    }

    public bool IsWaitingForEmotionAugmentChoice =>
        HasPendingEmotionAugmentOffer();

    public void NextTurn()
    {
        if (!initializedSuccessfully ||
            endingOrEnded ||
            destroyed ||
            TurnManager == null ||
            TurnManager.IsResolving)
        {
            return;
        }

        // 증강 선택 패널을 잠시 내려둔 상태라도 PendingOffer 자체는 유지된다.
        // 선택을 완료하기 전에는 START/다음 턴 해석을 절대 허용하지 않는다.
        if (HasPendingEmotionAugmentOffer())
        {
            Debug.Log(
                "[BattleManager] 감정 증강을 먼저 선택해야 다음 턴을 시작할 수 있습니다.");

            RequestEmotionAugmentPresentation();
            return;
        }

        if (ActionManager == null ||
            BattleContext == null ||
            BattleContext.Player == null)
        {
            return;
        }

        int playerSlotCount =
            ActionManager.CountSlots(BattleContext.Player);

        if (playerSlotCount <= 0)
        {
            Debug.LogWarning(
                "플레이어 ActionSlot이 하나도 없습니다. " +
                "최소 하나 이상의 행동을 선택해야 턴을 진행할 수 있습니다.");

            ActionManager.PrintSlots(
                "NEXT TURN BLOCKED - CURRENT SLOTS");

            return;
        }

        ActionManager.PrintSlots("BEFORE RESOLVE");

        BattlePlaybackSpeedController.Instance?
            .SetResolutionActive(true);
        BattleResolutionUiController.BeginCurrentResolution();
        TurnManager.ResolveTurn(OnTurnResolved);

        if (!TurnManager.IsResolving)
        {
            BattlePlaybackSpeedController.Instance?
                .SetResolutionActive(false);
            BattleResolutionUiController.EndCurrentResolution();
        }
    }

    private void OnTurnResolved()
    {
        BattlePlaybackSpeedController.Instance?
            .SetResolutionActive(false);
        BattleResolutionUiController.EndCurrentResolution();

        if (endingOrEnded ||
            destroyed ||
            !initializedSuccessfully)
        {
            return;
        }

        battleUIManager?.RefreshAllBodyPartButtons();

        if (CheckBattleEnd())
        {
            EndBattle();
            return;
        }

        // 열광 레벨업에서 감정 증강 제안이 만들어졌다면 다음 턴을 시작하지 않는다.
        // 패널은 잠시 최소화할 수 있지만 PendingOffer를 고르기 전까지 전투 진행은 잠긴다.
        if (HasPendingEmotionAugmentOffer())
        {
            Debug.Log(
                "[BattleManager] 감정 증강 선택 대기 / 다음 턴 시작 보류.");

            RequestEmotionAugmentPresentation();
            return;
        }

        AdvanceToNextTurnAfterResolution();
    }

    public bool ContinueAfterEmotionAugmentChoice()
    {
        if (endingOrEnded ||
            destroyed ||
            !initializedSuccessfully ||
            TurnManager == null ||
            TurnManager.IsResolving)
        {
            return false;
        }

        // 한 번의 턴 종료에서 여러 열광 레벨업이 발생했다면 다음 제안을 먼저 고른다.
        if (HasPendingEmotionAugmentOffer())
        {
            RequestEmotionAugmentPresentation();
            return false;
        }

        if (CheckBattleEnd())
        {
            EndBattle();
            return false;
        }

        AdvanceToNextTurnAfterResolution();
        return true;
    }

    private bool HasPendingEmotionAugmentOffer()
    {
        return BattleContext?.Services?
                   .EmotionAugmentManager?
                   .PendingOffer != null;
    }

    private void RequestEmotionAugmentPresentation()
    {
        BattleContext?.Services?
            .EmotionAugmentManager?
            .RequestPendingOfferPresentation();
    }

    private void AdvanceToNextTurnAfterResolution()
    {
        TurnManager?.NextTurn();
        battleUIManager?.RefreshAllBodyPartButtons();

        if (CheckBattleEnd())
            EndBattle();
    }

    public void ResetPlayerActions()
    {
        Character player =
            BattleContext?.Player;

        if (player == null ||
            ActionManager == null)
        {
            return;
        }

        PlanningActionCancellationService cancellation =
            new PlanningActionCancellationService(
                ActionManager);

        int cancelled =
            cancellation.CancelOwner(
                player,
                out string failureReason);

        if (!string.IsNullOrWhiteSpace(
                failureReason))
        {
            Debug.LogWarning(
                $"[BATTLE] Player planning reset partially failed. " +
                $"Cancelled={cancelled}, Reason={failureReason}");
        }
        else
        {
            Debug.Log(
                $"[BATTLE] Player planning reset. " +
                $"Cancelled={cancelled}, Energy={player.CurrentEnergy}/{player.MaxEnergy}");
        }

        battleUIManager?.RefreshAllBodyPartButtons();
    }

    private bool CheckBattleEnd()
    {
        if (BattleContext?.Player == null)
            return true;

        if (BattleContext.Player.IsDead)
            return true;

        if (BattleContext.Enemies == null ||
            BattleContext.Enemies.Count == 0)
        {
            return true;
        }

        foreach (Character enemy in BattleContext.Enemies)
        {
            if (enemy != null && !enemy.IsDead)
                return false;
        }

        return true;
    }

    public void EndBattle()
    {
        EndBattleInternal("Battle completed");
    }

    private void EndBattleInternal(string reason)
    {
        if (endingOrEnded)
            return;

        // 종료 플래그를 가장 먼저 세워 OnDisable -> OnDestroy 연쇄 호출에서
        // 동일한 종료/Presentation 정리가 두 번 실행되지 않게 한다.
        endingOrEnded = true;

        if (BattlePlaybackSpeedController.Instance != null)
        {
            RunCleanupStep(
                "BattlePlaybackSpeedController.SetResolutionActive",
                () => BattlePlaybackSpeedController.Instance.SetResolutionActive(false));
        }

        RunCleanupStep(
            "BattleResolutionUI.EndCurrentResolution",
            BattleResolutionUiController.EndCurrentResolution);

        BattleEvent battleEvent = BattleContext?._battleEvent;

        try
        {
            RunCleanupStep(
                "TurnManager.EndBattle",
                () => TurnManager?.EndBattle());

            RunCleanupStep(
                "BattleEvent.RaiseBattleEnded",
                () => battleEvent?.RaiseBattleEnded());



            RunCleanupStep(
                "R6.StepwiseReactionEnd",
                () => ProductionReactionActivation.Deactivate(BattleContext));
            RunCleanupStep(
                "Character Mechanics",
                CleanupCharacters);

            RunCleanupStep(
                "ActionManager.Clear",
                () => ActionManager?.Clear());

            RunCleanupStep(
                "Battle UI Refresh",
                () => battleUIManager?.RefreshAllBodyPartButtons());

            Debug.Log(
                "===== Battle End ===== " +
                $"Reason={reason}");
        }
        finally
        {
            RunCleanupStep(
                "BattleEvent.Dispose",
                () => battleEvent?.Dispose());
        }
    }

    private void OnDisable()
    {
        if (!Application.isPlaying ||
            destroyed ||
            !initializedSuccessfully ||
            endingOrEnded ||
            TurnManager == null ||
            !TurnManager.IsBattleRunning)
        {
            return;
        }

        EndBattleInternal("BattleManager disabled");
    }

    private void OnDestroy()
    {
        if (destroyed)
            return;

        destroyed = true;

        if (!endingOrEnded)
            EndBattleInternal("BattleManager destroyed");

        ActionManager?.Dispose();

        if (BattleContext != null)
            BattleContext.Services = null;

        lifecycleGuard.Dispose();
        if (rosterController != null)
            rosterController.ReleaseSpawnedRoster();
    }

    private void HandleTurnFatalError(Exception exception)
    {
        if (endingOrEnded)
            return;

        Debug.LogError(
            "[BattleManager] 턴 처리 실패로 전투를 안전 종료합니다.");

        if (exception != null)
            Debug.LogException(exception);

        EndBattleInternal("Turn processing failure");
    }

    private void HandleInitializationFailure(Exception exception)
    {
        initializedSuccessfully = false;
        endingOrEnded = true;

        lifecycleGuard.Fault(exception);

        Debug.LogError(
            "[BattleManager] 전투 초기화에 실패했습니다.");

        if (exception != null)
            Debug.LogException(exception);

        try
        {
            CleanupCharacters();
        }
        finally
        {
            BattleContext?._battleEvent?.Dispose();
            ActionManager?.Dispose();

            if (BattleContext != null)
                BattleContext.Services = null;

            battleUIManager?.ClearParticipantButtons();
            if (rosterController != null)
            rosterController.ReleaseSpawnedRoster();
            enabled = false;
        }
    }

    private static void RunCleanupStep(
        string phase,
        Action cleanup)
    {
        if (cleanup == null)
            return;

        try
        {
            cleanup();
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[BattleManager] 전투 종료 정리 실패 / " +
                $"Phase={phase}");

            Debug.LogException(exception);
        }
    }

    private void CleanupCharacters()
    {
        if (charactersCleanedUp)
            return;

        if (BattleContext?.AllCharacters == null)
            return;

        charactersCleanedUp = true;

        foreach (Character character in BattleContext.AllCharacters)
        {
            if (character == null)
                continue;

            try
            {
                character.UnregisterMechanics();
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[BattleManager] 캐릭터 메커닉 해제 실패 / " +
                    $"Character={character.name}");

                Debug.LogException(exception);
            }
        }
    }
}
