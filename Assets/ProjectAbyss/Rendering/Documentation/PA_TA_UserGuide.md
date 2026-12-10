# Project Abyss — Toon Rendering User Guide (`PA_TA_UserGuide.md`)

## 1. 히후미 테스트 씬 바로 확인하기
1. `Assets/ProjectAbyss/Rendering/Tests/IntegrationTest/Hifumi_Toon_TA_Test.unity` 씬을 엽니다.
2. **Play 버튼**을 누르면 히후미가 `Hifumi_Idle_AbyssPhysics` 애니메이션으로 자연스럽게 움직이며 16가지 툰 기법이 실시간 동작합니다.
3. **Play Mode 조작 (`Main Camera → PA_ToonShowcaseController`)**:
   - **우클릭 드래그**: 카메라 360° 회전 / **마우스 휠**: 줌인·아웃 (클로즈업 시 `#07` 외곽선 보정, `#08` 앞머리 굵기, `#12` 눈 비침 확인)
   - **`Q` / `E` 키** (또는 `AutoRotateLight` 체크): 캐릭터 전용 광원 회전 (`#01` 셀 램프, `#10` 얼굴 노멀, `#11` 앞머리 좌/정/우 그림자 보간, `#15` 엔젤 링 이동 실시간 확인)
   - **`GlobalSurfaceDebug` 드롭다운**: `BaseColor`, `RegionRGB`, `FaceMask`, `EyeMask`, `BangsInterp`, `HairWidth`, `HairFlow`, `DiffuseRamp`, `EnvShadow`, `CharacterID` 등 18종 디버그 뷰 즉시 전환

## 2. 16가지 기법 개별 ON/OFF 테스트 위치
- **머티리얼별 (`Assets/ProjectAbyss/Rendering/Materials/Characters/Hifumi/*.mat`)**:
  - 역할별 커스텀 인스펙터(`PA_ToonShaderGUI`)에서 `#01`~`#02`, `#05`~`#08`, `#10`~`#15`를 각각 토글/조절 가능.
- **화면 후처리 (`Assets/Settings/PC_Renderer.asset`)**:
  - `PA_ScreenStylizationFeature`에서 `#09 Depth/Normal Inner Edge`, `#16 Depth Rim Light` 및 `ScreenDebugMode`(`CharacterID`, `BangsFlag`, `CharacterNormal`, `InnerEdge`, `DepthRim`)를 즉시 토글 가능.
- **환경 차폐 (`#04`)**:
  - 씬의 `TA04_EnvShadow_TestRoof (Toggle Active To Test)` 오브젝트를 활성화하고 높이를 조절하면 4높이 Raycast 차폐를 즉시 확인할 수 있습니다.

## 3. 빌야르·명성 등 새 캐릭터 추가 절차
1. 캐릭터 FBX(헤어 Vertex Color G + `UVMap_HairFlow` UV2 포함)와 `TA_Masks/` 폴더를 캐릭터 모델 폴더에 배치합니다 (`PA_ToonTexturePostprocessor`가 자동으로 Linear/Uncompressed 설정).
2. `CharacterRenderProfile` 에셋을 생성하고 `PA_DefaultToonLightingProfile`, `PA_DefaultRegionMaterialProfile`을 연결합니다.
3. `ProjectAbyss/Toon/Character High` 셰이더로 역할별(`Body`, `Face`, `Hair`, `Weapon`) 머티리얼을 생성해 바인딩합니다.
4. 캐릭터 루트에 `CharacterShaderController`를 추가하고 Profile을 연결한 뒤, 메뉴 `ProjectAbyss → Rendering → Validate Active Scene Toon TA Setup`으로 검증합니다.
