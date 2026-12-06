# Custom GCS 남은 작업 및 구현 방향

- 기준 문서: `docs/custom-gcs/SPEC.md` (각 기능의 동작 정의). 이 문서는 **남은 작업 목록 + 어디에 어떻게 구현할지**를 정리한다.
- 작성일: 2026-12-06 / 브랜치 `custom-gcs` / 기준 커밋 `7cb202cb`
- **갱신: 2026-12-06 — Orca 워커 2개(Claude `조수`, Codex `codex-d`)로 E/F/D/G4/J 진행, 상호 교차 리뷰 후 `integrate/workers` 에서 병합·SITL 통합 검증, `custom-gcs` = `bd9d48bd`.**
- **갱신: 2026-12-06 (2차) — Orca 워커 `fix-data`(Claude, 사용자 수정 1·2·3·5)와 `map3d`(Codex, 수정 4: VWorld 2D/3D)를 `custom-gcs` 에 병합, `InitMap3D()` 훅 추가. 전체 Release 빌드 오류 0, MSTest 134 통과/7 실패(네트워크·보드 감지 테스트, 병합 전과 동일)/12 건너뜀, SITL `-I4` 통합 확인.** 아래 "완료 현황"이 현재 상태다. 각 단계 표의 "구현 방향"은 기록으로 남긴다.
- 진행 순서: E 나머지 → F → D → G → J 나머지 (SPEC 순서 유지)
- 상세 문서: `G_DESIGN.md` (G1~G3 설계, 결정 대기), `J2_J3_NOTES.md` (J2 구현 근거, J3 보류 사유)

## 0. 공통 규칙 (지금까지 확정된 것)

| 항목 | 규칙 |
|---|---|
| 위치 | 새 코드는 `Custom/` 아래, 네임스페이스 `MissionPlanner.CustomGcs` (`MissionPlanner.Custom`은 지도 공급자 `Maps.Custom`과 충돌하므로 금지) |
| 원본 수정 | 원본 파일에는 훅 1줄만 (`// custom: ...` 주석). 원본 클래스는 partial 이므로 `Custom/<Screen>.Custom.cs` 로 확장 |
| 팝업 | `Custom/FloatingPanel.cs` (키별 위치·크기·투명도 저장, `DefaultLocation`, `Body` 패널) |
| 색상 | ThemeManager 가 색을 덮어쓰므로 커스텀 색은 `StyleLock.Lock/Set` 사용 |
| 메시지박스 | `using CustomMessageBox = MissionPlanner.MsgBox.CustomMessageBox;` (모호성 오류 방지) |
| 설정 | `Settings.Instance["Custom_*"]`, 소수는 InvariantCulture 로 저장 |
| FC 쓰기 | `MainV2.comPort.setParamAsync` / `doCommandAsync`. 미연결이면 컨트롤 비활성 |
| DATA 체크박스 | `FlightData.AddCustomCheck(text, key, default, onChange, tip)` → 맵 하단 Auto Pan 오른쪽에 추가 |
| 빌드 | `build_quick.ps1` (메인 프로젝트만, 약 1~2분). 새 `.cs` 는 SDK csproj 가 자동 포함 |
| 시험 | SITL `-I1` (MP=5770, 스크립트=5771), scratchpad `mavtool.py`, 끝나면 eeprom 복원 |
| 커밋 | 묶음 단위로 커밋 → push (gh 토큰을 명령 1회에만 전달), `docs/` 는 `git add -f` |

## 완료 현황

