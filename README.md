# Software & Driver Manager

Windows용 통합 업데이트 확인 도구입니다. 설치형 소프트웨어, 포터블 프로그램, 장치 드라이버를 별도 카테고리에서 검색하고 업데이트 출처를 관리합니다.

## 0.1.0 초기 구현 범위

### 소프트웨어 검색 및 등록

- Windows uninstall registry의 64비트/32비트 및 사용자/컴퓨터 범위를 검색하고, 현재 사용자 MSIX/Appx 앱도 PowerShell의 `Get-AppxPackage`로 검색합니다. (다른 사용자 계정의 패키지는 관리자 권한 없이 열거하지 않습니다.)
- 포터블 프로그램은 첫 실행 기본값으로 모든 고정 드라이브를 재귀 검색하고, 사용자 프로필과 일반적인 `Portable`, `PortableApps`, `Apps`, `Tools`, `Utilities`, `Programs` 폴더도 확인합니다. 전체 드라이브 검색 시 Windows/Program Files/ProgramData/AppData/복구 폴더와 재분석 지점은 제외합니다.
- `검색 폴더 설정`에서 사용자가 원하는 폴더를 추가/제거할 수 있고, 하위 폴더까지 EXE 메타데이터를 확인합니다. 수동 추가 화면에서 EXE 파일 또는 폴더도 선택할 수 있습니다.
- 첫 실행 기본값으로 모든 고정 드라이브를 검색합니다. 저장장치 용량/파일 수에 따라 오래 걸릴 수 있으므로 이후 설정에서 `모든 고정 드라이브 검색`을 끌 수 있습니다. Windows, Program Files, ProgramData, AppData, 복구 폴더 등 시스템 폴더와 재분석 지점은 검색하지 않습니다.
- `USB / 외장 드라이브 포함`은 별도 선택 항목입니다.
- EXE의 제품명, 파일 설명, 제작사, 제품/파일 버전을 읽습니다. 식별 정보가 부족한 실행 파일은 검토 후보로 표시합니다.
- EXE 파일 또는 폴더/프로그램 정보를 수동 추가할 수 있습니다.
- WinGet의 `list --upgrade-available` 결과를 설치형/포터블 목록과 패키지 ID 및 이름으로 연결합니다.
- 업데이트가 확인된 WinGet 패키지는 Microsoft `winget-pkgs` 공식 매니페스트를 조회합니다. 다운로드 버튼은 공식 HTTPS URL과 유효한 SHA-256이 함께 확인된 경우에만 활성화하고, 파일 저장 후 해시를 검증합니다.
- GitHub Releases는 사용자가 `owner/repository`를 지정한 항목에 한해 최신 정식 Release와 Windows용 asset을 확인합니다. 현재 버전보다 최신 Release가 확인된 경우에만 직접 다운로드를 제공합니다.
- `원본 지정`으로 WinGet 패키지 ID 또는 GitHub 저장소를 자동 검색 항목에 연결할 수 있습니다.

### 드라이버

- `Win32_PnPSignedDriver`에서 장치명, 공급자, 버전, 날짜, INF, 장치 클래스 및 하드웨어 ID를 읽습니다.
- Windows Update Agent COM API에서 적용 가능한 `Type='Driver'` 업데이트를 검색합니다.
- 하드웨어 ID가 정확히 일치하면 장치에 연결합니다. 모델명/제조사만 유사하거나 매칭이 모호하면 업데이트 후보를 검토 대기 상태로 남기며, 직접 다운로드는 하드웨어 ID가 정확히 일치하고 제공 버전이 현재보다 최신일 때만 활성화합니다.
- 장치가 매칭되고 제공 버전이 설치 버전보다 최신으로 확인되는 경우 Windows Update가 제공한 HTTPS 콘텐츠 URL을 다운로드 대상으로 표시합니다.
- Windows Update가 제공하는 여러 다운로드 파일은 모두 별도 파일로 저장합니다.
- Windows Update에서 업데이트가 없다는 결과는 OEM 제조사 사이트에 최신 드라이버가 없다는 뜻이 아닙니다.
- 드라이버는 수동 등록할 수 있으며, Windows Update 또는 사용자 지정 HTTPS 업데이트 주소를 연결할 수 있습니다.

