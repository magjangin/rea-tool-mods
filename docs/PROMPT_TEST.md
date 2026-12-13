# 프롬프트 테스트

생성된 프롬프트가 **상황에 맞는 지시를 담는지**, 그리고 프롬프트에 적힌 **명령이 실제 도구에서 그대로 동작하는지**를 검증합니다.

- 테스트 코드: [`tests/PromptTests/Program.cs`](../tests/PromptTests/Program.cs)
- 실행: `bat\run_prompt_tests.bat` 또는

```bash
dotnet run --project tests/PromptTests
```

- 결과 표(`report.md`)와 타겟별 샘플 프롬프트는 `%TEMP%\reatool-prompttest\out`에 저장됩니다.
- 픽스처는 테스트가 직접 만드는 **가짜 바이너리**입니다 (시스템의 `where.exe` · `version.dll` 복사본, 헤더만 맞춘 `global-metadata.dat`, 직접 만든 APK/IPA zip). 그래서 덤프 자체는 실패하는 것이 정상이고, **인자 순서 · 옵션 파싱 · 단계 간 경로 일치**를 확인합니다.
- 픽스처는 `Games With Space` 폴더에 두어 **공백이 들어간 경로의 따옴표 처리**도 함께 검증합니다.

---

## 결과 요약 (2026-12-13, v1.9.0 어벤던웨어 보존 · 업데이트 내성 · 병목 최적화 후 재실행)

| 영역 | 내용 | 결과 |
|---|---|---|
| A. 판별 | 8종 픽스처 + 앱 실행 별칭이 올바른 타겟으로 판별되는지 | ✅ 9 / 9 |
| A. 생성 | 8종 타겟 × 5가지 작업 폴더 상태 = 40개 프롬프트 검증 | ✅ 40 / 40 |
| A. 보존모드 | 8종 타겟 아카이빙·오프라인 보존 모드 ON 프롬프트 검증 | ✅ 8 / 8 |
| B. 실행 · 경로 | 프롬프트의 명령 및 경로를 실제 도구로 실행 | ✅ 17 통과 · ⏭️ 1 건너뜀 |
| C. ViewModel | 앱 흐름 (판별 → 폴더 → 경고 → 보존 토글 → 이어하기 → 재사용) | ✅ 15 통과 · ⏭️ 1 건너뜀 |
| D. 내성 · 병목 | 파일 잠금 · 역방향 버퍼 · UE4SS/GM/RM · Steam/ACF/EOS · SHA-256 · XAPK 인메모리 검사 | ✅ 16 / 16 |
| **합계** | | **105 통과 · 0 실패 · 2 건너뜀** |

---

## A. 생성 매트릭스 — 40개 프롬프트

작업 폴더 상태 5가지를 만들어 놓고 8종 타겟 각각의 프롬프트를 생성해 검사했습니다.