| ID | 상태 | 비고 |
|---|---|---|
| J4 FloatingPanel, J5 MessageBox | 완료 | FloatingPanel 첫 표시 (0,0) 위치 버그 수정, TitleDoubleClick/ShowInactive 추가 |
| E2 Alt Profile, E3 통계, E5 Script | 완료 (SITL 확인) | E3 통계 박스 클램프, Disarm 오버레이·Clear/Save 확인. E5 깜박임은 MAV_CMD_SCRIPTING ACK 수신 시 중지(10 s 타임아웃) |
| E4 SITL Rst | 완료 | 직접 시작한 SITL 링크일 때만 활성, 실제 RemoteEndPoint 따라 재연결. Windows SITL 재시작은 UAC 문제로 끝까지 미검증 |
| E15 Copy Coords, E11 Land Here | 완료 (SITL 확인) | E11: 기체·연결 고정, 목표 수락 확인, 3 m 도착, 다른 GUIDED 목표(`GuidedTargetBus`)·모드 변경·링크 끊김 시 취소 |
| E6 Message 팝아웃, E7 나침반, E10 Info Box, E12 HUD, E16 10 Hz CSV | 완료 (SITL 확인) | E10 내용은 매뉴얼 §16 기준(armed·배터리 제외) |
| E1 빠른 명령, DragNumber, E8 Actions, E13 배터리, E9 Limits, E14 남은 비행 | 완료 (SITL 실제 창 확인) | 비행 중 위험 명령 경고, 배터리 failsafe 변경 확인·armed 차단, 오래된 GUIDED 목표 재사용 금지 |
| F1 Mission Alt Profile, F2 Undo/Redo, F3 Alt Warn, F4 Terrain Avoidance | 완료 | `AltProfileRenderer` 로 DATA/PLAN 공용(DATA 회귀 PNG 해시 일치). F4/E9 공용 `MissionAltShift`: NAV 화이트리스트, 0 m 이하 거부 |
| D1/D3 Slider Tuning, D2 PID 매뉴얼, D4 AutoTune, D5 Notch, D7 파라미터 한글화(197개) | 완료 | D1 PID 표는 `pid_tuning_reference.md` 값 채택(매뉴얼에 공칭 표 없음). FFT Setup 은 SETUP·CONFIG 둘 다 |
| G4 지도 공급자 | 완료 | VWorld/VWorld Satellite/VWorld Hybrid, NGII(EPSG:5179), Esri. 키는 CONFIG > "지도 API 키" (설정 `Custom_VWorldKey`/`Custom_NgiiKey`). VWorld·NGII 실제 타일은 키 입력 후 확인 필요 |
| 3D 지도 (원본 net461 이식) | 완료 (SITL 확인) | `Custom/Map3D/` — WebView2 1.0.2903.40 + 원본 `map3d.html`(CesiumJS) 그대로, C# 쪽 메시지 연동만 재작성. DATA·PLAN 지도 오른쪽 위 2D/3D 버튼(DATA 훅 `InitMap3D()`). 기체 모델 8종, 미션·구역, 추적/FPV 카메라, flyTo, 정보 박스, 영상 VWorld/Esri/NGII. 3D 우클릭 Fly to Here 는 기존 GUIDED 안전 규칙(기체 고정·확인창·`GuidedTargetBus` 취소) 적용. 제외: Group Swarm, Mothership, 시험 코스, 추락 표시, 다중 목표, 리플레이, HUD FPV 캡처 |
| 사용자 수정 (fix-data) | 완료 (SITL 확인) | E13 BATT WARN/CRIT → Messages 다음 "Battery" 탭. E10 정보 박스가 CONFIG > Planner 단위 사용. E14 남은 비행을 Compass 창 안(홈 거리 아래)으로 이동, Compass 최소 168×168. E7 종료 시 Compass 체크가 꺼진 채 저장되던 버그 수정. F1 PLAN WP 표↔고도 차트 사이 드래그 바(각 최소 200 px, 비율 저장, 더블클릭 45%) |
| J1 빌드 정보·업데이트, J2 Guided 보조, J6 messageHigh 쿨다운 | 완료 | J1: upstream 자동 업데이트 차단(포크 덮어쓰기 방지). J6: 안전 경고는 억제 예외, MSTest 12개 |
| StyleLock, Read WP, 연결 시 미션 자동 읽기 | 완료 | SPEC 외 추가 |
| **남음** | D6 Quick 탭 경고 색, G1/G2/G3 (설계만, `G_DESIGN.md` 결정 대기), J3 (동작 정의 부족), J7 (보류) | |

---

## 1단계 남은 것: E. DATA 화면

훅 위치: `GCSViews/FlightData.cs` 생성자 끝 `CustomInit()` (이미 있음). 추가 기능은 모두 `Custom/FlightData.Custom.cs` 의 `CustomInit()` 에서 초기화한다.

