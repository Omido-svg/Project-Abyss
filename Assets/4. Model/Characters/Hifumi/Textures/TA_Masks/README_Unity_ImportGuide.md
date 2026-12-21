# 히후미 (`Hifumi_Anim.blend`) — Unity 6 URP 16가지 툰 셰이딩 텍스쳐 & 메시 데이터 가이드

> 기준 문서: `TA영역.docx` (게임을 애니메이션처럼 보이게 하는 16가지 기술 — Unity 6 URP 구현)  
> 기준 에셋: `Hifumi_Anim.blend` (Rest Pose 베이크 · 16px UV Bleed · **Face RGBA 2장 통합 완료** · **`Hair.001` Vertex Color G & UV2 저장 완료**)

---

## 1. Unity 실전 권장 텍스쳐 구성 (최적화 최종 규격)

### A. 필수 캐릭터 마스크 (6장 — 통합 완료)
| 폴더 / 파일명 | 해상도 | 포맷 | 대응 기법 | 적용 대상 메시 / 머티리얼 | 채널 규약 |
|---|---|---|---|---|---|
| `02_Face_Masks/T_Hifumi_Face_CharacterMask_RGBA.png` | `1024×1024` | **RGBA** | **#10 · #13 · #14** | `body.001` Slot 1 (`Material_얼굴 · 눈꺼풀 보정`) | **R=피부**, **G=가죽(0)**, **B=금속(0)**, **A=얼굴 노멀 보정(`FaceMask`)** |
| `02_Face_Masks/T_Hifumi_Face_EffectMask_RGBA.png` | `1024×1024` | **RGBA** | **#11 · #12** | `body.001` Slot 1 (`Material_얼굴 · 눈꺼풀 보정`) | **R=좌광(-45°)**, **G=정면광(0°)**, **B=우광(+45°)** 앞머리 그림자, **A=눈 마스크(`EyeMask`, 611폴리곤·이탈 0건 검증)** |
| `03_Region_Masks/T_Hifumi_Body_RegionMask_RGB.png` | `2048×2048` | RGB | **#13 · #14** | `body.001` Slot 0 + `리본_Rig` + `술잔_Rig` | **R=피부**, **G=가죽/샌들/반광 술잔**, **B=금속(금장식)**, **검정=천(기모노·붕대·리본)** |
| `03_Region_Masks/T_Hifumi_Weapon_Sword_RegionMask_RGB.png` | `1024×1024` | RGB | **#13 · #14** | `검_Tex` | **B=금속(칼날·금 코등이·폼멜)**, **G=가죽(손잡이)**, **검정=천(붉은 끈)** |
| `03_Region_Masks/T_Hifumi_Weapon_Scabbard_RegionMask_RGB.png` | `1024×1024` | RGB | **#13 · #14** | `검집_Tex` | **B=금속(금장식)**, **G=반광 옻칠 검집**, **검정=천(붉은 사게오 끈)** |
| `04_Hair_Masks/T_Hifumi_Hair_BangsMask.png` | `1024×1024` | RGB | **#12** | `Hair.001`, Base Color UV `Attribute` (`TEXCOORD0`) | **흰색=눈 비침을 허용할 앞머리**, **검정=정수리·뒷머리·나머지 가닥** |

> *참고: `Skirt.001`과 `Coat_3`는 100% 천 단일 재질이므로 별도 `RegionMask` 없이 셰이더 상수 `Cloth(0,0,0)`로 처리합니다.*  
> *개별 원본 4장(`T_Hifumi_Face_FaceMask.png`, `T_Hifumi_Face_BangsShadow_RGB.png`, `T_Hifumi_Face_EyeMask.png`, `T_Hifumi_Face_RegionMask_RGB.png`)은 디버깅/원본 보존용으로 그대로 유지되어 있으며, Unity 실사용 시에는 통합본 `CharacterMask_RGBA` + `EffectMask_RGBA` 2장만 임포트하시면 됩니다.*

### B. 공용 / 선택적 텍스쳐 (4장 + 백업 1장)
| 폴더 / 파일명 | 해상도 | 대응 기법 | 비고 |
|---|---|---|---|
| `01_Ramp_LUT/T_Toon_DiffuseRamp.png` | `256×16` | **#01 램프 셀 셰이딩** | 전 캐릭터 공용 (또는 셰이더 `Smoothstep(0.48, 0.52)`로 대체 가능) |
| `01_Ramp_LUT/T_Toon_SpecularRamp.png` | `256×16` | **#02 스페큘러 램프** | 전 캐릭터 공용 (또는 셰이더 `Smoothstep(0.785, 0.815)`로 대체 가능) |
| `04_Hair_Masks/T_Hifumi_Hair_AnisoShift.png` | `512×512` | **#15 이방성 반사광 (권장)** | 독자 URP 셰이더 이방성 보정용 (반드시 **`UV2`** 로 샘플링) |
| `04_Hair_Masks/T_Hifumi_Hair_AngelRing.png` | `512×512` | **#15 엔젤 링 (대체 방식 B)** | Unity Toon Shader UV2 투영용 보관 |
| `04_Hair_Masks/T_Hifumi_Hair_StrandWidth.png` | `1024×1024` | **#08 가닥 굵기 (백업)** | **`Hair.001` Vertex Color G 채널로 이관 완료** (검증 후 Unity에서 미사용 가능) |

