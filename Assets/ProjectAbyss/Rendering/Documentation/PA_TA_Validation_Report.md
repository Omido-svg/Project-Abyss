# Project Abyss — Validation Report (`PA_TA_Validation_Report.md`)

## 1. 테스트 환경
- **Unity**: `6000.0.56f1` / **URP**: `17.0.4` (`ForwardPlus`, Native RenderGraph, MSAA=1, DepthTex=On, OpaqueTex=On)
- **테스트 씬**: `Assets/ProjectAbyss/Rendering/Tests/IntegrationTest/Hifumi_Toon_TA_Test.unity`
- **캐릭터 에셋**: `Assets/4. Model/Characters/Hifumi/Hifumi_TA_Test.fbx` (8.70 MB, `Hifumi_Idle_AbyssPhysics` 10.58s 루프 클립 포함)
- **TA 텍스쳐 소스**: `Unity_Toon_Textures_HFM` (15장 전부 `sRGB=False`, `alphaIsTransparency=False`, `Uncompressed` 검증)

## 2. 자동화 & 콘솔 검증 결과
- **Shader 컴파일 (`ShaderUtil.ShaderHasError`)**:
  - `ProjectAbyss/Toon/Character High`: **0 errors**
  - `ProjectAbyss/Toon/Character Lite`: **0 errors**
  - `ProjectAbyss/Toon/Environment`: **0 errors**
  - `Hidden/ProjectAbyss/ScreenStylization`: **0 errors**
- **FBX 메시 데이터 검증**:
  - `Hair.001`: `verts=10356`, `colors32=True (G: 13..255, mean=131.3)`, `uv2=True`
- **Play Mode 실행 검증**:
  - Console Error: **0**, New Warning: **0**
  - `Animator`: `Hifumi_Idle_AbyssPhysics` (`len=10.58s, loop=True`) 정상 재생
  - `CharacterShaderController`: 8개 Renderer MPB 갱신, `HeadFwd=(0.00, 0.00, 1.00)`, `EnvHeights=(0.00, 0.30, 0.63, 0.93)`

## 3. 시각 검증 스크린샷 증적 (`Assets/ProjectAbyss/Rendering/Tests/IntegrationTest/Captures/`)
1. `02_Hifumi_FullBody_Tuned.png` — 전신 툰 셰이딩, 지면 그림자(`#03`), 치마 내부선(`#09`), 실루엣 림 라이트(`#16`), 검 금장식 스페큘러(`#14`) 확인
2. `03_Hifumi_FaceHair_Closeup.png` — 얼굴 노멀 보정(`#10`), 앞머리 그림자(`#11`), 앞머리 너머 눈 비침(`#12`), 앞머리 얇은 외곽선(`#08`), 헤어 이방성 하이라이트(`#15`) 확인
3. `04_Hifumi_SideSword.png` — 측면 실루엣, 검·검집 재질 분리(`#13`, `#14`), 컬러 외곽선(`#06`) 확인
4. `05_Hifumi_PlayMode_Idle.png` — Play Mode 애니메이션 구동 중 렌더링 안정성 확인

## 4. 미검증 / 후속 확인 권장 항목
- `TA04_EnvShadow_TestRoof` 활성화 후 캐릭터 이동 시 4높이 차폐 전환 확인
- 다중 캐릭터 중첩 및 손/벽/무기 가림 시 `#12 Eyes Through Bangs` 차단 스트레스 테스트
- 빌야르(`Hair_RegionMask` 금속 장식 제외 포함)·명성 바인딩 및 Frame Debugger / GPU Profiler 수치 측정
