using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// 스킬 전용 Camera Rig Prefab의 Runtime Registry.
/// 자식 CinemachineCamera 이름을 CameraKey로 사용한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class SkillCutsceneCameraRig :
    MonoBehaviour
{
    [SerializeField]
    private string overviewCameraKey =
        "CM_Overview";

    [SerializeField]
    private int activePriority =
        250;

    [SerializeField]
    private int inactivePriority =
        -10;

    [SerializeField]
    private CinemachineBrain brain;

    private readonly Dictionary<
        string,
        CinemachineCamera> cameras =
            new Dictionary<
                string,
                CinemachineCamera>(
                    StringComparer
                        .OrdinalIgnoreCase);

    private CinemachineBlendDefinition
        originalBlend;

    private bool hasOriginalBlend;

    public Transform RigRoot =>
        transform;

    public CinemachineBrain Brain =>
        brain;

    public string OverviewCameraKey =>
        overviewCameraKey;

    private void Awake()
    {
        Rebuild();
        ResolveBrain();
        CaptureOriginalBlend();
    }

    private void OnEnable()
    {
        Rebuild();
        ResolveBrain();
        CaptureOriginalBlend();
    }

    public void ConfigureBrain(
        CinemachineBrain value)
    {
        brain =
            value;

        CaptureOriginalBlend();
    }

    public void Rebuild()
    {
        cameras.Clear();

        CinemachineCamera[] found =
            GetComponentsInChildren<
                CinemachineCamera>(
                    true);

        foreach (CinemachineCamera camera
                 in found)
        {
            if (camera == null)
                continue;

            cameras[camera.name] =
                camera;

            camera.Priority =
                inactivePriority;
        }
    }

    public IReadOnlyCollection<string>
        GetCameraKeys()
    {
        Rebuild();
        return cameras.Keys;
    }

    public CinemachineCamera GetCamera(
        string key)
    {
        if (string.IsNullOrWhiteSpace(
                key))
        {
            return null;
        }

        if (cameras.Count == 0)
            Rebuild();

        return cameras.TryGetValue(
                key,
                out CinemachineCamera camera)
            ? camera
            : null;
    }

    public Transform GetPoseTransform(
        string key)
    {
        CinemachineCamera camera =
            GetCamera(key);

        if (camera == null)
            return null;

        SkillCutsceneCameraBindingRoot
            bindingRoot =
                camera.GetComponentInParent<
                    SkillCutsceneCameraBindingRoot>();

        return bindingRoot != null
            ? bindingRoot.transform
            : camera.transform;
    }

    public bool Activate(
        string key,
        CinemachineBlendDefinition.Styles style,
        float duration,
        AnimationCurve customCurve)
    {
        CinemachineCamera target =
            GetCamera(key);

        if (target == null)
        {
            Debug.LogWarning(
                "[SkillCutsceneCameraRig] " +
                $"CameraKey를 찾지 못했습니다: {key}",
                this);

            return false;
        }

        ResolveBrain();
        ApplyBlend(
            style,
            duration,
            customCurve);

        foreach (CinemachineCamera camera
                 in cameras.Values)
        {
            if (camera == null)
                continue;

            camera.Priority =
                camera == target
                    ? activePriority
                    : inactivePriority;
        }

        return true;
    }

    public void RestoreOverview()
    {
        ResolveBrain();

        if (brain != null)
        {
            brain.DefaultBlend =
                new CinemachineBlendDefinition(
                    CinemachineBlendDefinition
                        .Styles
                        .EaseOut,
                    0.2f);
        }

        // Skill Rig의 모든 카메라를 비활성 우선순위로 내리면
        // 기존 BattleCinemachineRig의 Overview가 다시 Live가 된다.
        foreach (CinemachineCamera camera
                 in cameras.Values)
        {
            if (camera != null)
            {
                camera.Priority =
                    inactivePriority;
            }
        }
    }

    public void RestoreOriginalBlend()
    {
        if (brain != null &&
            hasOriginalBlend)
        {
            brain.DefaultBlend =
                originalBlend;
        }
    }

    private void ResolveBrain()
    {
        if (brain != null)
            return;

        // 런타임에서는 반드시 메인 카메라의 CinemachineBrain을 최우선 선택 (에디터 프리뷰의 숨겨진 Brain 오염 방지)
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            brain = mainCam.GetComponent<CinemachineBrain>();
            if (brain != null)
                return;
        }

        CinemachineBrain[] allBrains = FindObjectsByType<CinemachineBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allBrains.Length; i++)
        {
            CinemachineBrain candidate = allBrains[i];
            if (candidate == null) continue;
            if ((candidate.gameObject.hideFlags & HideFlags.HideAndDontSave) != 0)
                continue;

            brain = candidate;
            return;
        }
    }

    private void CaptureOriginalBlend()
    {
        if (brain == null ||
            hasOriginalBlend)
        {
            return;
        }

        originalBlend =
            brain.DefaultBlend;

        hasOriginalBlend =
            true;
    }

    private void ApplyBlend(
        CinemachineBlendDefinition.Styles style,
        float duration,
        AnimationCurve customCurve)
    {
        if (brain == null)
            return;

        CinemachineBlendDefinition definition =
            new CinemachineBlendDefinition(
                style,
                Mathf.Max(
                    0f,
                    duration));

        if (style ==
                CinemachineBlendDefinition
                    .Styles
                    .Custom &&
            customCurve != null)
        {
            definition =
                TryAssignCustomCurve(
                    definition,
                    customCurve);
        }

        brain.DefaultBlend =
            definition;
    }

    private static CinemachineBlendDefinition
        TryAssignCustomCurve(
            CinemachineBlendDefinition definition,
            AnimationCurve curve)
    {
        object boxed =
            definition;

        Type type =
            typeof(
                CinemachineBlendDefinition);

        FieldInfo field =
            type.GetField(
                "CustomCurve",
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic);

        if (field != null)
        {
            field.SetValue(
                boxed,
                curve);

            return
                (CinemachineBlendDefinition)
                boxed;
        }

        PropertyInfo property =
            type.GetProperty(
                "CustomCurve",
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic);

        if (property != null &&
            property.CanWrite)
        {
            property.SetValue(
                boxed,
                curve);

            return
                (CinemachineBlendDefinition)
                boxed;
        }

        return definition;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        // Prefab 편집 화면에서 월드 좌표계 기준 아군(-X) / 적군(+X) / 카메라(-Z) 기준을 시각적으로 표시
        Matrix4x4 prevMatrix = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;

        // 중앙 원점 (0, 0, 0) 및 바닥 기준선
        Gizmos.color = new Color(1f, 0.85f, 0.25f, 0.7f);
        Gizmos.DrawLine(new Vector3(-1.2f, 0.02f, 0f), new Vector3(1.2f, 0.02f, 0f));

        // 아군 기준 위치 (-X, 파란색)
        Gizmos.color = new Color(0.25f, 0.65f, 1f, 0.85f);
        Gizmos.DrawWireCube(new Vector3(-1.0f, 0.85f, 0f), new Vector3(0.45f, 1.7f, 0.45f));

        // 적군 기준 위치 (+X, 빨간색)
        Gizmos.color = new Color(1f, 0.35f, 0.35f, 0.85f);
        Gizmos.DrawWireCube(new Vector3(1.0f, 0.85f, 0f), new Vector3(0.45f, 1.7f, 0.45f));

        // 기본 시청자/카메라 방향 (-Z, 초록색 화살표)
        Gizmos.color = new Color(0.3f, 0.95f, 0.55f, 0.8f);
        Gizmos.DrawLine(new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0.05f, -2.5f));
        Gizmos.DrawSphere(new Vector3(0f, 0.05f, -2.5f), 0.08f);

        Gizmos.matrix = prevMatrix;
    }
#endif
}