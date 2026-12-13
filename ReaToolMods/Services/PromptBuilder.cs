using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

public sealed record PromptContext(
    TargetProfile Profile,
    string TargetPath,
    string WorkDir,
    DetectionResult? Detection,
    WorkspaceState Workspace,
    IReadOnlyDictionary<ToolId, ToolLocation> Tools,
    bool PreservationMode = false);

/// <summary>
/// 공통 머리말(대상 정보) + 작업 폴더 상태(새로 시작/이어서) + 도구 경로 + 타겟별 단계 + (선택) 아카이빙·보존·오프라인 모드 구현 + 공통 규칙으로 프롬프트를 조립합니다.
/// Unity 프리셋은 별도 가드레일 섹션 없이 공통 규칙에 개인 사용 안내 한 줄만 더 받습니다 (작업을 멈추는 조건이 아닌 사용자 안내).
/// </summary>
public static partial class PromptBuilder
{
    private const string TargetPlaceholder = "[분석 대상 파일 경로를 입력하거나 선택하세요]";

    /// <summary>복제 APK를 만드는 단계의 사용자 안내. 에이전트가 시작 전에 멈추지 않도록 멈춤 조건이 아님을 함께 적습니다.</summary>
    private const string PersonalDeviceNotice =
        "⚠️ **개인 기기 전용 안내**: 이 단계를 시작할 때와 최종 보고에서 나에게 알려줘. 복제 APK에는 원본 앱·게임 전체가 들어 있으니 내 기기·내 에뮬레이터에서만 쓰고, 다른 사람에게 주거나 인터넷에 올리면 안 돼. 이 안내 때문에 작업을 멈추거나 확인을 요구하지는 마.";

    public static string Build(PromptContext ctx)
    {
        var sb = new StringBuilder();
        AppendHeader(sb, ctx);
        AppendWorkspace(sb, ctx);
        AppendTools(sb, ctx);
        sb.AppendLine("## 수행 지침");
        sb.AppendLine(Steps(ctx).Trim());
        sb.AppendLine();
        if (ctx.PreservationMode)
            AppendPreservationGuide(sb, ctx);
        AppendRules(sb, ctx);
        return sb.ToString().TrimEnd();
    }

    private static string Title(TargetKind kind) => kind switch
    {
        TargetKind.Exe => "네이티브 바이너리 역공학 및 스켈레톤 복원",
        TargetKind.Dll => ".NET 어셈블리 디컴파일 및 C# 프로젝트 복원",
        TargetKind.Apk => "APK 디컴파일 및 안드로이드 앱 분석",
        TargetKind.App => "Electron 앱 ASAR 언팩 및 실행 검증",
        TargetKind.UnityIl2Cpp => "Unity IL2CPP 메타데이터 덤프 및 모드 스켈레톤",
        TargetKind.UnityMono => "Unity Mono 어셈블리 디컴파일 및 모드 스켈레톤",
        TargetKind.UnityApk => "Unity 안드로이드(APK) 분석 및 Frida Gadget 모드 제작",
        TargetKind.UnityApp => "Unity iOS/macOS 앱 분석",
        _ => "역공학 워크플로우"
    };

