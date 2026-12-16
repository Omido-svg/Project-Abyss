# Skill Cinematic Editor 개발 및 검증 기록

2026-12-16 · Project Abyss · Unity 6000.0.56f1

## 메뉴와 연출 배정

Tools → Project Abyss → Skill Presentation Editor는 스킬·굴림 편집으로 열리고 Skill Cinematic Editor는 촬영 화면으로 열린다. 현재 선택과 수정 내용을 유지하도록 같은 창을 재사용한다. F2로 모드를 전환한다. 두 타임라인에서 휠 버튼을 누른 채 드래그하면 재생 헤드를 바꾸지 않고 화면을 이동한다. 시네마틱은 가로 이동 및 세로 트랙 스크롤, 프레젠테이션은 가로·세로 스크롤을 지원한다.

기존 미연결 경고 32개를 점검했다. 명성의 장비별 normal_red, duel_red, blue, repeat 공용 템플릿 12개는 실제 전투 조회와 동일한 키로 등록 여부를 검사한다. 전투 정의와 직접 연결된 98개와 함께 전투·공용 목록에 남겼다.

정의가 없는 히후미 14개, 빌야르 1개, 명성 5개는 동일한 레지스트리의 UnassignedPresentations로 옮겼다. 전투 조회에서는 제외하지만 두 편집 화면에서 계속 검색·편집할 수 있다. 에셋 GUID, 원래 ID, 굴림과 Hit를 유지했다. 미배정 목록에서 연출을 고른 후 SkillDefinition을 지정하고 선택한 스킬에 연결을 누르면 대상 ID를 사용해 전투 목록으로 이동한다. 기존 연출과 충돌하거나 공격 굴림이 부족하면 배정을 차단한다. 배정 작업은 실행 취소할 수 있다.

전체 130개를 다시 검사한 결과 미연결 경고 0개, 미배정 ID의 전투 조회 0건이었다. 임시 복제본에서 새 연결과 중복 차단을 확인했다. 이전 검증 내역의 경고 32건은 분리 전 수치다.

## 이전 작업 결과

**F2**로 상세 설정을 전환한다. **Alt + 1~8**은 상세 설정에서 기본 정보, 예비·후속, 카메라, 위치·이동, 전환, 굴림·Hit, 이벤트, 검증을 차례로 연다. 타임라인에서 Hit 마커 또는 이벤트를 고르면 연결된 상세 페이지가 열린다. 상세 설정에서는 원래의 마커 수정 기능을 사용할 수 있다.

### 이번에 변경한 기능

- 1·4·5단계. BattleCinemachineRigController와 .Shots, SkillPresentationPreviewRunner가 전장 기본 카메라에서 시작한다. 절차적 샷과 기본 Rotation Composer 리그는 동일한 전환 시간과 진동 계산을 쓰며 기존 리그의 구도 계산을 유지한다. 추가 확장 컴포넌트가 있는 리그는 자체 Cinemachine 평가를 사용한다. 촬영 옵션에 화면 중심 이동, 시작 위치·기준축 잠금, 움직임 예측, 추적 유예를 추가했다.
- 2·3단계. SkillPresentationEditorWindow의 상세 설정을 8개 탭으로 분리했다. 카메라 속성 키를 클릭해 커브로 이동한다. 공격 동작과 상대 반응을 편집할 수 있다. 상대 클립은 기존 반응 프로필과 판정에 따라 결정된다. 리그 프리팹에서 타깃 그룹과 충격 발생기를 추가할 수 있다.
- 6단계. PresentationEnums, PresentationEventData, PresentationEventRegistry, CinematicEffects, BattlePresentationClock, PresentationEventScheduler 및 편집창 strip/details에 조명, 레터박스, UI, 화면 효과, 시간 배율, 카메라 노이즈, 후처리 행을 연결했다. 이벤트 추가로 행이 생성되고 행 이름으로 음소거, −로 행 전체 삭제, 화살표로 행 이동이 가능하다. UI의 전투 UI 숨김을 켜면 지정한 루트 Canvas가 숨겨진다. 이름은 쉼표로 구분하고 비우면 활성 화면 Canvas 전체에 적용된다. 후처리는 기존 VolumeProfile을 참조한다. 시간 배율은 연출 시계에만 적용된다.
- 7단계. SkillPresentationEditorWindow.Scan의 구도 일괄에서 현재 스킬의 각 굴림을 스크럽하며 양쪽 가슴 기준점과 장애물 레이어를 검사한다. 단독 클로즈업도 화면 이탈로 분류되므로 연출 의도에 맞춰 판단한다. 돌진 샘플 검사 대상 117프레임 중 65프레임은 한 명 이상 화면 밖이었다. 117프레임 모두 마스크 미지정으로 가림 판정은 미검증이다.
- 8단계. CinematicBattleProbe를 추가했다. Battle Test Scene의 Play 모드에서 전투가 진행 중이지 않을 때 스킬과 프리팹을 선택하고 **Battle 비교**를 누른다. 다시 누르면 중단한다. 테스트용 두 쌍을 생성하고 프리뷰와 실제 Main Camera의 CinemachineBrain에 같은 일방 연출을 보낸다. 게임 뷰가 렌더될 때만 검사가 진행된다. Console에서 finished, active, mismatch, output, transition, return, final을 확인한다. 카메라가 없는 스킬은 active가 0이므로 통과로 간주하지 않는다.