| 상태 | 준비한 작업 폴더 | 프롬프트에 있어야 하는 것 |
|---|---|---|
| `new` | 없음 | "폴더가 아직 없습니다" + PROGRESS.md 생성 지시, 이어하기 문구 없음 |
| `empty` | 빈 폴더 | "폴더가 비어 있습니다" |
| `resume` | `il2cpp_dump\` + `PROGRESS.md` + 같은 대상의 `workspace.json` | "기존 작업에 이어서", PROGRESS.md 먼저 읽기, 최근 기록 첨부, `src_v2` 덮어쓰기 금지, 변경 경고는 **없어야 함** |
| `changed` | resume + 기록된 파일 크기가 현재와 다름 (또는 `TargetSha256` 불일치) | "대상 파일이 바뀌었습니다" + `il2cpp_dump_v2\` · `docs\update_diff.md` 업데이트 내성 복구 절차 |
| `differs` | resume + 기록된 대상 경로가 다른 파일 | "분석용으로 만들어졌습니다" (진행 전 확인 요청) |

모든 프롬프트에 공통으로 검사한 것:
- 머리말 `# [타겟명]`, 대상 파일 · 작업 디렉터리 경로, 필수 섹션 6개 (`0. 작업 폴더 상태`, `사용할 도구`, `수행 지침`, `아카이빙 · 보존 · 오프라인 모드 지침`, `공통 규칙`, `최종 보고`)
- 어떤 타겟에도 `## 시작 전 확인 (Unity 게임 가드레일)` 섹션, 공통 범위 규칙(로컬·싱글플레이...), 복호화 멈춤 지시, 안티치트/DRM/크랙/서버 검증 및 플랫폼 인증·DLC 우회 문구(`Goldberg`, `Steamless`, `ColdClientLoader`, `BIsDlcInstalled`, `DLCVerify`, `SteamAPI` 등)가 없음
- 치환되지 않은 `{변수}`나 객체 이름(`ReaToolMods.…`)이 노출되지 않음
- 타겟의 필요 도구가 "사용할 도구"에 모두 나오고, **단계에서 쓰는 도구는 반드시 필요 도구 목록에 있음** (경로 안내 누락 방지)
- Unity PC 타겟은 `<게임…>` 자리표시자가 남지 않고, Unity APP은 덤프 명령에 실제 `.app` 경로가 들어감
- Unity APK는 Cpp2IL에 숫자 형식 Unity 버전(`2022.3.10`)이 전달됨
- 모든 타겟: 타임아웃은 "같은 오류 2번이면 멈춤" 규칙에서 빠지고, 다시 하라고 하면 거절하지 말고 나눠서 다시 하라는 문구가 있음
- EXE · Unity IL2CPP: "10MB가 넘는 PE는 통째로 열지 마" 안내가 있고(다른 타겟엔 없어야 함), IL2CPP는 `REA로 GameAssembly.dll을 열고` 지시가 없고 `pe_slice`가 1단계 덤프의 `script.json`을 가리킴
- 모든 타겟: 덤프·디컴파일처럼 오래 걸리는 명령은 로그를 남기며 백그라운드로 실행하라는 규칙이 있음
- Unity Mono: 전체 디컴파일 동안 `ilspycmd -l c`(클래스 목록) · `ilspycmd -t <클래스>`(한 클래스만)로 바로 볼 수 있다는 안내
- Unity APK · APP: "REA는 PE만 열 수 있어" 안내가 있고(다른 타겟엔 없어야 함), REA로 네이티브 라이브러리를 열라는 지시(`REA MCP 도구(open_binary…`, `REA inspect_macho로`, `REA로 UnityFramework`)가 없고, `il2cpp_asm`이 덤프 산출물(`dump.cs` · `script.json`)을 가리킴. APP은 `il2cpp_asm --check-encryption` 명령이 있음
- 개인 사용 안내: APK · Unity APK의 복제 APK 단계에 "개인 기기 전용 안내"와 작업을 멈추지 말라는 문구가 있고(다른 타겟엔 없어야 함), Unity 프리셋 4종의 공통 규칙에 공유 금지 안내가 있음(다른 타겟엔 없어야 함). 기기 전송을 "배포"로 표현하지 않음
- APK · Unity APK: 원본과 서명이 다른 수정 APK를 덮어쓰지 말라는 경고(`INSTALL_FAILED_UPDATE_INCOMPATIBLE`)와 `.mod` 복제 패키지 안내가 있음. Unity APK는 Play 자동 업데이트 해제 경고, Frida Gadget `script` 모드(`libfrida-gadget.config.so` · `mod.js` · `frida-il2cpp-bridge`), OBB 복사 안내가 모두 포함됨
- 보존 모드 (`PreservationMode: true`, UI 기본값 OFF): `## 아카이빙 · 보존 · 오프라인 모드 구현` 섹션에 **로컬 아카이빙·오프라인 안정화 범위(인증·라이선스 무변경)**, 원본 스냅샷(`archive_manifest.md`), `.acf` 버전 고정, 시그니처/문자열/Xref 앵커 기반 `offline_map.md`, `archive\responses\` 정적 리소스 스냅샷, **단순 `return true` 금지(`WaitUntil` 무한 대기 방어)**, 로컬 세이브 분리·텔레메트리 단락, 단절 환경(오프라인) 안정성 실행 검증 및 타겟/엔진별(Unity, Unreal, Godot, GameMaker, RPG Maker, NW.js, Android, Electron) 로컬 캐시 폴백 포인트를 포함
- 내성·병목 검증 (`D.내성` 16항목): `SafeOpenRead` 잠금 파일 판별, 대용량 `PROGRESS.md` 역방향 64KB 버퍼링, Unreal UE5/UE4SS, Unity 하위 `Plugins\` `steam_api64.dll` + `appmanifest_*.acf` AppID 자동 추출(프롬프트에는 인증 우회 문구 미포함 확인), GameMaker/RPG Maker 판별, 동일 크기·타임스탬프 핫픽스의 `TargetSha256` 변경 감지, 쓰기 잠금 XAPK 리소스 분할팩 스킵·인메모리 검사, 보존 산출물(`archive\responses\`, `archive_manifest.md`, `offline_map.md`) 사전 인덱싱을 검증

---

## B. 프롬프트 명령 실제 실행

프롬프트에서 `` `도구이름 …` `` 형태의 명령을 찾아 도구 이름만 실제 경로로 바꾼 뒤 `cmd /c`로 그대로 실행했습니다.

| 타겟 | 실행한 명령 | 확인한 것 | 결과 |
|---|---|---|---|
| DLL | `ilspycmd -p -o src -r <dir> <dll>` | 종료 코드 0, `.csproj` 1개 + `.cs` 56개 생성 | ✅ |
| Unity Mono | `ilspycmd -p -o src -r <Managed> <Managed>\Assembly-CSharp.dll` | 종료 코드 0, `.cs` 생성 | ✅ |
| Unity APK | `"C:\Windows\System32\tar.exe" -xf <apk> -C apk_unzipped` | 압축 해제 성공 | ✅ |
| Unity APK | (경로 검사) | 다음 단계 덤프 명령이 가리키는 `libil2cpp.so` · `global-metadata.dat`가 압축 해제 결과에 실제로 존재 | ✅ |
| Unity APK | `Il2CppDumper <libil2cpp.so> <metadata> <out>` | 출력에 `Initializing metadata` + `Metadata Version: 31` → 인자 순서 맞음 | ✅ |
| Unity APK | `Cpp2IL --game-path … --force-binary-path … --force-metadata-path … --force-unity-version … --skip-analysis --disable-registration-prompts --output-root …` | 옵션 파싱 통과 (`Using force options` 출력, 이후 가짜 바이너리라 LibCpp2IL 초기화 실패) | ✅ |
| Unity APK | `il2cpp_asm --binary <libil2cpp.so> --dump <dump.cs> --script-json <script.json> --class Fake --out <logs\Fake.asm>` | 픽스처 `libil2cpp.so`는 손으로 인코딩한 AArch64 ELF(adrp/ldr · adrp/add · bl · ret). 테스트가 만든 dump.cs·script.json으로 `→ Fake$$Helper`, `[Fake_TypeInfo]`, `StringLiteral "hello"` 주석 확인 | ✅ |
| Unity IL2CPP | (경로 검사) | `GameAssembly.dll` · `global-metadata.dat` 경로 존재 | ✅ |
| Unity IL2CPP | `Il2CppDumper <GameAssembly.dll> <metadata> <out>` | `Initializing metadata` → `Metadata Version: 29` → `Initializing il2cpp file` | ✅ |
| Unity IL2CPP | `Cpp2IL --game-path … --exe-name … --skip-analysis --disable-registration-prompts --output-root …` | 옵션 파싱 통과 후 본 처리 단계에서 실패 | ✅ |
| Unity IL2CPP | `pe_slice --dll <GameAssembly.dll> --script-json <il2cpp_dump\script.json> --class Fake --out <slices\Fake.dll>` | 테스트가 만든 script.json(엔트리 RVA에 `Fake$$Run`)으로 조각 PE 생성, 종료 코드 0, `MZ` 헤더 + export 이름 포함 | ✅ |
| APP | `asar extract <resources\app.asar> extracted` | `asar pack`으로 만든 실제 asar에서 `main.js` 추출 | ✅ |
| Unity APP | `tar.exe -xf <ipa> -C unpacked` + 경로 검사 | iOS 덤프 명령의 `Payload\Game.app\Frameworks\UnityFramework.framework\UnityFramework`와 metadata가 실제로 존재 | ✅ |
| Unity APP | `il2cpp_asm --check-encryption <UnityFramework>` | 덤프 명령과 같은 파일을 가리키고, 픽스처 Mach-O(arm64 + `LC_ENCRYPTION_INFO_64`)에서 `cryptid=0` · 종료 코드 0 | ✅ |
| APK | `jadx -d <out> <apk>` | JADX 1.5.6이 인자를 받아 입력을 처리 (가짜 dex라 `No classes to decompile`) | ✅ |
| APK | `apktool d -f -o <out> <apk>` | Apktool 3.0.3이 인자를 받아 디코딩 시작 (가짜 매니페스트에서 중단) | ✅ |
| APK · Unity APK | `adb install` · `pm path` · `logcat` | — | ⏭️ 녹스·기기 연결 필요 |

REA MCP 도구 이름(`open_binary`, `binary_overview`, `list_procedures`, `procedure_pseudo_code`, `inspect_macho`)은 연결된 REA 서버의 실제 도구 목록과 대조해 확인했습니다.

---

## C. ViewModel 흐름

`MainViewModel`을 UI 없이 생성해 사용자가 하는 동작을 그대로 흉내 냈습니다.

| 동작 | 기대 결과 | 결과 |
|---|---|---|
| 대상 경로 입력 (IL2CPP 게임 exe) | Unity IL2CPP로 자동 판별, 해당 버튼 선택 + 🔎 표시 | ✅ |
| 〃 | 작업 폴더 = `H:\source\repos\IlGame-unity-il2cpp` | ✅ |
| 〃 | 프롬프트에 판별된 `GameAssembly.dll` 경로 | ✅ |
| Mono 버튼 클릭 | "자동 판별 결과는 [Unity IL2CPP]" 경고, 폴더 접미사 `-unity-mono` | ✅ |
| Unity APK 버튼 클릭 (.exe 상태) | "'.exe' 파일이 맞지 않습니다" 경고 | ✅ |
| 작업 폴더 직접 입력 (PROGRESS.md 있는 폴더) | 이어하기 프롬프트 + "기존 작업 폴더" 상태 표시 | ✅ |
| 이후 EXE 버튼 클릭 | 직접 고른 작업 폴더 유지 | ✅ |
| 프롬프트를 직접 고친 뒤 환경 재점검 | 고친 내용 유지 | ✅ |
| 🔄 다시 생성 | 새로 생성 | ✅ |
| v1.3 폴더(`<이름>-windows` + `claude_prompt.md`)가 있을 때 | 그 폴더를 이어서 사용 | ✅ |
| 다른 접미사 폴더에 같은 대상의 `workspace.json`이 있을 때 | 그 폴더를 이어서 사용 | ✅ |
| 작업 폴더 선택 → 이전 대상 복원 | — | ⏭️ 폴더 선택 대화상자(UI) 필요. 같은 `LoadMetadata` 로직은 위 재사용 테스트로 확인 |

> 재사용 테스트는 `H:\source\repos`에 `ReaToolPromptTest*` 임시 폴더를 만들었다가 끝나면 지웁니다.

---

## 테스트로 발견해 고친 버그

| # | 문제 | 원인 | 수정 |
|---|---|---|---|
| 1 | Unity APK/APP 압축 해제 명령이 실패할 수 있음 | 프롬프트가 `tar`만 썼는데, Git Bash(Claude Code가 Windows에서 쓰는 셸)의 `tar`는 **GNU tar라 zip(APK/IPA)을 못 풂**. 이 PC는 cmd에서도 Git의 tar가 먼저 잡힘 | Windows 내장 bsdtar를 전체 경로(`"C:\Windows\System32\tar.exe"`)로 지정 |
| 2 | Unity APK의 Cpp2IL 재시도 명령이 즉시 크래시 | Cpp2IL 2022.0.7은 `--force-unity-version`을 숫자로만 파싱 → `2022.3.10f1`이면 `FormatException` | `2022.3.10`처럼 숫자 부분만 전달 |
| 3 | Cpp2IL 명령에 출력 위치가 없고, 입력 대기로 멈출 수 있음 | `--output-root` 누락, 주소를 못 찾으면 묻는 프롬프트, 오류 시 Enter 대기 | `--output-root` · `--skip-analysis` · `--disable-registration-prompts` 추가, 입력을 닫고 실행하라는 안내 추가 |
| 4 | APP 언팩 명령이 설치 확인 질문에서 멈출 수 있음 | `npx @electron/asar`는 로컬 패키지가 없으면 설치 여부를 물을 수 있음 | 설치된 `asar`를 직접 사용 (환경 점검으로 설치 확인) |
| 5 | Unity APP 프롬프트에 `<앱>.app` 자리표시자가 남음 | IPA 안의 앱 번들 이름을 쓰지 않음 | 판별된 메타데이터 경로에서 `.app` 위치를 계산해 실제 경로로 채우고, iOS/macOS 중 해당 명령만 표시 |
| 6 | 프롬프트의 `adb`가 녹스 연결을 끊을 수 있음 (녹스 실행 후 환경 점검에서 발견) | `adb`가 PATH의 platform-tools 1.0.41로 잡혔는데 녹스는 `nox_adb` 1.0.36을 씀 → 버전이 다르면 서로 adb 서버를 재시작 | 녹스가 설치되어 있으면 `nox_adb`를 우선 사용, 버전이 다를 때만 환경 점검에 경고 표시 |
| 7 | IL2CPP 3단계에서 에이전트가 타임아웃 후 다시 하기를 거절 (실제 게임 KAMITSUBAKI CITY ENSEMBLE에서 발견) | 프롬프트가 "REA로 GameAssembly.dll을 열고"라고 시킴 → REA(Windows Ghidra)가 70MB 전체를 자동 분석하느라 MCP 시간 제한 초과. 또 "같은 오류 2번이면 멈춤" 규칙 때문에 다시 하라고 해도 거절 | `pe_slice`로 함수 주변만 담은 조각 PE를 만들어 열게 바꿈(실측 1분 이내). 타임아웃은 멈춤 규칙에서 빼고, 나눠서 다시 하라고 명시 |
| 8 | `--method "Class$$Method"`가 셸에서 깨짐 | PowerShell·bash는 큰따옴표 안의 `$$`를 변수로 바꿈 | `Class::Method` 형식을 받게 하고 프롬프트도 `::`로 안내 |
| 9 | Unity APP 프롬프트가 이 PC에서 쓸 수 없는 도구를 시킴 → 에이전트가 "도구 없음"으로 멈추기 쉬움 | `inspect_macho`는 macOS 전용이고, Windows REA(Ghidra)는 PE만 열어 Mach-O를 거부 | 암호화 확인은 `il2cpp_asm --check-encryption`, 로직 분석은 `il2cpp_asm` 주석 어셈블리로 바꿈 |
| 10 | Unity APK 프롬프트에 네이티브 로직 분석 방법이 없음 | `libil2cpp.so`는 ARM64 ELF라 Windows REA로 열 수 없음 | `il2cpp_asm`으로 dump.cs 오프셋에서 바로 디스어셈블, REA로 열지 말라고 명시 |
| 11 | 큰 게임에서 덤프·디컴파일 명령이 셸 시간 제한에 걸림 | Il2CppDumper · `ilspycmd -p` · jadx가 몇 분 걸림 | 로그를 남기며 백그라운드로 실행하라는 공통 규칙 추가, Mono는 `ilspycmd -t`로 클래스 단위 즉시 확인 |

(이번 점검 중 별도로 `download_analysis_tools.bat`의 apktool 래퍼에 다운로드 로그가 섞이는 버그도 수정했습니다 — [CODE_SNIPPETS.md 12.5](CODE_SNIPPETS.md#125-if--블록-안에서-파일-쓰기--apktoolbat-래퍼-버그-수정).)

---

## 아직 검증하지 않은 것

| 항목 | 이유 | 검증 방법 |
|---|---|---|
| ADB 명령 (`pm path`, `pull`, `install`, `logcat`) | 기기 상태에 따라 결과가 달라 자동 테스트에 넣지 않음 | 녹스 연결과 `pm path`는 수동으로 확인함 (`127.0.0.1:62001`, Android 9, ABI에 arm64-v8a 포함). `bat\check_android_emulator_env.bat`으로 언제든 확인 |
| 실제 게임에서의 덤프 결과 | 가짜 바이너리로는 인자·경로까지만 확인 가능 | 본인이 가진 Unity 게임을 대상으로 앱에서 프롬프트를 만들어 에이전트에 보내 보기 |
| 에이전트가 지시를 따르는지 | 사람/에이전트의 실제 실행이 필요 | 위와 같음. 결과는 작업 폴더의 `PROGRESS.md`와 `logs\`로 확인 |

---

## 샘플: Unity IL2CPP · 이어하기 프롬프트

경로 중 사용자 폴더는 `%USERPROFILE%`, 테스트 픽스처 폴더는 `D:\ReaTest`, 저장소 위치는 `<repo>`로 바꿔 표시했습니다.

````markdown
# [Unity IL2CPP] Unity IL2CPP 메타데이터 덤프 및 모드 스켈레톤 요청
- 대상 파일: D:\ReaTest\Games With Space\IlGame\IlGame.exe
- 작업 디렉터리: D:\ReaTest\Work Dirs\UnityIl2Cpp-resume
- 자동 판별: Unity IL2CPP — GameAssembly.dll · global-metadata.dat (v29) · UnityPlayer.dll
- Unity 버전: 2022.3.10f1
- 스크립팅 백엔드: IL2CPP
- 게임 루트: D:\ReaTest\Games With Space\IlGame

## 0. 작업 폴더 상태
- **이미 작업하던 폴더입니다.** 기존 항목: il2cpp_dump\, PROGRESS.md
- 처음부터 다시 하지 말고 **기존 작업에 이어서** 진행해줘:
  1. 먼저 `PROGRESS.md`과 기존 산출물을 읽고, 완료된 단계 / 남은 단계 / 막혔던 지점을 3~5줄로 요약한 뒤 시작해줘.
  2. 기존 산출물 폴더는 삭제하거나 덮어쓰지 마. 다시 생성해야 하면 `src_v2`처럼 새 폴더로 출력하고 이유를 기록해줘.
  3. 아래 '수행 지침' 중 이미 끝난 단계는 산출물이 실제로 있는지만 확인하고 건너뛰어줘.
- `PROGRESS.md` 최근 기록:
```
# Progress
- [완료] 1. 덤프 — il2cpp_dump\
- [진행중] 2. 시그니처 탐색
```

## 사용할 도구
수행 지침의 명령에 쓰인 도구 이름(`ilspycmd`, `adb` 등)은 아래 경로로 실행해줘.
- Il2CppDumper (`Il2CppDumper`): `<repo>\tools\il2cppdumper\Il2CppDumper.exe`
- Cpp2IL (`Cpp2IL`): `<repo>\tools\cpp2il\Cpp2IL.exe`
- ilspycmd (`ilspycmd`): `%USERPROFILE%\.dotnet\tools\ilspycmd.EXE`
- .NET SDK (`dotnet`): `C:\Program Files\dotnet\dotnet.EXE`
- REA CLI (`rea`): `%USERPROFILE%\AppData\Roaming\npm\rea.CMD`
- PE 조각 추출기 (`pe_slice`): `<repo>\bat\pe_slice.bat`
- IL2CPP 주석 디스어셈블러 (`il2cpp_asm`): `<repo>\bat\il2cpp_asm.bat`
- REA MCP 도구(open_binary, binary_overview, procedure_pseudo_code 등)가 연결되어 있으면 정적 분석에 우선 사용해줘.
- ⚠️ 10MB가 넘는 PE(GameAssembly.dll 등)는 REA `open_binary`로 통째로 열지 마. Ghidra가 파일 전체를 자동 분석하느라 응답이 MCP 시간 제한을 넘겨 타임아웃이 나. 보고 싶은 함수만 `pe_slice`로 조각 PE(수백 KB)를 만들어 열면 1분 안에 의사코드가 나와.
- REA가 앞선 호출 때문에 계속 응답이 없으면 `binary_session`으로 상태를 확인하고, 그래도 막혀 있으면 REA MCP 서버를 다시 시작해 달라고 내게 말해줘.
- 경로에 공백이 있으므로 PowerShell에서는 `& "경로" 인자` 형태로 실행해줘.

## 수행 지침
1. IL2CPP 메타데이터 덤프 (metadata v29)
   `Il2CppDumper "D:\ReaTest\Games With Space\IlGame\GameAssembly.dll" "D:\ReaTest\Games With Space\IlGame\IlGame_Data\il2cpp_data\Metadata\global-metadata.dat" "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\il2cpp_dump"`
   - 산출물: DummyDll\, dump.cs, script.json, il2cpp.h
   - Il2CppDumper가 실패하거나 메타데이터 버전을 지원하지 않으면 Cpp2IL로 재시도해줘 (DummyDll만 생성. 오류 시 Enter를 기다리니 입력을 닫고 실행 — bash `< /dev/null`, cmd `< NUL`):
     `Cpp2IL --game-path "D:\ReaTest\Games With Space\IlGame" --exe-name "IlGame" --skip-analysis --disable-registration-prompts --output-root "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\cpp2il_out"`
   - 게임 폴더에 BepInEx\interop 또는 MelonLoader\Il2CppAssemblies가 이미 있으면 그 어셈블리를 우선 사용해줘.
2. 시그니처 탐색
   `ilspycmd -p -o "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\src_dummy" "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\il2cpp_dump\DummyDll\Assembly-CSharp.dll"`
   - DummyDll은 메서드 본문이 비어 있으므로 클래스/필드/메서드 시그니처와 RVA 주석만 참고해줘.
3. 네이티브 로직 분석 (GameAssembly.dll 원본은 REA로 통째로 열지 마 — 타임아웃 남)
   - 관심 클래스(또는 메서드)만 조각 PE로 만들어줘. script.json 이름이 export로 들어가서 의사코드에 메서드·문자열 이름이 그대로 보여:
     `pe_slice --dll "D:\ReaTest\Games With Space\IlGame\GameAssembly.dll" --script-json "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\il2cpp_dump\script.json" --class <클래스명> --out "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\slices\<클래스명>.dll"`
   - 메서드 하나만 볼 땐 `--class` 대신 `--method "<클래스명>::<메서드명>"`(셸이 `$$`를 변수로 바꾸니 `::`로 써줘), 주소로는 `--rva 0x<dump.cs의 RVA>`. 여러 번 써서 한 조각에 묶어도 돼.
   - 출력 끝의 'REA 다음 단계'대로 REA `open_binary`(조각 PE) → `procedure_pseudo_code`(출력된 VA)로 의사코드를 받아 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\logs\<메서드명>.rea.c'에 저장해줘.
   - 조각 PE에는 호출 대상 함수의 앞부분만 들어 있어. 호출 대상이 궁금하면 그 함수로 조각을 새로 만들어줘.
   - REA가 연결되어 있지 않으면 같은 클래스를 주석 달린 어셈블리로 봐줘 (몇 초, 의사코드 대신 어셈블리):
     `il2cpp_asm --binary "D:\ReaTest\Games With Space\IlGame\GameAssembly.dll" --dump "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\il2cpp_dump\dump.cs" --script-json "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\il2cpp_dump\script.json" --class <클래스명> --out "D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\logs\<클래스명>.asm"`
   - 후킹 후보(메서드명, RVA, 역할)를 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\docs\hooks.md'에 표로 정리해줘.
4. 모드 스켈레톤
   - 게임에 모드 로더가 없습니다. BepInEx 6 (IL2CPP) 또는 MelonLoader 중 무엇을 쓸지 제안만 하고, 게임 폴더에 설치하는 건 내 확인을 받은 뒤 진행해줘.
   - 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\mod'에 플러그인 프로젝트를 만들고 interop 어셈블리를 참조해 `dotnet build` 성공까지 확인해줘.
5. 실행 검증
   - 게임 실행 후 BepInEx\LogOutput.log 또는 MelonLoader\Latest.log에서 플러그인이 로드되는지 확인해줘.

## 아카이빙 · 보존 · 오프라인 모드 지침 (요청 시 수행)
내가 아카이빙, 영구 보존, 또는 오프라인 모드 구현을 요청한 경우 아래 순서로 분석·구현을 함께 진행해줘.
1. **원본 스냅샷 및 에셋 아카이빙** (`D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\archive\`, `D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\docs\archive_manifest.md`)
   - 대상 바이너리·메타데이터·패키지의 버전, 크기, SHA-256 해시를 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\docs\archive_manifest.md'에 기록해 기준 버전을 고정해줘.
   - 로컬 캐시, 다운로드 콘텐츠(에셋·번들·차트·오디오·데이터 테이블), 세이브/설정 파일의 저장 경로와 스키마를 파악해 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\archive\'에 원본 사본과 인덱스 매핑을 보존해줘 (원본 설치 폴더는 읽기 전용 유지).
2. **네트워크 의존성 및 오프라인 진입 장벽 분석** (`D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\docs\offline_map.md`)
   - 부팅·초기화 시 네트워크 상태 확인, 로그인/게스트 세션, 버전·공지·점검 게이트처럼 오프라인 진입을 막는 분기를 모두 찾아 정리해줘.
   - 원격 카탈로그·에셋·마스터 데이터 로더와 세이브·점수·텔레메트리 업로드 호출 지점을 표(클래스/메서드/RVA 또는 모듈 · 역할 · 로컬 대체 방안)로 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\docs\offline_map.md'에 기록해줘.
3. **오프라인 모드 및 로컬 폴백 구현**
   - **로컬 우선 폴백(Local-First Fallback)**: 원격 요청이 실패하거나 오프라인 모드가 켜져 있을 때 에러·무한 재시도 루프에 빠지지 않고 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\archive\' 또는 로컬 캐시/스냅샷에서 데이터를 대신 반환하도록 후킹·래핑해줘.
   - **로컬 세이브 분리·리다이렉션**: 클라우드 동기화 대신 별도 로컬 경로(`offline_save` 등)에 읽고 쓰도록 우회해 원본 세이브 손상을 방지하고, 백업·복원이 가능하게 구성해줘.
   - **업로드·동기화 단락(Short-Circuit)**: 오프라인 상태에서는 점수·통계·텔레메트리·클라우드 쓰기 호출을 네트워크 전송 없이 로컬 성공 응답으로 단락 처리해 크래시나 멈춤을 방지해줘.
   - **전환 가능한 설정**: 오프라인 모드 ON/OFF와 로컬 아카이브 경로는 설정 파일(config)로 쉽게 전환할 수 있게 분리해줘.
4. **단절 환경(오프라인) 실행 검증** (`D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\logs\`)
   - 실제 네트워크를 차단한 상태(방화벽 아웃바운드 차단 또는 기기 비행기 모드)에서 부팅 → 메인 진입 → 아카이빙된 로컬 콘텐츠 로드 → 로컬 세이브 저장·재시작 복원까지 검증하고 결과를 로그로 남겨줘.
5. **타겟별 보존·오프라인 포인트 (Unity IL2CPP)**
   - 탐색 키워드: `Application.internetReachability`, `UnityWebRequest`, `HttpClient`, `Addressables` / `AssetBundle` 카탈로그·캐시(`Application.persistentDataPath`, `StreamingAssets`, `%USERPROFILE%\AppData\LocalLow`), `PlayerPrefs` 및 세이브 직렬화 클래스.
   - 모드 구현: BepInEx 또는 MelonLoader 플러그인에서 Harmony 패치로 원격 로더·초기화 게이트에 로컬 폴백을 연결하고, 로컬 번들/JSON 스냅샷을 우선 읽도록 구성해줘.

## 공통 규칙
- 원본 파일과 게임 설치 폴더는 수정하지 마. 필요하면 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\input'에 복사본을 만들어 작업해줘.
- 단계를 마칠 때마다 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\PROGRESS.md'에 `[완료|진행중|막힘] 단계명 — 산출물 경로 — 메모` 형식으로 기록해줘. 다음 세션이 이 파일만 보고 이어갈 수 있어야 해.
- 실행한 명령과 핵심 출력은 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\logs\'에 남기고, 확인된 사실과 추정을 구분해서 써줘.
- 도구가 없거나 같은 오류가 2번 이상 반복되면 우회책을 계속 시도하지 말고 원인과 필요한 조치를 정리한 뒤 멈춰줘.
- 단, **타임아웃은 위 규칙에 넣지 마.** 도구가 고장 난 게 아니라 한 번에 맡긴 일이 너무 크다는 뜻이야. 같은 호출을 그대로 반복하지 말고 더 작게 나눠서 바로 이어가줘 (큰 PE는 `pe_slice`로 함수 단위 조각을 만들어 REA로 열고, 오래 걸리는 명령은 백그라운드로 돌리고 로그로 확인). 내가 다시 하라고 하면 타임아웃을 이유로 거절하지 말고 이렇게 나눠서 다시 해줘.
- 덤프 · 디컴파일 · 압축 해제(Il2CppDumper, Cpp2IL, `ilspycmd -p`, jadx, apktool 등)는 큰 게임에서 몇 분 걸릴 수 있어. 셸 도구 시간 제한에 걸리지 않게 출력을 'D:\ReaTest\Work Dirs\UnityIl2Cpp-resume\logs\' 아래 로그 파일로 남기면서 백그라운드로 실행하고, 끝났는지는 로그 마지막 줄과 산출물로 확인해줘.
- 디컴파일 코드·덤프·추출 리소스는 내 PC에서만 쓰고 공유하지 않을 거야. 최종 보고 끝에 이 점을 한 줄로 다시 알려줘.

## 최종 보고
1. 이번에 완료한 단계  2. 산출물 경로  3. 핵심 발견 (진입점, 후킹 후보, 네트워크 의존성·아카이빙 대상 등)  4. 다음 세션에서 이어서 할 일
````

## 샘플: Unity APK · 수행 지침 부분

````markdown
## 수행 지침
0. APK 확보 및 버전 고정 확인 (파일이 없을 때만 추출)
   - 먼저 `adb devices`로 기기 목록을 확인해줘. USB로 연결된 실제 스마트폰(실기기)이 있으면 가급적 그 기기를 우선 사용하고, 연결된 실기기가 없다면 `bat\check_android_emulator_env.bat`로 CPU 가상화(VT)·녹스 설치/실행·ADB 연결을 확인해줘.
   - ⚠️ **ADB 단일 버전 유지**: 지정된 `adb`(`nox_adb` 등)와 다른 버전의 `adb`(PATH의 platform-tools, REA 내장 ADB 도구 등)를 섞어 쓰면 ADB 서버가 재시작되면서 연결이 끊기고 기기가 `offline`이 돼. 반드시 위에 지정된 `adb`만 쓰고 REA의 `install_adb_package` 등은 호출하지 마.
   - ⚠️ **버전 고정 안내**: Play 스토어에서 이 게임의 **자동 업데이트를 반드시 꺼 두라고** 먼저 안내해줘. 앱이 업데이트되면 `libil2cpp.so`가 바뀌어 분석한 RVA가 전부 무효가 돼.
   - 스마트폰(또는 녹스)에 직접 설치한 앱이라면 `adb shell pm list packages -3`로 패키지명을 찾고, `adb shell pm path <패키지명>`에 나온 base.apk와 split APK를 모두 `adb pull`로 'D:\ReaTest\Work Dirs\UnityApk-new\apk'에 가져와 원본 사본으로 보존해줘 (기기가 여러 대면 `-s <기기ID>` 지정, `/sdcard/Android/obb/<패키지명>`에 OBB 파일이 있는지도 함께 확인).
1. 압축 해제
   `"C:\WINDOWS\system32\tar.exe" -xf "D:\ReaTest\Games With Space\unity game.apk" -C "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped"` (폴더를 먼저 만들 것. Windows 내장 bsdtar — Git Bash의 GNU tar는 zip을 풀지 못함)
2. IL2CPP 덤프
   `Il2CppDumper "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped\lib\arm64-v8a\libil2cpp.so" "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped\assets\bin\Data\Managed\Metadata\global-metadata.dat" "D:\ReaTest\Work Dirs\UnityApk-new\il2cpp_dump"`
   - Il2CppDumper가 실패하면 Cpp2IL로 재시도해줘 (APK는 force 옵션 3개를 함께 지정, 버전은 f1 같은 접미사 없이 숫자만. 오류 시 Enter를 기다리니 입력을 닫고 실행 — bash `< /dev/null`, cmd `< NUL`):
     `Cpp2IL --game-path "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped" --force-binary-path "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped\lib\arm64-v8a\libil2cpp.so" --force-metadata-path "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped\assets\bin\Data\Managed\Metadata\global-metadata.dat" --force-unity-version "2022.3.10" --skip-analysis --disable-registration-prompts --output-root "D:\ReaTest\Work Dirs\UnityApk-new\cpp2il_out"`
   `ilspycmd -p -o "D:\ReaTest\Work Dirs\UnityApk-new\src_dummy" "D:\ReaTest\Work Dirs\UnityApk-new\il2cpp_dump\DummyDll\Assembly-CSharp.dll"`
   - libil2cpp.so는 ARM64 ELF라 REA로 열 수 없어. 관심 클래스의 함수 본문은 주석 달린 어셈블리로 봐줘 (몇 초면 끝나):
     `il2cpp_asm --binary "D:\ReaTest\Work Dirs\UnityApk-new\apk_unzipped\lib\arm64-v8a\libil2cpp.so" --dump "D:\ReaTest\Work Dirs\UnityApk-new\il2cpp_dump\dump.cs" --script-json "D:\ReaTest\Work Dirs\UnityApk-new\il2cpp_dump\script.json" --class <클래스명> --out "D:\ReaTest\Work Dirs\UnityApk-new\logs\<클래스명>.asm"`
   - 네임스페이스가 있는 클래스는 `네임스페이스.클래스명` 전체 이름을 주고, 메서드가 많아(80개 초과) 거절되거나 하나만 볼 땐 `--class` 대신 `--method "<클래스명>::<메서드명>"`을 여러 번 써줘. 후킹 후보(메서드명, RVA, 역할)는 'D:\ReaTest\Work Dirs\UnityApk-new\docs\hooks.md'에 표로 정리해줘.
3. Java/네이티브 브리지 확인
   `jadx -d "D:\ReaTest\Work Dirs\UnityApk-new\jadx_src" "D:\ReaTest\Games With Space\unity game.apk"`
   - AndroidManifest.xml의 패키지명, `versionCode`, UnityPlayerActivity 확장 여부, ContentProvider(`android:authorities`), 네이티브 플러그인/SDK 브리지를 확인해 'D:\ReaTest\Work Dirs\UnityApk-new\docs\analysis.md'에 정리해줘.
4. 원본 실행 검증 (USB 연결 스마트폰 우선, 없으면 녹스 에뮬레이터)
   - `adb devices`로 확인하여 USB 연결된 실제 안드로이드 스마트폰이 있으면 해당 실기기를 우선 사용해줘.
   - 실기기가 연결되어 있지 않은 경우에만 녹스 에뮬레이터 포트(`adb connect 127.0.0.1:62001`, 다중 인스턴스는 62025부터)로 연결해줘.
   - 기기에 아직 설치되어 있지 않을 때만 `adb install -r "D:\ReaTest\Games With Space\unity game.apk"` (분할 패키지는 `install-multiple`)로 설치하고, 이미 Play 스토어 등에서 같은 버전이 깔려 있으면 덮어쓰지 마 (설치 출처만 바뀜). `adb logcat -s Unity`로 원본 런타임 로그를 확인해줘 (기기가 여러 대면 `-s <기기ID>` 지정).
   - ⚠️ **원본 패키지 위에 수정 APK를 `install -r`로 덮어쓰지 마**: 재서명한 APK는 원본과 서명이 달라 설치가 거부(`INSTALL_FAILED_UPDATE_INCOMPATIBLE`)되며, 원본을 지우고 깔면 로컬 세이브 데이터와 Google 로그인이 날아가. 모드는 반드시 아래 5단계의 **`.mod` 복제 앱**으로 만들어 원본 옆에 나란히 설치해줘.
5. Frida Gadget 복제 앱(`.mod`) + `script` 모드 제작 및 기기 설치
   - ⚠️ **개인 기기 전용 안내**: 이 단계를 시작할 때와 최종 보고에서 나에게 알려줘. 복제 APK에는 원본 앱·게임 전체가 들어 있으니 내 기기·내 에뮬레이터에서만 쓰고, 다른 사람에게 주거나 인터넷에 올리면 안 돼. 이 안내 때문에 작업을 멈추거나 확인을 요구하지는 마.
   - Android IL2CPP에서는 PC용 C# 모드 로더(MelonLoader·LemonLoader 등)가 동작하지 않는 경우가 많으므로, 루팅 없이도 PC 연결 없이 기기 단독으로 상시 동작하는 **Frida Gadget 복제 패키지(`<패키지명>.mod`) + `frida-il2cpp-bridge` 스크립트(`mod.js`)** 방식으로 모드를 제작해줘 (루팅 기기에서는 `frida-server`도 쓸 수 있지만, 세션 종료 시 훅이 풀리지 않게 하려면 Gadget `script` 모드가 표준이야):
   - **5-1. 복제 APK 디코드 및 매니페스트 `.mod` 분리 (원본 공존 · 세이브 보호)**
     `apktool d -f -o "D:\ReaTest\Work Dirs\UnityApk-new\build\clone\decoded" "D:\ReaTest\Games With Space\unity game.apk"`
     - `D:\ReaTest\Work Dirs\UnityApk-new\build\clone\decoded\AndroidManifest.xml`에서 `package` 속성, 모든 `android:authorities`, `android:taskAffinity`, 자체 정의 `.permission.` 이름, 푸시/SDK 스킴 host만 `<패키지명>.mod` 기준으로 바꿔 정품 앱과 ContentProvider·권한 충돌 없이 나란히 설치되게 해줘 (**주의: 액티비티/서비스 클래스명과 인텐트 액션 이름은 절대 바꾸지 마**).
   - **5-2. Frida Gadget 및 `script` 모드 설정 주입**
     - 진입점 액티비티 Smali(예: `UnityPlayerActivity.smali`)의 `onCreate` 맨 앞(annotation 직후)에 `System.loadLibrary("frida-gadget")` 호출을 삽입해줘.
     - `tools\frida-gadget\libfrida-gadget-arm64.so`를 `D:\ReaTest\Work Dirs\UnityApk-new\build\clone\decoded\lib\arm64-v8a\libfrida-gadget.so`로 복사하고, 같은 폴더에 설정 파일 `libfrida-gadget.config.so`를 아래 JSON으로 작성해줘 (실행할 때마다 `mod.js`를 자동 로드하고, 파일을 다시 push하면 즉시 리로드됨):
       `{"interaction":{"type":"script","path":"/storage/emulated/0/Android/data/<패키지명>.mod/files/mod.js","on_change":"reload"}}`
       (초기 탐색에서 PC 원격 콘솔 attach가 필요할 때만 일시적으로 `"type":"listen","address":"127.0.0.1","port":27042,"on_load":"wait"`를 쓰고 `adb forward tcp:27042 tcp:27042`로 붙어 확인해줘. 단, 앱이 백그라운드로 가면 세션이 끊기므로 본 모드는 `script` 모드로 전환할 것.)
   - **5-3. 리패키징 · 고정 키 서명 · 복제본 설치 · OBB 복사**
     `apktool b "D:\ReaTest\Work Dirs\UnityApk-new\build\clone\decoded" -o "D:\ReaTest\Work Dirs\UnityApk-new\build\clone\out\rebuilt.unsigned.apk"`
     `uber-apk-signer --apks "D:\ReaTest\Work Dirs\UnityApk-new\build\clone\out\rebuilt.unsigned.apk" -o "D:\ReaTest\Work Dirs\UnityApk-new\build\clone\out"`
     - 항상 같은 키(uber-apk-signer 기본 디버그 키 또는 `D:\ReaTest\Work Dirs\UnityApk-new\build\clone\modtest.keystore`)로 서명해야 이후 재빌드 시 세이브를 유지한 채 `adb install -r "D:\ReaTest\Work Dirs\UnityApk-new\build\clone\out\rebuilt-aligned-debugSigned.apk"`로 덮어쓸 수 있어.
     - **OBB 복사 (필수 확인)**: 원본 게임이 `/sdcard/Android/obb/<패키지명>/main.<versionCode>.<패키지명>.obb`를 사용한다면, 기기 안에서 복제 앱 경로로 복사해줘 (PC로 왕복 전송하지 말고 기기 내부에서 복사):
       `adb shell "mkdir -p /sdcard/Android/obb/<패키지명>.mod && cp /sdcard/Android/obb/<패키지명>/main.<versionCode>.<패키지명>.obb /sdcard/Android/obb/<패키지명>.mod/main.<versionCode>.<패키지명>.mod.obb"`
   - **5-4. `mod.js` 프로젝트 작성 및 기기 전송 (`D:\ReaTest\Work Dirs\UnityApk-new\mod`)**
     - 'D:\ReaTest\Work Dirs\UnityApk-new\mod'에 `frida-compile` + `frida-il2cpp-bridge` 기반 TypeScript(또는 JS) 프로젝트를 구성해 `mod.js`로 번들링하고 기기로 전송해줘:
       `adb push "D:\ReaTest\Work Dirs\UnityApk-new\mod\dist\mod.js" /sdcard/Android/data/<패키지명>.mod/files/mod.js`
     - 커스텀 에셋 폴더를 넣을 때도 기기 내부 `cp -r`(권한 `2770` 문제로 앱에서 읽기 실패 가능) 대신 PC에서 `adb push`로 넣어줘.
     - **스크립트 작성 시 실기 주의사항**:
       1. `Process.attachModuleObserver`는 Android 링커(`linker_phdr.cpp`) SIGABRT 크래시를 유발할 수 있으므로 쓰지 말고, `setInterval`(5ms)로 `Process.findModuleByName("libil2cpp.so")`를 폴링해 대기할 것.
       2. 원본을 호출한 뒤 반환값만 바꾸는 `Interceptor.attach` 훅에서 원본이 C# 예외(`Il2CppExceptionWrapper`)를 던지면 Frida 프레임을 넘지 못해 프로세스가 즉시 abort되므로, 예외 가능성이 있는 경로는 원본을 부르지 않는 `Interceptor.replace`를 쓸 것.
       3. `script` 모드에서는 `console.log`가 `logcat`에 나오지 않으므로, `adb shell "mkdir -p /sdcard/Android/data/<패키지명>.mod/files && touch /sdcard/Android/data/<패키지명>.mod/files/mod.log && chmod 666 /sdcard/Android/data/<패키지명>.mod/files/mod.log"`로 로그 파일을 미리 만들어 두고(앱이 직접 생성하면 권한 `0600`이라 `adb shell`에서 못 읽음) 파일에 이어 쓰는 로거로 동작을 확인할 것 (`/proc/self/cmdline`에서 패키지명을 동적으로 읽을 때는 끝의 NUL 바이트 때문에 `File.readAllText`가 예외를 던지니 `File.readAllBytes` 사용).
````
