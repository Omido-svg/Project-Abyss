# Shader Graph 모듈 지도

`Shaders/SubGraphs` 아래에 모듈을 기능별로 정리했다. High, Lite, Environment는 `Shaders/Graphs`의 표면 Graph를 뜻한다. 최종 반사와 그림자에 도달하는 의존성을 기준으로 연결 범위를 기록했다.

| Sub Graph | 기존 수식 | 주요 노드 흐름 | 참조 위치와 검증 |
|---|---|---|---|
| `00_Core/SSG_SurfaceInput` | `PA_ForwardFrag`의 Base Map·색·알파 | Split Texture Transform → UV 타일링·오프셋 → 샘플 → Tint → RGB/A | 세 그래프. 히후미 알파 패턴 전환 비교 |
| `00_Core/SSG_MaskDecoder` | `PA_DecodeMasks` | Round 역할 → Region/Face 선택 → Face·Eye 알파 분리 → RegionWeights | 세 그래프. 역할별 원본 머티리얼 비교 |
| `00_Core/SSG_RegionWeights` | `PA_ComputeRegionWeights` | Saturate RGB → 합 보정 → 여분을 기본 재질에 전달 | MaskDecoder 내부. 합성 A/B |
| `00_Core/SSG_NormalResolver` | `PA_ResolveNormalWS` | TBN 정규화 → Tangent X/Y에 Bump Scale 적용 → 합성 → 정규화 | 세 그래프. 테스트 노멀맵 비교 |
| `00_Core/SSG_LightInput` | `PA_GetPrimaryLight` | URP 광원 조회 → 캐릭터 전용광 오버라이드 → 거리·그림자 감쇠 | 세 그래프. 현재 Rendering Layer 및 MPB 방향 비교 |
| `01_Lighting/SSG_DiffuseRamp` | `PA_EvaluateDiffuseRamp` | Half Lambert → 문턱값 보정 LUT 또는 Smoothstep | 세 그래프. LUT/해석식 및 노드 수정·복원 확인 |
| `01_Lighting/SSG_SpecularRamp` | `PA_EvaluateSpecularRamp` | Saturate·Pow → 반사 LUT 또는 Smoothstep | ToonSpecular 내부. LUT/해석식 비교 |
| `01_Lighting/SSG_EnvironmentShadow` | `PA_EvaluateEnvironmentShadow` | 높이 유효성 검사 → 구간별 Smoothstep → 차폐 강도 | High, Lite. 히후미 4단 값 주입 비교 |
| `01_Lighting/SSG_IndirectLighting` | `PA_EvaluateIndirectLighting` | URP SH 샘플 → 하한 → Albedo·강도 | 세 그래프. 표면 A/B |
| `02_Surface/SSG_RegionShadowTint` | `PA_EvaluateRegionShadowTint` | 부위 색에 가중치 곱 → 합산 → 비활성화 시 기본 틴트 | 세 그래프. 히후미 토글 비교 |
| `02_Surface/SSG_RegionSpecular` | `PA_EvaluateRegionSpecular` | Dot 가중 강도·지수·문턱 → 부위 색 합산 → 기본값 선택 | 세 그래프. 히후미 토글 비교 |
| `03_Face/SSG_FaceNormalBending` | `PA_ApplyFaceNormalBending` | 얼굴 가중치 × 강도 → Head Forward로 Lerp → 안전 정규화 | High 디퓨즈. 히후미 확대 비교 |
| `03_Face/SSG_BangsShadow` | `PA_EvaluateBangsShadow` | Head 좌표계의 전방/우측 Dot → atan2 → R/G/B 보간 → 후광 감쇠 | High. 3방향 광원 비교 |
| `03_Face/SSG_EyeVisibility` | `PA_EvaluateEyeVisibility` | ID 복호화 → 앞머리 플래그 → 깊이 간격·눈 마스크 → 알파 | 참조. 런타임 `PA_EyeOverlay` |
| `04_Hair/SSG_HairFlowDirection` | `PA_ComputeHairFlowDirection` | Head Up 접평면 투영 → 정수리에서 Head Forward → 정규화 | High. 헤어 A·디버그 |
| `04_Hair/SSG_HairAnisotropic` | `PA_StrandSpecular`, `PA_EvaluateHairHighlight` A | UV2 시프트 → 두 Tangent → Kajiya–Kay & 램프 → 금속·그림자 게이트 | High. 히후미 모드 A 비교 |
| `04_Hair/SSG_HairAngelRing` | `PA_EvaluateHairHighlight` B | 시선 Pitch·V Scale·Offset → UV2 텍스처 → 금속·그림자 게이트 | High. 히후미 B/Off 비교 |
| `05_Outline/SSG_OutlineExpansion` | `PA_ExpandOutlinePositionCS` | 안전 정규화 → 월드 팽창 → 클립 좌표 변환 → reversed-Z 오프셋 | 참조. 런타임 `PA_Outline` |
| `05_Outline/SSG_OutlineColor` | `PA_ComputeOutlineColor` | Luminance → 채도·어둡기 → 최저 밝기 보정 → 솔리드 대체 | 참조. 런타임 `PA_Outline` |
| `05_Outline/SSG_OutlineCompensation` | `PA_ComputeOutlineCompensation` | 카메라 행렬 조회 → 원근/직교 배율 → Clamp | 참조. 런타임 `PA_Outline` |
| `05_Outline/SSG_HairStrandWidth` | `PA_SampleHairWidth`, `PA_EvaluateHairStrandWidth` | 정점 색 G 또는 LOD0 텍스처 G → Hair 역할·활성 검사 → 하한 | High·Lite 디버그. 실제 굵기는 `PA_Outline` |
| `06_Screen/SSG_DepthNormalEdge` | `PA_EvaluateInnerEdge` | ID·OctNormal·선형 깊이 → 4방향 비교 → 얼굴·실루엣 제외 | 참조. 런타임 `PA_ScreenStylizationPass` |
| `06_Screen/SSG_DepthRimLight` | `PA_EvaluateDepthRimLight` | 광원 방향 화면 오프셋 → 이웃 깊이 하락 검사 → 타 캐릭터 앞면 제외 | 참조. 런타임 `PA_ScreenStylizationPass` |
| `07_Composite/SSG_ToonDiffuse` | `PA_EvaluateToonDiffuse` | 감쇠·환경 차폐를 램프에 반영 → Lerp 틴트 → 앞머리 그림자 | 세 그래프. 표면 A/B |
| `07_Composite/SSG_ToonSpecular` | `PA_EvaluateToonSpecular` | Half Vector → SpecularRamp → 역광·그림자 게이트 | 세 그래프. 표면·재질 반사 A/B |
| `07_Composite/SSG_FinalColor` | `PA_ForwardFrag` 끝부분 | 직접 확산광 + 추가광 + 반사 + SH + 발광 | 세 그래프. HDR 색상 출력 후 메인 Graph에서 포그 합성 |

모두 Unity에서 유효하게 임포트했다. 참조용 그래프는 Renderer Feature에서 읽는 전역 RT, MRT 출력, 렌더 상태 연결 시 별도 검증이 필요하다. 위의 A/B는 히후미 씬에서 해당 입력 조합을 비교한 결과다. [검증 범위](PA_TA_Graph_Validation.md)

