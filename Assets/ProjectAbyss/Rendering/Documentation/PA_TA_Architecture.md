# Project Abyss — Toon Rendering Architecture (`PA_TA_Architecture.md`)

> Unity Version: `6000.0.56f1` | URP: `17.0.4` (`ForwardPlus`, Native RenderGraph `enableRenderCompatibilityMode = False`)  
> Active Pipeline Asset: `Assets/Settings/PC_RPAsset.asset` | Active Renderer: `Assets/Settings/PC_Renderer.asset`

## 1. 아키텍처 개요 및 설계 결정

- **단일 정본 HLSL + SRP Batcher ShaderLab Master 3계열 채택** (지시서 §2.2, §6 허용 기준 준수):
  - URP 17 `ForwardPlus`, `_LIGHT_LAYERS`, `ShadowCaster`, `DepthOnly`, `DepthNormals`, 및 3개 커스텀 RenderGraph 패스(`PA_CharacterBuffer`, `PA_Outline`, `PA_EyeOverlay`)를 하나의 SRP-Batcher 일관 CBUFFER에서 안정적으로 실행하기 위해 공용 HLSL 라이브러리(`Shaders/HLSL/**`)와 공용 패스(`Shaders/Passes/PA_ToonSharedPasses.hlsl`)를 단일 정본으로 구축하고, 3종의 마스터 셰이더(`PA_Character_High`, `PA_Character_Lite`, `PA_Environment`)가 동일한 함수를 공유합니다.
  - 빈 가짜 `.shadersubgraph` JSON 조작을 배제하고, 모든 핵심 HLSL 함수에 `_float` Shader Graph Custom Function 래퍼를 제공하여 향후 Shader Graph 확장이 즉시 가능하도록 설계했습니다.
- **기존 프로젝트 비파괴 원칙**:
  - 기존 `Assets/3. Shaders/Outliner/ProjectAbyssCharacterOutline.shader`, `Assets/1. Scripts/**`, `Assets/5. Scenes/**` 및 전투/프리팹은 전혀 수정하지 않았습니다.
  - 신규 렌더링 프레임워크는 `Assets/ProjectAbyss/Rendering/`에 독립 어셈블리(`ProjectAbyss.Rendering.Runtime.asmdef`, `ProjectAbyss.Rendering.Editor.asmdef`)로 분리했습니다.

## 2. 26개 논리 모듈(`SSG_*`) 구현 대응표

