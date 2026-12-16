using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 캐릭터별 무기 상태/슬롯/궤적 제어기.
    /// - 빌야르: 도끼/방패
    /// - 명성(유진): 낙일(Slot1), 백우(Slot0), 적설(Slot2) + 기존 YujinWeaponVisual 공존
    /// - 히후미: 검/검집 및 발도·납도 상태
    /// 애니메이션에 베이크된 무기 본 Transform을 덮어쓰지 않고 오브젝트 활성/궤적 상태만 안전하게 제어합니다.
    /// </summary>
    public sealed class BattleWeaponController
    {
        private readonly Dictionary<GameObject, bool> savedActiveStates = new();
        private readonly List<TrailRenderer> activeTrails = new();
        private readonly List<MyeongseongWeaponAndPropSync> overriddenPropSyncs = new();

        public void ApplyWeaponState(
            PresentationParticipantHandle handle,
            PresentationWeaponState state,
            PresentationParticipantHandle opponent = null)
        {
            if (handle == null || state == PresentationWeaponState.KeepCurrent)
                return;

            Transform root = handle.EffectiveTransform;
            if (root == null) return;

            if (state == PresentationWeaponState.TrailOn || state == PresentationWeaponState.TrailOff)
            {
                bool enable = state == PresentationWeaponState.TrailOn;
                var trails = root.GetComponentsInChildren<TrailRenderer>(true);
                for (int i = 0; i < trails.Length; i++)
                {
                    if (trails[i] == null) continue;
                    trails[i].emitting = enable;
                    if (enable && !activeTrails.Contains(trails[i]))
                        activeTrails.Add(trails[i]);
                }
                return;
            }

            var propSync = root.GetComponentInChildren<MyeongseongWeaponAndPropSync>(true);
            if (propSync != null)
            {
                switch (state)
                {
                    case PresentationWeaponState.Slot0_Baeku:
                        TrackPropSync(propSync);
                        propSync.HideAllHeldProps();
                        propSync.ApplyWeaponVisibility(YujinWeaponType.Baeku);
                        return;
                    case PresentationWeaponState.Slot1_Nakil:
                        TrackPropSync(propSync);
                        propSync.HideAllHeldProps();
                        propSync.ApplyWeaponVisibility(YujinWeaponType.Nakil);
                        return;
                    case PresentationWeaponState.Slot2_Jeokseol:
                        TrackPropSync(propSync);
                        propSync.HideAllHeldProps();
                        propSync.ApplyWeaponVisibility(YujinWeaponType.Jeokseol);
                        return;
                    case PresentationWeaponState.HideAll:
                        TrackPropSync(propSync);
                        propSync.HideAllWeapons();
                        return;
                    case PresentationWeaponState.ShowDefault:
                        propSync.EndPresentationOverride();
                        return;
                    case PresentationWeaponState.LedgerProp:
                        TrackPropSync(propSync);
                        propSync.ShowLedgerProp(true);
                        return;
                    case PresentationWeaponState.TrapExplosiveHold:
                        TrackPropSync(propSync);
                        propSync.ShowHeldTrap(MyeongseongTrapKind.Explosive);
                        return;
                    case PresentationWeaponState.TrapResonanceHold:
                        TrackPropSync(propSync);
                        propSync.ShowHeldTrap(MyeongseongTrapKind.Resonance);
                        return;
                    case PresentationWeaponState.TrapContagionHold:
                        TrackPropSync(propSync);
                        propSync.ShowHeldTrap(MyeongseongTrapKind.Contagion);
                        return;
                    case PresentationWeaponState.TrapExplosiveThrow:
                    case PresentationWeaponState.TrapResonanceThrow:
                    case PresentationWeaponState.TrapContagionThrow:
                    {
                        TrackPropSync(propSync);
                        MyeongseongTrapKind kind = state == PresentationWeaponState.TrapExplosiveThrow
                            ? MyeongseongTrapKind.Explosive
                            : (state == PresentationWeaponState.TrapResonanceThrow
                                ? MyeongseongTrapKind.Resonance
                                : MyeongseongTrapKind.Contagion);
                        Vector3 targetPos = opponent?.EffectiveTransform != null
                            ? opponent.EffectiveTransform.position
                            : root.position + root.forward * 2.5f;
                        propSync.ThrowTrap(kind, targetPos);
                        return;
                    }
                    case PresentationWeaponState.HideProps:
                        propSync.HideAllHeldProps();
                        return;
                }
            }

            if (state == PresentationWeaponState.Slot0_Baeku ||
                state == PresentationWeaponState.Slot1_Nakil ||
                state == PresentationWeaponState.Slot2_Jeokseol)
            {
                ApplyMyeongseongWeaponSlot(root, state);
                return;
            }

            if (state == PresentationWeaponState.HideAll)
            {
                ToggleWeaponsByKeyword(root, false, "weapon", "sword", "axe", "shield", "도끼", "방패", "낙일", "백우", "적설", "검");
            }
            else if (state == PresentationWeaponState.ShowDefault)
            {
                RestoreSavedStates();
            }
        }

        private void TrackPropSync(MyeongseongWeaponAndPropSync sync)
        {
            if (sync == null) return;
            sync.BeginPresentationOverride();
            if (!overriddenPropSyncs.Contains(sync))
                overriddenPropSyncs.Add(sync);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || overriddenPropSyncs.Count == 0)
                return;

            for (int i = 0; i < overriddenPropSyncs.Count; i++)
            {
                if (overriddenPropSyncs[i] != null)
                    overriddenPropSyncs[i].TickThrownProps(deltaTime);
            }
        }

        public void StopAllTrails()
        {
            for (int i = 0; i < activeTrails.Count; i++)
            {
                if (activeTrails[i] != null)
                    activeTrails[i].emitting = false;
            }
            activeTrails.Clear();
        }

        public void RestoreSavedStates()
        {
            StopAllTrails();
            foreach (var kv in savedActiveStates)
            {
                if (kv.Key != null)
                    kv.Key.SetActive(kv.Value);
            }
            savedActiveStates.Clear();

            for (int i = 0; i < overriddenPropSyncs.Count; i++)
            {
                if (overriddenPropSyncs[i] != null)
                {
                    overriddenPropSyncs[i].CleanupThrownProps();
                    overriddenPropSyncs[i].EndPresentationOverride();
                }
            }
            overriddenPropSyncs.Clear();
        }

        private void ApplyMyeongseongWeaponSlot(Transform root, PresentationWeaponState state)
        {
            bool showBaeku = state == PresentationWeaponState.Slot0_Baeku;
            bool showNakil = state == PresentationWeaponState.Slot1_Nakil;
            bool showJeokseol = state == PresentationWeaponState.Slot2_Jeokseol;

            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == root) continue;
                string n = t.name;
                if (n.Contains("백우") || n.IndexOf("Baek", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SetActiveTracked(t.gameObject, showBaeku);
                else if (n.Contains("낙일") || n.IndexOf("Nakil", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SetActiveTracked(t.gameObject, showNakil);
                else if (n.Contains("적설") || n.IndexOf("Jeokseol", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SetActiveTracked(t.gameObject, showJeokseol);
            }
        }

        private void ToggleWeaponsByKeyword(Transform root, bool active, params string[] keywords)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null || t == root) continue;
                string lower = t.name.ToLowerInvariant();
                for (int k = 0; k < keywords.Length; k++)
                {
                    if (lower.Contains(keywords[k]))
                    {
                        SetActiveTracked(t.gameObject, active);
                        break;
                    }
                }
            }
        }

        private void SetActiveTracked(GameObject go, bool active)
        {
            if (go == null) return;
            if (!savedActiveStates.ContainsKey(go))
                savedActiveStates[go] = go.activeSelf;
            if (go.activeSelf != active)
                go.SetActive(active);
        }
    }
}
