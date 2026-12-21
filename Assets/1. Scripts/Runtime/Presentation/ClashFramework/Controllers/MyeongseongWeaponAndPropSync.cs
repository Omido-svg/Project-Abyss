using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    public enum MyeongseongTrapKind
    {
        None = 0,
        Explosive = 1,
        Resonance = 2,
        Contagion = 3
    }

    /// <summary>
    /// 명성(천명/Yujin)의 3종 무기(백우·적설·낙일), 무기별 Idle 상태,
    /// 그리고 전술 프롭(장부, 폭발·공명·전염 덫)의 표시 및 투척을 담당하는 Presentation 전용 동기화 컴포넌트.
    /// 전투 로직(YujinMechanic)은 읽기 전용으로만 조회합니다.
    /// </summary>
    public sealed class MyeongseongWeaponAndPropSync : MonoBehaviour
    {
        [Header("Weapons (Bone-Parented Visuals)")]
        public GameObject BaekwooLeft;
        public GameObject BaekwooRight;
        public GameObject Jeokseol;
        public GameObject Nakil;

        [Header("Held Tactical Props (Hand-Parented)")]
        public GameObject HeldLedger;
        public GameObject HeldExplosiveTrap;
        public GameObject HeldResonanceTrap;
        public GameObject HeldContagionTrap;

        [Header("Throwable Trap Prefabs")]
        public GameObject ThrowableExplosivePrefab;
        public GameObject ThrowableResonancePrefab;
        public GameObject ThrowableContagionPrefab;

        [Header("Hand Anchors")]
        public Transform LeftHandBone;
        public Transform RightHandBone;

        [Header("Idle Animator State Names")]
        public string IdleStateBaeku = "MS_Idle_Baekwoo";
        public string IdleStateJeokseol = "MS_Idle_Jeokseol";
        public string IdleStateNakil = "MS_Idle_Nakil";

        private Yujin ownerYujin;
        private Animator visualAnimator;
        private YujinWeaponType? lastSyncedWeapon;
        private bool overriddenByPresentation;
        private readonly List<GameObject> activeThrownProps = new();

        public bool IsOverriddenByPresentation => overriddenByPresentation;

        private void Awake()
        {
            CacheReferences();
            HideAllHeldProps();
        }

        private void OnEnable()
        {
            CacheReferences();
            SyncFromMechanicIfIdle(force: true);
        }

        private void LateUpdate()
        {
            if (!overriddenByPresentation)
                SyncFromMechanicIfIdle(force: false);
        }

        private void OnDestroy()
        {
            CleanupThrownProps();
        }

        public void CacheReferences()
        {
            if (ownerYujin == null)
                ownerYujin = GetComponentInParent<Yujin>();
            if (visualAnimator == null)
                visualAnimator = GetComponent<Animator>();

            if (BaekwooLeft == null || BaekwooRight == null || Nakil == null || Jeokseol == null ||
                LeftHandBone == null || RightHandBone == null)
            {
                Transform[] all = GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null) continue;
                    switch (t.name)
                    {
                        case "백우_L": if (BaekwooLeft == null) BaekwooLeft = t.gameObject; break;
                        case "백우_R": if (BaekwooRight == null) BaekwooRight = t.gameObject; break;
                        case "적설": if (Jeokseol == null) Jeokseol = t.gameObject; break;
                        case "낙일": if (Nakil == null) Nakil = t.gameObject; break;
                        case "Prop_Ledger": if (HeldLedger == null) HeldLedger = t.gameObject; break;
                        case "Prop_ExplosiveTrap": if (HeldExplosiveTrap == null) HeldExplosiveTrap = t.gameObject; break;
                        case "Prop_ResonanceTrap": if (HeldResonanceTrap == null) HeldResonanceTrap = t.gameObject; break;
                        case "Prop_ContagionTrap": if (HeldContagionTrap == null) HeldContagionTrap = t.gameObject; break;
                        case "mixamorig:LeftHand": if (LeftHandBone == null) LeftHandBone = t; break;
                        case "mixamorig:RightHand": if (RightHandBone == null) RightHandBone = t; break;
                    }
                }
            }
        }

        public void BeginPresentationOverride()
        {
            CacheReferences();
            overriddenByPresentation = true;
        }

        public void EndPresentationOverride()
        {
            overriddenByPresentation = false;
            HideAllHeldProps();
            SyncFromMechanicIfIdle(force: true);
        }

        public void SyncFromMechanicIfIdle(bool force)
        {
            YujinWeaponType targetWeapon = ownerYujin != null && ownerYujin.YujinMechanic != null
                ? ownerYujin.YujinMechanic.CurrentWeapon
                : YujinWeaponType.Baeku;

            if (!force && lastSyncedWeapon.HasValue && lastSyncedWeapon.Value == targetWeapon)
                return;

            lastSyncedWeapon = targetWeapon;
            ApplyWeaponVisibility(targetWeapon);
            ApplyIdleState(targetWeapon);
        }

        public void ApplyWeaponVisibility(YujinWeaponType weapon)
        {
            CacheReferences();
            bool baeku = weapon == YujinWeaponType.Baeku;
            bool jeokseol = weapon == YujinWeaponType.Jeokseol;
            bool nakil = weapon == YujinWeaponType.Nakil;

            if (BaekwooLeft != null) BaekwooLeft.SetActive(baeku);
            if (BaekwooRight != null) BaekwooRight.SetActive(baeku);
            if (Jeokseol != null) Jeokseol.SetActive(jeokseol);
            if (Nakil != null) Nakil.SetActive(nakil);
        }

        public void HideAllWeapons()
        {
            CacheReferences();
            if (BaekwooLeft != null) BaekwooLeft.SetActive(false);
            if (BaekwooRight != null) BaekwooRight.SetActive(false);
            if (Jeokseol != null) Jeokseol.SetActive(false);
            if (Nakil != null) Nakil.SetActive(false);
        }

        public void HideAllHeldProps()
        {
            if (HeldLedger != null) HeldLedger.SetActive(false);
            if (HeldExplosiveTrap != null) HeldExplosiveTrap.SetActive(false);
            if (HeldResonanceTrap != null) HeldResonanceTrap.SetActive(false);
            if (HeldContagionTrap != null) HeldContagionTrap.SetActive(false);
        }

        public void ShowLedgerProp(bool show)
        {
            CacheReferences();
            BeginPresentationOverride();
            HideAllHeldProps();
            if (show)
            {
                HideAllWeapons();
                if (HeldLedger != null) HeldLedger.SetActive(true);
            }
        }

        public void ShowHeldTrap(MyeongseongTrapKind kind)
        {
            CacheReferences();
            BeginPresentationOverride();
            HideAllWeapons();
            HideAllHeldProps();

            GameObject target = GetHeldTrapObject(kind);
            if (target != null)
                target.SetActive(true);
        }

        public void ThrowTrap(MyeongseongTrapKind kind, Vector3 targetWorldPos)
        {
            CacheReferences();
            HideAllHeldProps();

            GameObject prefab = GetThrowableTrapPrefab(kind);
            GameObject heldFallback = GetHeldTrapObject(kind);
            GameObject source = prefab != null ? prefab : heldFallback;
            if (source == null)
                return;

            Vector3 startPos = RightHandBone != null
                ? RightHandBone.position
                : transform.position + Vector3.up * 0.78f + transform.forward * 0.30f;

            // 적 발 아래 지면(targetWorldPos)에 정확히 착지하도록 좌표 산출
            Vector3 toTarget = targetWorldPos - transform.position;
            toTarget.y = 0f;
            Vector3 landingPos;
            if (toTarget.sqrMagnitude < 0.04f)
            {
                landingPos = transform.position + transform.forward * 2.2f;
                landingPos.y = transform.position.y + 0.025f;
            }
            else
            {
                landingPos = new Vector3(targetWorldPos.x, targetWorldPos.y + 0.025f, targetWorldPos.z);
            }

            GameObject instance = Instantiate(source, startPos, Quaternion.identity);
            instance.name = $"Thrown_{kind}Trap_Visual";
            if (!Application.isPlaying)
                instance.hideFlags = HideFlags.HideAndDontSave;

            // 프리뷰 카메라 레이어 일치 보장
            int targetLayer = gameObject.layer;
            var allTr = instance.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTr.Length; i++)
                allTr[i].gameObject.layer = targetLayer;

            instance.SetActive(true);

            // Preserve world scale when cloning from a hand-parented mesh
            if (prefab == null && heldFallback != null)
                instance.transform.localScale = heldFallback.transform.lossyScale;

            var runner = instance.AddComponent<ThrownTrapVisualRunner>();
            runner.Launch(startPos, landingPos, arc: 0.72f, flight: 0.42f, linger: 2.2f);
            activeThrownProps.Add(instance);
        }

        /// <summary>
        /// Edit Mode 프리뷰 및 Play Mode 모두에서 투척된 덫 포물선 비행을 프레임 단위로 갱신합니다.
        /// </summary>
        public void TickThrownProps(float deltaTime)
        {
            if (activeThrownProps.Count == 0 || deltaTime <= 0f)
                return;

            for (int i = activeThrownProps.Count - 1; i >= 0; i--)
            {
                GameObject go = activeThrownProps[i];
                if (go == null)
                {
                    activeThrownProps.RemoveAt(i);
                    continue;
                }

                var runner = go.GetComponent<ThrownTrapVisualRunner>();
                if (runner == null)
                    continue;

                if (runner.Step(deltaTime, externalTick: true))
                {
                    activeThrownProps.RemoveAt(i);
                    DestroySafe(go);
                }
            }
        }

        public void CleanupThrownProps()
        {
            for (int i = 0; i < activeThrownProps.Count; i++)
            {
                if (activeThrownProps[i] != null)
                    DestroySafe(activeThrownProps[i]);
            }
            activeThrownProps.Clear();
        }

        private static void DestroySafe(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying)
                Destroy(go);
            else
                DestroyImmediate(go);
        }

        private GameObject GetHeldTrapObject(MyeongseongTrapKind kind) => kind switch
        {
            MyeongseongTrapKind.Explosive => HeldExplosiveTrap,
            MyeongseongTrapKind.Resonance => HeldResonanceTrap,
            MyeongseongTrapKind.Contagion => HeldContagionTrap,
            _ => null
        };

        private GameObject GetThrowableTrapPrefab(MyeongseongTrapKind kind) => kind switch
        {
            MyeongseongTrapKind.Explosive => ThrowableExplosivePrefab,
            MyeongseongTrapKind.Resonance => ThrowableResonancePrefab,
            MyeongseongTrapKind.Contagion => ThrowableContagionPrefab,
            _ => null
        };

        private void ApplyIdleState(YujinWeaponType weapon)
        {
            if (visualAnimator == null || !visualAnimator.isActiveAndEnabled || visualAnimator.runtimeAnimatorController == null)
                return;

            string stateName = weapon switch
            {
                YujinWeaponType.Jeokseol => IdleStateJeokseol,
                YujinWeaponType.Nakil => IdleStateNakil,
                _ => IdleStateBaeku
            };

            if (!string.IsNullOrEmpty(stateName))
            {
                int hash = Animator.StringToHash(stateName);
                if (visualAnimator.HasState(0, hash))
                    visualAnimator.CrossFade(hash, 0.12f, 0);
            }
        }

        private sealed class ThrownTrapVisualRunner : MonoBehaviour
        {
            private Vector3 startPos;
            private Vector3 endPos;
            private float arcHeight;
            private float flightDuration;
            private float lingerDuration;
            private float elapsed;
            private bool launched;
            private Vector3 initialScale;
            private int lastExternalTickFrame = -1;

            public void Launch(Vector3 start, Vector3 end, float arc, float flight, float linger)
            {
                startPos = start;
                endPos = end;
                arcHeight = Mathf.Max(0.15f, arc);
                flightDuration = Mathf.Max(0.1f, flight);
                lingerDuration = Mathf.Max(0.2f, linger);
                elapsed = 0f;
                initialScale = transform.localScale;
                launched = true;
            }

            public bool Step(float dt, bool externalTick)
            {
                if (!launched) return false;
                if (externalTick)
                    lastExternalTickFrame = Time.frameCount;

                elapsed += Mathf.Max(0f, dt);

                if (elapsed < flightDuration)
                {
                    float u = Mathf.Clamp01(elapsed / flightDuration);
                    Vector3 pos = Vector3.Lerp(startPos, endPos, u);
                    pos.y += 4f * arcHeight * u * (1f - u);
                    transform.position = pos;
                    transform.Rotate(new Vector3(320f, 540f, 180f) * dt, Space.Self);
                    return false;
                }

                transform.position = endPos;
                // 덫 메쉬의 원반 두께(0.07m)가 로컬 Z축이므로 X=-90° 회전으로 지면에 납작하게 윗면(문양)이 보이도록 안착
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(-90f, 0f, 0f), Mathf.Clamp01(dt * 16f));

                float lingerElapsed = elapsed - flightDuration;
                if (lingerElapsed >= lingerDuration)
                {
                    return true;
                }
                if (lingerElapsed > lingerDuration - 0.3f)
                {
                    float fade = Mathf.Clamp01((lingerDuration - lingerElapsed) / 0.3f);
                    transform.localScale = initialScale * Mathf.Max(0.01f, fade);
                }
                return false;
            }

            private void Update()
            {
                if (!Application.isPlaying || !launched) return;
                if (lastExternalTickFrame == Time.frameCount) return;

                if (Step(Time.deltaTime, externalTick: false))
                    Destroy(gameObject);
            }
        }
    }
}
