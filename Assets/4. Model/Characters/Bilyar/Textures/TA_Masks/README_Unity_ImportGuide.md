# 빌야르 Unity 툰 텍스처

`빌야르Anim.blend`의 중립 메시에서 구운 PNG 16장이다. `Hair_AnisoShift`는 **UV2**를 사용하고 다른 마스크는 기존 **UV0**으로 샘플링한다. 원본 텍스처 기준과 맞도록 공용 램프는 명성·히후미와 같은 파일을 사용한다.

## 텍스처 연결

| 폴더 | 파일 | 해상도 | 대상과 채널 |
|---|---|---|---|
| `01_Ramp_LUT` | `T_Toon_DiffuseRamp.png`, `T_Toon_SpecularRamp.png` | 256×16 | 확산광과 반사광 램프 |
| `02_Face_Masks` | `T_Bilyar_Face_CharacterMask_RGBA.png` | 1024×1024 | `Face_material`. R 피부, G/B 예약, A 얼굴 노멀 보정 |
| `02_Face_Masks` | `T_Bilyar_Face_EffectMask_RGBA.png` | 1024×1024 | R 좌광 −45°, G 정면광 0°, B 우광 +45°의 머리카락 차폐, A 눈·눈썹·눈꺼풀 라인 |
| `02_Face_Masks` | `T_Bilyar_Face_FaceMask.png`, `T_Bilyar_Face_EyeMask.png`, `T_Bilyar_Face_BangsShadow_RGB.png` | 1024×1024 | 얼굴 통합본 개별 채널 검수용 |
| `03_Region_Masks` | `T_Bilyar_Body_RegionMask_RGB.png` | 2048×2048 | `Body`와 `Skirt` 공용 아틀라스. R 피부, G 가죽, B 갑옷·금속 장식, 검정 천·모피 |
| `03_Region_Masks` | `T_Bilyar_Face_RegionMask_RGB.png`, `T_Bilyar_Hair_RegionMask_RGB.png` | 1024×1024 | 얼굴 피부 R와 헤어의 땋은 머리 금속 장식 B |
| `03_Region_Masks` | `T_Bilyar_Weapon_Axe_RegionMask_RGB.png`, `T_Bilyar_Weapon_Shield_RegionMask_RGB.png` | 1024×1024 | `도끼`의 날·철물과 `방패`의 테두리·중앙 보스는 B. 손잡이와 뒤쪽 가죽 스트랩은 G |
| `04_Hair_Masks` | `T_Bilyar_Hair_StrandWidth.png`, `T_Bilyar_Hair_BangsMask.png` | 1024×1024 | UV0. 외곽선 굵기와 이마·관자놀이 쪽 가닥 식별 |
| `04_Hair_Masks` | `T_Bilyar_Hair_AnisoShift.png` | 512×512 | 두 번째 UV `UVMap_HairFlow`. 이방성 하이라이트 이동량, 중립 0.5 |
| `04_Hair_Masks` | `T_Bilyar_Hair_AngelRing.png` | 512×512 | UV0. 커스텀 셰이더용 하이라이트 띠 |

## Unity 임포트

- 마스크와 램프는 **sRGB Off**로 임포트한다. RGBA 통합본에는 **Alpha Source → Input Texture Alpha**, **Alpha Is Transparency → Off**를 지정한다. 처음 비교할 때 Compression은 **None**을 사용한다.
- 두 램프는 **Wrap Mode → Clamp**, **Filter → Bilinear**, **Mip Maps → Off**를 사용한다.
- 얼굴 마스크는 `Face_material`에 연결한다. 치아·혀·구강은 각각 현재 메시의 별도 머티리얼을 사용한다. 그림자 각도는 캐릭터 정면 기준으로 보간한다. 베이크의 광원 고도는 34°다.
- 외곽선 배율은 `Hair` 메시의 **Vertex Color G**로 읽는다. FBX 내보내기의 Vertex Colors는 **Linear**로 지정한다.
- `AnisoShift`의 입력은 **TEXCOORD1**이다. 원통 UV의 뒷면 이음새를 위해 U를 Repeat, V를 Clamp로 설정한다. Base Color의 활성 렌더 UV는 `Attribute`다. 커스텀 이방성 반사 방향은 Head 본의 위쪽 벡터를 모발 표면에 투영해서 구할 수 있다.
- `AngelRing`은 UV0용 커스텀 데이터 맵이다. UTS 내장 Angel Ring에는 정면 투영 UV와 해당 패스의 색 텍스처 규격을 적용한다.

## 베이크 검증

빌야르의 눈과 눈썹은 얼굴 표면 텍스처에 포함되어 있어 정면에서 실제 눈과 눈썹의 경계를 표시하고 3D 표면으로 검수했다. 앞머리 그림자는 머리카락 지오메트리에 방향별로 광선을 쏴서 구웠다. 중립 포즈에서 눈을 직접 덮는 가닥은 측정 범위에서 발견되지 않았다. 가닥 굵기는 이마 주변 0.54, 측면 0.69, 정수리·뒤쪽 0.93을 평균으로 잡았다.

눈 마스크는 지정 영역 1,021개 표본의 99.90%를 포함했다. Bilinear 샘플링에서 영역 밖 피부 표본 9,583개 중 알파 0.5를 넘은 표본은 0개였다. 얼굴 전면의 2,436개 표본에 대해 좌·정면·우측을 각각 재검사했고, 그림자가 이마 윗부분과 관자놀이에 모이는 것을 확인했다.

`Hair`의 20,563개 코너에 `Col.g`를 이관했다. 중립 자세의 위쪽을 모발 표면에 투영해 30° 이내인 면적을 비교하면 UV0 **18.4%**, UV2 **82.9%**다. Blender FBX 왕복에서 두 UV 채널과 코너 컬러 값을 확인했다.

### Body와 장비 재질 구분

- `Body`와 `Skirt`의 공용 마스크를 원본 메시의 정면·후면·양측면에 입혀 확인했다. 목·팔·손의 노출 피부는 R, 가슴과 등의 교차 스트랩·허리 벨트·가죽 허리 패널·부츠는 G, 어깨 갑옷·완갑·무릎 보호대와 철물은 B다. 모피, 천 패널, 붉은 천 장식은 RGB 0으로 기본 재질을 사용한다.
- 도끼는 날·금속 머리·마구리·철물을 B로, 가죽이 감긴 구간을 G로 분류했다. 노출 목재와 천 끈은 기본 재질을 사용한다.
- 방패는 중앙 금속 보스·테두리·금속 고정쇠를 B로 분류했다. G는 뒤쪽의 독립된 가죽 스트랩 메시 두 개에만 적용했다. 목판과 천 감개는 기본 재질을 사용한다.
- 장비 마스크의 재질 내부는 0 또는 1로 분류하고 픽셀 경계에서 안티앨리어싱을 적용했다. 반사 강도와 거칠기는 Unity 머티리얼 파라미터에서 조절한다. 세 마스크 모두 8비트 기준 R+G+B가 255 이하다.