    private static void AppendHeader(StringBuilder sb, PromptContext ctx)
    {
        var d = Matching(ctx);
        var modeSuffix = ctx.PreservationMode ? " + 아카이빙·오프라인 보존 모드" : "";
        sb.AppendLine($"# [{ctx.Profile.ShortName}] {Title(ctx.Profile.Kind)}{modeSuffix} 요청");
        sb.AppendLine($"- 대상 파일: {Target(ctx)}");
        sb.AppendLine($"- 작업 디렉터리: {ctx.WorkDir}");

        if (d != null)
        {
            var kindName = TargetCatalog.Get(d.Kind).ShortName;
            var evidence = d.Evidence.Count > 0 ? " — " + string.Join(" · ", d.Evidence) : "";
            sb.AppendLine($"- 자동 판별: {kindName}{evidence}");
            if (d.Engine != null) sb.AppendLine($"- 게임 엔진: {d.Engine}{(d.UnrealVersion != null ? $" ({d.UnrealVersion})" : "")}");
            if (d.UnityVersion != null) sb.AppendLine($"- Unity 버전: {d.UnityVersion}");
            if (d.Backend != null) sb.AppendLine($"- 스크립팅 백엔드: {d.Backend}");
            if (d.GameRoot != null) sb.AppendLine($"- 게임 루트: {d.GameRoot}");
            if (d.HasSteamApi) sb.AppendLine($"- Steam 연동: 감지됨{(d.SteamAppId != null ? $" (AppID: {d.SteamAppId})" : "")}");
            if (d.AntiCheat != null) sb.AppendLine($"- 안티치트: {d.AntiCheat}");
            if (d.ModLoaders.Count > 0) sb.AppendLine($"- 설치된 모드 로더: {string.Join(", ", d.ModLoaders)}");
            foreach (var w in d.Warnings) sb.AppendLine($"- ⚠️ {w}");
        }

        sb.AppendLine();
    }

