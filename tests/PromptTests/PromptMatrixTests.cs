using System.Text.Json;
using System.Text.RegularExpressions;
using ReaToolMods.Models;
using ReaToolMods.Services;

namespace PromptTests;

internal static class PromptMatrixTests
{
    public static void Run(TestContext ctx)
    {
        // ───────── A. 생성 매트릭스: 8종 × 5가지 작업 폴더 상태 ─────────
        string[] states = ["new", "empty", "resume", "changed", "differs"];
        foreach (var (kind, target) in ctx.Fixtures)
        {
            var profile = TargetCatalog.Get(kind);
            var detection = TargetDetector.Detect(target);
            ctx.Check("A.판별", $"{profile.ShortName} 픽스처 → {kind}", detection.Kind == kind, string.Join(" · ", detection.Evidence));

            foreach (var state in states)
            {
                var w = Path.Combine(ctx.Work, $"{kind}-{state}");
                PrepareWorkDir(ctx.Fx, w, state, target);
                var ws = WorkspaceInspector.Inspect(w, target);
                var prompt = PromptBuilder.Build(new PromptContext(profile, target, w, detection, ws, ctx.Tools));
                var name = $"{profile.ShortName} / {state}";
                var problems = ValidatePrompt(ctx.Tools, prompt, profile, target, w, state, detection, preservationMode: false);
                ctx.Check("A.생성", name, problems.Count == 0, string.Join("; ", problems));
                if (state is "new" or "resume") File.WriteAllText(Path.Combine(ctx.OutDir, $"prompt-{kind}-{state}.md"), prompt);
            }

            // 아카이빙 · 오프라인 보존 모드 ON 검증 (8종 타겟)
            {
                var w = Path.Combine(ctx.Work, $"{kind}-new");
                var ws = WorkspaceInspector.Inspect(w, target);
                var prompt = PromptBuilder.Build(new PromptContext(profile, target, w, detection, ws, ctx.Tools, PreservationMode: true));
                var problems = ValidatePrompt(ctx.Tools, prompt, profile, target, w, "new", detection, preservationMode: true);
                ctx.Check("A.보존모드", $"{profile.ShortName} / preservation", problems.Count == 0, string.Join("; ", problems));
                File.WriteAllText(Path.Combine(ctx.OutDir, $"prompt-{kind}-preservation.md"), prompt);
            }
        }

        // 앱 실행 별칭(WindowsApps\*.exe, 0바이트 재분석 지점)은 열 수 없으므로 실제 exe로 바꿔 판별
        if (ctx.Alias != null)
        {
            var ad = TargetDetector.Detect(ctx.Alias);
            ctx.Check("A.판별", $"앱 실행 별칭 {Path.GetFileName(ctx.Alias)} → 실제 exe",
                !ad.FilePath.Equals(ctx.Alias, StringComparison.OrdinalIgnoreCase) && File.Exists(ad.FilePath) && ad.Warnings.Count == 0,
                $"{ad.FilePath} | {string.Join(" · ", ad.Evidence)} | {string.Join(" · ", ad.Warnings)}");
        }
        else
        {
            ctx.Skip("A.판별", "앱 실행 별칭 → 실제 exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps에 별칭 없음");
        }
    }