| ID | 작업 내용 | 구현 방향 |
|---|---|---|
| E15 Copy Coords | 맵 우클릭 → `lat, lng` 클립보드 | `contextMenuStripMap.Items.Add(...)`. 우클릭 좌표는 `gMapControl1.FromLocalToLatLng(MouseDownStart)` (upstream `MouseDownStart` 필드 사용). 가장 쉬움 → 먼저 |
| E11 Land Here | 우클릭 메뉴, 연결+Armed+alt≥2 m 일 때만 보이기 | `contextMenuStripMap.Opening` 이벤트에서 `Visible` 결정. 실행: `setGuidedModeWP(new Locationwp{lat,lng,alt=현재})` → 도착 감시 Timer(거리<반경) → `setMode("QLAND")` (Q_ENABLE=1) 또는 `"LAND"`. `LandingMarker.Set`, SITL Rst 시 `Clear` |
| E6 Message 팝아웃 | Messages 탭 더블클릭 → 분리, 창 더블클릭 → 복귀 | `tabControlactions.MouseDoubleClick` 에서 선택 탭이 `tabPagemessages` 인지 확인 → `txt_messagebox` 를 `FloatingPanel.Body` 로 옮김 (Parent 변경). 닫기/더블클릭 시 원래 탭으로. 기본 위치: 맵 우하단, Alt Profile 보이면 그 위. 기본 투명도 0.9 |
| E7 나침반 | 원형 나침반 팝아웃 | `Custom/CompassView.cs` (UserControl, OnPaint): `cs.yaw`, 홈 방위 = `cs.HomeLocation` 과 현재 위치의 bearing. FloatingPanel 에 넣고 체크박스 "Compass". 연결 시 자동 표시, `FlightData` 의 VisibleChanged 로 DATA 화면 벗어나면 숨김 |
| E10 Info Box | 맵 기체 옆 정보 박스 | `GMapMarker` 상속 `GMapMarkerInfoBox` (Custom/). 별도 overlay `custom_info` 에 기체 위치로 매 200 ms 갱신. 내용: mode, armed, alt(AGL=`cs.alt`), groundspeed, battery V/%, `GCS{sysid}`, VSI 막대(`cs.verticalspeed`, ±5 m/s). 체크박스 "Info Box" |
| E8 Actions 창 | Speed/Alt/LoiterR + Set, Fly to Coords | `Custom/ActionsPanel.cs` (FloatingPanel). 숫자 드래그 입력은 공용 `Custom/DragNumber.cs` (E13 재사용). Speed: `doCommandAsync(DO_CHANGE_SPEED, 0/1, v, -1)`, Alt: GUIDED 일 때 `setGuidedModeWP` 로 현재 목표 재지정, LoiterR: `setParamAsync("WP_LOITER_RAD")`. 가용 하늘색(0,200,255)/불가 흰색, 결과 초록·적색 깜박. 열기 경로: 체크박스 "Actions" |
| E9 Warnings & Limits | 고도 한계 ↔ Alt Profile, Fuel ↔ BATT 파라미터, Terrain Avoidance | `Custom/LimitsPanel.cs`. Altitude 칸 ↔ `AltProfileControl.MinAlt/MaxAlt/SetLimits` + `LimitsChanged` 양방향. Fuel: `BATT_LOW_MAH`, `BATT_CRT_MAH` 읽기/Set. Terrain Avoidance: `FlightPlanner` 그리드 Alt 열 전체 +N (F4 와 같은 함수 공유) → "FC Write 필요" 안내 |
| E13 배터리 패널 | BATT WARN/CRIT V·mAh, FS_LOW_ACT/FS_CRT_ACT | `Custom/BatteryPanel.cs`. 파라미터 `BATT_LOW_VOLT`, `BATT_LOW_MAH`, `BATT_CRT_VOLT`, `BATT_CRT_MAH`, `BATT_FS_LOW_ACT`, `BATT_FS_CRT_ACT`. DragNumber 놓을 때 쓰기. WARN≤CRIT 이면 쓰기 거부 + `cs.messageHigh` 경고. Volt Cond/Cap Cond 체크 해제 시 해당 값을 0 으로 쓰기 |
| E14 남은 비행 | 잔여 거리·시간 라벨 | `AltProfileData` 의 소모량/거리 재사용 → mAh/km, mAh/min 계산, `BATT_CAPACITY` 기준 잔여 km·분. 맵 하단 체크박스 줄에 Label 추가 |
| E12 HUD | 투명도 버튼, `Guided(Q:n)` 표기 | 투명도: hud1 은 GL 컨트롤이라 진짜 투명 불가 → `hud1.bgimage`/배경 알파 조절 가능 여부 먼저 확인, 불가하면 HUD 를 FloatingPanel 로 분리하는 대안. 모드 표기: `cs.mode == "Guided"` 일 때 `Q_GUIDED_MODE` 를 붙여 HUD 모드 문자열 갱신(훅 1줄 필요할 수 있음) |
| E1 빠른 명령 아이콘 | 메뉴바 우측 아이콘 묶음 | `MainV2.MainMenu.Items` 에 `ToolStripButton` 삽입 (`Custom/QuickCommands.cs`, `MainV2` 생성자 끝 훅 1줄). 명령: `setMode`, `doARM`, `ARMING_CHECK` 0/1 토글, `PREFLIGHT_CALIBRATION`(baro/airspeed), `PREFLIGHT_REBOOT_SHUTDOWN`, TAKEOFF↔LAND(공중이면 LAND), SITL(SIMULATION 화면). ARM/REBOOT/ARMCHK 은 확인창 |
| E16 10 Hz CSV | tlog → 10 Hz CSV | `Custom/TlogExport.cs`: `MAVLinkInterface` 로 tlog 읽기 (`logplaybackfile`), `CurrentState` 갱신 후 100 ms 간격으로 행 기록. 열: time, lat, lng, alt, roll, pitch, yaw, groundspeed, airspeed, volt, current, mode. Telemetry Logs 탭에 버튼 1개 추가 |