---

## 2. `Hifumi_Anim.blend` 메시 직접 저장 데이터 (FBX 익스포트 포함)

### ① `#08` 머리카락 가닥 굵기 → `Hair.001` Vertex Color G (`Col`, `CORNER`, `BYTE_COLOR`)
- 총 `31,011` 루프 코너에 저장 완료 (`R=1.0, G=StrandWidth, B=1.0, A=1.0`)
- **앞머리 영역 G 평균 = `0.220`** (눈 가림 방지용 얇은 외곽선) / **정수리·뒷머리 G 평균 = `0.849`** (실루엣 유지)
- Blender FBX 익스포트 시 `Geometry → Vertex Colors: Linear` (또는 `sRGB` 시 셰이더에서 보정) 옵션을 확인하세요.

### ② `#15` Hair Tangent 검증 결과 & `UV2` (`UVMap_HairFlow`) 추가
- **기존 `UV1 (Attribute, Tripo SmartUV)` 검증 결과**:
  - `Bitangent(V)`의 모발 흐름(뿌리→끝) 정렬률 **40.7%** (`mean |dot| = 0.574`, 가로 41.5% / 반전 18.1%)
  - → Unity 기본 `mesh.tangents`(UV0 기반)를 그대로 Kajiya-Kay 이방성 반사에 쓰면 섬(Island)마다 하이라이트 방향이 깨집니다.
- **해결 조치 — `UV2 (UVMap_HairFlow)` 추가 완료** (`UV1 Attribute`는 Active/Render 그대로 유지하여 BaseColor 영향 0%):
  - 원통형 모발 흐름 전개 적용 → `Bitangent(V)` 모발 흐름 정렬률 **40.7% → 95.6% (`mean |dot| = 0.963`, `+Z` 일관성 96.4%)**
  - **Unity URP 셰이더 적용 가이드**:
    - **방식 A (커스텀 이방성 반사광)**: `T_Hifumi_Hair_AnisoShift`는 **`UV2 (TEXCOORD1)`** 로 샘플링하고, 이방성 탄젠트는 `UV0` 탄젠트 대신 **Head Bone Up 벡터의 표면 투영**(`strandDirWS = normalize(headUpWS - normalWS * dot(headUpWS, normalWS))`)을 사용하면 UV0 회전과 무관하게 100% 끊김 없는 엔젤 링이 나옵니다.
    - **방식 B (Unity Toon Shader Angel Ring)**: `UV2 (UVMap_HairFlow)` + `T_Hifumi_Hair_AngelRing.png` 그대로 사용 가능합니다.

### ③ `#12` 앞머리 마스크

- `Hair_BangsMask`의 R은 헤어 가림 패스에서 기존 Base Color UV로 샘플링한다. 얼굴 쪽은 `Face_EffectMask_RGBA.a`를 사용하고, 깊이 검사 또는 캐릭터 스텐실을 함께 적용한다.
- 앞머리 본의 영향 범위와 중립 얼굴의 눈 마스크를 대조해 굽고, 원본 헤어의 정면·측면·후면에 역투영해 확인했다.
- 꽁지의 붉은 묶음은 천 재질로 처리한다. 헤어의 재질 분류는 기본값 RGB `(0,0,0)`을 사용한다.

---

## 3. Unity Import Settings 주의사항

1. **모든 마스크·램프는 `sRGB (Color Texture)` OFF (Linear)** 필수.
2. **RGBA 통합 마스크 2장**(`CharacterMask_RGBA`, `EffectMask_RGBA`):
   - `Alpha Source = Input Texture Alpha`
   - **`Alpha Is Transparency` 체크 해제 (OFF)** ← 체크 시 Unity가 Alpha=0 영역의 RGB(이마 앞머리 그림자 등)를 변형할 수 있습니다!
   - `Compression = None` 또는 `High Quality (BC7)` 권장 (DXT5/BC3 압축 시 RGB↔A 경계 간섭 방지).
3. `01_Ramp_LUT/` 2종: `Wrap Mode = Clamp`, `Generate Mip Maps = OFF`, `Compression = None`.
