# 🛠️ REA Tool Mods

> **Reverse Engineer Anything (REA) & Game Modding Workflow Helper**  
> Avalonia UI (.NET 10) 기반의 8종 타겟(EXE · DLL · APK · APP + Unity IL2CPP · Mono · APK · APP) 분석 및 AI 에이전트 연동 도우미

[![Version](https://img.shields.io/badge/version-1.12.4-blue?style=flat-square)](https://github.com/magjangin/rea-tool-mods/releases)
[![.NET Version](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Avalonia UI](https://img.shields.io/badge/Avalonia-12.2.2-9A4993?style=flat-square&logo=avalonia&logoColor=white)](https://avaloniaui.net/)
[![REA Compatibility](https://img.shields.io/badge/REA-Compatible-1F6FEB?style=flat-square)](https://github.com/morluto/rea)
[![License](https://img.shields.io/badge/license-MIT-green?style=flat-square)](LICENSE)

---

## 📖 소개 (Introduction)

**REA Tool Mods**는 바이너리 분석, 안드로이드 모바일 리버스 엔지니어링, C# .NET/Mono 어셈블리 디컴파일, Unity IL2CPP 메타데이터 덤프, Electron 패키지 추출 작업을 손쉽게 수행할 수 있도록 돕는 데스크톱 GUI 유틸리티입니다.

대상 파일을 불러오면 **파일 내용을 검사해 타겟 종류를 자동 판별**하고, 적절한 **작업 폴더(Work Directory)**를 구성한 뒤 **디컴파일 도구 경로 · 단계별 지침 · 아카이빙/보존/오프라인 모드 구현 지침 · 진행 기록 규칙**이 포함된 프롬프트를 생성합니다. 이미 작업하던 폴더가 있으면 **이어서 진행하는 프롬프트**를 만들고, 현재 PC 화면에 실행 중인 **Claude 앱** 및 **Antigravity 앱**으로 프롬프트를 원클릭 전송(자동 포커스 + 붙여넣기 + 전송)할 수 있습니다.

> ⚖️ 본인이 정당하게 구매·소유한 게임·프로그램의 로컬 싱글플레이 모딩 및 **개인용 어벤던웨어(Abandonware) 영구 오프라인 보존** 용도로 사용하세요 (외부 공유·재배포 금지).

## ⚠️ 사용 전에 꼭 읽어 주세요

> **🎮 가급적 게임 모딩에 쓰는 게 좋습니다.**
>
> **REA 자체에는 "이건 분석하면 안 된다"를 막는 장치가 없습니다.** 범위는 사용자가 정하고, 이 툴은 그 범위를 프롬프트 규칙으로 에이전트에게 전달할 뿐입니다.
> EXE · DLL · APK · APP도 다룰 수 있지만, 목적이 분명하지 않은 상용 소프트웨어 분석은 AI가 거절할 수 있고 법적·계정·보안 위험이 사용자에게 돌아옵니다.

- 🧪 **현재 상태:** 이 툴은 지금 **AI 모델에게 REA를 써 보게 하는 테스트 목적**으로 쓰고 있습니다. REA를 써도 되는 **정당한 목적을 찾는 즉시 바로 업데이트하겠습니다.** 지금은 아예 새 앱 만들기, 남의 기능을 참고해 내 앱에 붙이기처럼 허용되는 쪽을 빨리 찾으려고 노력 중입니다.
- 💭 **만든 사람의 가설:** 이런 리버싱이 정당해지려면 **관행이 확실하게 굳어지거나**, **AI 회사들의 코드 학습 관련 법적 문제**가 해결되어야 한다고 봅니다. 하지만 둘 다 현실적으로 어려워서, **다른 방법을 찾는 게 좋겠다**고 판단하고 지금 찾고 있습니다. ([자세히](docs/USAGE_SCOPE.md))
- 🚧 **지금은 울타리가 없다:** 게임 모딩은 개발사와 서로 윈윈이라는 인식과 오래된 관행 덕분에 회색지대 안에서도 개인·연구 목적이 넓게 허용되고, 온라인 랭킹 조작 같은 선도 분명합니다. REA에는 그런 **관행이 아예 없고**, AI 회사의 코드 학습 관련 **법적 문제도 아직 해결되지 않아** 선을 그을 기준이 없습니다. 그래서 지금 REA로 쓰는 건 위험하며, 가급적 **에이전트에게 관행과 법적 문제를 먼저 확인**하게 하세요. ([자세히 · 프롬프트 예시](docs/USAGE_SCOPE.md#1-지금-rea가-위험한-이유--울타리가-없다))
- 🔁 **수정과 클로닝:** 모딩은 원본 위에 얹는 **"수정"** 에 가깝고, 지금 말하는 리버싱은 원본과 같은 것을 다시 만드는 **"클로닝"** 에 가깝습니다. 정확히 엄청 위험한 것은 **REA를 이용한 클로닝**입니다. 반대로 원본 코드가 아닌 **아예 새 앱**을 만들거나, 남의 기능을 **참고만 해서** 내 앱에 직접 구현하는 것은 허용되는 쪽입니다 (디컴파일한 코드 · 리소스는 옮기지 않음). ([자세히](docs/USAGE_SCOPE.md#2-모딩은-수정-지금-말하는-리버싱은-클로닝))
- 🧭 **먼저 할 일:** 정말 REA를 쓰고 싶다면 **목적부터 확인**하고, 그 목적이 받아들여지는 구분에 들어가는지 **근거를 먼저 찾으세요.** 내가 구매한 게임을 개조하는 모딩도 법적으로는 회색지대지만, 개발사의 모드 정책과 커뮤니티 관행 덕분에 받아들여지는 쪽에 가깝습니다. 만든 사람인 저 역시 이 구분을 먼저 찾는 것이 가장 중요하다고 생각합니다. ([자세히](docs/USAGE_SCOPE.md#0-rea를-쓰기-전에-먼저-할-일))
- ✅ **해도 됨:** 본인이 구매·소유한 게임의 싱글플레이 모드 제작, 본인이 만든 프로그램·오픈소스 분석, 학습용 크랙미/CTF
- 🌐 **온라인 게임이면 모딩 경로는 멈춤:** 오프라인(싱글플레이)으로 확정된 게임만 모딩 경로를 따르고, 온라인으로 확정되면 웹 검색 등 다른 안내로 넘어갑니다.
- ⚠️ **목적을 밝히면 대체로 가능:** 구매한 상용 소프트웨어의 호환성·상호운용(파일 형식 읽기, 플러그인), 내 PC의 오류 원인 찾기 — 구매 내역을 작업 폴더에 넣어 에이전트가 확인하게 하고, 결과물은 배포하지 않음
- ❌ **하지 않음:** 온라인 게임 핵, 디컴파일 코드·수정 APK 재배포 (복제 APK는 내 기기에서만 사용), 남의 계정·결제·개인정보에 닿는 분석
- 🤖 AI 에이전트(Claude 등)는 목적이 불분명하거나 위험한 리버싱 요청을 **거절하도록 설계**되어 있습니다. 거절은 버그가 아니라 정상 동작이므로, 우회하려고 하지 말고 **목적 · 소유 여부 · 결과물 사용처**를 밝히거나 작업을 멈추세요.
  - ℹ️ **전역 지침 자동 주입 참고:** `ReaToolMods`가 생성하는 프롬프트에서 DRM·플랫폼 인증·DLC 우회 문구를 제거했더라도, 사용자의 전역 에이전트 지침/메모리 파일(`GEMINI.md`, `CLAUDE.md` 등)은 모든 새 대화 시작 시 자동 포함되므로 해당 파일에 관련 키워드가 남아 있으면 새 세션에서도 거절이 발생할 수 있습니다.
- 📋 **자세한 범위 안내** (REA가 하는 것과 하지 않는 것, 목적 문장 예시, 체크리스트): [docs/USAGE_SCOPE.md](docs/USAGE_SCOPE.md)
- 📚 **왜 그런지** 비유로 쉽게 풀어 쓴 설명: [docs/WHY_GAME_MODDING.md](docs/WHY_GAME_MODDING.md)

---

## ✨ 핵심 기능 (Key Features)

### 1. 🎯 8종 분석 타겟
| 구분 | 타겟 | 내용 | 작업 폴더 접미사 |
|---|---|---|---|
| 일반 | 🖥️ **EXE** | 네이티브 PE 분석(REA), 의사코드 덤프, 스켈레톤 프로젝트 | `-windows` |
| 일반 | ⚙️ **DLL** | `ilspycmd -p` C# 프로젝트 복원, `dotnet build`, 후킹 포인트 정리 | `-dotnet` |
| 일반 | 📱 **APK** | `JADX` Java 디컴파일 + `Apktool` 리소스 추출, ADB 실행 | `-android` |
| 일반 | 📦 **APP** | `@electron/asar` 언팩, IPC 분석, `npx electron .` 실행 | `-electron` |
| Unity | ⚡ **IL2CPP** | `Il2CppDumper`(실패 시 `Cpp2IL`) 덤프 → DummyDll 시그니처 → `pe_slice` 조각 PE를 REA로 분석 → 모드 스켈레톤 | `-unity-il2cpp` |
| Unity | 🐵 **Mono** | `Managed\Assembly-CSharp.dll` 디컴파일(읽기용, 전체는 백그라운드 · 관심 클래스는 `ilspycmd -t`로 바로) → BepInEx/MelonLoader + HarmonyX 모드 프로젝트 빌드 | `-unity-mono` |
| Unity | 📲 **Unity APK** | APK/XAPK 압축 해제 → `libil2cpp.so` + `global-metadata.dat` 덤프(또는 Mono 디컴파일) → `il2cpp_asm` 주석 어셈블리(Windows REA는 ELF를 못 엶) → 녹스 실행 검증 | `-unity-android` |
| Unity | 🍎 **Unity APP** | iOS IPA / macOS .app — `il2cpp_asm --check-encryption`으로 FairPlay 확인 후 UnityFramework·GameAssembly.dylib 덤프 → `il2cpp_asm` 주석 어셈블리 | `-unity-app` |

### 2. 🔎 파일 내용 기반 자동 판별 + 드래그 앤 드롭 (Drag & Drop)
윈도우 탐색기에서 분석할 파일이나 작업 폴더를 **앱 화면으로 바로 끌어다 놓으면(Drag & Drop)** 즉시 타겟을 자동 판별합니다.
확장자만 보지 않고 **파일 시그니처 · 주변 폴더 구조 · 압축 엔트리**를 확인합니다 (`Services/TargetDetector.cs`).
- `Game.exe` 옆에 `GameAssembly.dll` / `Game_Data\il2cpp_data\Metadata\global-metadata.dat` → **Unity IL2CPP** (메타데이터 버전 및 Unity 6 v31~v39 분기 표시)
- `Game_Data\Managed\Assembly-CSharp.dll` → **Unity Mono**
- `.apk` / `.xapk` / `.apks` / `.aab` 안에 `lib/<abi>/libil2cpp.so` · `libunity.so` → **Unity APK** (ABI, 분할 패키지 여부 표시 및 `config.<abi>.apk` 압축 해제 명령 안내)
- `.exe` 옆에 `resources\app.asar` → **APP(Electron)**, .NET 관리 어셈블리 EXE → **DLL**
- **Unreal Engine 4 & 5 (UE4/UE5)**: `<Game>-Win64-Shipping.exe`, `Engine/Binaries/Win64`, `Content\Paks` 또는 IoStore ZenLoader(`.utoc`/`.ucas`) 자동 판별 및 `ue4ss.dll`, `dwmapi.dll` 프록시, `UE4SS-settings.ini` 감지 → UE4SS / REA 슬라이스 가이드 자동 생성
- **Godot · GameMaker · RPG Maker · NW.js 엔진**: `*.pck`, `data.win`/`game.unx`, `www\data\System.json`·`Game.rgss*`, `nw.dll`+`package.nw` 자동 판별 및 비파괴 오버라이드/보존 가이드 안내
- **Steam/Goldberg/EOS & 런처 모듈 감지**: 루트 및 `*_Data\Plugins\` 하위 폴더 `steam_api(64).dll`, `steam_settings`/`ColdClientLoader.ini`, `steamapps\appmanifest_*.acf` AppID 자동 추출, `EOSSDK`, `EasyAntiCheat`/`BattlEye` 감지 → 오프라인 보존 및 버전 고정 프롬프트 자동 생성
- **게임 설치 폴더 드롭 보호**: 게임 설치 루트 폴더를 드롭해도 작업 폴더로 오인하지 않고 실행 파일을 찾아 자동 바인딩 (`.reatool`/`PROGRESS.md` 폴더는 작업 폴더로 이어하기)
- Unity 버전(UnityPlayer.dll / globalgamemanagers), 설치된 **BepInEx · MelonLoader · UE4SS** 버전과 플러그인 수도 함께 표시
- 선택한 타겟 버튼과 파일이 맞지 않거나, 확장자와 실제 시그니처가 다르거나, `global-metadata.dat`가 비표준(암호화/보호) 헤더면 **경고**를 표시합니다.

### 3. ♻️ 기존 작업 폴더 이어하기 + 산출물 인벤토리 (Artifact Inventory)
- 작업 폴더가 이미 있고 산출물이 있으면, 프롬프트가 **"PROGRESS.md를 먼저 읽고 끝난 단계는 건너뛰고 이어서 진행"** 모드로 생성됩니다 (최근 기록 20줄 포함).
- **📦 이미 확보된 핵심 산출물 사전 인덱싱**: 작업 폴더를 스캔하여 `il2cpp_dump\` (`dump.cs`, `script.json` 크기, `DummyDll` 개수), `cpp2il_out\`, `slices\` (조각 PE 목록), 디컴파일 C#/Java 소스, `mod\` 프로젝트, `docs\` 문서 목록을 프롬프트 상단에 직접 명시합니다. 에이전트가 폴더 목록 조회를 위해 터미널에서 `ls`/`dir`를 반복 호출하는 **수천 토큰 및 턴 낭비를 원천 차단**합니다.
- 기존 산출물은 덮어쓰지 않고 `src_v2`처럼 새 폴더로 출력하도록 지시합니다.
- 전송 시 `.reatool/workspace.json`(대상 경로 · 크기 · 수정 시각)을 남겨, 다음 번에 **대상 파일이 바뀌었으면 버전 비교부터** 하도록, **다른 대상의 폴더면 멈추고 확인**하도록 알려 줍니다.
- 접미사가 바뀌어도(예: 예전에 `-windows`로 만든 Unity 게임 폴더) 같은 대상을 다루던 `<이름>-*` 폴더를 찾아 이어서 사용합니다.
- `작업 폴더 선택...`으로 기존 폴더를 고르면 이전 대상 파일과 타겟 종류를 복원합니다.
- 전송한 프롬프트는 `.reatool/prompts/yyyyMMdd-HHmmss-<agent>.md`로 시간순 보관됩니다.

### 4. 🧰 환경 점검 (도구 · 에뮬레이터 · REA 연동 · 게임 모드 로더)
앱 시작 시 자동 실행되며 `🔍 다시 점검`으로 갱신합니다 (`Services/EnvironmentChecker.cs`).
- **분석 도구:** .NET SDK, ilspycmd, Java(11+ 확인, 잘못된 `JAVA_HOME` 감지), JADX, Apktool, Node.js, asar, Il2CppDumper, Cpp2IL — 실제 실행해 버전 확인
- **Android · 에뮬레이터:** CPU 가상화(VT-x/AMD-V, Hyper-V 점유 여부), 녹스 설치/실행, ADB, PATH adb ↔ nox_adb 버전 충돌 주의
- **REA · 에이전트:** REA CLI, REA 스킬, REA MCP 등록(Claude Code / Claude 앱 설정), Claude 앱 · Antigravity 설치
- **대상 게임 플러그인:** Unity 빌드 정보, BepInEx / MelonLoader 설치 여부
- 현재 타겟에 필요한 도구 중 빠진 것을 요약하고, 프롬프트에도 실제 도구 경로와 누락 도구 안내가 들어갑니다.

### 5. 🤖 열려있는 AI 앱으로 직접 전송 (Auto-Focus & Send)
Win32 창 제어(`WindowsAutomation`)로 현재 열린 앱을 찾아 `Ctrl + V` ➔ `Enter`를 자동 입력합니다. 창이 없으면 앱을 실행하고 최대 10초간 창을 기다립니다.

### 6. ⚡ 자동화 배치 스크립트 모음 (`bat/`)
- `download_analysis_tools.bat`: `ilspycmd`, `@electron/asar`, `JADX`, `Apktool`, **`Il2CppDumper`**(비대화식 실행 설정 포함), **`Cpp2IL`**, **Ghidra**(JDK 21+ 자동 설치, `GHIDRA_INSTALL_DIR` 설정 — REA 네이티브 분석용) 다운로드
- `check_android_emulator_env.bat`: **CPU 가상화(VT) · Hyper-V 계열 기능 · 녹스 설치/실행 · ADB 연결 · 기기 ABI** 점검 (종료 코드 0=준비됨, 1=문제, 2=경고)
- `setup_rea_workflows.bat`: [morluto/rea](https://github.com/morluto/rea) 워크플로우 스킬 동기화 및 MCP 에이전트 연동
- `run_tool.bat`: Avalonia UI 앱 원클릭 실행기
- `run_prompt_tests.bat`: 8종 타겟 × 작업 폴더 상태별 프롬프트 생성 검증 + 프롬프트 속 명령을 실제 도구로 실행 ([결과](docs/PROMPT_TEST.md))
- `pe_slice.bat`: 큰 x64 PE(GameAssembly.dll 등)에서 **보고 싶은 함수 주변 페이지만 담은 조각 PE**를 만듭니다 (`tools\pe_slice.py`, Python 3 + `capstone` 권장).
  REA(Windows Ghidra)로 70MB짜리 GameAssembly.dll을 통째로 열면 전체 자동 분석이 MCP 시간 제한을 넘겨 **타임아웃**이 납니다. 조각 PE(수백 KB)는 1분 안에 열리고, `script.json` 이름이 export로 들어가 의사코드에 메서드·문자열 이름이 그대로 보입니다.

  ```bat
  bat\pe_slice.bat --dll "<게임>\GameAssembly.dll" --script-json "<작업 폴더>\il2cpp_dump\script.json" --class TileDataLoader --out "<작업 폴더>\slices\TileDataLoader.dll"
  ```
  - 메서드 하나: `--method "TileDataLoader::GenerateNote"` (script.json의 `$$` 대신 `::` — PowerShell·bash가 큰따옴표 안 `$$`를 변수로 바꾸기 때문), 주소: `--rva 0x66F670` (여러 번 써서 한 조각에 묶기 가능)
  - 출력 끝의 'REA 다음 단계'대로 `open_binary`(조각 PE) → `procedure_pseudo_code`(출력된 VA)
  - 실측 (KAMITSUBAKI CITY ENSEMBLE, 70MB): 메서드 1개 조각 0.8초·110KB, 클래스 1개(함수 11개) 1.3초·370KB, REA 열기+디컴파일 1분 이내
- `il2cpp_asm.bat`: IL2CPP 메서드를 **이름 주석이 달린 어셈블리**로 출력합니다 (`tools\il2cpp_asm.py`, ARM64·x64 / ELF·Mach-O·PE, `capstone` 필요).
  Windows REA는 PE만 열 수 있어서 안드로이드 `libil2cpp.so`(ELF)와 iOS `UnityFramework`(Mach-O)는 REA로 볼 수 없습니다. dump.cs의 파일 오프셋으로 함수 바이트를 바로 읽어 `bl`/`call` 대상 메서드와 ADRP+LDR/ADD·RIP 상대로 읽는 문자열·TypeInfo 이름을 붙입니다 (같은 주소에 합쳐진 메서드는 `(+N개 같은 주소)`로 표시).

  ```bat
  bat\il2cpp_asm.bat --binary "<apk_unzipped>\lib\arm64-v8a\libil2cpp.so" --dump "<작업 폴더>\il2cpp_dump\dump.cs" --script-json "<작업 폴더>\il2cpp_dump\script.json" --class PlayerController --out "<작업 폴더>\logs\PlayerController.asm"
  bat\il2cpp_asm.bat --check-encryption "<Game.app>\Frameworks\UnityFramework.framework\UnityFramework"
  ```
  - `--check-encryption`: Mach-O의 `LC_ENCRYPTION_INFO` cryptid 확인 (REA `inspect_macho`는 macOS 전용). 암호화됐으면 종료 코드 2
  - 함수 끝은 dump.cs의 다음 메서드 시작으로 추정합니다. 유니버설 Mach-O는 `--arch arm64|x64`

---

## 📁 프로젝트 구조 (Project Structure)

```text
rea-tool-mods/
├── ReaToolMods.slnx                      # 루트 솔루션 파일 (.NET 10)
├── README.md
├── docs/
│   ├── CODE_SNIPPETS.md                  # 핵심 코드 스니펫 (C# · bat · ps1)
│   ├── PROMPT_TEST.md                    # 프롬프트 테스트 결과 · 발견한 버그 · 샘플 프롬프트
│   ├── NOX_WORKFLOW.md                   # 녹스로 Unity APK 꺼내기 · 판별 · 분석 순서 · 문제 해결
│   ├── USAGE_SCOPE.md                    # 사용 범위 안내 (REA 동작 · 용도별 허용 범위 · 목적 문장 예시)
│   └── WHY_GAME_MODDING.md               # 게임 모딩을 권장하는 이유 (비유 설명)
│
├── bat/
│   ├── download_analysis_tools.bat       # 분석 도구 자동 다운로더 (Unity IL2CPP 도구 포함)
│   ├── check_android_emulator_env.bat    # VT · 녹스 · ADB 점검 (→ .ps1 실행)
│   ├── check_android_emulator_env.ps1
│   ├── setup_rea_workflows.bat           # REA 워크플로우 동기화 & MCP 에이전트 설정
│   ├── run_prompt_tests.bat              # 프롬프트 테스트 실행
│   ├── pe_slice.bat                      # 큰 PE → 함수 주변만 담은 조각 PE (REA 타임아웃 회피)
│   ├── il2cpp_asm.bat                    # IL2CPP 메서드 → 이름 주석 어셈블리 (ELF · Mach-O · PE) / Mach-O 암호화 확인
│   └── run_tool.bat                      # 앱 원클릭 실행 런처
│
├── tools/                                # 아래 스크립트 외에는 다운로드한 도구 (git 제외)
│   ├── pe_slice.py                       # 조각 PE 생성기
│   └── il2cpp_asm.py                     # 주석 디스어셈블러 · cryptid 확인
│
├── ReaToolMods/                          # Avalonia MVVM 프로젝트
│   ├── Models/
│   │   ├── TargetProfile.cs              # 8종 타겟 정의 (라벨 · 접미사 · 허용 확장자 · 필요 도구)
│   │   ├── DetectionResult.cs            # 자동 판별 결과 (Unity 버전 · 백엔드 · ABI · 모드 로더)
│   │   └── ToolLocation.cs
│   ├── Services/
│   │   ├── TargetDetector.cs             # 시그니처 · 폴더 구조 · 압축 엔트리 기반 판별 및 검증
│   │   ├── PromptBuilder.cs              # 머리말 + 작업 폴더 상태 + 도구 + 공통 규칙
│   │   ├── PromptBuilder.Steps.cs        # 8종 타겟 · 멀티 엔진별 수행 지침
│   │   ├── PromptBuilder.Preservation.cs # 로컬 아카이빙 · 오프라인 캐시 폴백 · 무한대기 방어 (인증 무변경)
│   │   ├── WorkspaceInspector.cs         # 기존 작업 폴더 / PROGRESS.md / .reatool 메타데이터
│   │   ├── EnvironmentChecker.cs         # 도구 · VT · 녹스 · REA · 모드 로더 점검
│   │   ├── ToolLocator.cs                # 도구 경로 탐색 (tools/, PATH, 녹스 설치 경로)
│   │   ├── AgentLauncher.cs              # Claude / Antigravity 전송 공통 흐름
│   │   ├── ClipboardService.cs
│   │   └── WindowsAutomation.cs          # Win32 창 검색 및 자동 붙여넣기/전송
│   ├── ViewModels/
│   │   ├── MainViewModel.cs
│   │   └── TargetButtonViewModel.cs
│   └── Views/
│       └── MainWindow.axaml
│
├── tests/PromptTests/                    # 프롬프트 생성 · 명령 실행 · ViewModel 흐름 테스트 (콘솔)
│
└── .agents/skills/                       # REA 에이전트 분석 스킬
```

---

## 🚀 빠른 시작 (Getting Started)

### 요구 사양
- **OS:** Windows 10 / 11 (x64)
- **.NET SDK:** .NET 10 SDK
- **Node.js:** v22+ (REA 에이전트 연동용)
- **Java:** JDK 17+ (JADX · Apktool 실행용)
- **(Unity APK)** CPU 가상화(VT) 활성화 + 녹스(NoxPlayer)

### 실행 방법

1. **저장소 클론:**
   ```bash
   git clone https://github.com/magjangin/rea-tool-mods.git
   cd rea-tool-mods
   ```

2. **도구 다운로드:** `bat/download_analysis_tools.bat` 실행 (또는 앱의 `⬇️ 분석 도구 설치` 버튼)

3. **(Unity APK 작업 시) 에뮬레이터 점검:** `bat/check_android_emulator_env.bat` 실행 (또는 앱의 `📱 VT · 녹스 점검` 버튼). APK 꺼내기부터 분석까지의 순서는 [docs/NOX_WORKFLOW.md](docs/NOX_WORKFLOW.md) 참고

4. **단일 파일 배포 빌드:** `bat/publish.bat` 실행 시 `Publish/ReaToolMods.exe` 생성

5. **앱 실행:** `bat/run_tool.bat`을 더블 클릭하거나:
   ```bash
   dotnet run --project ReaToolMods
   ```

---

## 📝 릴리즈 노트 (Release Notes)

### v1.12.4 (2026-12)
- 🛡️ **비동기·창 종료·타임아웃·인자 안전성 보강:** `MainWindow.OnClosed` → `MainViewModel.CancelPendingWork()` 연결로 창 종료 후 디바운스/비동기 UI 콜백을 차단하고, `Interlocked.Exchange` + `CancelSafe`로 CTS 해제 경쟁을 제거. `LoadTargetAsync`에서 이전 타겟의 오래된 `_lastWorkspaceState`를 재사용해 상태 문구가 어긋나던 버그 수정 및 `RegeneratePromptAsync` 예외 방어 추가.
- 🐛 **클립보드·프로세스·정규식·파일 열거 경계값 수정:** `ClipboardService`의 `clip.exe` `StandardInput.WriteAsync`를 5초 타임아웃 `CancellationToken` 범위 안으로 포함, `AgentLauncher` 실행 인자 끝 역슬래시(`H:\` 등) 따옴표 이스케이프 방지, `PromptBuilder.Steps`의 Unity 버전 정규식을 `[GeneratedRegex]` + `[0-9]` + `RegexOptions.CultureInvariant`로 통일, `WorkspaceInspector` 열거/파일 크기 조회에 `IgnoreInaccessible` 및 예외 방어 추가.
- 🧹 **`.gitignore` 보안 보강:** `[Pp]ublish/` 대소문자 안전 패턴 및 `.env.*`, `*.keystore`, `*.jks`, `*.p12`, `*.pem` 무시 규칙 추가.

### v1.12.3 (2026-12)
- 🛡️ **정규식 `CultureInvariant` · 정수 파싱 방어 · 경로 정규화 · Process 핸들 해제:** `EnvironmentChecker`, `TargetDetector`, `TargetDetector.Engines`의 정규식과 `TryParse`를 `CultureInvariant`/명시적 `[0-9]`로 통일하고, `AgentLauncher`/`MainViewModel`의 `Process.Start` 반환 핸들 `using` 해제를 보강.

### v1.12.2 (2026-12)
- 🛡️ **클립보드 폴백 인코딩·경로·예외 방어:** `ClipboardService` Windows `clip.exe` 폴백에서 UTF-16LE BOM(`UnicodeEncoding`)을 명시해 한글·이모지 깨짐과 `cmd.exe` 경유 오버헤드를 제거, `MainViewModel.OpenShell`의 `explorer.exe` 폴백 경로 따옴표 처리 및 예외 방어 추가, `BrowseFileAsync`/`BrowseFolderAsync`의 `Path.IsAbsoluteUri` 가드 보강.

### v1.12.1 (2026-12)
- 🛡️ **스레드 안전성·예외 방어 및 리소스 내성 강화:** `ToolLocator` 캐시·`FindNoxBinDir`에 `Lock` 동기화 적용 및 `UninstallString` 대소문자 무관 파싱, `TargetDetector.Engines` Unreal `Paks` 탐색 깊이 제한(`MaxRecursionDepth=5`, `IgnoreInaccessible=true`), `CountDirectories`/`FileVersion`/`FileVersionInfo`/`CollectFileNames` 예외 방어, `DetectUnityVersionWindows` 다중 파일 폴백, `ReadTailLines` 대용량 파일 UTF-8 경계 불완전 첫 줄 제외.
- 🐛 **UI·자동화 버그 수정:** `MainViewModel` 디바운스 `CancellationTokenSource` 조기 `Dispose`로 인한 `ObjectDisposedException` 경쟁 상태 해소, `WindowsAutomation.ForceForeground`에서 최대화 창이 복원(un-maximize)되지 않도록 `IsIconic` 조건 분기.
- 📝 **CriWare 문구 일관화 및 문서 최신화:** Unity IL2CPP/Mono/보존 프롬프트의 CriWare 안내를 `.awb/.acb/.cpk/.usm` 기준으로 통일, `README.md` 버전 배지 및 `v1.11.0`~`v1.12.1` 릴리즈 노트 반영.

### v1.12.0 (2026-12)
- 🎵 **CriWare 컨테이너·SWF·seed-only 확장:** `.acb`/`.cpk`/`.usm` 및 Flash `.swf` 검사·추출 지침 추가, 대용량 PE용 `REA_GHIDRA_ANALYSIS_MODE=seed-only` 안내 추가.
- ⚡ **프롬프트 생성 경쟁 상태 수정 및 비동기화:** `MainViewModel` 도구 탐지·작업 폴더 점검 백그라운드화, 대상 경로 입력 디바운스 및 프롬프트 버전 가드 보강.

### v1.11.0 (2026-12)
- 🎮 **`rea-hwa` 아티팩트 포맷 동기화:** `.bundle`/`.unity3d`/`.assets`/`.luac`/`.pyc`/`.wxapkg`/`.dds`/`.glb`/`.ktx`/`.ktx2`/`.bk2`/`.opus`/`.xma` 및 Godot C#(`GodotSharp.dll`) 판별·프롬프트 지원.

### v1.10.0 (2026-12)
- 🛡️ **프롬프트 스코프 정화 — DRM·플랫폼 인증·DLC 우회 문구 완전 제거:** [PromptBuilder.Preservation.cs](ReaToolMods/Services/PromptBuilder.Preservation.cs) 및 [PromptBuilder.cs](ReaToolMods/Services/PromptBuilder.cs)에서 `Goldberg`/`Steamless`/`ColdClientLoader`/`SteamAPI`/`BIsDlcInstalled`/`DLCVerify` 등 인증·라이선스 우회 지시를 완전히 제거하고, **"로컬 에셋·세이브 아카이빙 및 네트워크 장애 시 로컬 캐시 폴백(인증·라이선스 무변경)"**으로 범위를 명확화하여 AI 에이전트 오탐 거절을 방지.
- ⚙️ **보존 모드 체크박스 기본값 OFF 복원:** 앱 실행 시 깔끔한 일반 분석·모딩 프롬프트를 기본 생성하며, 로컬 에셋 백업·오프라인 캐시 폴백이 필요할 때만 `📦 로컬 아카이빙·오프라인 폴백 모드`를 켜서 사용하도록 분리.
- 🧪 **회귀 테스트 가드 강화:** `PromptMatrixTests`에 DRM/인증/DLC 우회 금지어 차단 검증을 추가해 105개 항목 전원 통과 확인.

### v1.9.0 (2026-12)
- 📚 **어벤던웨어 보존 문서화 전면 강화 (`docs/` + `H:\memory` 동기화):** [docs/USAGE_SCOPE.md](docs/USAGE_SCOPE.md)와 [docs/WHY_GAME_MODDING.md](docs/WHY_GAME_MODDING.md)에 개인 소유 어벤던웨어 영구 오프라인 보존 6대 울타리와 비유·목적 문장 예시를 신설하고, [docs/PROMPT_TEST.md](docs/PROMPT_TEST.md)·[AGENTS.md](AGENTS.md)·`H:\memory` 보존 플레이북을 `v1.9.0` 동작과 동기화.
- 🧹 **전수 코드/프로젝트 구조 감사 및 릴리즈 마감:** 모든 `.cs` 파일 600줄 미만 모듈 분할 검증, Release 경고 0 · `PromptTests` 105개 항목 전원 통과 확인 및 단일 파일 배포(`Publish\ReaToolMods.exe`) 최신화.

### v1.8.0 (2026-12)
- 🛡️ **업데이트 내성 자동 복구 워크플로 (`TargetSha256` + `update_diff.md`):** `.reatool/workspace.json`에 256MB 이하 바이너리의 SHA-256 해시·엔진 버전·보존 모드 상태를 함께 저장해 크기와 타임스탬프가 같은 핫픽스 패치까지 정밀 감지하고, 변경 시 기존 산출물을 보존한 채 `il2cpp_dump_v2\`·`src_v2\` 비교 및 시그니처 앵커 재매핑(`docs\update_diff.md`) 절차를 프롬프트에 자동 주입.
- 📦 **보존 산출물 인벤토리(Artifact Inventory) 확장:** `archive\responses\` 스냅샷 개수, `docs\archive_manifest.md`, `docs\offline_map.md`, `steam_settings` 백업 여부를 사전 인덱싱해 에이전트의 중복 탐색 차단.
- ⚡ **XAPK·레지스트리·파일 열거 병목 해결:** `SafeOpenRead` 기반 `ZipArchive` 판별, 리소스/언어 분할 APK(`unitydataassetpack`·비-ABI `config.*.apk`) 건너뛰기 및 32MB 이하 내부 APK 인메모리 검사, `ToolLocator.FindNoxBinDir()` 레지스트리 결과 캐싱, `WorkspaceInspector.Inspect` 중복 호출 제거 및 8KB 헤더 검사 적용.

### v1.7.0 (2026-12)
- 📦 **어벤던웨어 영구 오프라인 보존 모드 기본 활성화 (Default ON):** 앱 시작 시 `아카이빙·오프라인 보존 모드`가 기본 체크 상태로 동작하며, 프롬프트 상단에 **개인 소유 보존 목적·외부 무배포 서약**과 `WaitUntil`/코루틴 무한 대기 방어·시그니처 앵커 내성·5대 단절 환경 무결성 검증 지침을 자동 조립(`PromptBuilder.Preservation.cs` 분리).
- 🔍 **하위 폴더 Steam/Goldberg/EOS 및 `.acf` AppID 자동 추출:** Unity `*_Data\Plugins\x86_64\steam_api64.dll` 등 하위 폴더 탐색, `steam_settings`·`ColdClientLoader.ini`·`EOSSDK` 감지, `steamapps\appmanifest_*.acf` 자동 파싱으로 Steam AppID와 버전 고정 경로를 프롬프트에 직접 반영.
- 🎮 **멀티 엔진 판별 확장 (GameMaker · RPG Maker · NW.js) 및 게임 폴더 드롭 보호:** `data.win`/`game.unx`, `www\data\System.json`·`Game.rgss*`, `nw.dll`+`package.nw` 엔진을 자동 식별하고, 게임 설치 폴더를 드롭했을 때 작업 폴더로 오인하지 않고 게임 실행 파일을 찾아 바인딩.

### v1.6.0 (2026-11)
- 🎮 **Unreal Engine 4 & 5 (UE4/UE5) 프로젝트 및 UE4SS 모드 로더 자동 감지:** `<Game>-Win64-Shipping.exe`, `Engine/Binaries/Win64`, `Content\Paks` 또는 IoStore ZenLoader(`.utoc`/`.ucas`)를 감지하고, `ue4ss.dll`, `dwmapi.dll` 프록시 및 `UE4SS-settings.ini` 설정을 식별하여 언리얼 전용 모딩 가이드 및 `pe_slice` 연계 프롬프트를 자동 생성.
- 📦 **작업 폴더 산출물 인벤토리 (Artifact Inventory) 사전 인덱싱:** 기존 작업 폴더 이어하기 시 `dump.cs` 크기, `script.json` 크기, `DummyDll` 개수, `slices/*.dll` 목록, C# 및 Java 디컴파일 결과, `mod/` 프로젝트, `docs/` 문서를 자동 스캔하여 프롬프트 상단에 주입. 에이전트의 불필요한 `ls/dir` 반복 탐색 및 중복 덤프로 인한 수천 토큰/턴 낭비를 원천 차단.
- 🔒 **Steam API 런타임, AppID, 안티치트(Easy Anti-Cheat, BattlEye) 솔루션 감지:** `steam_api64.dll`, `steam_appid.txt`, `EasyAntiCheat`, `BattlEye`를 탐지하여 오프라인 보존 모딩 및 바이패스 필요성을 프롬프트에 자동 경고.
- 🧩 **Godot 엔진 감지 및 PCK 언팩 워크플로우:** `*.pck` 파일 및 내장 PCK를 식별하여 GDRE tools / gdsdecomp 연계 안내 제공.
- 🪟 **Win32 전면 창 전환(ForceForeground) 및 클립보드 내성 극대화:** Alt 더미 키 이벤트 전송으로 Windows Foreground Lock Timeout 권한을 획득하고, 최소화(`IsIconic`) 상태 창을 복원하며, 클립보드 잠금 경합 시 최대 3회 지수 백오프 재시도 적용.
- ⚡ **Cursor 및 VS Code 에이전트 원클릭 연동 지원:** `AgentApps`에 Cursor 및 VS Code를 추가하여 프롬프트 원클릭 복사/전송 지원.
- 🛡️ **안정성·성능 감사 (`v0.1.0`~`v0.1.4`):** 어셈블리 버전 자동 동기화, `Dispatcher.UIThread`·비동기 예외 방어, 프로세스 핸들 누수 제거, 1-pass 마커 판별·`ArrayPool` 기반 할당 최적화, Avalonia `TryGetLocalPath()` 및 `PromptBuilder` 도구 맵 방어 적용.
- 🧪 **내성 및 신규 엔진 회귀 테스트 확장:** Unreal Engine, Steam/EAC, Artifact Inventory, PromptBuilder 방어력, 다수 엔트리 APK 판별을 검증하는 100개 테스트 전원 통과 (0 fail).

### v1.5.0 (2026-11)
- 🖱️ **파일 & 작업 폴더 드래그 앤 드롭 (Drag & Drop):** 탐색기에서 실행 파일, DLL, APK, ASAR 또는 작업 폴더를 앱 창으로 끌어다 놓으면 즉시 분석/바인딩.
- 🛡️ **업데이트 내성 및 파일 잠금 공유 위반 방지:** `SafeOpenRead` 적용으로 실행 중인 게임이나 타 프로세스가 바이너리를 점유 중이어도 `IOException` 없이 안전 분석.
- ⚡ **대용량 파일 읽기 병목 완화:** 대형 `PROGRESS.md`나 작업 로그에서 전체 메모리 할당 없이 뒤쪽 N줄만 역방향 버퍼링으로 추출하는 `ReadTailLines` 적용.
- 🎮 **Unity 6 & 최신 번들 버전 헤더 인식 강화:** `ReadUnityVersion` 버퍼를 16KB로 확장하고 최신 Unity 6 (6000.x / metadata v39) 지원 및 Cpp2IL / pe_slice 연동 가이드 보강.
- 🧩 **분할 패키지(XAPK/APKS) 스마트 추출 지침:** `config.<abi>.apk` 내부 네이티브 라이브러리 추가 해제 명령을 프롬프트에 자동 주입해 에이전트 실패 방지.
- ⌨️ **하드웨어 스캔 코드 매핑 & 적응형 전송 딜레이:** Win32 `MapVirtualKey` 기반 키 누락 차단 및 대용량 프롬프트 DOM 렌더링 동기화.
- 🔍 **다중 에뮬레이터 포트 & Python 리버스 환경 진단:** MuMu, LDPlayer, 블루스택, WSA 포트 지원 및 `capstone`/`frida` 패키지 진단 추가.
- 🔒 **Steam 보존 모드 자동 업데이트 방지 안내 강화:** `steamapps\appmanifest_<AppID>.acf` 파일의 `AutoUpdateBehavior 1` 설정 및 읽기 전용(`attrib +r`) 잠금 지침 추가.
- 📦 **버전 관리 자동화:** UI 배지(`AppVersion`)와 프로젝트 속성 연동, 단일 파일 릴리즈 배포 빌드(`bat/publish.bat`) 최신화.

---

## 🔗 관련 프로젝트 (Related Links)
- **REA (Reverse Engineer Anything):** [morluto/rea](https://github.com/morluto/rea)
- **Avalonia UI:** [avaloniaui.net](https://avaloniaui.net/)
- **ICSharpCode.Decompiler (ilspycmd):** [icsharpcode/ILSpy](https://github.com/icsharpcode/ILSpy)
- **JADX Dex Decompiler:** [skylot/jadx](https://github.com/skylot/jadx)
- **Il2CppDumper:** [Perfare/Il2CppDumper](https://github.com/Perfare/Il2CppDumper)
- **Cpp2IL:** [SamboyCoding/Cpp2IL](https://github.com/SamboyCoding/Cpp2IL)
