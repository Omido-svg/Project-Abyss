# Shader Graph 학습 및 작업 가이드

## 비교 씬으로 시작

1. `Tests/GraphComparison/Hifumi_Toon_Graph_Comparison.unity`를 연다. 기존 HLSL 화면은 검증 문서의 A/B 캡처에서 확인한다. `Tests/IntegrationTest/Hifumi_Toon_TA_Test.unity`는 현재 전환된 원본 머티리얼을 사용한다.
2. `Shaders/Graphs/SG_PA_Character_High.shadergraph`를 연다. Blackboard의 이름표와 `_PA_` Reference Name을 구분한다. 런타임의 머리 방향, 키 라이트, 캐릭터 ID, 그림자 높이는 기존 C#이 MPB로 제공한다.
3. 왼쪽부터 표면 입력, 마스크, 조명/그림자, 재질, 헤어, 합성, 디버그, 알파를 읽는다. Sub Graph를 더블클릭하면 입력 포트, 네이티브 수식, 출력이 보인다.
4. Game View를 보고 수정 전후를 비교한다. Sub Graph 저장 후 Unity에서 컴파일이 끝날 때까지 기다린다. Graph 프로퍼티 구성을 바꾸면 머티리얼 버퍼가 다시 생성된다. 필요하면 `Tools > Project Abyss > Rendering > Synchronize Graph Material Layouts`를 실행한다.

## 조절할 지점

| 학습 대상 | 기준 계산 | 실습 |
|---|---|---|
| Surface Input, Normal Resolver | Base Map ST는 UV0을 공용으로 이동시킨다. Bump Scale은 접공간의 X/Y에 적용된다. | Base Map ST를 변경한 뒤 알베도와 마스크 경계가 같이 움직이는지 본다. |
| Region Weights, Mask Decoder | `RGB / max(1, R+G+B)`와 `1-(R+G+B)`가 네 재질의 가중치를 만든다. 얼굴 알파에는 별도 역할이 있다. | Debug Mode 2–9로 피부·가죽·금속·기본 및 얼굴 채널을 확인한다. |
| Diffuse Ramp, Specular Ramp | 확산은 Half Lambert, 반사는 Half Vector의 Dot과 Pow를 사용한다. LUT/해석식 모두 문턱값·폭을 노출한다. | `_PA_UseDiffuseRampTex`를 끄고 Shadow Threshold와 Softness를 바꾼다. Debug Mode 15에서 스텝을 본다. |
| Light Input, Environment Shadow, Indirect Lighting | 기본 광원과 캐릭터 오버라이드를 선택한다. 환경 그림자는 4개 높이별 상태를 곡선으로 보간하고 SH는 간접광 하한을 유지한다. | 조명 방향과 Probe 높이를 바꾼 뒤 Debug Mode 17과 Game View를 비교한다. |
| Region Shadow Tint, Region Specular | 부위 가중치를 색 및 반사 설정에 곱해 합산한다. | Skin Tint와 Metal Spec Strength를 바꿔 마스크가 다른 부분의 반응을 비교한다. |
| Face Normal, Bangs Shadow, Eye Visibility | 디퓨즈 노멀만 머리 전방으로 굽힌다. 앞머리 그림자는 방위각에 따라 R/G/B를 읽는다. 눈 비침은 별도 깊이 패스의 검사 결과에 따른다. | 얼굴 가까이에서 키 라이트를 좌우로 회전한다. Debug Mode 10과 14로 그림자와 보정 노멀을 확인한다. |
| Hair Flow, Hair Anisotropic, Hair Angel Ring | Head Up을 접평면에 투영한다. A는 2개의 Shifted Tangent 반사, B는 UV2의 V를 시선으로 오프셋한 텍스처 샘플이다. | `_PA_HairSpecMode`를 0, 1, 2로 바꾼다. 반사 띠와 금속 영역을 따로 본다. |
| Outline Expansion, Color, Compensation, Strand Width | 거리·투영과 스트랜드 굵기를 곱해 팽창량을 만들고 색의 채도와 최저 밝기를 적용한다. | 운영 외곽선은 비교 머티리얼의 Outline 설정으로 조정한다. Hair Width를 Graph로 볼 때 Debug Mode 11을 사용한다. |
| Depth Normal Edge, Depth Rim | 버퍼의 ID, OctNormal, 선형 깊이를 비교한다. 내부선은 실루엣을 피하고 림은 광원 방향의 실제 깊이 하락을 찾는다. | Frame Debugger에서 `PA_CharacterBuffer` 다음의 `PA_ScreenStylizationPass`를 확인한다. 해당 수식 Graph는 입력과 출력 학습용이다. |
| Toon Diffuse, Toon Specular, Final Color | 디퓨즈는 리트/그림자 틴트를 혼합한다. 반사는 역광·깊이·앞머리에서 줄어든다. 마지막에 추가광·간접광·발광을 더한다. | Graph의 최종 합성 그룹을 열고 비교 씬에서 반사·간접광 강도를 한 항목씩 바꾼다. |

## 사용 시 주의할 연결

`ProjectAbyss/Toon Graph Integration`의 비교 셰이더는 Graph 표면과 기존 커스텀 Pass를 묶는다. 단독 `ProjectAbyss/Toon Graph` 셰이더는 표면 실습 및 구조 검사에 사용한다. 비교 씬의 재질 사본으로 작업한다. Lite는 얼굴 보정, 헤어 A/B 및 캐릭터 MRT를 사용하지 않으며 표면의 얼굴 텍스처 입력은 기존 Lite 바인딩 규칙을 따른다. 표면과 특수 Pass의 수정 지점을 확인하려면 모듈 지도와 예외 목록을 참고한다. [모듈 지도](PA_TA_Graph_Module_Map.md) · [예외 목록](PA_TA_Graph_Exceptions.md)