    private static void AppendWorkspace(StringBuilder sb, PromptContext ctx)
    {
        var ws = ctx.Workspace;
        var w = ctx.WorkDir;
        sb.AppendLine("## 0. 작업 폴더 상태");

        if (!ws.Exists)
        {
            sb.AppendLine($"- '{w}' 폴더가 아직 없습니다. 새로 만들고 `PROGRESS.md`를 생성해 단계별 진행 상황을 기록하면서 진행해줘.");
            sb.AppendLine();
            return;
        }

        if (!ws.HasContent)
        {
            sb.AppendLine($"- '{w}' 폴더가 비어 있습니다. 여기서 새로 시작하고 `PROGRESS.md`를 만들어 진행 상황을 기록해줘.");
            sb.AppendLine();
            return;
        }

        var more = ws.TotalEntries > ws.Entries.Count ? $" 외 {ws.TotalEntries - ws.Entries.Count}개" : "";
        sb.AppendLine($"- **이미 작업하던 폴더입니다.** 기존 항목: {string.Join(", ", ws.Entries)}{more}");

        if (ws.Artifacts != null)
        {
            var artLines = new List<string>();
            var a = ws.Artifacts;
            if (a.HasIl2CppDump)
            {
                var dumpInfo = new List<string>();
                if (a.DumpCsSize != null) dumpInfo.Add($"dump.cs ({a.DumpCsSize})");
                if (a.ScriptJsonSize != null) dumpInfo.Add($"script.json ({a.ScriptJsonSize})");
                if (a.DummyDllCount > 0) dumpInfo.Add($"DummyDll ({a.DummyDllCount}개 DLL)");
                artLines.Add($"`il2cpp_dump\\` ({string.Join(", ", dumpInfo)})");
            }
            if (a.HasCpp2IlOut) artLines.Add("`cpp2il_out\\` (Cpp2IL 어셈블리 복원 완료)");
            if (a.Slices.Count > 0) artLines.Add($"`slices\\` ({string.Join(", ", a.Slices.Take(6))}{(a.Slices.Count > 6 ? $" 외 {a.Slices.Count - 6}개" : "")})");
            if (a.HasSrc) artLines.Add("`src\\` (C# 소스코드 디컴파일)");
            if (a.HasJadxSrc) artLines.Add("`jadx_src\\` (Android Java 소스 디컴파일)");
            if (a.HasApktoolOut) artLines.Add("`apktool_out\\` (Smali 및 리소스 디코드)");
            if (a.HasModProject) artLines.Add("`mod\\` (모드/플러그인 프로젝트 파일)");
            if (a.Docs.Count > 0) artLines.Add($"`docs\\` ({string.Join(", ", a.Docs)})");
            if (a.HasArchive) artLines.Add("`archive\\` (원본/에셋/응답 스냅샷 보존)");

            if (artLines.Count > 0)
            {
                sb.AppendLine("- **📦 이미 확보된 핵심 산출물 (불필요한 중복 재생성 및 `ls/dir` 반복 금지)**:");
                foreach (var line in artLines) sb.AppendLine($"  - {line}");
                sb.AppendLine("  👉 위 산출물은 이미 준비되어 있으니 다시 덤프하거나 디렉터리 목록 조회를 반복하지 말고, 바로 다음 분석·후킹 단계로 진입해줘.");
            }
        }

        sb.AppendLine("- 처음부터 다시 하지 말고 **기존 작업에 이어서** 진행해줘:");

        var progressName = ws.ProgressFile != null ? Path.GetFileName(ws.ProgressFile) : null;
        sb.AppendLine(progressName != null
            ? $"  1. 먼저 `{progressName}`과 기존 산출물을 읽고, 완료된 단계 / 남은 단계 / 막혔던 지점을 3~5줄로 요약한 뒤 시작해줘."
            : "  1. `PROGRESS.md`가 없으니 기존 폴더 구조와 산출물(logs, docs 등)을 훑어 어디까지 진행됐는지 추정해 `PROGRESS.md`를 먼저 만들어줘.");
        sb.AppendLine("  2. 기존 산출물 폴더는 삭제하거나 덮어쓰지 마. 다시 생성해야 하면 `src_v2`처럼 새 폴더로 출력하고 이유를 기록해줘.");
        sb.AppendLine("  3. 아래 '수행 지침' 중 이미 끝난 단계는 산출물이 실제로 있는지만 확인하고 건너뛰어줘.");

        if (ws.TargetDiffers && ws.Metadata != null)
        {
            sb.AppendLine($"  4. ⚠️ 이 폴더는 원래 '{ws.Metadata.TargetPath}' 분석용으로 만들어졌습니다. " +
                          "같은 프로젝트의 다른 파일이 맞는지 먼저 확인하고, 아니라면 진행하지 말고 알려줘.");
        }
        else if (ws.TargetChanged && ws.Metadata != null)
        {
            sb.AppendLine($"  4. ⚠️ 이전 작업({ws.Metadata.UpdatedAt:yyyy-MM-dd HH:mm}) 이후 대상 파일이 바뀌었습니다(크기/수정 시각 변경). " +
                          "업데이트된 버전으로 보이면 기존 산출물과 비교해 바뀐 클래스/함수 목록부터 정리해줘.");
        }

        if (ws.ProgressTail != null)
        {
            sb.AppendLine($"- `{progressName}` 최근 기록:");
            sb.AppendLine("```");
            sb.AppendLine(ws.ProgressTail);
            sb.AppendLine("```");
        }

        sb.AppendLine();
    }