| 그룹 | 논리 모듈 | 실제 구현 파일 / 함수 | 실행 단계 | 관련 TA |
|---|---|---|---|---|
| 00 Core | `SSG_SurfaceInput` | `Passes/PA_ToonSharedPasses.hlsl` (`PA_ForwardFrag` step 1) | Fragment | 공용 |
| | `SSG_MaskDecoder` | `HLSL/Core/PA_MaskDecoder.hlsl` (`PA_DecodeMasks`) | Fragment | #10~#14 |
| | `SSG_RegionWeights` | `HLSL/Core/PA_RegionWeights.hlsl` (`PA_ComputeRegionWeights`) | Fragment | #13, #14 |
| | `SSG_NormalResolver` | `HLSL/Core/PA_Normal.hlsl` (`PA_ResolveNormalWS`) | Fragment | 공용 |
| | `SSG_LightInput` | `HLSL/Lighting/PA_LightInput.hlsl` (`PA_GetPrimaryLight`) | Fragment | #01~#03 |
| 01 Lighting | `SSG_DiffuseRamp` | `HLSL/Lighting/PA_ToonDiffuse.hlsl` (`PA_EvaluateDiffuseRamp`) | Fragment | #01 |
| | `SSG_SpecularRamp` | `HLSL/Lighting/PA_ToonSpecular.hlsl` (`PA_EvaluateSpecularRamp`) | Fragment | #02 |
| | `SSG_EnvironmentShadow` | `HLSL/Lighting/PA_EnvironmentShadow.hlsl` (`PA_EvaluateEnvironmentShadow`) | Fragment | #04 |
| | `SSG_IndirectLighting` | `HLSL/Lighting/PA_ToonDiffuse.hlsl` (`PA_EvaluateIndirectLighting`) | Fragment | 공용 |
| 02 Surface | `SSG_RegionShadowTint` | `HLSL/Lighting/PA_ToonDiffuse.hlsl` (`PA_EvaluateRegionShadowTint`) | Fragment | #13 |
| | `SSG_RegionSpecular` | `HLSL/Lighting/PA_ToonSpecular.hlsl` (`PA_EvaluateRegionSpecular`) | Fragment | #14 |
| 03 Face | `SSG_FaceNormalBending` | `HLSL/Character/PA_Face.hlsl` (`PA_ApplyFaceNormalBending`) | Fragment | #10 |
| | `SSG_BangsShadow` | `HLSL/Character/PA_BangsShadow.hlsl` (`PA_EvaluateBangsShadow`) | Fragment | #11 |
| | `SSG_EyeVisibility` | `HLSL/Character/PA_EyeVisibility.hlsl` (`PA_EvaluateEyeVisibility`) | Fragment (`PA_EyeOverlay`) | #12 |
| 04 Hair | `SSG_HairFlowDirection` | `HLSL/Character/PA_Hair.hlsl` (`PA_ComputeHairFlowDirection`) | Fragment | #15 |
| | `SSG_HairAnisotropic` | `HLSL/Character/PA_Hair.hlsl` (`PA_EvaluateHairHighlight` Mode 1) | Fragment | #15 (A) |
| | `SSG_HairAngelRing` | `HLSL/Character/PA_Hair.hlsl` (`PA_EvaluateHairHighlight` Mode 2) | Fragment | #15 (B) |
| 05 Outline | `SSG_OutlineExpansion` | `HLSL/Outline/PA_Outline.hlsl` (`PA_ExpandOutlinePositionCS`) | Vertex (`PA_Outline`) | #05 |
| | `SSG_OutlineColor` | `HLSL/Outline/PA_Outline.hlsl` (`PA_ComputeOutlineColor`) | Fragment (`PA_Outline`) | #06 |
| | `SSG_OutlineCompensation` | `HLSL/Outline/PA_Outline.hlsl` (`PA_ComputeOutlineCompensation`) | Vertex (`PA_Outline`) | #07 |
| | `SSG_HairStrandWidth` | `HLSL/Outline/PA_Outline.hlsl` (`PA_EvaluateHairStrandWidth`) | Vertex (`PA_Outline`) | #08 |
| 06 Screen | `SSG_DepthNormalEdge` | `HLSL/Screen/PA_DepthNormalEdge.hlsl` (`PA_EvaluateInnerEdge`) | FullScreen | #09 |
| | `SSG_DepthRimLight` | `HLSL/Screen/PA_DepthRimLight.hlsl` (`PA_EvaluateDepthRimLight`) | FullScreen | #16 |
| 07 Composite | `SSG_ToonDiffuse` | `HLSL/Lighting/PA_ToonDiffuse.hlsl` (`PA_EvaluateToonDiffuse`) | Fragment | #01, #04, #11, #13 |
| | `SSG_ToonSpecular` | `HLSL/Lighting/PA_ToonSpecular.hlsl` (`PA_EvaluateToonSpecular`) | Fragment | #02, #14, #15 |
| | `SSG_FinalColor` | `Passes/PA_ToonSharedPasses.hlsl` (`PA_ForwardFrag` step 12 + `PA_DebugView`) | Fragment | 전체 |

## 3. URP 17 Native RenderGraph 실행 순서 (`PC_Renderer.asset`)

1. URP Opaque (`UniversalForward`) + ShadowCaster / Depth
2. **`PA_CharacterBufferFeature`** (`AfterRenderingOpaques`): MRT `RT0 (RGBA8: ID, BangsFlag, OctNormal)` + `RT1 (R32F: LinearEyeDepth)`, `ZTest LEqual / ZWrite Off` against real scene depth
3. **`PA_OutlineFeature`** (`AfterRenderingOpaques + 1`): `LightMode="PA_Outline"` (`Cull Front`, `ZTest LEqual`, `ZWrite On`)
4. **`PA_ScreenStylizationFeature`** (`AfterRenderingOpaques + 2`): Zero-copy RenderGraph swap, `#09` Inner Edge (same CharacterID only, outer silhouette suppressed) + `#16` Directional Depth Rim Light (character-only)
5. **`PA_EyeOverlayFeature`** (`AfterRenderingOpaques + 3`): `LightMode="PA_EyeOverlay"` (`ZTest Greater`, `ZWrite Off`, strict 4-condition check: `eyeMask && sameCharID && isHairBangs && validDepthGap`)