E 단계 권장 묶음
1. E15 → E11 메뉴 → E6 → E7 (작고 독립적)
2. DragNumber 공용 → E8 → E13 → E9 → E14
3. E10 → E12 → E1 → E16

## 2단계: F. PLAN 화면

훅: `GCSViews/FlightPlanner.cs` 생성자 끝 `CustomInit();` 1줄 + `Custom/FlightPlanner.Custom.cs` (partial).

| ID | 작업 내용 | 구현 방향 |
|---|---|---|
| F1 Mission Alt Profile | PLAN 우하단 차트, 점 드래그로 고도 변경 | `AltProfileControl` 에서 그리기 코드(축·지형·미션선)를 `AltProfileRenderer` 로 분리해 DATA/PLAN 공용. 데이터 소스는 FC 가 아니라 `Commands` 그리드 (`GetCommandList()` 결과 → `AltProfileData.UpdateMission` 과 같은 계산). 점 드래그 → 그리드 Alt 셀 갱신 → `writeKML()` 로 지도 갱신 |
| F2 Undo/Redo | 그리드 변경 스냅샷 50단계, Ctrl+Z/Y | `Commands.CellEndEdit`, `RowsAdded`, `RowsRemoved`, WP 드래그 후 시점에 그리드 전체를 `List<object[]>` 로 스냅샷. 연속 이벤트는 300 ms 디바운스로 1개로 합침. 복원 시 스냅샷 기록 일시 중지. 단축키는 `FlightPlanner.ProcessCmdKey` 에 훅 없이 `KeyDown` (KeyPreview) 로 처리 |
| F3 Alt Warn | Write 시 낮은 WP 경고 | upstream 에 이미 `TXT_altwarn` + 경고 로직 있음 → 먼저 동작 확인. 부족한 부분(차트 점선 표시)만 F1 차트에 추가 |
| F4 Terrain Avoidance | 체크 + Apply → 모든 WP +N | F1 차트 상단에 체크·숫자·Apply. E9 와 같은 `MissionAltShift(int n)` 함수 공유 |

## 3단계: D. 튜닝

