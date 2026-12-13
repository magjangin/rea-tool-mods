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
            if (d.HasSteamApi)
            {
                var steamLoc = d.SteamApiPath != null && d.GameRoot != null
                    ? $" — {Path.GetRelativePath(d.GameRoot, d.SteamApiPath)}"
                    : "";
                var goldberg = d.HasGoldberg ? ", Goldberg 설정 있음" : "";
                sb.AppendLine($"- Steam 연동: 감지됨{(d.SteamAppId != null ? $" (AppID: {d.SteamAppId})" : "")}{steamLoc}{goldberg}");
            }
            if (d.HasEos) sb.AppendLine("- EOS 연동: 감지됨 (EOSSDK)");
            if (d.AntiCheat != null) sb.AppendLine($"- 보호/런처 모듈: {d.AntiCheat}");
            if (d.ModLoaders.Count > 0) sb.AppendLine($"- 설치된 모드 로더: {string.Join(", ", d.ModLoaders)}");
            foreach (var w in d.Warnings) sb.AppendLine($"- ⚠️ {w}");
        }
        if (ctx.PreservationMode)
            sb.AppendLine("- 보존 범위: 본인 정식 구매·소유 소프트웨어의 개인 PC/기기 전용 오프라인 보존 (외부 공유·재배포 금지)");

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
            if (a.HasArchive || a.ResponseSnapshotCount > 0 || a.HasSteamSettingsBackup)
            {
                var archiveInfo = new List<string>();
                if (a.HasArchiveManifest) archiveInfo.Add("archive_manifest.md");
                if (a.HasOfflineMap) archiveInfo.Add("offline_map.md");
                if (a.ResponseSnapshotCount > 0) archiveInfo.Add($"응답 스냅샷 {a.ResponseSnapshotCount}개");
                if (a.HasSteamSettingsBackup) archiveInfo.Add("steam_settings 백업");
                var detail = archiveInfo.Count > 0 ? string.Join(", ", archiveInfo) : "원본/에셋/응답 스냅샷 보존";
                artLines.Add($"`archive\\` ({detail})");
            }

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
            sb.AppendLine($"  4. ⚠️ 이전 작업({ws.Metadata.UpdatedAt:yyyy-MM-dd HH:mm}) 이후 대상 파일이 바뀌었습니다(크기·수정 시각 또는 SHA-256 해시 변경). " +
                          "아래 **🔄 업데이트 내성 복구 절차**대로 진행해줘:");
            sb.AppendLine("     - 기존 `il2cpp_dump\\` · `src\\` · `archive\\`를 덮어쓰지 말고 `il2cpp_dump_v2\\` · `src_v2\\`처럼 새 버전 폴더에 추출해 비교해줘.");
            sb.AppendLine($"     - `{w}\\docs\\hooks.md` · `{w}\\docs\\offline_map.md`에 기록된 **클래스·메서드 시그니처, 문자열 리터럴, Xref 앵커**를 기준으로 바뀐 심볼/RVA 대조표를 `{w}\\docs\\update_diff.md`에 정리해줘.");
            sb.AppendLine($"     - RVA 하드코딩 패치가 있다면 시그니처·패턴 앵커로 재매핑하고 `{w}\\docs\\archive_manifest.md`의 버전·SHA-256 해시를 최신화해줘.");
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