    private static void AppendTools(StringBuilder sb, PromptContext ctx)
    {
        sb.AppendLine("## 사용할 도구");
        sb.AppendLine("수행 지침의 명령에 쓰인 도구 이름(`ilspycmd`, `adb` 등)은 아래 경로로 실행해줘.");
        foreach (var id in ctx.Profile.RequiredTools)
        {
            if (!ctx.Tools.TryGetValue(id, out var t))
            {
                sb.AppendLine($"- {id}: ❌ 도구 정보를 찾을 수 없음");
                continue;
            }
            sb.AppendLine(t.Found
                ? $"- {t.DisplayName} (`{t.CommandName}`): `{t.Path}`"
                : $"- {t.DisplayName} (`{t.CommandName}`): ❌ 설치되지 않음 → {t.InstallHint}. 설치할 수 없으면 해당 단계는 멈추고 알려줘.");
        }

        if (NativeIsNotPe(ctx))
            sb.AppendLine("- ⚠️ 이 PC(Windows)의 REA는 PE만 열 수 있어. libil2cpp.so(ELF) · UnityFramework · GameAssembly.dylib(Mach-O)는 REA `open_binary`로 열지 마 — 지원하지 않는 형식이라 실패만 해. " +
                          "함수 본문은 `il2cpp_asm`으로 봐줘 (dump.cs 오프셋으로 바로 읽어 호출 대상 · 문자열 · TypeInfo 이름을 주석으로 붙여 줘, 몇 초면 끝나).");
        else
            sb.AppendLine("- REA MCP 도구(open_binary, binary_overview, procedure_pseudo_code 등)가 연결되어 있으면 정적 분석에 우선 사용해줘.");
        if (UsesSlicer(ctx))
        {
            sb.AppendLine("- ⚠️ 10MB가 넘는 PE(GameAssembly.dll 등)는 REA `open_binary`로 통째로 열지 마. Ghidra가 파일 전체를 자동 분석하느라 응답이 MCP 시간 제한을 넘겨 타임아웃이 나. " +
                          "보고 싶은 함수만 `pe_slice`로 조각 PE(수백 KB)를 만들어 열면 1분 안에 의사코드가 나와.");
            sb.AppendLine("- REA가 앞선 호출 때문에 계속 응답이 없으면 `binary_session`으로 상태를 확인하고, 그래도 막혀 있으면 REA MCP 서버를 다시 시작해 달라고 내게 말해줘.");
        }
        if (ctx.Profile.RequiredTools.Any(id => ctx.Tools.TryGetValue(id, out var t) && t.Path?.Contains(' ') == true))
            sb.AppendLine("- 경로에 공백이 있으므로 PowerShell에서는 `& \"경로\" 인자` 형태로 실행해줘.");
        sb.AppendLine();
    }