### 렌더 시점 비교

초기 검사에서 기본 카메라와 타격 진동이 달랐고, 에디터 업데이트 시점에 측정하면 직전 게임 프레임을 읽는 경우가 있었다. 최종 검사는 URP endCameraRendering에서 실제 메인 카메라 출력과 같은 스텝의 프리뷰 출력을 비교했다. 서로 떨어진 테스트 무대의 원점 차이를 빼고 위치 거리, 회전 각도, 수직 화각 차이를 측정했다. 전환 분류에는 샷 진입 후 약 0.3초와 Brain 블렌딩 구간이 포함된다.

| 테스트 | 활성 샷 관측 | 안정 / 전환 | 복귀 관측 | 샷 불일치 | 최대 위치 차이 |
|---|---:|---:|---:|---:|---:|
| Bilyar_N01_OldWolfFang | 93 | 56 / 37 | 43 | 0 | 0.0000 m |
| Hifumi_N01_SmallChange | 130 | 96 / 34 | 0 | 0 | 0.0000 m |
| MS_W_Baeku_NormalRed | 121 | 87 / 34 | 11 | 0 | 0.0000 m |
| ChargeStudy | 127 | 69 / 58 | 45 | 0 | 0.0001 m |

네 경우 모두 회전과 화각 오차는 표시 정밀도에서 0.0000°였고 CM_Overview로 종료했다. 히후미는 별도의 복귀 스텝이 없어 종료 상태만 확인했다. 임시 리그, 샷, 효과 오브젝트 잔존 0개. 등록 130개 스킬의 dirty 0개, 샘플과 원본 Hit 일치, UNLINKED_SKILL_ID 32건 유지. 기존 스킬 에셋은 수정하지 않았다.

Windows Standalone 일반 빌드 시 BattleRandomDebugController에서 개발 빌드 전용 함수를 호출하는 오류를 발견해 Awake·OnEnable에도 동일한 전처리 조건을 적용했다. PlayerBuildInterface.CompilePlayerScripts 결과 런타임 포함 36개 어셈블리 생성. 실행 파일 패키징과 기기 실행은 검증하지 않았다. 상세 탭을 처음 순회할 때 Unity TextCore 글꼴 아틀라스 관련 assertion이 한 번 발생했다. 마지막 리로드와 실행 후 Console 오류 0건.

### 검증 범위

일방 연출과 메인 카메라를 비교했고 전체 전투 입력, 모든 합 분기 및 실제 대미지 적용, 전체 130개 스킬 재생, 임의의 캐릭터 크기·배치와 확장 리그 조합, 최종 픽셀·오디오 일치, 장시간 프로파일링은 검증하지 않았다. 상세 설정에서 기존 기능을 유지하며 ScriptableObject와 프로젝트 스케줄러를 계속 사용한다. 독립 TimelineAsset 편집기와 모든 컴포넌트의 전용 인라인 Inspector는 만들지 않았다. 스크럽은 시간 누적 효과와 실제 재생 결과가 다를 수 있다.

## 첫 촬영

