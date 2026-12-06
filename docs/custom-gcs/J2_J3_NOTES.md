# J2 Guided 보조와 J3 VTOL 캘리브레이션

## J2 Guided 보조

매뉴얼 V1.6.3 17장(41–43쪽)은 DATA의 **Fly To Here Alt**에서 고도 숫자를 위아래로 드래그한 뒤 확인하고, **Fly To Here**로 이동을 요청하는 순서를 설명한다. 58쪽 부록과 CHANGELOG는 **Fly to Coords**에 위도·경도·고도 입력란을 따로 제공하고 기존 좌표 문자열을 계속 허용할 것을 명시한다. 목표까지 거리와 `Guided(Q:0/1)` 표시는 각각 DATA 지도 정보 상자와 HUD의 별도 기능이다(SPEC E10·E12).

`Custom/GuidedAssist.cs`에서 두 입력 개선을 구현했다. `ExtLibs/Controls/AltInputBox.cs`의 훅은 Guided 고도 대화상자의 숫자 입력에만 드래그를 연결한다. 원래 Absolute·Relative·Terrain 선택과 저장 경로를 이용한다. `ExtLibs/Controls/InputBox.cs`의 훅은 정확히 **Enter Fly To Coords** 호출에서만 세 입력란과 기존 좌표 형식을 제공하고, 위도·경도 범위를 검사해 기존 호출자가 처리하는 세미콜론 구분 형식으로 반환한다. FC 쓰기, 프레임 선택, 비행 모드 전환은 기존 호출자가 담당한다. 따라서 DATA 워커의 파일에 훅을 추가할 필요가 없다.

## J3 VTOL 캘리브레이션

매뉴얼 V1.6.3 20장(48쪽)은 **SETUP → Mandatory Hardware → ESC Calibration → VTOL Calibrate ESCs**라는 위치와 버튼을 명시한다. CHANGELOG와 SPEC에서는 버튼이 어떤 파라미터를 어떤 값으로 쓰는지, 교정 종료 시 어떻게 복구하는지 확인할 수 없었다.

기존 `ConfigESCCalibration`은 Copter용 `ESC_CALIBRATION`을 사용한다. QuadPlane 공식 절차는 PWM ESC에서 `Q_ESC_CAL`의 스로틀 직접 제어와 전출력 모드를 구분한다. 버튼 문구로 두 동작 중 어느 것이 의도인지 결정할 수 없으므로 J3 쓰기 훅은 추가하지 않았다.

구현 전에 결정할 사항은 버튼이 공식 절차 안내만 제공하는지 또는 특정 교정 모드를 선택하는지, 지원 ESC 종류와 펌웨어, 사용자가 완료하거나 취소하거나 링크가 끊겼을 때의 원래 값 복구 범위다. 자동 시동이나 자동 전출력 단계의 근거는 매뉴얼에서 확인되지 않았다. [ArduPilot QuadPlane ESC Calibration](https://software.ardupilot.org/plane/docs/quadplane-esc-calibration.html)
