using System;

namespace ProjectAbyss.Presentation.Clash
{
    public enum PresentationEventType
    {
        Animation = 0,
        Movement = 1,
        Rotation = 2,
        Weapon = 3,
        Vfx = 4,
        Sfx = 5,
        Reaction = 6,
        Camera = 7,
        CameraShake = 8,
        FacialExpression = 9,
        ShaderEffect = 10,
        HitStop = 11,
        RollUi = 12,
        EnvironmentEffect = 13,
        Lighting=14, Letterbox=15, Overlay=16, ScreenEffect=17,
        TimeScale=18, CameraNoise=19, PostProcessing=20,
        Custom = 99
    }

    public enum PresentationEventCondition
    {
        Always = 0,
        OnClashWin = 1,
        OnClashLose = 2,
        OnClashTie = 3,
        OnDamageDealt = 4,
        OnOneSided = 5,
        OnCritical = 6,
        OnKill = 7,
        OnPartBreak = 8,
        OnStagger = 9,
        OnDefenseResolution = 10
    }

    public enum PresentationSocketType
    {
        Root = 0,
        Head = 1,
        Chest = 2,
        Pelvis = 3,
        LeftArm = 4,
        RightArm = 5,
        LeftLeg = 6,
        RightLeg = 7,
        WeaponTip = 8,
        WeaponTrailStart = 9,
        WeaponTrailEnd = 10,
        Muzzle = 11,
        Ground = 12,
        CameraFocus = 13,
        Custom = 99
    }

    public enum PresentationFacingMode
    {
        FaceOpponent = 0,
        KeepCurrent = 1,
        FaceActionDirection = 2,
        AwayFromOpponent = 3
    }

    public enum PresentationPositionAnchor
    {
        ClashMidpoint = 0,
        TargetRelative = 1,
        AttackerOrigin = 2,
        CurrentPosition = 3
    }

    public enum PresentationRootMotionPolicy
    {
        ExternalMovementOnly = 0,
        UseAnimationRootMotion = 1,
        HybridCurveOffset = 2
    }

    public enum PresentationReturnPolicy
    {
        ReturnAtClashEnd = 0,
        HoldUntilNextAction = 1,
        ImmediateReturn = 2
    }

    public enum PresentationReactionType
    {
        None = 0,
        LightHit = 1,
        HeavyHit = 2,
        SlashHit = 3,
        BluntHit = 4,
        Knockback = 5,
        Block = 6,
        Dodge = 7,
        ClashLose = 8,
        Stagger = 9,
        PartBreak = 10,
        Death = 11,
        CombatMove = 12,
        CombatRetreat = 13,
        Idle = 14,
        Custom = 99
    }

    public enum PresentationRepeatHitPolicy
    {
        RestartClip = 0,
        CrossFadeAlternate = 1,
        ShortenBlend = 2,
        IgnoreIfPlaying = 3
    }

    public enum PresentationWeaponState
    {
        KeepCurrent = 0,
        ShowDefault = 1,
        HideAll = 2,
        Unsheathed = 3,
        Sheathed = 4,
        Slot0_Baeku = 10,
        Slot1_Nakil = 11,
        Slot2_Jeokseol = 12,
        TrailOn = 20,
        TrailOff = 21,
        LedgerProp = 30,
        TrapExplosiveHold = 31,
        TrapResonanceHold = 32,
        TrapContagionHold = 33,
        TrapExplosiveThrow = 34,
        TrapResonanceThrow = 35,
        TrapContagionThrow = 36,
        HideProps = 37
    }

    public enum PresentationCameraPreset
    {
        KeepCurrent = 0,
        Overview = 1,
        FocusBetween = 2,
        FocusAttacker = 3,
        FocusDefender = 4,
        ClashCloseUp = 5,
        ImpactZoom = 6
    }

    public enum PresentationCameraMode
    {
        Preset = 0,
        CinemachineRig = 1
    }

    public enum PresentationCameraRigAnchor
    {
        CombatFrameMidpoint = 0,
        AttackerRoot = 1,
        DefenderRoot = 2,
        WorldOrigin = 3
    }

    public enum PresentationCameraTargetBinding
    {
        KeepRigDefault = 0,
        Attacker = 1,
        Defender = 2,
        Midpoint = 3,
        AttackerSocket = 4,
        DefenderSocket = 5,
        None = 6
    }

    public enum PresentationCameraBlendStyle
    {
        EaseInOut = 0,
        Cut = 1,
        EaseIn = 2,
        EaseOut = 3,
        HardIn = 4,
        HardOut = 5,
        Linear = 6,
        Custom = 7
    }

    public enum PresentationHitStopScope
    {
        BothCharacters = 0,
        AttackerOnly = 1,
        DefenderOnly = 2,
        CharactersAndVfx = 3
    }

    public enum ClashExchangeOutcome
    {
        None = 0,
        FirstWon = 1,
        SecondWon = 2,
        Tie = 3,
        OneSidedFirst = 4,
        OneSidedSecond = 5,
        Cancelled = 6
    }

    public enum PresentationActorSide
    {
        Attacker = 0,
        Target = 1,
        World = 2
    }
}