1. Tools → Project Abyss → Skill Cinematic Editor를 연다. 예전 Skill Presentation Editor 메뉴도 같은 창을 연다. 상단 상세 설정은 기존 편집 화면이다.
2. **돌진 샘플**을 누르고 샷 보기를 켠다. 첫 굴림 16f에서 준비, 40f에서 추적, 96f에서 줌이 시작된다. H로 99f 충돌을 본다. 둘째 굴림의 104f에서 궤도 촬영, 112f에서 후속타, 132f에서 전장 복귀를 확인한다. 샘플은 Editor 폴더에 있는 별도 데이터라 전투에 등록되지 않는다. 샘플 자체를 저장하면 예제가 수정된다.
3. 실제 작업은 스킬 목록에서 대상과 굴림을 고르고 샷 프리셋을 카메라 줄에 놓는다. 끝을 끌면 길이가 변한다. 같은 위치에 이벤트가 겹치면 오른쪽 목록에서 선택한다. Alt를 누른 채 이동하면 스냅을 무시한다. 클립 이동은 절대 프레임으로 전환된다.
4. **1 구도**에서 공격자·상대·두 인물 중심과 소켓을 선택한다. **2 이동**에서 추적 지연, 궤도, 돌리, 경로와 시간 기준을 조절한다. **3 키·커브**에서 속성별 값을 찍는다. 커브 가로축 0과 1은 샷의 시작과 끝이다. 키가 있으면 속성 기본값보다 우선한다. **4 전환**에서 컷·블렌드·복귀를 고른다. **5 리그**에서 기존 카메라를 선택하거나 전용 리그를 만든다.
5. Cinemachine 원본 모듈을 세밀히 조정하려면 공유 리그를 먼저 복제하고 리그 카메라를 선택한 뒤 Prefab 모드에서 연다. 모듈 선택 메뉴로 추가하고 Inspector에서 수치를 편집한다. 공유 원본을 바꾸면 다른 스킬도 영향을 받는다. 절차적 샷은 자체 계산을 사용하므로 리그 모듈을 쓰려면 해당 리그 카메라로 전환한다.
6. Hit 표식은 새 타임라인에서 잠겨 있다. FromHit 및 오프셋은 연출 이벤트에만 적용한다. 기준 마커가 없으면 굴림 Hit를 사용하고 유효 구간 안으로 제한한다. 30fps에서 0.15초는 4.5프레임이므로 정수 반올림에 유의한다. 원본 상세 설정에서는 기존 마커 편집 기능이 유지된다.
7. G로 구도 표시를 켠다. 가슴 기준점이 5% 안전 영역을 벗어나는지 확인한다. 장애물 마스크가 설정된 선택 샷은 카메라에서 가슴까지 물리 레이어를 검사한다. 배우 콜라이더를 포함하면 오탐할 수 있다. 실루엣 전체를 검사하는 기능은 아니다.

| 키 | 동작 |
|---|---|
| Space / Shift Space / Esc | 재생·일시정지 / 강제 합 / 정지 및 굴림 처음 |
| ← → / Shift ← → | 1 / 5프레임 이동 |
| Home / End / H | 처음 / 끝 / Hit |
| [ / ] | 이전 / 다음 카메라 |
| K / Shift K | 구도 키 / Scene 뷰 구도 기록 |
| 1~5 / G / F1 | 카메라 탭 / 구도 확인 / 도움말 |
| 휠 / 가운데 드래그 / F | 시간축 확대 / 이동 / 전체 보기 |
| Ctrl C·V·D / Delete | 이벤트 복사·붙여넣기·복제 / 삭제 |
| Ctrl S·Z·Y | 저장·실행 취소·다시 실행 |

## 초기 구현 기록 (이후 변경은 위 최신 결과 참조)

스크립트 경로는 Assets/1. Scripts 아래 Editor/ClashPresentation과 Runtime/Presentation/ClashFramework 기준이다. 원래 SkillPresentationSO → RollSegmentData → PresentationEventData를 편집한다. 기존 Playables 및 이벤트 스케줄러를 계속 사용하며 별도 TimelineAsset 사본을 만들지 않는다. 원래 Shot이 비어 있는 이벤트는 기존 카메라 처리로 연결된다.

