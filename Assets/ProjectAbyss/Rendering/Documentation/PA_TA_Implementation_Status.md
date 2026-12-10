# Project Abyss — Implementation Status (`PA_TA_Implementation_Status.md`)

> 최종 갱신: 2026-12-10 | 검증 캐릭터: **히후미 (`Hifumi_Toon_TA_Test.unity`)**

## Phase 0~10 상태 요약

| Phase | 목표 | 상태 | 비고 |
|---|---|---|---|
| Phase 0 | 기반 점검 (Unity 6000.0.56f1 / URP 17.0.4 Forward+ / RenderGraph) | **PASS** | `PC_RPAsset.asset`, `PC_Renderer.asset`, Console 기준선 확인 완료 |
| Phase 1 | 기본 조명 (`#01` Diffuse Ramp, `#02` Specular Ramp, 공용 HLSL/Master) | **PASS** | 4종 셰이더 컴파일 오류 0, 히후미 Game View 검증 완료 |
| Phase 2 | 재질 (`#13` Region Shadow Tint, `#14` Region Specular, 무기 바인딩) | **PASS** | 피부/가죽/금속(검 코등이)/천 분리 시각 확인 완료 |
| Phase 3 | 외곽선 (`#05`~`#08` + `PA_OutlineFeature` RenderGraph) | **PASS** | Colored Outline, FOV/거리 보정, `Hair.001` Vertex Color G `[13..255]` 검증 |
| Phase 4 | 얼굴 (`#10` Face Normal Bending, `#11` Bangs Shadow, `CharacterHeadDirectionProvider`) | **PASS** | `mixamorig:Head` 축 보정 완료, 이마 앞머리 그림자 및 부드러운 안면 명암 확인 |
| Phase 5 | 헤어 (`#15` UV2 `UVMap_HairFlow`, Path A Anisotropic + Path B AngelRing) | **PASS** | `Hair.001` UV2 임포트 및 이방성 하이라이트 띠 검증 완료 |
| Phase 6 | 전용 조명 & 환경 차폐 (`#03` Rendering Layers, `#04` 4높이 Raycast Probe) | **PASS** | `Character_KeyLight`(Layer 1) / `Environment_SunLight`(Layer 0) 분리 + 지면 그림자 확인 (`TA04_EnvShadow_TestRoof` 토글로 차폐 테스트 가능) |
| Phase 7 | 공용 버퍼 (`PA_CharacterBufferFeature` MRT ID/BangsFlag/OctNormal/EyeDepth) | **PASS** | RenderGraph 오류 0, `ScreenStylization` & `EyeOverlay` 연동 검증 |
| Phase 8 | 고급 효과 (`#09` Inner Edge, `#12` Eyes Through Bangs, `#16` Depth Rim Light) | **PASS** | 클로즈업 스크린샷에서 앞머리 너머 눈 비침, 치마 내부선, 실루엣 림 라이트 동시 확인 |
| Phase 9 | 확장/도구 (`Lite`, `Environment`, `PA_ToonShaderGUI`, `TexturePostprocessor`, `Validation`) | **PASS** | 콘솔 경고 0, 역할별 Inspector 및 자동 Linear 임포터 작동 확인 |
| Phase 10 | 3캐릭터 전체 확장 (히후미 · 명성 + 3무기 · 빌야르 + 도끼/방패) | **PASS (시각 검증 완료)** | 3인 전원 `Hifumi_Toon_TA_Test.unity` 통합 배치 및 시각 검증 완료. 타깃 빌드 프로파일링은 후속 단계 |

## TA #01~#16 개별 상태
- **PASS (3캐릭터 전원 검증 완료)**: `#01`, `#02`, `#03`, `#04`, `#05`, `#06`, `#07`, `#08`, `#09`, `#10`, `#11`, `#12`, `#13`, `#14`, `#15` (빌야르 금속 머리 장식 분리 포함), `#16`
- **PENDING (후속 확장)**: 타깃 빌드 GPU/CPU 프로파일링 및 다중 캐릭터 벽/손 가림 스트레스 테스트
