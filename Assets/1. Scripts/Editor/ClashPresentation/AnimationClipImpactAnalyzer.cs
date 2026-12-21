#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    public struct DetectedRollFrames
    {
        public int StartFrame;
        public int SlowFrame;
        public int HitFrame;
        public int EndFrame;
        public float PeakEnergy;
    }

    /// <summary>
    /// 실제 AnimationClip의 무기·손·팔·상체 본 커브(회전/위치 각속도 에너지)를 프레임 단위로 분석해
    /// 전투 규칙의 굴림 수(N)에 해당하는 실제 타격 정점(HitFrame), 타격 직전 준비 자세(SlowFrame),
    /// 그리고 굴림 간 전환 골짜기(StartFrame/EndFrame)를 검출합니다.
    /// </summary>
    public static class AnimationClipImpactAnalyzer
    {
        private static readonly string[] HighWeightBoneTokens =
        {
            "weapon", "sword", "axe", "shield", "blade", "gun", "pistol", "flail", "chain",
            "도끼", "방패", "낙일", "백우", "적설", "검", "righthand", "lefthand"
        };

        private static readonly string[] MediumWeightBoneTokens =
        {
            "rightforearm", "leftforearm", "rightarm", "leftarm", "spine2", "spine1", "rightfoot", "leftfoot"
        };

        private static readonly string[] IgnoreBoneTokens =
        {
            "sec_", "drv_", "hair", "skirt", "coat", "ribbon", "cloth", "리본", "술잔", "치마", "코트", "finger", "thumb", "index", "middle", "ring", "pinky"
        };

        public static List<DetectedRollFrames> AnalyzeClip(AnimationClip clip, int rollCount, bool isNonDamageRoll = false)
        {
            var result = new List<DetectedRollFrames>();
            int safeRolls = Mathf.Max(1, rollCount);

            if (clip == null)
            {
                for (int r = 0; r < safeRolls; r++)
                {
                    int s = r * 30;
                    result.Add(new DetectedRollFrames { StartFrame = s, SlowFrame = s + 10, HitFrame = s + 17, EndFrame = s + 30 });
                }
                return result;
            }

            float fps = clip.frameRate > 0.01f ? clip.frameRate : 30f;
            int totalFrames = Mathf.Max(8, Mathf.RoundToInt(clip.length * fps));

            if (isNonDamageRoll)
            {
                int slow = Mathf.Clamp(Mathf.RoundToInt(totalFrames * 0.35f), 2, totalFrames - 3);
                int hit = Mathf.Clamp(Mathf.RoundToInt(totalFrames * 0.55f), slow + 1, totalFrames - 2);
                result.Add(new DetectedRollFrames
                {
                    StartFrame = 0,
                    SlowFrame = slow,
                    HitFrame = hit,
                    EndFrame = totalFrames
                });
                return result;
            }

            float[] energy = ComputeSmoothedCombatEnergy(clip, totalFrames, fps);
            float maxEnergy = 0f;
            for (int f = 0; f <= totalFrames; f++)
                if (energy[f] > maxEnergy) maxEnergy = energy[f];

            // Active action window (trim static leading/trailing padding where energy < 8% of peak)
            int activeStart = 0;
            int activeEnd = totalFrames;
            if (maxEnergy > 0.0001f)
            {
                float threshold = maxEnergy * 0.08f;
                for (int f = 0; f <= totalFrames; f++)
                {
                    if (energy[f] >= threshold) { activeStart = Mathf.Max(0, f - 4); break; }
                }
                for (int f = totalFrames; f >= activeStart; f--)
                {
                    if (energy[f] >= threshold) { activeEnd = Mathf.Min(totalFrames, f + 6); break; }
                }
            }
            if (activeEnd - activeStart < safeRolls * 6)
            {
                activeStart = 0;
                activeEnd = totalFrames;
            }

            // 1. Detect N distinct strike peaks (HitFrames) inside [activeStart, activeEnd]
            List<int> hitFrames = DetectStrikePeaks(energy, activeStart, activeEnd, safeRolls);

            // 2. Compute natural low-energy transition valleys between consecutive hits for Start/End boundaries
            int[] segStarts = new int[safeRolls];
            int[] segEnds = new int[safeRolls];
            segStarts[0] = activeStart;
            segEnds[safeRolls - 1] = activeEnd;

            for (int i = 0; i < safeRolls - 1; i++)
            {
                int hA = hitFrames[i];
                int hB = hitFrames[i + 1];
                int searchFrom = Mathf.Clamp(hA + 2, 0, totalFrames);
                int searchTo = Mathf.Clamp(hB - 2, searchFrom, totalFrames);

                int bestValley = (hA + hB) / 2;
                float minVal = float.MaxValue;
                for (int f = searchFrom; f <= searchTo; f++)
                {
                    if (energy[f] < minVal)
                    {
                        minVal = energy[f];
                        bestValley = f;
                    }
                }
                segEnds[i] = Mathf.Max(hA + 2, bestValley);
                segStarts[i + 1] = Mathf.Min(hB - 3, segEnds[i]);
                if (segStarts[i + 1] < segStarts[i] + 1)
                    segStarts[i + 1] = segEnds[i];
            }

            // 3. For each roll, find SlowFrame = wind-up onset right before the strike acceleration surge into HitFrame
            for (int i = 0; i < safeRolls; i++)
            {
                int start = Mathf.Clamp(segStarts[i], 0, totalFrames - 4);
                int end = Mathf.Clamp(segEnds[i], start + 4, totalFrames);
                int hit = Mathf.Clamp(hitFrames[i], start + 3, end - 1);

                int slow = FindWindupSlowFrame(energy, start, hit);
                result.Add(new DetectedRollFrames
                {
                    StartFrame = start,
                    SlowFrame = slow,
                    HitFrame = hit,
                    EndFrame = end,
                    PeakEnergy = energy[Mathf.Clamp(hit, 0, totalFrames)]
                });
            }

            return result;
        }

        private static float[] ComputeSmoothedCombatEnergy(AnimationClip clip, int totalFrames, float fps)
        {
            float[] raw = new float[totalFrames + 1];
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);

            var weightedCurves = new List<(AnimationCurve curve, float weight)>(64);
            for (int i = 0; i < bindings.Length; i++)
            {
                EditorCurveBinding b = bindings[i];
                string prop = b.propertyName;
                bool isRot = prop.StartsWith("m_LocalRotation.");
                bool isPos = prop.StartsWith("m_LocalPosition.");
                if (!isRot && !isPos) continue;

                float w = GetBoneWeight(b.path);
                if (w <= 0f) continue;

                AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
                if (curve == null || curve.length < 2) continue;

                // Position deltas are typically in meters (0.01~0.5), rotation quaternion deltas in [-1..1]
                weightedCurves.Add((curve, isPos ? w * 3.0f : w * 1.5f));
            }

            // Fallback if clip has non-standard bone naming: sample all rotation curves equally
            if (weightedCurves.Count == 0)
            {
                for (int i = 0; i < bindings.Length; i++)
                {
                    if (!bindings[i].propertyName.StartsWith("m_LocalRotation.")) continue;
                    var c = AnimationUtility.GetEditorCurve(clip, bindings[i]);
                    if (c != null && c.length >= 2) weightedCurves.Add((c, 1f));
                }
            }

            float invFps = 1f / Mathf.Max(1f, fps);
            for (int cIdx = 0; cIdx < weightedCurves.Count; cIdx++)
            {
                AnimationCurve curve = weightedCurves[cIdx].curve;
                float weight = weightedCurves[cIdx].weight;
                float prev = curve.Evaluate(0f);
                for (int f = 1; f <= totalFrames; f++)
                {
                    float cur = curve.Evaluate(f * invFps);
                    float d = cur - prev;
                    raw[f] += (d * d) * weight;
                    prev = cur;
                }
            }

            // Convert squared sum to velocity magnitude and apply 3-tap smoothing
            for (int f = 0; f <= totalFrames; f++)
                raw[f] = Mathf.Sqrt(raw[f]);

            float[] smooth = new float[totalFrames + 1];
            for (int f = 0; f <= totalFrames; f++)
            {
                float l = raw[Mathf.Max(0, f - 1)];
                float m = raw[f];
                float r = raw[Mathf.Min(totalFrames, f + 1)];
                smooth[f] = l * 0.25f + m * 0.50f + r * 0.25f;
            }

            return smooth;
        }

        private static float GetBoneWeight(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0f;
            string lower = path.ToLowerInvariant();
            for (int i = 0; i < IgnoreBoneTokens.Length; i++)
                if (lower.Contains(IgnoreBoneTokens[i])) return 0f;

            for (int i = 0; i < HighWeightBoneTokens.Length; i++)
                if (lower.Contains(HighWeightBoneTokens[i])) return 3.0f;

            for (int i = 0; i < MediumWeightBoneTokens.Length; i++)
                if (lower.Contains(MediumWeightBoneTokens[i])) return 1.2f;

            return 0f;
        }

        private static List<int> DetectStrikePeaks(float[] energy, int start, int end, int count)
        {
            int span = Mathf.Max(1, end - start);
            int marginStart = start + Mathf.Max(3, Mathf.RoundToInt(span * 0.06f));
            int marginEnd = end - Mathf.Max(2, Mathf.RoundToInt(span * 0.05f));
            if (marginEnd <= marginStart) { marginStart = start + 1; marginEnd = end - 1; }

            // Collect all local maxima inside active window
            var candidates = new List<(int frame, float val)>();
            for (int f = marginStart; f <= marginEnd; f++)
            {
                float v = energy[f];
                if (v >= energy[Mathf.Max(0, f - 1)] && v >= energy[Mathf.Min(energy.Length - 1, f + 1)])
                    candidates.Add((f, v));
            }
            candidates.Sort((a, b) => b.val.CompareTo(a.val));

            int minDist = Mathf.Max(5, Mathf.RoundToInt(span / (count * 1.85f)));
            var chosen = new List<int>(count);

            // Greedy non-maximum suppression
            for (int i = 0; i < candidates.Count && chosen.Count < count; i++)
            {
                int cf = candidates[i].frame;
                bool tooClose = false;
                for (int j = 0; j < chosen.Count; j++)
                {
                    if (Mathf.Abs(chosen[j] - cf) < minDist) { tooClose = true; break; }
                }
                if (!tooClose) chosen.Add(cf);
            }

            // If clip had fewer distinct peaks than count, relax spacing & pick highest remaining energy points in largest gaps
            while (chosen.Count < count)
            {
                chosen.Sort();
                int bestGapStart = marginStart, bestGapEnd = marginEnd, bestGapLen = -1;

                if (chosen.Count == 0)
                {
                    bestGapStart = marginStart;
                    bestGapEnd = marginEnd;
                }
                else
                {
                    int prev = marginStart;
                    for (int i = 0; i < chosen.Count; i++)
                    {
                        int g = chosen[i] - prev;
                        if (g > bestGapLen) { bestGapLen = g; bestGapStart = prev; bestGapEnd = chosen[i]; }
                        prev = chosen[i];
                    }
                    int tail = marginEnd - prev;
                    if (tail > bestGapLen) { bestGapLen = tail; bestGapStart = prev; bestGapEnd = marginEnd; }
                }

                int midStart = bestGapStart + Mathf.Max(1, (bestGapEnd - bestGapStart) / 4);
                int midEnd = bestGapEnd - Mathf.Max(1, (bestGapEnd - bestGapStart) / 4);
                int pick = (bestGapStart + bestGapEnd) / 2;
                float bestVal = -1f;
                for (int f = midStart; f <= midEnd; f++)
                {
                    if (energy[f] > bestVal) { bestVal = energy[f]; pick = f; }
                }
                chosen.Add(Mathf.Clamp(pick, start + 3, end - 2));
            }

            chosen.Sort();
            return chosen;
        }

        private static int FindWindupSlowFrame(float[] energy, int start, int hit)
        {
            int minSlow = Mathf.Min(hit - 2, start + 2);
            int maxSlow = Mathf.Max(minSlow, hit - 3);
            if (maxSlow <= minSlow) return Mathf.Clamp(hit - 2, start, hit);

            float peakVal = energy[Mathf.Clamp(hit, 0, energy.Length - 1)];
            float onsetThreshold = peakVal * 0.45f;

            // Walk backward from hit-3 until we cross below 45% of peak strike energy (exact wind-up apex before burst!)
            int chosen = Mathf.Clamp(hit - Mathf.Max(4, (hit - start) / 3), minSlow, maxSlow);
            for (int f = maxSlow; f >= minSlow; f--)
            {
                if (energy[f] <= onsetThreshold)
                {
                    chosen = f;
                    break;
                }
            }

            return Mathf.Clamp(chosen, start + 1, hit - 2);
        }
    }
}
#endif
