# Tacked for Windows

맥용 [Tacked](https://github.com/taeStyle/Tacked)의 Windows 11 버전.
화면을 찍고, 바로 표시하고, 화면 위에 핀으로 꽂아 두고, 고른 영역을 소리와 함께 녹화한다.

- 캡처: **Ctrl+Alt+A** · 녹화: **Ctrl+Alt+W** (설정에서 바꿀 수 있다)
- 네트워크를 쓰지 않는다. 찍은 것은 PC 밖으로 나가지 않는다.

## 설치

1. [릴리스](https://github.com/taeStyle/Tacked-Windows/releases/latest)에서 `Tacked-x.y.z-win-x64.zip`을 받아 압축을 풀고 `Tacked.exe`를 원하는 폴더에 둔다. .NET 설치는 필요 없다. (Windows 11 x64)
2. 서명하지 않은 앱이라 SmartScreen이 막으면 **추가 정보 → 실행**을 누른다.
3. 작업 표시줄의 **^** 안에 아이콘이 생긴다.

## 빌드와 실행

.NET 10 SDK가 필요하다.

```powershell
dotnet build Tacked.slnx
dotnet test Tacked.slnx
dotnet run --project src\Tacked.App -- --settings
```

- 실행하면 알림 영역(트레이)에 아이콘이 생긴다. 아이콘을 누르면 메뉴가 열린다.
- `--settings`: 설정 창을 바로 연다. `--background`: 처음 안내 알림 없이 조용히 켠다.
- 이미 켜져 있을 때 한 번 더 실행하면 켜져 있는 쪽의 설정 창이 열린다.
- 설정은 `%APPDATA%\Tacked\settings.json`, 기록은 `%LOCALAPPDATA%\Tacked\Tacked.log`에 둔다.

## 캡처

- **Ctrl+Alt+A**를 누르면 화면이 어두워진다.
  - 끌면 그 영역을 찍는다. 영역은 가장 많이 걸친 모니터 하나 안으로 자른다.
  - 클릭하면 마우스 아래 창을 찍는다. 창이 없으면 그 모니터 전체를 찍는다.
  - **Space**: 마우스가 있는 모니터 전체 · **D**: 마지막으로 찍은 영역 · **Esc**나 오른쪽 클릭: 취소
- 트레이 메뉴의 "화면 전체"는 마우스가 있는 모니터를 바로 찍는다. "지연 캡처"는 설정한 초를 센 뒤 고르는 화면을 띄운다.
- 찍은 뒤에는 설정의 "캡처한 뒤"를 따라 복사하거나 저장하거나, 툴바를 띄운다.
- 트레이 메뉴의 "글자 추출"은 고른 영역의 글자를 Windows 글자 인식으로 읽어 복사한다. 네트워크를 쓰지 않는다.

## 편집 툴바

- 찍은 영역이 화면 위에 그대로 남고, 그 아래에 툴바가 뜬다. 편집 전 그림은 이때 바로 클립보드에 복사된다.
- 처음 표시를 넣으려고 영역을 누르면, 편집한 뒤에는 저장해야 한다는 안내가 뜬다. "앞으로 보지 않기"로 끌 수 있다.
- 도구(**1~6**): 사각형 · 화살표 · 글자 · 모자이크 · 번호 · 형광펜. 색은 툴바에서 고른다. **Ctrl+Z**: 되돌리기
- **Enter**·**Ctrl+C**: 복사 · **Ctrl+S**: 파일로 저장하고 복사 · **P**: 핀 · **T**: 글자 추출 · **Esc**: 취소

## 핀

- 찍은 그림을 다른 창 위에 띄워 둔다. 끌어서 옮기고, 휠로 크기를 바꾸고, 두 번 누르거나 Esc로 닫는다.
- 핀이 있으면 트레이 메뉴에 "핀 모두 닫기"가 생긴다.

## 녹화

- **Ctrl+Alt+W**로 영역을 고르면 준비 막대가 뜬다. 시스템 소리·마이크를 켜고 끈 뒤 "녹화 시작"(또는 Enter)을 누른다.
- 녹화 중에는 영역 둘레에 점선 테두리(일시정지면 노랑)와 작은 조작판(일시정지·멈춤·시간)이 뜬다. 둘 다 녹화에 찍히지 않는다.
- 멈추는 법: 조작판의 ■, 트레이 메뉴, 또는 **Ctrl+Alt+W**를 한 번 더.
- MP4(H.264, AAC 48 kHz)로 저장하고 탐색기에서 그 파일을 보여 준다. 시스템 소리와 마이크는 섞어서 한 트랙에 넣는다.
- 인코딩은 Windows의 Media Foundation을 쓴다(그래픽 카드 인코더가 있으면 그것을, 없으면 소프트웨어 인코더를).
- 고르는 화면과 안내는 캡처 제외를 걸지 않는다. 원격 데스크톱이나 화면 공유로 보는 사람에게도 보여야 해서다. 대신 찍기 직전에 숨기고 화면이 다시 그려진 뒤 찍는다.

### 시험 모드

`TACKED_OUT` 환경 변수에 폴더를 주면 평소 Tacked와 따로 켜진다(이름이 다른 단일 실행 잠금). 설정은 그 폴더의 `settings.json`에 두고, 저장도 그 폴더에만 하며, 복사는 클립보드 대신 `clipboard.png`로 쓴다. 로그인 시 실행 설정은 건드리지 않는다.

```powershell
$env:TACKED_OUT = "$env:TEMP\tacked-test"; dotnet run --project src\Tacked.App
```

시험으로 찍은 파일은 끝나면 지운다.

시험 모드에서만 쓰는 환경 변수:

- `TACKED_TEST_RECORD="x,y,w,h,초"`: 켜자마자 그 영역을 그만큼 녹화한다. `TACKED_TEST_PAUSE=1`을 같이 주면 중간에 일시정지·재개한다.
- `TACKED_TEST_OCR=그림 경로`: 그 그림의 글자를 읽어 `ocr.txt`로 쓴다.
- `TACKED_TEST_UI=그림 경로`: 편집 화면(저장 안내 확인, 표시 6개를 넣고 복사), 핀, 녹화 준비, 고르는 화면을 차례로 띄웠다 닫는다.

## 배포용 파일 만들기

```powershell
dotnet publish src\Tacked.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

서명하지 않은 exe라 처음 실행할 때 SmartScreen 경고가 뜰 수 있다. "추가 정보 → 실행"을 누르면 된다.

## 쓰는 라이브러리

- [NAudio](https://github.com/naudio/NAudio) (MIT): 시스템 소리와 마이크 받기

인수인계 문서: [HANDOFF.md](HANDOFF.md)