훅: `GCSViews/SoftwareConfig.cs` 의 `AddBackstageViewPage(...)` 목록에 1줄씩 (CONFIG 화면 왼쪽 메뉴).

| ID | 작업 내용 | 구현 방향 |
|---|---|---|
| D1 Custom Slider Tuning | 프롭·중량 → 기본 PID, 슬라이더, Write/Revert, 파일 저장 | `Custom/Tuning/SliderTuning.cs` (UserControl). PID 표는 `Custom/Tuning/pid_table.json` (참고 문서 값을 옮김, 출처 표시). 파라미터: Plane 이면 `Q_A_RAT_RLL_*`, `Q_A_RAT_PIT_*`, `Q_A_RAT_YAW_*`, Copter 면 `ATC_RAT_*`. Revert = 화면 열 때 값. 파일 형식은 MP `.param` 호환 |
| D2 PID 매뉴얼 | 7단계 가이드 팝업 | FloatingPanel + RichTextBox. 본문은 `Custom/Tuning/pid_guide_ko.md` (내장 리소스) |
| D3 QP 확장 튜닝 | `Q_A_*`/`Q_P_*` 핵심 파라미터, 롤↔피치 동기, 변경 비교 | D1 화면의 탭 2. upstream `ConfigArducopter` 의 Lock 동작 참고. 비교는 그리드(이름/FC값/새값) |
| D4 AutoTune 가이드 | AXES/AGGR 쓰기 → RC 옵션 17 → 단계 안내 | 단계별 Wizard 패널. Copter 는 `AUTOTUNE_AXES/AGGR`, Plane 은 `AUTOTUNE_LEVEL` · `Q_AUTOTUNE_*` 확인 후 맞춤. RC 옵션은 `RCx_OPTION` 중 빈 채널 선택 |
| D5 Harmonic Notch | FFT 결과 → `INS_HNTCH_*` | upstream `ConfigFFT` 가 있음 → 그 화면에 "Apply Notch" 버튼만 추가하는 방식 우선 검토. 계산: `INS_HNTCH_FREQ = FFT_FREQ_HOVER`, `INS_HNTCH_REF = FFT_THR_REF`, `INS_HNTCH_BW = FREQ/2`, `MODE=1(throttle)` |
| D6 Quick 탭 경고 색 | 항목별 min/max·색 | `quickView_DoubleClick` 기존 대화상자 대신 메뉴 1개 추가(훅 1줄). 설정은 `quickview_warnings.xml` (Settings 폴더). 200 ms Timer 로 `numberColor` 변경 |
| D7 파라미터 한글화 | Desc 번역 | upstream `ParameterMetaDataRepository` 결과를 표시 직전에 바꿈. 번역표 `Custom/Params/param_desc_ko.json` (이름→설명). 범위가 크므로 자주 쓰는 Q_/BATT_/ARMING_ 부터 |

## 4단계: G. 지도·3D·재생

| ID | 작업 내용 | 구현 방향 |
|---|---|---|
| G4 지도 공급자 | VWorld, NGII, Esri | `Custom/Maps/VWorldProvider.cs` 등 `GMapProvider` 상속 (upstream `ExtLibs/Maps/Custom.cs` 형식 참고). 등록: `Program.cs:345` 부근 `GMapProviders.List.Add(...)` 훅 1줄. API 키는 `Settings["Custom_VWorldKey"]`, 최초 사용 시 입력창. 키가 필요하므로 사용자가 키를 준비해야 시험 가능 |
| G1/G2 3D 지도 | 지형+기체+WP, FPV 토글 | upstream `Controls/OpenGLtest2.cs` 가 이미 지형·기체를 그림 → 상속하지 말고 그 창을 FloatingPanel 로 띄우고, WP 선/FPV 카메라만 추가하는 방식 검토. 범위가 커서 착수 전 별도 상세 설계 필요 |
| G3 다중 비행 재생 | 여러 tlog/BIN 동시 재생 | 파일별 `MAVLinkInterface` 로그 재생 인스턴스 + 공통 시계. 2D 는 기체별 overlay, 3D 는 G1 완료 후. 착수 전 상세 설계 필요 |

## 5단계: J 나머지