    private static List<string> ValidatePrompt(
        IReadOnlyDictionary<ToolId, ToolLocation> tools,
        string p,
        TargetProfile profile,
        string target,
        string w,
        string state,
        DetectionResult d,
        bool preservationMode)
    {
        var errs = new List<string>();
        void Need(bool cond, string msg) { if (!cond) errs.Add(msg); }

        Need(p.StartsWith($"# [{profile.ShortName}]"), "머리말 타겟명");
        Need(p.Contains($"- 대상 파일: {target}"), "대상 파일 경로");
        Need(p.Contains($"- 작업 디렉터리: {w}"), "작업 디렉터리");
        Need(p.Contains("## 0. 작업 폴더 상태") && p.Contains("## 사용할 도구") && p.Contains("## 수행 지침") &&
             p.Contains("## 공통 규칙") && p.Contains("## 최종 보고"), "필수 섹션");
        Need(preservationMode == p.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"),
             preservationMode ? "보존 모드 ON인데 보존 섹션 누락" : "보존 모드 OFF인데 보존 섹션 노출");
        Need(preservationMode == p.Contains("+ 아카이빙·오프라인 보존 모드 요청"),
             preservationMode ? "보존 모드 ON인데 머리말에 보존 목표 누락" : "보존 모드 OFF인데 머리말에 보존 목표 노출");
        Need(!p.Contains("(요청 시 수행)"), "모호한 '(요청 시 수행)' 문구가 남아 있음");
        // 가드레일 · 공통 범위 규칙 · 복호화 멈춤 지시는 뺐음: 어떤 타겟에도 없어야 함
        Need(!p.Contains("범위: 로컬·싱글플레이"), "공통 범위 규칙이 남아 있음");
        Need(!p.Contains("복호화하지 말고"), "복호화 멈춤 지시가 남아 있음");
        Need(!p.Contains("## 시작 전 확인") && !p.Contains("가드레일") && !p.Contains("구조 → 덤프 → 웹 검색"), "Unity 가드레일 섹션이 남아 있음");
        Need(!p.Contains("안티치트") && !p.Contains("DRM") && !p.Contains("크랙") && !p.Contains("서버 검증"), "안티치트/DRM/크랙/서버 검증 문구가 남아 있음");
        Need(!p.Contains("Goldberg") && !p.Contains("Steamless") && !p.Contains("ColdClientLoader") &&
             !p.Contains("BIsDlcInstalled") && !p.Contains("BIsSubscribedApp") && !p.Contains("DLCVerify") &&
             !p.Contains("DLC.txt") && !p.Contains("SteamAPI"),
             "플랫폼 인증·DRM·DLC 우회 문구가 남아 있음");
        Need(!Regex.IsMatch(p, @"\{[A-Za-z_]+\}"), "치환 안 된 {변수}");
        Need(!p.Contains("ReaToolMods.") && !p.Contains("System.Collections"), "객체 ToString 노출");

        switch (state)
        {
            case "new": Need(p.Contains("폴더가 아직 없습니다"), "새 폴더 문구"); Need(!p.Contains("기존 작업에 이어서"), "새 폴더인데 이어하기 문구"); break;
            case "empty": Need(p.Contains("폴더가 비어 있습니다"), "빈 폴더 문구"); break;
            case "resume":
                Need(p.Contains("**기존 작업에 이어서**"), "이어하기 문구");
                Need(p.Contains("`PROGRESS.md`과 기존 산출물을 읽고"), "PROGRESS.md 먼저 읽기");
                Need(p.Contains("[진행중] 2. 시그니처 탐색"), "PROGRESS 최근 기록 첨부");
                Need(p.Contains("src_v2"), "덮어쓰기 금지 지시");
                Need(!p.Contains("대상 파일이 바뀌었습니다") && !p.Contains("분석용으로 만들어졌습니다"), "변경 경고 오탐");
                break;
            case "changed":
                Need(p.Contains("대상 파일이 바뀌었습니다"), "대상 변경 경고");
                Need(p.Contains("update_diff.md") && p.Contains("il2cpp_dump_v2"), "업데이트 내성 복구 절차 누락");
                break;
            case "differs": Need(p.Contains("분석용으로 만들어졌습니다"), "다른 대상 경고"); break;
        }

        // 도구 섹션: 필요한 도구가 모두 나오고, 단계에서 쓰는 도구는 필요한 도구 목록에 있어야 함
        var stepsPart = p[p.IndexOf("## 수행 지침", StringComparison.Ordinal)..p.IndexOf("## 공통 규칙", StringComparison.Ordinal)];
        foreach (var id in profile.RequiredTools)
            Need(p.Contains($"- {tools[id].DisplayName} (`{tools[id].CommandName}`)"), $"도구 목록에 {tools[id].DisplayName} 없음");
        foreach (var t in tools.Values)
        {
            if (stepsPart.Contains($"`{t.CommandName} ") && !profile.RequiredTools.Contains(t.Id))
                errs.Add($"단계에서 {t.CommandName} 사용하지만 필요 도구 목록에 없음");
        }

        // 타임아웃: '같은 오류 2번이면 멈춤'에서 빼고, 다시 하라고 하면 나눠서 다시 하게
        Need(p.Contains("**타임아웃은 위 규칙에 넣지 마.**") && p.Contains("타임아웃을 이유로 거절하지 말고"), "타임아웃 재시도 규칙");
        var slicer = profile.RequiredTools.Contains(ToolId.PeSlice);
        Need(slicer == p.Contains("통째로 열지 마"), slicer ? "큰 PE를 통째로 열지 말라는 안내 없음" : "조각 PE 안내가 다른 타겟에 노출");
        if (profile.Kind == TargetKind.UnityIl2Cpp)
        {
            Need(!p.Contains("REA로 GameAssembly.dll을 열고"), "GameAssembly.dll 통째로 열기 지시가 남음");
            Need(stepsPart.Contains($"--script-json \"{w}\\il2cpp_dump\\script.json\""), "pe_slice가 1단계 덤프의 script.json을 가리키지 않음");
        }

        // 오래 걸리는 덤프 · 디컴파일은 백그라운드 + 로그
        Need(p.Contains("백그라운드로 실행하고, 끝났는지는 로그"), "오래 걸리는 명령의 백그라운드 실행 규칙");
        // Mono: 통째로 디컴파일하는 동안 클래스 하나씩 볼 수 있게
        if (profile.Kind == TargetKind.UnityMono)
            Need(stepsPart.Contains("-t <네임스페이스.클래스명>") && stepsPart.Contains(" -l c "), "Mono: 클래스 단위 빠른 디컴파일 안내");
        // APK · APP: Windows REA는 ELF · Mach-O를 못 여니 il2cpp_asm으로, inspect_macho(macOS 전용)는 쓰지 않게
        var notPe = profile.Kind is TargetKind.UnityApk or TargetKind.UnityApp;
        Need(notPe == p.Contains("REA는 PE만 열 수 있어"), notPe ? "ELF · Mach-O를 REA로 열지 말라는 안내 없음" : "ELF · Mach-O 안내가 다른 타겟에 노출");
        if (notPe)
        {
            Need(!p.Contains("REA MCP 도구(open_binary") && !p.Contains("REA inspect_macho로") && !p.Contains("REA로 UnityFramework"),
                "APK · APP에 REA로 네이티브 라이브러리를 열라는 지시가 남음");
            Need(stepsPart.Contains($"--dump \"{w}\\il2cpp_dump\\dump.cs\" --script-json \"{w}\\il2cpp_dump\\script.json\""),
                "il2cpp_asm이 덤프 산출물(dump.cs · script.json)을 가리키지 않음");
        }
        if (profile.Kind == TargetKind.UnityApp)
            Need(stepsPart.Contains("il2cpp_asm --check-encryption \""), "Unity APP: 암호화 확인 명령");

        // 판별 정보가 있으면 자리표시자가 남지 않아야 함
        if (profile.Kind is TargetKind.UnityIl2Cpp or TargetKind.UnityMono)
            Need(!p.Contains("<게임"), "게임 경로 자리표시자 남음");
        if (profile.Kind == TargetKind.UnityApp)
            Need(!Regex.IsMatch(stepsPart, "Il2CppDumper \"<앱>"), ".app 경로 자리표시자 남음");
        if (profile.Kind == TargetKind.UnityApk && d.UnityVersion != null)
            Need(stepsPart.Contains($"--force-unity-version \"{Regex.Match(d.UnityVersion, @"^\d+\.\d+\.\d+").Value}\""), "Cpp2IL에 숫자 형식 Unity 버전 전달");
        if (profile.Kind is TargetKind.Apk or TargetKind.UnityApk)
            Need(stepsPart.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE") && stepsPart.Contains(".mod"), "APK/Unity APK: 서명 불일치 install -r 경고 및 .mod 복제 패키지 안내");
        // 개인 사용 안내: 복제 APK를 만드는 타겟과 Unity 게임에만, 작업을 멈추는 조건이 아닌 안내로
        var makesCloneApk = profile.Kind is TargetKind.Apk or TargetKind.UnityApk;
        Need(makesCloneApk == stepsPart.Contains("**개인 기기 전용 안내**"), makesCloneApk ? "복제 APK 개인 기기 전용 안내 없음" : "복제 APK 안내가 다른 타겟에 노출");
        if (makesCloneApk)
            Need(stepsPart.Contains("이 안내 때문에 작업을 멈추거나 확인을 요구하지는 마"), "개인 기기 안내가 멈춤 조건이 아니라는 문구 없음");
        var unityGame = profile.Kind is TargetKind.UnityIl2Cpp or TargetKind.UnityMono or TargetKind.UnityApk or TargetKind.UnityApp;
        Need(unityGame == p.Contains("내 PC에서만 쓰고 공유하지 않을 거야"), unityGame ? "Unity 개인 사용 안내 없음" : "Unity 개인 사용 안내가 다른 타겟에 노출");
        Need(!stepsPart.Contains("실기 배포") && !stepsPart.Contains("기기에 배포"), "기기 전송을 '배포'로 표현 (배포 금지 안내와 혼동)");
        if (profile.Kind == TargetKind.UnityApk)
        {
            Need(stepsPart.Contains("자동 업데이트를 반드시 꺼 두라고"), "Unity APK: Play 자동 업데이트 해제 경고");
            Need(stepsPart.Contains("libfrida-gadget.config.so") && stepsPart.Contains("mod.js") && stepsPart.Contains("frida-il2cpp-bridge"), "Unity APK: Frida Gadget script 모드 및 mod.js 안내");
            Need(stepsPart.Contains("OBB 복사"), "Unity APK: OBB 복사 안내");
        }

        // 아카이빙 · 보존 · 오프라인 모드 지침 (PreservationMode ON일 때만 포함)
        if (preservationMode)
        {
            Need(stepsPart.Contains($"{w}\\docs\\archive_manifest.md") && stepsPart.Contains($"{w}\\docs\\offline_map.md") &&
                 stepsPart.Contains($"{w}\\archive\\responses\\") && stepsPart.Contains("로컬 리플레이(목) 서버") &&
                 stepsPart.Contains("로컬 우선 폴백") && stepsPart.Contains("단절 환경(오프라인) 안정성 실행 검증"),
                 "아카이빙 · 보존 · 오프라인 모드 공통 지침 누락");
            Need(stepsPart.Contains("이미 구매한 DLC·콜라보 보존: 판매가 끝나도 내가 산 콘텐츠를 계속 쓸 수 있게 하는 일") &&
                 stepsPart.Contains("인증·라이선스 무변경") &&
                 stepsPart.Contains("단순 `return true` 금지") &&
                 stepsPart.Contains("시그니처, 고유 문자열 리터럴"),
                 "구매 콘텐츠 보존 · 인증 무변경 선언 · 무한대기 방어 · 시그니처 앵커 누락");
            if (profile.Kind is TargetKind.UnityIl2Cpp or TargetKind.UnityMono)
                Need(stepsPart.Contains("UnityWebRequest") && stepsPart.Contains("Addressables") &&
                     stepsPart.Contains("IEnumerator"),
                     "Unity PC: 로컬 캐시 폴백·코루틴 탐색/구현 키워드 누락");
            if (profile.Kind == TargetKind.UnityApk)
                Need(stepsPart.Contains("adb pull") && stepsPart.Contains("adb push") &&
                     stepsPart.Contains("/storage/emulated/0/Android/data/") && stepsPart.Contains("Interceptor.replace") &&
                     stepsPart.Contains("비행기 모드"),
                     "Unity APK: 에셋 보존·경로·Frida·비행기 모드 검증 안내 누락");
            if (profile.Kind == TargetKind.Apk)
                Need(stepsPart.Contains("adb pull") && stepsPart.Contains("adb push") &&
                     stepsPart.Contains("Java.use") && stepsPart.Contains("OkHttp") &&
                     stepsPart.Contains("비행기 모드"),
                     "APK: Java.use HTTP 후킹·에셋 보존·비행기 모드 검증 안내 누락");
            if (profile.Kind == TargetKind.UnityApp)
                Need(stepsPart.Contains("StreamingAssets/") && stepsPart.Contains("il2cpp_asm"),
                     "Unity APP: 번들 리소스·오프라인 캐시 분기 안내 누락");
            if (profile.Kind == TargetKind.App)
                Need(stepsPart.Contains("autoUpdater") && stepsPart.Contains("userData") && stepsPart.Contains("protocol.handle"),
                     "Electron APP: 원격 호출·로컬 핸들러·자동 업데이트 비활성화 안내 누락");
            if (profile.Kind is TargetKind.Exe or TargetKind.Dll)
                Need(stepsPart.Contains("WinHTTP") && stepsPart.Contains("HttpClient"),
                     "EXE/DLL: 네트워크·로컬 폴백 안내 누락");
        }
        return errs;
    }

    private static void PrepareWorkDir(string fx, string w, string state, string target)
    {
        if (state == "new") return;
        Directory.CreateDirectory(w);
        if (state == "empty") return;
        Directory.CreateDirectory(Path.Combine(w, "il2cpp_dump"));
        File.WriteAllText(Path.Combine(w, "PROGRESS.md"), "# Progress\n- [완료] 1. 덤프 — il2cpp_dump\\\n- [진행중] 2. 시그니처 탐색\n");
        var info = new FileInfo(target);
        var meta = new WorkspaceMetadata(
            state == "differs" ? Path.Combine(fx, "Other", "Other.exe") : target,
            TargetKind.Exe,
            state == "changed" ? info.Length + 1 : info.Length,
            info.LastWriteTimeUtc, DateTime.Now.AddDays(-1), DateTime.Now.AddDays(-1));
        Directory.CreateDirectory(Path.Combine(w, ".reatool"));
        File.WriteAllText(Path.Combine(w, ".reatool", "workspace.json"), JsonSerializer.Serialize(meta));
    }
}
