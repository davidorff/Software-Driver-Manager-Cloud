# Software & Driver Manager - 개발 인수인계

- 기준일: 2026-12-31 (Asia/Seoul)
- 버전 기준: v0.1.0 초기 소스 스냅샷
- 프로젝트 상태: 첫 구현 소스 준비 및 정적 검사 완료 / GitHub Cloud 빌드 대기

## 1. 프로젝트 목적 및 현재 단계

Windows 10/11용 통합 업데이트 확인 프로그램이다. 메인 카테고리는 `소프트웨어`와 `드라이버`로 구분한다. 업데이트가 발견된 항목은 `업데이트 페이지`와 `바로 다운로드` 버튼을 함께 제공한다. 설치/드라이버 업데이트 파일은 다운로드만 하며 자동 실행 또는 자동 설치하지 않는다.

현재 WPF .NET 10 프로젝트와 Windows Cloud Actions 워크플로를 작성했다. GitHub 새 저장소가 아직 없어 소스 push와 실제 Windows Cloud 빌드는 진행되지 않았다.

## 2. 확정 요구사항 및 변경 금지 사항

### 소프트웨어
- 설치형 자동 검색: 32/64비트 Windows Uninstall 레지스트리의 사용자/컴퓨터 범위.
- 현재 사용자 MSIX/Appx 앱도 검색.
- 포터블 자동 검색: 첫 실행 기본값으로 모든 고정 드라이브를 검색. Windows, Program Files, ProgramData, AppData, 복구/시스템 폴더와 reparse point는 제외한다.
- USB/외장 드라이브 검색은 별도 선택 옵션.
- 검색 폴더 추가/제거, EXE/폴더/프로그램 수동 등록 지원.
- WinGet package ID 및 GitHub owner/repository를 수동으로 연결할 수 있다.

### 드라이버
- `Win32_PnPSignedDriver`를 통해 장치명, 공급자, 버전, 날짜, INF, 클래스, 하드웨어 ID를 읽는다.
- Windows Update Agent의 적용 가능한 `Type='Driver'` 업데이트를 확인한다.
- 직접 다운로드는 장치 Hardware ID가 정확히 일치하고 제공 버전이 현재보다 최신이며 HTTPS 다운로드 주소가 확인된 경우에만 활성화한다.
- 모델명/제조사만 유사하거나 매칭이 모호한 후보는 검토 상태로 유지하고 직접 다운로드를 차단한다.
- 드라이버는 자동 설치하지 않는다.

### 업데이트 버튼/보안
- 각 행에 `업데이트 페이지`, `바로 다운로드` 버튼을 제공한다.
- 공식/사용자 확인 HTTPS URL이 없는 버튼은 비활성화한다.
- WinGet 다운로드는 Microsoft winget-pkgs 매니페스트의 URL과 SHA-256을 확인하고 저장 후 해시를 검증한다.
- 다운로드 리디렉션은 HTTPS만 허용한다. 설치 파일을 자동 실행하지 않는다.
- Windows Update가 HTTP 콘텐츠 주소를 반환하면 직접 다운로드를 제공하지 않고 업데이트 페이지를 제공한다.

### 개발/빌드 규칙
- public GitHub repository + GitHub-hosted `windows-2025` runner만 사용한다.
- 비용이 발생하는 private Actions runner, 유료 runner, self-hosted runner 금지.
- 사용자의 Windows PC 로컬 빌드, PowerShell 빌드 금지.
- Actions artifact retention 1일.
- 빌드 성공 이후 필요하면 `v0.1.0` 태그를 만들어 Draft Release를 생성한다.
- 기존 RenameLite/LSR/SYplayer/ReVanced 등 다른 저장소는 재사용하거나 변경하지 않는다.

## 3. 저장소/기준 파일

- 작업 디렉터리: `/mnt/data/SoftwareDriverManager`
- 소스 패키지: `/mnt/data/Software-Driver-Manager-Cloud-Source-v0.1.0.zip`
- 이 문서: `/mnt/data/SoftwareDriverManager/HANDOFF.md`
- 예정 GitHub 저장소: `davidorff/Software-Driver-Manager-Cloud` (아직 생성되지 않음)
- 예정 기본 브랜치: `main`
- 예정 버전: `0.1.0`

현재 연결된 GitHub 계정 로그인은 `davidorff`로 확인되었다. `davidorff/Software-Driver-Manager-Cloud` 조회는 404였다. 사용 가능한 GitHub 연결 도구에는 새 repository 생성 및 workflow dispatch 기능이 노출되어 있지 않아, 저장소 생성은 사용자가 한 번 수행해야 한다.

## 4. 구현 완료 범위

