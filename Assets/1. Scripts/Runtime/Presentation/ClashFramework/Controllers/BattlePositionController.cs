using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    /// <summary>
    /// 상대 거리 기반 전투 이동, 위치 보정, 방향 정렬 및 복귀를 관리합니다.
    /// 월드 절대 좌표를 하드코딩하지 않으며, 전투 로직의 판정 Transform이 아닌 Visual/Mover 대상을 제어합니다.
    /// </summary>
    public sealed class BattlePositionController
    {
        public struct StagingTargets
        {
            public Vector3 FirstPosition;
            public Vector3 SecondPosition;
            public Quaternion FirstRotation;
            public Quaternion SecondRotation;
        }

        public StagingTargets ComputeStagingTargets(
            PresentationParticipantHandle first,
            PresentationParticipantHandle second,
            SkillPresentationSO firstSkill,
            SkillPresentationSO secondSkill,
            RollSegmentData firstSeg,
            RollSegmentData secondSeg,
            ClashPresentationConfigSO config,
            bool isOneSided,
            bool useOriginalOrigins = false)
        {
            Vector3 p1 = useOriginalOrigins && first != null
                ? first.OriginalWorldPosition
                : (first?.EffectiveTransform != null ? first.EffectiveTransform.position : Vector3.zero);
            Quaternion r1 = useOriginalOrigins && first != null
                ? first.OriginalWorldRotation
                : (first?.EffectiveTransform != null ? first.EffectiveTransform.rotation : Quaternion.identity);

            if (second == null ||
                (first?.Character != null && ReferenceEquals(first.Character, second.Character)))
            {
                return new StagingTargets
                {
                    FirstPosition = p1,
                    SecondPosition = p1,
                    FirstRotation = r1,
                    SecondRotation = r1
                };
            }

            Vector3 p2 = useOriginalOrigins
                ? second.OriginalWorldPosition
                : (second.EffectiveTransform != null ? second.EffectiveTransform.position : Vector3.forward * 4f);

            Vector3 dir = p2 - p1;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f)
            {
                dir = first?.EffectiveTransform != null ? first.EffectiveTransform.forward : Vector3.forward;
                dir.y = 0f;
            }
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            dir.Normalize();

            float scale1 = BattlePresentationContext.ResolveActorVisualScale(first);
            float scale2 = BattlePresentationContext.ResolveActorVisualScale(second);
            float pairScale = Mathf.Max(scale1, scale2);

            float defaultDist = (config != null
                ? (isOneSided ? config.DefaultOneSidedDistance : config.DefaultClashDistance)
                : 2.4f) * pairScale;

            float d1 = firstSkill != null
                ? (isOneSided ? firstSkill.ResolveAttackDistance(firstSeg) : firstSkill.ResolveClashDistance(firstSeg)) * scale1
                : defaultDist;

            float d2 = secondSkill != null
                ? (isOneSided ? secondSkill.ResolveAttackDistance(secondSeg) : secondSkill.ResolveClashDistance(secondSeg)) * scale2
                : defaultDist;

            bool firstRanged = firstSkill != null && firstSkill.IsRangedSkill;
            bool secondRanged = secondSkill != null && secondSkill.IsRangedSkill;

            // 무기별 사거리 차이 조율:
            // - 일방공격 또는 상대 스킬 없음: 공격자 스킬의 거리를 그대로 사용 (임의 평균/확대 금지)
            // - 양측 모두 근접 합: 두 요구 거리의 평균 (최소 0.5m)
            // - 한쪽만 원거리: 근접 쪽이 접근하고 원거리 쪽은 사거리 유지
            // - 양측 모두 원거리: 현재 거리 유지 (최대 요구 거리 이내)
            float desiredDist;
            if (isOneSided)
            {
                float activeDist = firstSkill != null ? d1 : (secondSkill != null ? d2 : defaultDist);
                desiredDist = firstRanged || secondRanged
                    ? Mathf.Max(Vector3.Distance(new Vector3(p1.x, 0f, p1.z), new Vector3(p2.x, 0f, p2.z)), activeDist)
                    : Mathf.Max(0.4f, activeDist);
            }
            else if (firstRanged && secondRanged)
                desiredDist = Mathf.Max(Vector3.Distance(new Vector3(p1.x, 0f, p1.z), new Vector3(p2.x, 0f, p2.z)), Mathf.Max(d1, d2));
            else if (firstRanged || secondRanged)
                desiredDist = Mathf.Max(0.8f, Mathf.Min(d1, d2));
            else if (secondSkill == null)
                desiredDist = Mathf.Max(0.4f, d1);
            else if (firstSkill == null)
                desiredDist = Mathf.Max(0.4f, d2);
            else
                desiredDist = Mathf.Max(0.5f, (d1 + d2) * 0.5f);

            Vector3 anchorMid = (p1 + p2) * 0.5f;
            Vector3 t1, t2;

            PresentationPositionAnchor anchorMode = firstSeg != null
                ? firstSeg.PositionAnchor
                : (firstSkill != null ? firstSkill.PositionAnchor : PresentationPositionAnchor.ClashMidpoint);

            if (isOneSided)
            {
                // 일방/단독 연출에서는 피격자(t2)는 항상 원래 자리(p2)를 유지합니다.
                t2 = p2;
                if (firstRanged ||
                    anchorMode == PresentationPositionAnchor.AttackerOrigin ||
                    anchorMode == PresentationPositionAnchor.CurrentPosition)
                {
                    // '제자리에서만 재생' 또는 제자리 기준점: 공격자도 이동하지 않고 원래 자리(p1)에서 그대로 재생합니다.
                    t1 = p1;
                }
                else
                {
                    t1 = p2 - dir * desiredDist;
                }
            }
            else if (firstRanged && secondRanged)
            {
                t1 = p1;
                t2 = p2;
            }
            else if (firstRanged && !secondRanged)
            {
                t1 = p1;
                t2 = p1 + dir * desiredDist;
            }
            else if (secondRanged && !firstRanged)
            {
                t2 = p2;
                t1 = p2 - dir * desiredDist;
            }
            else if (anchorMode == PresentationPositionAnchor.TargetRelative)
            {
                t2 = p2;
                t1 = p2 - dir * desiredDist;
            }
            else if (anchorMode == PresentationPositionAnchor.AttackerOrigin)
            {
                t1 = p1;
                t2 = p1 + dir * desiredDist;
            }
            else if (anchorMode == PresentationPositionAnchor.CurrentPosition)
            {
                t1 = p1;
                t2 = p2;
            }
            else
            {
                t1 = anchorMid - dir * (desiredDist * 0.5f);
                t2 = anchorMid + dir * (desiredDist * 0.5f);
            }

            // 지면 높이 유지 (원래 각 참가자 Y 또는 Ground Alignment)
            t1.y = p1.y;
            t2.y = p2.y;

            Quaternion qForward = Quaternion.LookRotation(dir, Vector3.up);
            if (firstSeg != null)
            {
                if (firstSeg.AttackerOffset.sqrMagnitude > 0.0001f)
                    t1 += qForward * (firstSeg.AttackerOffset * scale1);
                if (firstSeg.TargetOffset.sqrMagnitude > 0.0001f)
                    t2 += qForward * (firstSeg.TargetOffset * scale1);
            }

            if (secondSeg != null && secondSeg.AttackerOffset.sqrMagnitude > 0.0001f)
            {
                Quaternion q2 = Quaternion.LookRotation(-dir, Vector3.up);
                t2 += q2 * (secondSeg.AttackerOffset * scale2);
            }

            Quaternion rot1 = ComputeFacing(t1, t2, firstSeg?.FacingMode ?? PresentationFacingMode.FaceOpponent, first);
            Quaternion rot2 = ComputeFacing(t2, t1, secondSeg?.FacingMode ?? PresentationFacingMode.FaceOpponent, second);

            return new StagingTargets
            {
                FirstPosition = t1,
                SecondPosition = t2,
                FirstRotation = rot1,
                SecondRotation = rot2
            };
        }

        public void ApplyWorldPosition(PresentationParticipantHandle handle, Vector3 position, Quaternion rotation)
        {
            if (handle == null) return;
            Transform t = handle.EffectiveTransform;
            if (t == null) return;

            t.SetPositionAndRotation(position, rotation);
        }

        public void ApplyLocalOffset(PresentationParticipantHandle handle, Vector3 startPos, Quaternion baseRot, Vector3 localDelta, float tNormalized)
        {
            if (handle?.EffectiveTransform == null) return;
            Vector3 worldDelta = baseRot * (localDelta * tNormalized);
            handle.EffectiveTransform.position = startPos + worldDelta;
        }

        public void RestoreOriginalPoseImmediate(PresentationParticipantHandle handle)
        {
            if (handle == null || handle.IsDeadInPresentation) return;
            Transform t = handle.EffectiveTransform;
            if (t == null) return;
            t.SetPositionAndRotation(handle.OriginalWorldPosition, handle.OriginalWorldRotation);
        }

        private static Quaternion ComputeFacing(
            Vector3 from,
            Vector3 to,
            PresentationFacingMode mode,
            PresentationParticipantHandle handle)
        {
            if (mode == PresentationFacingMode.KeepCurrent && handle?.EffectiveTransform != null)
                return handle.EffectiveTransform.rotation;

            Vector3 flat = to - from;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.0001f)
                return handle?.EffectiveTransform != null ? handle.EffectiveTransform.rotation : Quaternion.identity;

            if (mode == PresentationFacingMode.AwayFromOpponent)
                flat = -flat;

            return Quaternion.LookRotation(flat.normalized, Vector3.up);
        }
    }
}