| ID | 작업 내용 | 구현 방향 |
|---|---|---|
| J1 업데이트 확인 | 버전 비교, HELP 빌드 정보 | 포크 GitHub Releases API (`DDEDDEDE/MissionPlanner`) 의 최신 태그와 비교. HELP 화면에 브랜치·커밋 해시 표시 (빌드 시 `version.txt` 활용) |
| J6 안정성 | `messageHigh` 30초 쿨다운 등 | 같은 메시지가 30초 안에 반복되면 무시. `CurrentState.messageHigh` setter 수정은 원본 변경이므로 1줄 훅 + 정적 필터 함수로 |
| J2 Guided 보조 / J3 VTOL 캘리브레이션 | 원본 동작 정보 부족 | 매뉴얼·CHANGELOG 재확인 후 SPEC 보강, 그 다음 구현 |
| J7 | 보류 | 용도 불명 |

---

## 확인이 필요한 사항 (사용자 결정)

해결됨 (2026-12-06 결정):
1. ~~portproxy 규칙~~ → 규칙 유지, E4 가 실제 연결 주소를 따라가도록 코드 수정.
2. ~~G4 API 키~~ → CONFIG "지도 API 키" 입력 버튼, 사용자가 직접 입력.
3. ~~D1 PID 문서~~ → 매뉴얼 V1.6.3 > CHANGELOG > `net461/pid_*_reference.md` 순으로 사용.
4. FFT Setup 메뉴는 SETUP·CONFIG 둘 다 유지. E5 Script 깜박임은 ACK 기준.

남은 결정:
- `Documents\Mission Planner\sitl\ArduPlane.exe` 의 HKCU 호환성 플래그 `~ RUNASADMIN` 삭제 여부 (있으면 SITL 시작·SITL Rst 마다 UAC 창).
- G1~G3 (`G_DESIGN.md` 의 결정 사항), J3 동작 정의.
- 매뉴얼 p.42–43 Q_GUIDED_MODE 표 정정 (SITL 실측: 0 = 고정익 선회, 1 = 목표 위 호버 — 매뉴얼과 반대).
- 매뉴얼 p.36 vs p.39 E8 CIRCLE 가용 여부 불일치 (현재 상세 표대로 제외).

## 알려진 문제

- 미확인 (2026-12-06 병합분): VWorld·NGII 실제 영상(2D·3D, 키 필요), 3D 다중 기체 표시, 3D 에서 실제 GUIDED 전송, WebView2 런타임 없을 때 안내 문구, 실행 중 단위 변경 즉시 반영, F1 드래그 바 실제 마우스 조작. PLAN WP 패널 높이는 MP 가 저장하지 않아 재시작 시 기본값.
- VWorld 키는 발급 시 등록한 서비스 URL 기준으로 검사될 수 있다. 3D 페이지는 기본 `https://map3d.local/` 로 열리며, 다른 도메인으로 등록했다면 설정 `VWorldReferer` 에 그 도메인을 넣으면 그 호스트로 연다 (UI 없음, config.xml 직접 편집).

- QuadPlane SITL 시험 미션에서 WP4 이후 70 m 제자리 호버링이 발생했다 (Alt Profile 과 무관, 원인 미확인). 다음 시험에서는 미션 고도·거리를 바꾸거나 Plane 모델로 확인한다.
- ~~E3 통계 오버레이·버튼 클릭 미확인~~ → 2026-12-06 SITL 확인 완료.
- Ctrl+Y: 모달 대화상자가 떠 있거나 PLAN 밖이면 upstream 단축키(EEPROM 쓰기)로 간다 (F2 Redo 와 충돌).
- HUD 한글 문자열이 표시되지 않음, HUD 폭이 좁으면 `Guided(Q:n)` 오른쪽 잘림 (HUD.cs 수정 필요 — 1줄 훅 규칙 초과).
- Q_GUIDED_MODE=0 에서 고정익 전환 후 정지 현상 (통합 시험은 Q_GUIDED_MODE=1 로 진행).
- E5 DENIED/FAILED, E4 재연결 heartbeat 판정, E1 TAKEOFF NACK 복귀, Copter 경로는 코드 리뷰만 (SITL 미재현).