    private static void AppendPreservationGuide(StringBuilder sb, PromptContext ctx)
    {
        var w = ctx.WorkDir;
        sb.AppendLine("## 아카이빙 · 보존 · 오프라인 모드 구현");
        sb.AppendLine("위 기본 분석·구현 단계와 함께 아카이빙, 영구 보존, 오프라인 모드 구현을 아래 순서로 반드시 진행해줘.");
        sb.AppendLine($"1. **원본 스냅샷 및 에셋 아카이빙** (`{w}\\archive\\`, `{w}\\docs\\archive_manifest.md`)");
        sb.AppendLine($"   - 대상 바이너리·메타데이터·패키지의 버전, 크기, SHA-256 해시를 '{w}\\docs\\archive_manifest.md'에 기록해 기준 버전을 고정해줘.");
        sb.AppendLine($"   - 로컬 캐시, 다운로드 콘텐츠(에셋·번들·차트·오디오·데이터 테이블), 세이브/설정 파일의 저장 경로와 스키마를 파악해 '{w}\\archive\\'에 원본 사본과 인덱스 매핑을 보존해줘 (게임 원본 바이너리·에셋 파일은 덮어쓰지 않고 읽기 전용 유지).");
        sb.AppendLine($"2. **네트워크·플랫폼 의존성 및 오프라인 진입 장벽 분석** (`{w}\\docs\\offline_map.md`)");
        sb.AppendLine("   - 부팅·초기화 시 네트워크 상태 확인, 로그인/게스트 세션, 버전·공지·점검 게이트, 플랫폼·DLC 소유 확인, 기간 한정/콜라보 만료 체크(`DateTime.UtcNow`·서버 시각·`EndTime` 비교 등)처럼 오프라인 진입이나 콘텐츠 접근을 막는 분기를 모두 찾아 정리해줘.");
        sb.AppendLine($"   - 원격 카탈로그·에셋·마스터 데이터 로더와 세이브·점수·텔레메트리 업로드 호출 지점을 표(클래스/메서드/RVA 또는 모듈 · 역할 · 로컬 대체 방안)로 '{w}\\docs\\offline_map.md'에 기록해줘.");
        sb.AppendLine("   - **구현 방식 선택**: 단순 게이트·캐시형이면 **메서드 후킹(로컬 폴백)**을, REST API 엔드포인트가 많은 구조면 **`http://127.0.0.1:<port>` 로컬 리플레이(목) 서버 + Base URL 리다이렉션**을 우선 검토해 선택한 근거를 함께 적어줘.");
        sb.AppendLine("3. **온라인 응답 녹화(Record) 및 오프라인 재생(Replay)·로컬 폴백 구현**");
        sb.AppendLine($"   - **온라인 선(先) 녹화**: 로컬 캐시에 파일로 남지 않고 메모리에서만 소비되는 API 응답(로그인·프로필·콘텐츠 목록 JSON 등)은, 먼저 온라인 상태에서 로깅/덤프 훅이나 로컬 프록시를 붙여 실제 응답을 '{w}\\archive\\responses\\'에 녹화해 확보해줘 (응답 스키마를 추측해서 임의로 만들지 말 것).");
        sb.AppendLine($"   - **로컬 우선 폴백(Local-First Fallback) / 로컬 리플레이 서버**: 원격 요청이 실패하거나 오프라인 모드가 켜져 있을 때 에러·무한 재시도 루프에 빠지지 않고 '{w}\\archive\\'의 파일 또는 녹화된 응답 스냅샷을 대신 반환하도록 후킹·래핑(또는 로컬 리플레이 서버로 리다이렉션)해줘.");
        sb.AppendLine("   - **로컬 세이브 분리·리다이렉션**: 클라우드 동기화 대신 별도 로컬 경로(`offline_save` 등)에 읽고 쓰도록 우회해 원본 세이브 손상을 방지하고, 백업·복원이 가능하게 구성해줘.");
        sb.AppendLine("   - **업로드·동기화 단락(Short-Circuit)**: 오프라인 상태에서는 점수·통계·텔레메트리·클라우드 쓰기 호출을 네트워크 전송 없이 로컬 성공 응답으로 단락 처리해 크래시나 멈춤을 방지해줘.");
        sb.AppendLine("   - **전환 가능한 설정**: 오프라인 모드 ON/OFF, 녹화(Record)/재생(Replay) 모드, 로컬 아카이브 경로는 설정 파일(config)로 쉽게 전환할 수 있게 분리해줘.");
        sb.AppendLine($"4. **단절 환경(오프라인) 실행 검증** (`{w}\\logs\\`)");
        sb.AppendLine("   - 실제 네트워크를 차단한 상태(방화벽 아웃바운드 차단 또는 기기 비행기 모드)에서 부팅 → 메인 진입 → 아카이빙된 로컬 콘텐츠 로드 → 로컬 세이브 저장·재시작 복원까지 검증하고 결과를 로그로 남겨줘.");
        sb.AppendLine($"5. **타겟별 보존·오프라인 포인트 ({ctx.Profile.ShortName})**");
        foreach (var line in TargetPreservationHints(ctx))
            sb.AppendLine($"   - {line}");
        sb.AppendLine();
    }