### 업데이트 버튼과 안전 장치

- `페이지`: 제조사/패키지 안내 페이지 또는 Microsoft 공식 매니페스트·Update Catalog 페이지를 엽니다.
- `다운로드`: 확인된 HTTPS 주소로 파일을 내려받습니다. WinGet 매니페스트 파일은 SHA-256을 확인하고 불일치 파일을 삭제합니다.
- HTTPS 리디렉션도 HTTPS로 유지되는 경우에만 허용합니다.
- 설치 파일은 자동 실행하거나 자동 설치하지 않습니다.
- 드라이버 업데이트도 다운로드만 수행합니다. 드라이버 설치 및 재부팅은 사용자가 별도로 결정합니다.
- 확인할 수 없는 URL이나 장치 매칭이 끝나지 않은 드라이버는 직접 다운로드 버튼을 비활성화합니다.

## 현재 한계와 주의점

- 포터블 검색은 EXE 파일 메타데이터를 바탕으로 후보를 찾습니다. 메타데이터가 없거나 불완전한 EXE, 런처/보조 실행 파일은 검토가 필요할 수 있습니다.
- 전체 고정 드라이브 검색은 첫 실행 기본값으로 켜져 있습니다. 시스템 폴더 제외 후에도 검색량이 많을 수 있으므로 설정에서 끌 수 있으며, 추가 사용자 경로와 USB/외장 드라이브 검색은 별도 설정으로 관리합니다.
- 포터블 프로그램이 WinGet 또는 GitHub Release와 자동으로 연결된다고 보장하지 않습니다. `원본 지정`에서 패키지 ID나 GitHub 저장소를 연결하면 이후 업데이트 확인에 사용할 수 있습니다.
- WinGet 표 출력은 Windows 지역/콘솔 환경에 영향을 받을 수 있습니다. 파서 smoke test는 Cloud CI에서 실행합니다.
- GitHub Releases 연결은 현재 사용자가 저장소 `owner/repository`를 지정해야 합니다.
- 드라이버 검색은 Windows Update 정책, 장치 제조사, 드라이버 메타데이터에 따라 결과가 달라집니다. 장치에 정확히 매칭되지 않은 업데이트는 다운로드할 수 없습니다.
- Windows Update Agent가 다운로드 URL을 노출하지 않거나 해당 파일 주소가 HTTPS가 아닌 경우 업데이트 페이지는 제공하되 직접 다운로드 버튼은 비활성화합니다. Windows Update가 반환하는 모든 다운로드 주소가 HTTPS인 것은 아니므로 일부 드라이버는 직접 다운로드가 제공되지 않을 수 있습니다.
- 목록과 수동 설정은 `%LOCALAPPDATA%\SoftwareDriverManager\settings.json`에 저장됩니다.

## 빌드 정책

- 빌드: public GitHub repository의 GitHub-hosted `windows-2025` runner only.
- 과금 가능한 private repo runner, 유료 runner, self-hosted runner 및 사용자 PC 로컬 빌드는 사용하지 않습니다.
- SDK: .NET 10.
- Output: self-contained Windows x64 single-file application ZIP.
- Actions artifact retention: 1 day.
- `v*` tag: GitHub Draft Release 생성.

## 실행

Cloud build에서 생성된 ZIP을 풀고 `SoftwareDriverManager.exe`를 실행합니다. 첫 실행 시 설치형 프로그램, 장치 드라이버, 포터블 후보를 검색하며 포터블은 기본적으로 모든 고정 드라이브에서 검색합니다(시스템 폴더 제외). 전체 드라이브 검사가 오래 걸리는 환경에서는 `모든 고정 드라이브 검색`을 끌 수 있고, USB/외장 드라이브는 별도 옵션으로 포함할 수 있습니다. 사용자 지정 경로는 `검색 폴더 설정`에서 관리합니다.