| 단계 | 구현 및 파일 | 확인 결과와 남은 작업 |
|---|---|---|
| 0 조사 완료 | Packages/manifest.json, 기존 프리뷰·전투 코드 조사. Cinemachine 3.1.7, Splines 2.8.1, Timeline 1.8.9, URP 17.0.4. Animation Rigging 미설치 | 패키지 추가 없이 기존 Runtime·Editor asmdef에 렌더링 Core 참조 추가 |
| 1 카메라 실행 부분 완료 | Controllers/BattleCinemachineRigController.cs 및 .Shots.cs, Events/PresentationEventRegistry.cs. Brain 채널, 샷 풀, 블렌드, 종료 처리 | 프리뷰 재생과 중단 확인. 실제 전투 Brain 복원 및 병렬 연출 부하 미검증 |
| 2 데이터와 프리셋 부분 완료 | Data/CinematicShot.cs, Data/PresentationEventData.cs, CinematicPreset.cs. 19개 기본 프리셋, 개별·시퀀스 보관 | 샘플 리로드와 복제 확인. 사용자 프리셋 저장·삭제 전체 조작 회귀 테스트 필요 |
| 3 창 기본 구현 | SkillPresentationEditorWindow.cs, .workspace.cs, .library.cs, .strip.cs, .details.cs. UI Toolkit 툴바 및 IMGUI 본문 | Unity 창 열기 확인. 전체 해상도·도킹 조합의 육안 검수 필요 |
| 4 촬영 부분 완료 | .keys.cs, .rig.cs, SkillPresentationPreviewRunner.cs. 20개 채널, 포즈 캡처, Bézier 경로와 네이티브 리그 편집 | 프레임별 렌더 확인. 시작 고정·시간 누적·감쇠·볼륨은 스크럽과 연속 재생이 다를 수 있다. 모든 Cinemachine 모듈의 전용 인라인 UI는 미구현 |
| 5 전투 연동 부분 완료 | Events/PresentationEventScheduler.cs. 기존 조건과 이벤트 ID, 애니메이션 시간, Hit 기준 오프셋 | 일방 및 강제 합 두 가지 프리뷰 성공. 전체 승패 조합과 다른 캐릭터의 실전 재생 미검증 |
| 6 확장 트랙 부분 완료 | .strip.cs, .details.cs 및 .Shots.cs. 카메라·VFX·오디오·충격·기타 이벤트 5행. 기존 HitStop·무기·반응·이동·셰이더·표정 연동. 볼륨 프로필과 렌즈 제어 | 조명·UI 독립 트랙, 실제 URP 후처리와 사운드 동기화 검수 미완료 |
| 7 자동화 부분 완료 | .workspace.cs, .library.cs, CinematicShot.cs. 두 인물 구도, 방향 유지, 타격 동기화, SphereCast, 가림 표시, 전체 검증 | 좌우 계산 확인. 모든 프레임의 가림·충돌 자동 검사 및 교정 미구현 |
| 8 검증 진행 중 | Assets/2. Data/ClashPresentation/Editor/Samples/ChargeStudy.asset | 아래 결과 참조. 플레이어 빌드, 실제 전투와 프리뷰 대조, 장기 메모리 프로파일링 필요 |

전체 진행은 9단계 중 조사와 창 기본 구현 2단계 완료, 7단계 부분 구현·검증 중이다. 기능별 작업량이 달라 단순 단계 수를 완성도 백분율로 환산하지 않았다.

## 초기 검증 기록

- 빌야르 Bilyar_D05_Svinfylking을 복제한 ChargeStudy에 Low Angle, Side Tracking, Impact Zoom, Orbit Shot, 복귀 및 99f 충격을 구성했다. 원본과 복제본의 두 HitFrame과 직렬화된 HitMarkers가 일치했다. 샘플 재로드 후 네 샷 모두 20개 커브 필드가 존재했다.
- 빌야르와 히후미 프리뷰에서 29, 69, 99, 112, 140f를 RenderTexture로 확인했다. 일방 재생은 네 샷, 강제 합 두 경우는 세 샷을 거쳐 종료했다. 추적 중 중단도 실행했다. 종료·Dispose 뒤 Abyss Shot 카메라 잔존 0개. 전체 메모리 누수가 없다는 뜻은 아니다.
- 19개 프리셋 × 좌우 2배치 × 시간 11지점의 418개 결과가 유한했다. 테스트용 Transform 기준이며 모든 화면 구도의 미적 검증은 아니다.
- 기존 130개 등록 데이터의 PresentationValidator 결과 UNLINKED_SKILL_ID 32건, 나머지 코드 0건. 원본 등록 에셋 dirty 0개. ID를 임의 연결하지 않았다.
- 최초 창 표시 중 Unity TextCore 글꼴 아틀라스 관련 assertion이 있었으나 최종 컴파일과 반복 테스트 후 Console 오류 조회는 0건이었다. 재발 여부를 확인할 필요가 있다. git diff --check에서 추적 중인 스크립트 공백 오류 없음.
