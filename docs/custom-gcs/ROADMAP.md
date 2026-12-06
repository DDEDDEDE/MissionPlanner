# Custom GCS 남은 작업 및 구현 방향

- 기준 문서: `docs/custom-gcs/SPEC.md` (각 기능의 동작 정의). 이 문서는 **남은 작업 목록 + 어디에 어떻게 구현할지**를 정리한다.
- 작성일: 2026-12-06 / 브랜치 `custom-gcs` / 기준 커밋 `7cb202cb`
- 진행 순서: E 나머지 → F → D → G → J 나머지 (SPEC 순서 유지)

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
| J4 FloatingPanel, J5 MessageBox | 완료 | |
| E2 Alt Profile, E3 통계, E4 SITL Rst, E5 Script | 완료 (SITL 확인) | Disarm 시 통계 오버레이, 버튼 클릭 동작은 미확인 |
| E11 착륙 마커 | 마커만 완료 | 우클릭 메뉴 남음 |
| StyleLock, Read WP, 연결 시 미션 자동 읽기 | 완료 | SPEC 외 추가 |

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

1. 포트 5760 을 막는 Windows portproxy 규칙(`0.0.0.0:5760 → 172.31.147.198:14550`) 삭제 여부. 삭제하지 않으면 E4 SITL Rst 는 5760 재연결이 실패한다 → 현재는 `-I1`(5770) 로 시험 중. SITL Rst 가 시작 인자의 포트를 따라가도록 바꾸는 것도 방법.
2. G4 VWorld/NGII API 키 준비.
3. D1 기본 PID 표의 원본 참고 문서(`pid_*_reference.md`) 확보 여부. 없으면 ArduPilot 권장 초기값 기준으로 작성.

## 알려진 문제

- QuadPlane SITL 시험 미션에서 WP4 이후 70 m 제자리 호버링이 발생했다 (Alt Profile 과 무관, 원인 미확인). 다음 시험에서는 미션 고도·거리를 바꾸거나 Plane 모델로 확인한다.
- E3 통계 오버레이(Disarm 시점)와 Clear/SITL Rst/Script/Save 버튼 클릭 동작은 아직 SITL 에서 직접 확인하지 않았다.