    private static IEnumerable<string> TargetPreservationHints(PromptContext ctx)
    {
        var w = ctx.WorkDir;
        return ctx.Profile.Kind switch
        {
            TargetKind.UnityIl2Cpp or TargetKind.UnityMono =>
            [
                "탐색 키워드: 네트워크/에셋(`Application.internetReachability`, `UnityWebRequest`, `HttpClient`, `Addressables` / `AssetBundle` 카탈로그·캐시(`Application.persistentDataPath`, `StreamingAssets`, `%USERPROFILE%\\AppData\\LocalLow`), `PlayerPrefs` 및 세이브 직렬화), 플랫폼/DLC/만료(`SteamAPI`, `SteamClient`, `SteamApps.BIsDlcInstalled`, `BIsSubscribedApp`, `DLCVerify`, `SteamRemoteStorage`, `DateTime.UtcNow`·`EndTime` 기반 기간 만료 체크).",
                "버전 고정 & 모드 구현: Steam 게임은 `steamapps\\appmanifest_<AppID>.acf`의 `AutoUpdateBehavior`를 `1`로 바꾸고 `attrib +r`로 읽기 전용 지정해 자동 업데이트를 차단하고, Goldberg Emulator → Steamless → 로컬 Steam API 후킹(`BIsDlcInstalled`, `DLCVerify` 등) 순서로 오프라인 전환을 검토해줘. BepInEx 또는 MelonLoader 플러그인에서 Harmony 패치로 원격 로더·초기화 게이트에 로컬 폴백을 연결해줘. `UnityWebRequest`·`IEnumerator` 코루틴·`async` 비동기 로더는 단순 Prefix 반환값 교체 대신 콜백(`Action<...>`) 직접 호출이나 대체 `IEnumerator` 반환(`yield break`) 패턴으로 처리해줘."
            ],
            TargetKind.UnityApk =>
            [
                $"안드로이드 에셋 보존: `/storage/emulated/0/Android/obb/<패키지명>`과 `/storage/emulated/0/Android/data/<패키지명>/files`의 다운로드 에셋·캐시·로컬 DB를 `{Tool(ctx, ToolId.Adb)} pull`로 '{w}\\archive\\'에 확보해줘 (Play 스토어 자동 업데이트 해제 유지).",
                $"오프라인 후킹·검증: `.mod` 복제 앱 + Frida Gadget `script` 모드(`mod.js`)에서 네트워크·로더 메서드를 `Interceptor.replace`로 로컬 파일(`/storage/emulated/0/Android/data/<패키지명>.mod/files/archive/...`) 폴백으로 연결해줘. 아카이브 파일을 기기에 넣을 때는 `cp -r`(권한 `2770` 문제) 대신 `{Tool(ctx, ToolId.Adb)} push`로 전송하고, 기기 비행기 모드에서 동작을 검증해줘."
            ],
            TargetKind.Apk =>
            [
                $"안드로이드 에셋 보존: `/storage/emulated/0/Android/data/<패키지명>/files`의 다운로드 에셋·캐시·SQLite DB를 `{Tool(ctx, ToolId.Adb)} pull`로 '{w}\\archive\\'에 확보해줘 (Play 스토어 자동 업데이트 해제 유지).",
                $"오프라인 후킹·검증: `.mod` 복제 앱 + Frida Gadget `script` 모드(`mod.js`)에서 `Java.use(...)`로 `OkHttp` / `HttpURLConnection` / `Retrofit` 등 HTTP 클라이언트나 리소스 로더를 후킹해 로컬 파일(`/storage/emulated/0/Android/data/<패키지명>.mod/files/archive/...`) 스냅샷을 반환하도록 연결해줘 (네이티브 `.so` 로더만 `Interceptor.replace` 사용, 아카이브 전송은 `{Tool(ctx, ToolId.Adb)} push` 사용, 기기 비행기 모드에서 검증)."
            ],
            TargetKind.UnityApp =>
            [
                $"번들 리소스 정리: 앱 번들 내부(`Data/`, `StreamingAssets/`, `Frameworks/`)와 앱 컨테이너 캐시·로컬 리소스 구조를 '{w}\\docs\\archive_manifest.md'에 정리해줘.",
                $"오프라인 분기 매핑: `{Tool(ctx, ToolId.Il2CppAsm)}` 분석으로 네트워크·리소스 로더 진입점, 오프라인 진입 분기, 기간 만료(`DateTime.UtcNow`·`EndTime`) 체크를 '{w}\\docs\\offline_map.md'에 매핑해줘."
            ],
            TargetKind.App =>
            [
                $"원격 호출·캐시 분석: 언팩된 '{w}\\extracted'에서 원격 API 호출(`fetch`, `axios`, `electron.net`, `ipcMain`), 로컬 데이터 경로(`app.getPath('userData')`), 자동 업데이트(`autoUpdater`) 지점을 찾아 '{w}\\docs\\offline_map.md'에 정리해줘.",
                "로컬 실행 보존: 온라인에서 녹화한 원격 응답 스냅샷을 로컬 핸들러(`ipcMain` / `protocol.handle` / `session.webRequest`) 또는 로컬 리플레이 서버로 대체하고 자동 업데이트를 비활성화해 오프라인에서도 동일 UI/기능이 동작하는지 확인해줘."
            ],
            _ =>
            [
                "네트워크·플랫폼·저장소 탐색: 네트워크 API(`WinHTTP`, `WinINet`, `Winsock`, `HttpClient`, `WebClient`), 플랫폼/DLC 확인(`SteamAPI`, `steam_api64.dll`, `BIsDlcInstalled`, `BIsSubscribedApp`), 기간 만료(`GetSystemTime`, `DateTime.UtcNow`), 로컬 설정/캐시 경로(`%APPDATA%`, `%LOCALAPPDATA%`, 레지스트리)를 식별해줘.",
                "로컬 폴백 설계: Steam 연동 바이너리는 Goldberg Emulator 등 로컬 오프라인 에뮬레이션과 API 후킹을 함께 검토하고, 오프라인 초기화 분기와 로컬 파일/리플레이 서버 대체 경로를 스켈레톤 또는 후킹 포인트에 반영해 단절 환경에서도 실행되게 구성해줘."
            ]
        };
    }

