#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    public enum ValidationSeverity
    {
        Info,
        Warning,
        Error
    }

    public sealed class PresentationValidationIssue
    {
        public ValidationSeverity Severity;
        public string Code;
        public string Message;
        public int RollSegmentIndex = -1;
        public int EventIndex = -1;
    }

    /// <summary>
    /// Phase 12.5: SkillPresentationSO 및 CharacterReactionProfileSO 자동 정합성 검증기.
    /// 공격 굴림과 방어/비피해 특수 굴림을 구분하여 오탐 없이 오류/경고를 검출합니다.
    /// </summary>
    public static class PresentationValidator
    {
        public static List<PresentationValidationIssue> ValidateSkillPresentation(
            SkillPresentationSO asset,
            GameObject optionalCharacterPrefab = null)
        {
            var issues = new List<PresentationValidationIssue>();
            if (asset == null)
            {
                issues.Add(new PresentationValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = "NULL_ASSET",
                    Message = "SkillPresentationSO가 null입니다."
                });
                return issues;
            }

            // 1. Skill ID binding check
            SkillDefinition matchedSkill = null;
            if (string.IsNullOrWhiteSpace(asset.SkillId))
            {
                issues.Add(new PresentationValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = "MISSING_SKILL_ID",
                    Message = "SkillId가 비어 있습니다. 기존 SkillDefinition.SkillId와 연결하세요."
                });
            }
            else
            {
                matchedSkill = FindSkillDefinitionById(asset.SkillId);
                var catalog=Resources.Load<SkillPresentationRegistrySO>("SkillPresentationRegistry");
                bool pending=catalog && catalog.UnassignedPresentations.Contains(asset) && !catalog.SkillPresentations.Contains(asset);
                if (matchedSkill && asset.SkillId.StartsWith("yujin.", System.StringComparison.Ordinal))
                {
                    string suffix = asset.SkillId == "yujin.prestige.certain_execution" ? "repeat"
                        : matchedSkill.ActionType != ActionType.NormalAttack && matchedSkill.ActionType != ActionType.Duel ? null
                        : matchedSkill.Color == SkillColor.Blue ? "blue"
                        : matchedSkill.ActionType == ActionType.Duel ? "duel_red" : "normal_red";
                    bool swap = asset.SkillId == "yujin.preparation.hwanhyeong.attack" || asset.SkillId == "yujin.preparation.hwanhyeong.defense";
                    if (suffix != null || swap)
                    {
                        foreach (var weapon in new[] { YujinWeaponType.Baeku, YujinWeaponType.Jeokseol, YujinWeaponType.Nakil })
                        {
                            var expected = swap ? "yujin.preparation.hwanhyeong." + weapon.ToString().ToLowerInvariant()
                                : SkillPresentationRegistrySO.WeaponTemplateId(weapon, suffix);
                            var target = asset.ResolveWeaponFollowUp(weapon);
                            if (!target || target.SkillId != expected || !catalog || catalog.FindSkillPresentation(expected) != target ||
                                target.HasWeaponFollowUp || target.RollSegments == null || target.RollSegments.Count == 0)
                                issues.Add(new PresentationValidationIssue { Severity = ValidationSeverity.Error,
                                    Code = "WRONG_WEAPON_TEMPLATE", Message = $"{weapon} 공용 연출을 확인하세요. 필요 ID {expected}" });
                        }
                    }
                }
                if (matchedSkill == null && !pending && !(catalog && catalog.IsWeaponTemplate(asset)))
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Warning,
                        Code = "UNLINKED_SKILL_ID",
                        Message = $"프로젝트 내 SkillDefinition에서 SkillId '{asset.SkillId}'를 찾을 수 없습니다."
                    });
                }
            }

            // 2. Roll segments presence (Lead-In + Shared Weapon Follow-Up wrapper skills delegate rolls to FollowUp skills!)
            if (asset.HasWeaponFollowUp)
            {
                if (!asset.FollowUpBaekuSkill || !asset.FollowUpJeokseolSkill || !asset.FollowUpNakilSkill)
                    issues.Add(new PresentationValidationIssue { Severity = ValidationSeverity.Error, Code = "INCOMPLETE_WEAPON_SET", Message = "백우·적설·낙일 연출을 모두 연결하세요." });
            }
            if (asset.HasWeaponFollowUp && (asset.RollSegments == null || asset.RollSegments.Count == 0))
            {
                for (int li = 0; li < (asset.LeadInClips?.Count ?? 0); li++)
                {
                    var lc = asset.LeadInClips[li];
                    if (lc == null || lc.Clip == null)
                    {
                        issues.Add(new PresentationValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            Code = "MISSING_LEADIN_CLIP",
                            Message = $"LeadInClips[{li}]에 AnimationClip이 비어 있습니다."
                        });
                    }
                }
                return issues;
            }

            if (asset.RollSegments == null || asset.RollSegments.Count == 0)
            {
                issues.Add(new PresentationValidationIssue
                {
                    Severity = ValidationSeverity.Error,
                    Code = "NO_ROLL_SEGMENTS",
                    Message = "RollSegments가 비어 있습니다. 최소 1개 이상의 굴림 구간이 필요합니다."
                });
                return issues;
            }

            bool isNoRollSkill =
                (matchedSkill != null && (matchedSkill.ActionType == ActionType.Preparation || matchedSkill.ActionType == ActionType.Prestige)) ||
                (!string.IsNullOrWhiteSpace(asset.SkillId) &&
                 (asset.SkillId.IndexOf(".preparation.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                  asset.SkillId.IndexOf(".prestige.", StringComparison.OrdinalIgnoreCase) >= 0));

            if (!isNoRollSkill && matchedSkill != null && asset.RollSegments.Count < matchedSkill.EffectiveRollCount)
            {
                issues.Add(new PresentationValidationIssue
                {
                    Severity = ValidationSeverity.Warning,
                    Code = "FEWER_SEGMENTS_THAN_ROLLS",
                    Message = $"SkillDefinition 굴림 수({matchedSkill.EffectiveRollCount})보다 RollSegments({asset.RollSegments.Count})가 적습니다. 부족한 굴림은 마지막 구간으로 폴백됩니다."
                });
            }

            CharacterPresentationSockets prefabSockets = optionalCharacterPrefab != null
                ? optionalCharacterPrefab.GetComponentInChildren<CharacterPresentationSockets>(true)
                : null;

            var seenRollIndices = new HashSet<int>();
            for (int i = 0; i < asset.RollSegments.Count; i++)
            {
                RollSegmentData seg = asset.RollSegments[i];
                if (seg == null)
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "NULL_SEGMENT",
                        Message = $"RollSegments[{i}]가 null입니다.",
                        RollSegmentIndex = i
                    });
                    continue;
                }

                // 3. Duplicate RollIndex
                if (!seenRollIndices.Add(seg.RollIndex))
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "DUPLICATE_ROLL_INDEX",
                        Message = $"중복된 RollIndex={seg.RollIndex}가 존재합니다.",
                        RollSegmentIndex = i
                    });
                }

                // 4. Missing AnimationClip
                AnimationClip clip = seg.ResolveClip(asset.DefaultClip);
                if (clip == null)
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "MISSING_CLIP",
                        Message = $"Roll {seg.RollIndex}: AnimationClip과 DefaultClip이 모두 비어 있습니다.",
                        RollSegmentIndex = i
                    });
                }

                int maxFrames = clip != null ? Mathf.Max(1, Mathf.RoundToInt(clip.length * clip.frameRate)) : int.MaxValue;

                // 5. Frame ordering: Start <= Slow <= Hit <= End (Hit only required for damage rolls)
                if (seg.StartFrame < 0 || seg.EndFrame <= seg.StartFrame)
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "INVALID_RANGE",
                        Message = $"Roll {seg.RollIndex}: StartFrame({seg.StartFrame}) < EndFrame({seg.EndFrame}) 조건을 위반했습니다.",
                        RollSegmentIndex = i
                    });
                }

                if (seg.HasSlowMarker && (seg.SlowFrame < seg.StartFrame || seg.SlowFrame > seg.EndFrame))
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "INVALID_SLOW_FRAME",
                        Message = $"Roll {seg.RollIndex}: SlowFrame({seg.SlowFrame})이 구간 [{seg.StartFrame}, {seg.EndFrame}] 밖입니다.",
                        RollSegmentIndex = i
                    });
                }

                if (seg.HasHitMarker)
                {
                    int minHitBound = seg.HasSlowMarker ? seg.SlowFrame : seg.StartFrame;
                    if (seg.HitFrame < minHitBound || seg.HitFrame > seg.EndFrame)
                    {
                        issues.Add(new PresentationValidationIssue
                        {
                            Severity = ValidationSeverity.Error,
                            Code = "INVALID_HIT_FRAME",
                            Message = $"Roll {seg.RollIndex}: HitFrame({seg.HitFrame})이 [{minHitBound}, {seg.EndFrame}] 순서를 위반했습니다.",
                            RollSegmentIndex = i
                        });
                    }
                }

                // 6. Clip range overflow
                if (clip != null && seg.EndFrame > maxFrames + 1)
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "CLIP_RANGE_EXCEEDED",
                        Message = $"Roll {seg.RollIndex}: EndFrame({seg.EndFrame})가 AnimationClip 총 프레임({maxFrames})을 초과합니다.",
                        RollSegmentIndex = i
                    });
                }

                // 7. Speed validation
                if (seg.BasePlaybackSpeed <= 0.01f || seg.SlowMotionSpeed <= 0.001f || seg.OneSidedPlaybackSpeed <= 0.01f)
                {
                    issues.Add(new PresentationValidationIssue
                    {
                        Severity = ValidationSeverity.Error,
                        Code = "INVALID_SPEED",
                        Message = $"Roll {seg.RollIndex}: 재생 속도는 0보다 커야 합니다.",
                        RollSegmentIndex = i
                    });
                }

                // 8. Hit markers validation (타격 없음 버프형 구간은 HitMarker 검사 면제)
                int combatDamageMarkers = 0;
                var seenMarkerFrames = new HashSet<int>();
                if (!seg.IsNonDamageRoll && seg.HitMarkers != null)
                {
                    for (int m = 0; m < seg.HitMarkers.Count; m++)
                    {
                        var hm = seg.HitMarkers[m];
                        if (hm == null) continue;
                        if (hm.AppliesCombatDamage) combatDamageMarkers++;

                        if (hm.Frame < seg.StartFrame || hm.Frame > seg.EndFrame)
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Error,
                                Code = "HIT_MARKER_OUT_OF_RANGE",
                                Message = $"Roll {seg.RollIndex} HitMarker[{m}]: Frame({hm.Frame})이 구간 밖입니다.",
                                RollSegmentIndex = i
                            });
                        }

                        if (!seenMarkerFrames.Add(hm.Frame))
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Warning,
                                Code = "DUPLICATE_HIT_MARKER_FRAME",
                                Message = $"Roll {seg.RollIndex}: 동일 프레임({hm.Frame})에 중복 HitMarker가 있습니다.",
                                RollSegmentIndex = i
                            });
                        }

                        if (hm.AppliesCombatDamage && hm.ReactionType == PresentationReactionType.None)
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Warning,
                                Code = "MISSING_REACTION",
                                Message = $"Roll {seg.RollIndex} HitMarker[{m}]: 피해 HitMarker의 ReactionType이 None입니다.",
                                RollSegmentIndex = i
                            });
                        }

                        if (hm.ImpactSocket == PresentationSocketType.Custom && string.IsNullOrWhiteSpace(hm.CustomSocketName))
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Error,
                                Code = "MISSING_CUSTOM_SOCKET",
                                Message = $"Roll {seg.RollIndex} HitMarker[{m}]: Custom Socket 이름이 비어 있습니다.",
                                RollSegmentIndex = i
                            });
                        }
                        else if (prefabSockets != null && !prefabSockets.TryGetSocket(hm.ImpactSocket, hm.CustomSocketName, out _, out _))
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Warning,
                                Code = "SOCKET_FALLBACK",
                                Message = $"Roll {seg.RollIndex}: 선택된 캐릭터 프리팹에 Socket '{hm.ImpactSocket}'이 없어 기본 오프셋으로 폴백됩니다.",
                                RollSegmentIndex = i
                            });
                        }
                    }

                    if (combatDamageMarkers > 1)
                    {
                        issues.Add(new PresentationValidationIssue
                        {
                            Severity = ValidationSeverity.Warning,
                            Code = "MULTIPLE_DAMAGE_MARKERS",
                            Message = $"Roll {seg.RollIndex}: AppliesCombatDamage=true인 HitMarker가 {combatDamageMarkers}개입니다. 시각 전용 다단 타격은 AppliesCombatDamage=false로 설정하세요.",
                            RollSegmentIndex = i
                        });
                    }
                }

                // 9. Events validation
                if (seg.Events != null)
                {
                    for (int e = 0; e < seg.Events.Count; e++)
                    {
                        var ev = seg.Events[e];
                        if (ev == null) continue;

                        if (ev.TriggerFrame < seg.StartFrame || ev.TriggerFrame > seg.EndFrame)
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Warning,
                                Code = "EVENT_OUT_OF_RANGE",
                                Message = $"Roll {seg.RollIndex} Event[{e}] '{ev.DisplayName}': TriggerFrame({ev.TriggerFrame})이 구간 밖입니다.",
                                RollSegmentIndex = i,
                                EventIndex = e
                            });
                        }

                        if (ev.IsContinuous && ev.TriggerFrame + ev.DurationFrames > maxFrames + 1)
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Warning,
                                Code = "CONTINUOUS_EVENT_EXCEEDS_CLIP",
                                Message = $"Roll {seg.RollIndex} Event[{e}] '{ev.DisplayName}': 지속 이벤트 종료 프레임이 클립 길이를 초과합니다.",
                                RollSegmentIndex = i,
                                EventIndex = e
                            });
                        }

                        if (ev.EventType == PresentationEventType.Vfx && ev.VfxDefinition == null && ev.VfxPrefab == null)
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Warning,
                                Code = "MISSING_VFX_ASSET",
                                Message = $"Roll {seg.RollIndex} Event[{e}] '{ev.DisplayName}': VFX 에셋이 비어 있습니다.",
                                RollSegmentIndex = i,
                                EventIndex = e
                            });
                        }

                        if (ev.EventType == PresentationEventType.Sfx && ev.AudioClip == null)
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Info,
                                Code = "MISSING_SFX_ASSET",
                                Message = $"Roll {seg.RollIndex} Event[{e}] '{ev.DisplayName}': AudioClip이 비어 있습니다(런타임에서 안전 스킵).",
                                RollSegmentIndex = i,
                                EventIndex = e
                            });
                        }

                        if (ev.Socket == PresentationSocketType.Custom && string.IsNullOrWhiteSpace(ev.CustomSocketName))
                        {
                            issues.Add(new PresentationValidationIssue
                            {
                                Severity = ValidationSeverity.Error,
                                Code = "EVENT_MISSING_CUSTOM_SOCKET",
                                Message = $"Roll {seg.RollIndex} Event[{e}] '{ev.DisplayName}': Custom Socket 이름이 비어 있습니다.",
                                RollSegmentIndex = i,
                                EventIndex = e
                            });
                        }
                    }
                }
            }

            return issues;
        }

        public static List<PresentationValidationIssue> ValidateReactionProfile(CharacterReactionProfileSO profile)
        {
            var issues = new List<PresentationValidationIssue>();
            if (profile == null) return issues;

            if (profile.CombatMoveClip == null)
                issues.Add(new PresentationValidationIssue { Severity = ValidationSeverity.Warning, Code = "NO_MOVE_CLIP", Message = $"{profile.name}: CombatMoveClip 누락" });
            if (profile.ClashLoseClip == null)
                issues.Add(new PresentationValidationIssue { Severity = ValidationSeverity.Warning, Code = "NO_CLASH_LOSE_CLIP", Message = $"{profile.name}: ClashLoseClip 누락" });
            if (profile.HeavyHitClip == null && profile.LightHitClip == null)
                issues.Add(new PresentationValidationIssue { Severity = ValidationSeverity.Error, Code = "NO_HIT_CLIP", Message = $"{profile.name}: 피격 AnimationClip 누락" });
            if (profile.DeathClip == null)
                issues.Add(new PresentationValidationIssue { Severity = ValidationSeverity.Warning, Code = "NO_DEATH_CLIP", Message = $"{profile.name}: DeathClip 누락" });

            return issues;
        }

        public static SkillDefinition FindSkillDefinitionById(string skillId)
        {
            if (string.IsNullOrWhiteSpace(skillId))
                return null;

            string[] guids = AssetDatabase.FindAssets("t:SkillDefinition");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                SkillDefinition def = AssetDatabase.LoadAssetAtPath<SkillDefinition>(path);
                if (def != null && string.Equals(def.SkillId, skillId.Trim(), StringComparison.OrdinalIgnoreCase))
                    return def;
            }

            return null;
        }
    }
}
#endif