- `SoftwareDriverManager.csproj`: WPF, `net10.0-windows`, x64, System.Management 10.0.16.
- `MainWindow.xaml` / `.cs`: 소프트웨어·드라이버 탭, 자동 검색/포터블 검색/검색 경로/수동 추가/업데이트 확인 버튼, 업데이트 페이지와 직접 다운로드 버튼.
- `Services/SoftwareDiscoveryService.cs`: 설치 프로그램, 현재 사용자 Appx, 포터블 EXE 검색, 폴더 보호 및 USB 경로 탐색.
- `Services/DriverDiscoveryService.cs`: WMI 장치 드라이버와 Windows Update Agent 검색, 엄격한 Hardware ID/버전 확인.
- `Services/WingetUpdateService.cs`: WinGet `list --upgrade-available` 호출과 표 파서.
- `Services/WingetManifestService.cs`: Microsoft winget-pkgs 공식 매니페스트에서 버전/페이지/다운로드 URL/SHA-256 확인.
- `Services/GitHubReleaseService.cs`: 사용자가 지정한 GitHub 저장소의 최신 정식 Release 확인.
- `Services/DownloadService.cs`: HTTPS 다운로드, HTTPS 리디렉션 제한, SHA-256 확인, 자동 설치 미실행.
- `Services/UpdateCoordinator.cs`: 검색 항목과 WinGet/GitHub 업데이트 연결.
- `Views/ManualEntryDialog.cs`: EXE/폴더/업데이트 소스/페이지/HTTPS 다운로드/Hardware ID 수동 입력.
- `Views/PortableRootsDialog.cs`: 포터블 검색 폴더 관리.
- `tests/Program.cs`: WinGet 파서 및 버전 비교 smoke test.
- `.github/workflows/windows-cloud-build.yml`: Windows 2025 runner에서 restore/build/smoke/publish/zip/artifact; retention 1일; 태그에서 Draft Release.

## 5. 검사 결과 및 검증 한계

### 실행한 정적 검사
- XML parse: App.xaml, MainWindow.xaml, 앱 csproj, 테스트 csproj, app.manifest 통과.
- YAML parse: Cloud workflow 통과. `runs-on: windows-2025`, smoke-test step 및 9개 단계 확인.
- C# 렉서 기반 `{}`, `[]`, `()` delimiter balance: 16개 C# 파일 통과.
- MainWindow.xaml 이벤트 핸들러 연결: 14개 이벤트명 모두 코드에 존재.
- 요구 기능 소스 확인: 두 카테고리, 수동 추가, 포터블/레지스트리/Appx 검색, WMI/WUA 드라이버, WinGet, 두 업데이트 버튼 및 artifact 1일 설정 확인.

### 아직 검증하지 않은 항목
- C# 컴파일 및 WPF XAML 빌드.
- 테스트 프로그램 실제 실행 결과.
- Windows 실제 장치/드라이버 검색 및 WUA COM 동작.
- WinGet 표 파서의 각 Windows 지역/로캘 실제 출력.
- 실 URL 다운로드, 해시 검사 및 GitHub Release 흐름.
- Cloud Actions 결과 및 ZIP 산출물.

위 항목은 모두 실제 Windows Cloud build 또는 실제 Windows 실행 후 검증해야 한다. 현재 빌드 성공/실행 성공이라고 표현하지 않는다.

## 6. 다음 대화에서 즉시 실행할 작업

1. 사용자가 빈 public repository `davidorff/Software-Driver-Manager-Cloud`를 만든 뒤 URL을 제공하면 `get_repo`로 확인한다.
2. 저장소는 README/.gitignore/license를 자동 생성하지 않는 빈 저장소로 만들도록 안내했다. (현재 소스 파일은 별도로 준비됨.)
3. README.md만 먼저 초기 commit하여 기본 branch를 만든 뒤, 나머지 소스 전체를 Git Data API blob/tree/commit/ref 흐름으로 한 번에 push한다. 첫 README commit에는 workflow 파일이 없으므로 불필요한 빈 프로젝트 Actions 실행을 방지한다.
4. workflow 파일을 포함한 두 번째 push로 `main`의 `push` workflow를 단 한 번 실행한다.
5. Cloud Actions 로그, smoke tests, publish/ZIP artifact를 확인한다. 빌드 실패 시 오류 로그에서 원인을 분리해 수정 후 재실행한다.
6. 성공 후 artifact 다운로드/구조/EXE 존재 여부를 확인한다. 그 후 `v0.1.0` tag를 생성해 Draft Release 생성 여부를 확인한다.
7. 빌드에서 실패하거나 드라이버/업데이트 흐름이 검증되지 않으면 미검증이라고 분명히 표시한다.

## 7. 사용자에게 필요한 작업

GitHub에서 `https://github.com/new`로 이동하여:
- Owner: `davidorff`
- Repository name: `Software-Driver-Manager-Cloud`
- Visibility: Public
- README, .gitignore, License: 모두 추가하지 않음 (빈 저장소)

생성 후 repository URL을 다음 대화에 전달하면 된다. Cloud 빌드는 저장소로 소스가 push된 뒤 GitHub Actions가 자동 실행되도록 구성되어 있다.

## 8. 주요 구현 한계

- 포터블 자동검색은 모든 고정 드라이브의 실행 파일 메타데이터 기반 후보 검색이다. 게임/런처/보조 EXE 및 메타데이터가 빈 실행 파일은 검토 후보가 될 수 있다.
- 첫 실행 전체 고정 드라이브 검사는 파일 수가 많은 저장장치에서 오래 걸릴 수 있다. 설정에서 끌 수 있다.
- Appx 검색은 현재 로그인 사용자 범위다.
- WinGet 표 출력은 로캘/CLI 버전에 따라 달라질 수 있다.
- WinGet과 GitHub Release가 모든 소프트웨어의 업데이트 출처를 자동으로 식별하지는 않는다. 수동 매핑을 제공한다.
- Windows Update가 URL을 제공하지 않거나 HTTP 전용 다운로드 주소를 반환하면 직접 다운로드는 비활성화된다.
- Windows Update에서 업데이트가 없다는 것은 OEM 제조사 사이트에 새 드라이버가 없다는 뜻이 아니다.