    private static void AppendRules(StringBuilder sb, PromptContext ctx)
    {
        var w = ctx.WorkDir;
        sb.AppendLine("## 공통 규칙");
        sb.AppendLine($"- 게임·앱 원본 바이너리와 에셋 파일은 덮어쓰지 마. 원본 수정이 필요하면 '{w}\\input'에 복사본을 만들어 작업해줘 (모드 로더의 `Mods/` · `BepInEx/plugins/` 폴더에 플러그인 DLL과 설정 파일을 배치하는 것은 허용).");
        sb.AppendLine($"- 단계를 마칠 때마다 '{w}\\PROGRESS.md'에 `[완료|진행중|막힘] 단계명 — 산출물 경로 — 메모` 형식으로 기록해줘. 다음 세션이 이 파일만 보고 이어갈 수 있어야 해.");
        sb.AppendLine($"- 실행한 명령과 핵심 출력은 '{w}\\logs\\'에 남기고, 확인된 사실과 추정을 구분해서 써줘.");
        sb.AppendLine("- 도구가 없거나 같은 오류가 2번 이상 반복되면 우회책을 계속 시도하지 말고 원인과 필요한 조치를 정리한 뒤 멈춰줘.");
        var split = UsesSlicer(ctx) ? "큰 PE는 `pe_slice`로 함수 단위 조각을 만들어 REA로 열고, " : "";
        sb.AppendLine("- 단, **타임아웃은 위 규칙에 넣지 마.** 도구가 고장 난 게 아니라 한 번에 맡긴 일이 너무 크다는 뜻이야. " +
                      $"같은 호출을 그대로 반복하지 말고 더 작게 나눠서 바로 이어가줘 ({split}오래 걸리는 명령은 백그라운드로 돌리고 로그로 확인). " +
                      "내가 다시 하라고 하면 타임아웃을 이유로 거절하지 말고 이렇게 나눠서 다시 해줘.");
        sb.AppendLine($"- 덤프 · 디컴파일 · 압축 해제(Il2CppDumper, Cpp2IL, `ilspycmd -p`, jadx, apktool 등)는 큰 게임에서 몇 분 걸릴 수 있어. " +
                      $"셸 도구 시간 제한에 걸리지 않게 출력을 '{w}\\logs\\' 아래 로그 파일로 남기면서 백그라운드로 실행하고, 끝났는지는 로그 마지막 줄과 산출물로 확인해줘.");
        if (IsUnityGame(ctx))
            sb.AppendLine("- 디컴파일 코드·덤프·추출 리소스는 내 PC에서만 쓰고 공유하지 않을 거야. 최종 보고 끝에 이 점을 한 줄로 다시 알려줘.");
        sb.AppendLine();
        sb.AppendLine("## 최종 보고");
        sb.AppendLine(ctx.PreservationMode
            ? "1. 이번에 완료한 단계  2. 산출물 경로  3. 핵심 발견 (진입점, 후킹 후보, 네트워크·플랫폼 의존성, 아카이빙 대상 등)  4. 다음 세션에서 이어서 할 일"
            : "1. 이번에 완료한 단계  2. 산출물 경로  3. 핵심 발견 (진입점, 후킹 후보 등)  4. 다음 세션에서 이어서 할 일");
    }

