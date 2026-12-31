# SY Updater

Windows용 설치형 프로그램 및 주요 제조사 드라이버 업데이트 확인 도구입니다.

## v0.2.0 변경 사항

- 제품명과 실행 파일을 SY Updater / SYUpdater.exe로 변경했습니다.
- 파란색 순환 화살표 앱 아이콘을 적용했습니다.
- 설치형 소프트웨어는 Windows Uninstall Registry(64/32비트, HKLM/HKCU)와 현재 사용자 MSIX/Appx 패키지에서 검색합니다.
- 포터블 프로그램의 자동 검색, 전체 드라이브 검색, 폴더 검색 기능을 제거했습니다.
- 포터블 프로그램은 EXE를 화면의 드래그&드롭 영역에 놓으면 메타데이터를 읽어 수동 등록합니다. 같은 EXE 경로는 중복 등록하지 않습니다.
- 드라이버 검색은 Windows 기본 드라이버를 제외하고 주요 외부 제조사 장치에 한정합니다.

## 검색 범위

### 설치형 소프트웨어
- Windows Uninstall Registry 64비트/32비트, 사용자/컴퓨터 범위
- 현재 사용자 MSIX/Appx 패키지
- 설치형 프로그램을 자동 검색하며, 포터블 EXE는 자동으로 찾지 않습니다.

### 주요 제조사 드라이버
- 그래픽(Display), 오디오(Media), 유선/무선 네트워크(Net), Bluetooth
- 칩셋 관련 System 장치(SMBus, LPC, GPIO, Serial IO, Management Engine, PCI Express Root 등)
- 저장장치 컨트롤러(HDC, SCSIAdapter)
- Microsoft/Generic/Standard 공급자 드라이버와 주요 범위 밖의 장치 클래스는 기본 검색에서 제외합니다.
- Windows Update 드라이버 제안은 검색된 주요 제조사 장치와 매칭되는 항목만 반영합니다. 직접 다운로드는 하드웨어 ID가 정확히 일치하고 버전이 최신으로 확인된 경우에만 허용합니다.

### 포터블 수동 등록
- 화면의 파란색 드롭 영역에 하나 이상의 EXE 파일을 끌어 놓으면 제품명, 파일 설명, 제조사, 제품/파일 버전을 읽어 등록합니다.
- 메타데이터가 부족한 파일은 검토 필요로 표시합니다.
- 파일을 실행하거나 설치하지 않습니다.
- 등록 목록과 업데이트 원본 연결 설정은 설정 파일에 저장됩니다.

## 데이터 및 다운로드 위치

- 기본 데이터 폴더: 실행 파일과 같은 폴더의 Data
- 실행 파일 폴더에 쓰기 권한이 없으면 자동으로 %LOCALAPPDATA%\SY Updater를 사용합니다.
- 설정 파일: Data\settings.json (대체 위치에서는 %LOCALAPPDATA%\SY Updater\settings.json)
- 이전 버전의 %LOCALAPPDATA%\SoftwareDriverManager\settings.json이 발견되면 첫 실행 때 새 위치로 복사·이전합니다. 기존 파일은 삭제하지 않습니다.
- 다운로드 파일: 사용자 Downloads\SY Updater\Software 또는 Downloads\SY Updater\Drivers

## 업데이트 확인 및 안전 장치

- WinGet 공식 매니페스트와 사용자가 지정한 GitHub Releases를 통해 소프트웨어 업데이트를 확인합니다.
- 드라이버는 Windows Update Agent의 제안을 실제 설치된 주요 장치와 매칭합니다.
- 업데이트 페이지와 바로 다운로드 버튼을 제공합니다.
- 직접 다운로드는 HTTPS 주소만 사용하고, WinGet 파일은 SHA-256을 검증합니다.
- 드라이버 직접 다운로드는 하드웨어 ID가 정확히 매칭되고 제공 버전이 현재보다 최신인 경우에만 활성화합니다.
- 설치 파일이나 드라이버를 자동 실행하거나 자동 설치하지 않습니다.

## 빌드 정책

- GitHub-hosted windows-2025 runner에서만 빌드합니다.
- 무료 GitHub Actions 한도 내에서만 실행하며, private repo 유료 사용이나 self-hosted runner 및 사용자 PC 로컬 빌드는 사용하지 않습니다.
- .NET 10, Windows x64, self-contained single-file ZIP
- 테스트용 Actions artifact 보관 기간: 1일
- v* 태그 빌드는 Draft Release를 생성합니다.

## 실행

Cloud build에서 생성된 SY-Updater-V0.2.0-win-x64.zip을 압축 해제한 뒤 SYUpdater.exe를 실행합니다. 첫 실행에서 설치형 프로그램과 주요 제조사 드라이버를 검색합니다. 포터블 프로그램을 등록하려면 EXE 파일을 창의 드롭 영역에 놓으세요.