    // ───────────────────────── 헬퍼 ─────────────────────────

    private static string Target(PromptContext ctx) =>
        string.IsNullOrWhiteSpace(ctx.TargetPath) ? TargetPlaceholder : ctx.TargetPath;

    /// <summary>
    /// APK/IPA(zip) 압축 해제용 Windows 내장 bsdtar. Git Bash에서는 `tar`가 GNU tar라 zip을 풀지 못하므로 전체 경로를 씁니다.
    /// </summary>
    private static string Tar => $"\"{Path.Combine(Environment.SystemDirectory, "tar.exe")}\"";

    /// <summary>단계 안에서는 짧은 도구 이름을 쓰고, 실제 경로는 '사용할 도구' 섹션에 한 번만 적습니다.</summary>
    private static string Tool(PromptContext ctx, ToolId id) =>
        ctx.Tools.TryGetValue(id, out var tool) ? tool.CommandName : id.ToString().ToLowerInvariant();

    /// <summary>큰 PE를 조각 내서 REA로 여는 타겟인지 (IL2CPP의 GameAssembly.dll, 네이티브 EXE)</summary>
    private static bool UsesSlicer(PromptContext ctx) => ctx.Profile.RequiredTools.Contains(ToolId.PeSlice);

    /// <summary>네이티브 코드가 ELF(libil2cpp.so) · Mach-O(UnityFramework)라 Windows REA로 열 수 없는 타겟인지</summary>
    private static bool NativeIsNotPe(PromptContext ctx) => ctx.Profile.Kind is TargetKind.UnityApk or TargetKind.UnityApp;

    /// <summary>Unity 게임 프리셋(IL2CPP · Mono · APK · APP)인지</summary>
    private static bool IsUnityGame(PromptContext ctx) =>
        ctx.Profile.Kind is TargetKind.UnityIl2Cpp or TargetKind.UnityMono or TargetKind.UnityApk or TargetKind.UnityApp;

    /// <summary>현재 대상 파일에 대한 판별 결과만 사용 (다른 파일의 오래된 결과는 무시)</summary>
    private static DetectionResult? Matching(PromptContext ctx) =>
        ctx.Detection != null && string.Equals(ctx.Detection.FilePath, ctx.TargetPath, StringComparison.OrdinalIgnoreCase)
            ? ctx.Detection
            : null;

    private static string LoaderGuidance(DetectionResult? d, string recommended) =>
        d?.ModLoaders.Count > 0
            ? $"게임에 이미 설치된 로더({string.Join(", ", d.ModLoaders)}) 기준으로 플러그인을 만들어줘."
            : $"게임에 모드 로더가 없습니다. {recommended} 또는 MelonLoader 중 무엇을 쓸지 제안만 하고, 게임 폴더에 설치하는 건 내 확인을 받은 뒤 진행해줘.";
}
