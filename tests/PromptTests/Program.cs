using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ReaToolMods.Models;
using ReaToolMods.Services;
using ReaToolMods.ViewModels;

// 프롬프트 테스트 — 생성된 프롬프트의 내용과, 프롬프트에 적힌 명령이 실제 도구에서 동작하는지 검증합니다.
//   A. 생성 매트릭스: 8종 타겟 × 5가지 작업 폴더 상태(new/empty/resume/changed/differs)
//   B. 실행: 프롬프트의 명령을 그대로 픽스처에 실행 (ilspycmd, bsdtar, Il2CppDumper, Cpp2IL, asar, jadx)
//   C. ViewModel 흐름: 자동 판별 → 작업 폴더 → 경고 → 이어하기 → 기존 폴더 재사용
// 사용법: dotnet run --project tests/PromptTests [-- <fixtureRoot> <outDir>]   (또는 bat\run_prompt_tests.bat)
// 픽스처는 가짜 바이너리라 덤프 자체는 실패하는 것이 정상이며, 인자 순서 · 옵션 파싱 · 단계 간 경로 일치만 확인합니다.
// C 단계는 ReposRoot(H:\source\repos)에 ReaToolPromptTest* 임시 폴더를 만들었다가 지웁니다.
var fixtureBase = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "reatool-prompttest", "fixtures");
var outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "reatool-prompttest", "out");
var results = new List<(string Area, string Name, string Status, string Detail)>();
void Check(string area, string name, bool ok, string detail = "") => results.Add((area, name, ok ? "PASS" : "FAIL", detail));
void Skip(string area, string name, string why) => results.Add((area, name, "SKIP", why));
bool Has(params ToolId[] ids) => ids.All(id => ToolLocator.LocateAll()[id].Found);
string Missing(params ToolId[] ids) =>
    "미설치: " + string.Join(", ", ids.Where(id => !ToolLocator.LocateAll()[id].Found).Select(id => ToolLocator.LocateAll()[id].DisplayName)) +
    @" → bat\download_analysis_tools.bat";

if (Directory.Exists(fixtureBase)) Directory.Delete(fixtureBase, true);
if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
Directory.CreateDirectory(outDir);
var fx = Path.Combine(fixtureBase, "Games With Space");   // 공백 경로로 따옴표 처리 검증
var work = Path.Combine(fixtureBase, "Work Dirs");
Directory.CreateDirectory(fx);
Directory.CreateDirectory(work);

var tools = ToolLocator.LocateAll();
var sysTar = "\"" + Path.Combine(Environment.SystemDirectory, "tar.exe") + "\"";
var nativeExe = @"C:\Windows\System32\where.exe";
var nativeDll = @"C:\Windows\System32\version.dll";
var managedDll = Path.Combine(AppContext.BaseDirectory, "CommunityToolkit.Mvvm.dll");

byte[] Meta(int v)
{
    var b = new byte[8192];
    new byte[] { 0xAF, 0x1B, 0xB1, 0xFA, (byte)v, 0, 0, 0 }.CopyTo(b, 0);
    return b;
}
void Put(string path, byte[] bytes) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes); }
void Copy(string src, string dst) { Directory.CreateDirectory(Path.GetDirectoryName(dst)!); File.Copy(src, dst, true); }
string Zip(string path, params (string Name, byte[] Data)[] entries)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using var z = ZipFile.Open(path, ZipArchiveMode.Create);
    foreach (var (n, d) in entries) { using var s = z.CreateEntry(n).Open(); s.Write(d); }
    return path;
}
var ggm = Encoding.ASCII.GetBytes("\0\0\0\0\0\0\0\x16\0\0\0\02022.3.10f1\0rest");

// AArch64 ELF: 0x1000 Fake$$Run = adrp/ldr(Fake_TypeInfo @0x5010) · adrp/add("hello" @0x5018) · bl Fake$$Helper(0x1040) · ret
byte[] ArmElf()
{
    var b = new byte[0x1080];
    new byte[] { 0x7F, 0x45, 0x4C, 0x46, 2, 1, 1, 0 }.CopyTo(b, 0);
    BitConverter.GetBytes((ushort)3).CopyTo(b, 0x10);      // ET_DYN
    BitConverter.GetBytes((ushort)0xB7).CopyTo(b, 0x12);   // EM_AARCH64
    uint[] code = [0x90000020, 0xF9400800, 0x90000021, 0x91006021, 0x9400000C, 0xD65F03C0];
    for (var i = 0; i < code.Length; i++) BitConverter.GetBytes(code[i]).CopyTo(b, 0x1000 + 4 * i);
    BitConverter.GetBytes(0xD65F03C0u).CopyTo(b, 0x1040);
    return b;
}
// arm64 Mach-O 헤더 + LC_ENCRYPTION_INFO_64 하나
byte[] MachO(uint cryptid)
{
    var m = new byte[32 + 24];
    uint[] header = [0xFEEDFACF, 0x0100000C, 0, 6, 1, 24, 0, 0];
    uint[] enc = [0x2C, 24, 0x4000, 0x1000, cryptid, 0];
    for (var i = 0; i < header.Length; i++) BitConverter.GetBytes(header[i]).CopyTo(m, 4 * i);
    for (var i = 0; i < enc.Length; i++) BitConverter.GetBytes(enc[i]).CopyTo(m, 32 + 4 * i);
    return m;
}
// ArmElf()에 맞춘 dump.cs · script.json
void PutFakeDump(string dumpDir)
{
    Put(Path.Combine(dumpDir, "dump.cs"), Encoding.UTF8.GetBytes(
        "public class Fake // TypeDefIndex: 1\n{\n\t// RVA: 0x1000 Offset: 0x1000 VA: 0x1000\n\tpublic void Run() { }\n" +
        "\t// RVA: 0x1040 Offset: 0x1040 VA: 0x1040\n\tpublic void Helper() { }\n}\n"));
    Put(Path.Combine(dumpDir, "script.json"), JsonSerializer.SerializeToUtf8Bytes(new
    {
        ScriptMethod = new[] { new { Address = 0x1000, Name = "Fake$$Run" }, new { Address = 0x1040, Name = "Fake$$Helper" } },
        ScriptString = new[] { new { Address = 0x5018, Value = "hello" } },
        ScriptMetadata = new[] { new { Address = 0x5010, Name = "Fake_TypeInfo" } },
        ScriptMetadataMethod = Array.Empty<object>()
    }));
}

// ───────── fixtures ─────────
var il2Root = Path.Combine(fx, "IlGame");
var il2Exe = Path.Combine(il2Root, "IlGame.exe");
Copy(nativeExe, il2Exe);
Copy(nativeDll, Path.Combine(il2Root, "GameAssembly.dll"));
Copy(nativeDll, Path.Combine(il2Root, "UnityPlayer.dll"));
Put(Path.Combine(il2Root, "IlGame_Data", "il2cpp_data", "Metadata", "global-metadata.dat"), Meta(29));
Put(Path.Combine(il2Root, "IlGame_Data", "globalgamemanagers"), ggm);

var monoRoot = Path.Combine(fx, "MonoGame");
var monoExe = Path.Combine(monoRoot, "MonoGame.exe");
Copy(nativeExe, monoExe);
Copy(managedDll, Path.Combine(monoRoot, "MonoGame_Data", "Managed", "Assembly-CSharp.dll"));
Directory.CreateDirectory(Path.Combine(monoRoot, "MonoBleedingEdge"));

var libDll = Path.Combine(fx, "Libs", "Sample.Library.dll");
Copy(managedDll, libDll);

var unityApk = Zip(Path.Combine(fx, "unity game.apk"),
    ("classes.dex", [1]), ("lib/arm64-v8a/libil2cpp.so", ArmElf()), ("lib/arm64-v8a/libunity.so", [1]),
    ("assets/bin/Data/Managed/Metadata/global-metadata.dat", Meta(31)), ("assets/bin/Data/globalgamemanagers", ggm));

var ipa = Zip(Path.Combine(fx, "unity game.ipa"),
    ("Payload/Game.app/Frameworks/UnityFramework.framework/UnityFramework", MachO(cryptid: 0)),
    ("Payload/Game.app/Data/Managed/Metadata/global-metadata.dat", Meta(29)));

var plainApk = Zip(Path.Combine(fx, "plain app.apk"), ("classes.dex", [1]), ("AndroidManifest.xml", [3, 0, 8, 0]));

// Electron: real asar built with the installed asar CLI
var electronRoot = Path.Combine(fx, "ElectronApp");
Copy(nativeExe, Path.Combine(electronRoot, "ElectronApp.exe"));
var asarSrc = Path.Combine(fixtureBase, "asar-src");
Put(Path.Combine(asarSrc, "package.json"), Encoding.UTF8.GetBytes("{\"name\":\"fixture\",\"main\":\"main.js\"}"));
Put(Path.Combine(asarSrc, "main.js"), Encoding.UTF8.GetBytes("console.log('fixture');"));
var asarFile = Path.Combine(electronRoot, "resources", "app.asar");
Directory.CreateDirectory(Path.GetDirectoryName(asarFile)!);
if (tools[ToolId.Asar].Found) Run($"\"{tools[ToolId.Asar].Path}\" pack \"{asarSrc}\" \"{asarFile}\"", 60);

var fixtures = new Dictionary<TargetKind, string>
{
    [TargetKind.Exe] = nativeExe,
    [TargetKind.Dll] = libDll,
    [TargetKind.Apk] = plainApk,
    [TargetKind.App] = Path.Combine(electronRoot, "ElectronApp.exe"),
    [TargetKind.UnityIl2Cpp] = il2Exe,
    [TargetKind.UnityMono] = monoExe,
    [TargetKind.UnityApk] = unityApk,
    [TargetKind.UnityApp] = ipa,
};

// ───────── A. 생성 매트릭스: 8종 × 5가지 작업 폴더 상태 ─────────
string[] states = ["new", "empty", "resume", "changed", "differs"];
foreach (var (kind, target) in fixtures)
{
    var profile = TargetCatalog.Get(kind);
    var detection = TargetDetector.Detect(target);
    Check("A.판별", $"{profile.ShortName} 픽스처 → {kind}", detection.Kind == kind, string.Join(" · ", detection.Evidence));

    foreach (var state in states)
    {
        var w = Path.Combine(work, $"{kind}-{state}");
        PrepareWorkDir(w, state, target);
        var ws = WorkspaceInspector.Inspect(w, target);
        var prompt = PromptBuilder.Build(new PromptContext(profile, target, w, detection, ws, tools));
        var name = $"{profile.ShortName} / {state}";
        var problems = ValidatePrompt(prompt, profile, target, w, state, detection, preservationMode: false);
        Check("A.생성", name, problems.Count == 0, string.Join("; ", problems));
        if (state is "new" or "resume") File.WriteAllText(Path.Combine(outDir, $"prompt-{kind}-{state}.md"), prompt);
    }

    // 아카이빙 · 오프라인 보존 모드 ON 검증 (8종 타겟)
    {
        var w = Path.Combine(work, $"{kind}-new");
        var ws = WorkspaceInspector.Inspect(w, target);
        var prompt = PromptBuilder.Build(new PromptContext(profile, target, w, detection, ws, tools, PreservationMode: true));
        var problems = ValidatePrompt(prompt, profile, target, w, "new", detection, preservationMode: true);
        Check("A.보존모드", $"{profile.ShortName} / preservation", problems.Count == 0, string.Join("; ", problems));
        File.WriteAllText(Path.Combine(outDir, $"prompt-{kind}-preservation.md"), prompt);
    }
}

// 앱 실행 별칭(WindowsApps\*.exe, 0바이트 재분석 지점)은 열 수 없으므로 실제 exe로 바꿔 판별
var aliasDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
var alias = Directory.Exists(aliasDir)
    ? Directory.EnumerateFiles(aliasDir, "*.exe").FirstOrDefault(f => AppExecutionAlias.TryResolve(f, out var t) && File.Exists(t))
    : null;
if (alias != null)
{
    var ad = TargetDetector.Detect(alias);
    Check("A.판별", $"앱 실행 별칭 {Path.GetFileName(alias)} → 실제 exe",
        !ad.FilePath.Equals(alias, StringComparison.OrdinalIgnoreCase) && File.Exists(ad.FilePath) && ad.Warnings.Count == 0,
        $"{ad.FilePath} | {string.Join(" · ", ad.Evidence)} | {string.Join(" · ", ad.Warnings)}");
}
else
{
    Skip("A.판별", "앱 실행 별칭 → 실제 exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps에 별칭 없음");
}

List<string> ValidatePrompt(string p, TargetProfile profile, string target, string w, string state, DetectionResult d, bool preservationMode)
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
        case "changed": Need(p.Contains("대상 파일이 바뀌었습니다"), "대상 변경 경고"); break;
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
             stepsPart.Contains("로컬 우선 폴백") && stepsPart.Contains("단절 환경(오프라인) 실행 검증"),
             "아카이빙 · 보존 · 오프라인 모드 공통 지침 누락");
        if (profile.Kind is TargetKind.UnityIl2Cpp or TargetKind.UnityMono)
            Need(stepsPart.Contains("UnityWebRequest") && stepsPart.Contains("Addressables") &&
                 stepsPart.Contains("SteamAPI") && stepsPart.Contains("BIsDlcInstalled") &&
                 stepsPart.Contains("Goldberg") && stepsPart.Contains("IEnumerator"),
                 "Unity PC: 보존·오프라인·Steam/DLC·코루틴 탐색/구현 키워드 누락");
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
            Need(stepsPart.Contains("StreamingAssets/") && stepsPart.Contains("il2cpp_asm") && stepsPart.Contains("EndTime"),
                 "Unity APP: 번들 리소스·오프라인 매핑·만료 분기 안내 누락");
        if (profile.Kind == TargetKind.App)
            Need(stepsPart.Contains("autoUpdater") && stepsPart.Contains("userData") && stepsPart.Contains("protocol.handle"),
                 "Electron APP: 원격 호출·로컬 핸들러·자동 업데이트 비활성화 안내 누락");
        if (profile.Kind is TargetKind.Exe or TargetKind.Dll)
            Need(stepsPart.Contains("WinHTTP") && stepsPart.Contains("HttpClient") &&
                 stepsPart.Contains("SteamAPI") && stepsPart.Contains("Goldberg"),
                 "EXE/DLL: 네트워크·Steam/Goldberg·로컬 폴백 안내 누락");
    }
    return errs;
}

void PrepareWorkDir(string w, string state, string target)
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

// ───────── B. 프롬프트의 명령을 그대로 실행 ─────────
string Prompt(TargetKind kind, string target, string w) =>
    PromptBuilder.Build(new PromptContext(TargetCatalog.Get(kind), target, w, TargetDetector.Detect(target), WorkspaceState.Missing, tools));

// 프롬프트에서 `도구이름 ...` 형태의 명령을 찾아 도구 이름을 실제 경로로 바꿔 줌
string? Command(string prompt, ToolId? id, string commandName)
{
    foreach (Match m in Regex.Matches(prompt, "`([^`]+)`"))
    {
        var cmd = m.Groups[1].Value;
        if (!cmd.StartsWith(commandName + " ")) continue;
        return id is { } t ? $"\"{tools[t].Path}\"" + cmd[commandName.Length..] : cmd;
    }
    return null;
}
List<string> QuotedArgs(string cmd) => Regex.Matches(cmd, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

// B1. DLL — ilspycmd 프로젝트 복원
if (Has(ToolId.Ilspy))
{
    var w = Path.Combine(work, "B1 dll");
    var cmd = Command(Prompt(TargetKind.Dll, libDll, w), ToolId.Ilspy, "ilspycmd");
    var (code, output) = Run(cmd!, 180);
    var csproj = Directory.Exists(Path.Combine(w, "src")) ? Directory.GetFiles(Path.Combine(w, "src"), "*.csproj", SearchOption.AllDirectories) : [];
    var cs = Directory.Exists(Path.Combine(w, "src")) ? Directory.GetFiles(Path.Combine(w, "src"), "*.cs", SearchOption.AllDirectories).Length : 0;
    Check("B.실행", "DLL: ilspycmd -p -o src -r <dir> <dll>", code == 0 && csproj.Length > 0 && cs > 0, $"exit={code}, csproj={csproj.Length}, .cs={cs} {Tail(output)}");
}
else Skip("B.실행", "DLL: ilspycmd", Missing(ToolId.Ilspy));

// B2. Unity Mono — Managed 참조 경로 포함 디컴파일
if (Has(ToolId.Ilspy))
{
    var w = Path.Combine(work, "B2 mono");
    var cmd = Command(Prompt(TargetKind.UnityMono, monoExe, w), ToolId.Ilspy, "ilspycmd");
    var (code, output) = Run(cmd!, 180);
    var cs = Directory.Exists(Path.Combine(w, "src")) ? Directory.GetFiles(Path.Combine(w, "src"), "*.cs", SearchOption.AllDirectories).Length : 0;
    Check("B.실행", "Unity Mono: ilspycmd (Managed\\Assembly-CSharp.dll)", code == 0 && cs > 0, $"exit={code}, .cs={cs} {Tail(output)}");
}
else Skip("B.실행", "Unity Mono: ilspycmd", Missing(ToolId.Ilspy));

// B3. Unity APK — tar 압축 해제 후, 다음 단계(Il2CppDumper)가 가리키는 경로가 실제로 존재하는지
if (Has(ToolId.Il2CppDumper, ToolId.Cpp2Il))
{
    var w = Path.Combine(work, "B3 unity apk");
    var prompt = Prompt(TargetKind.UnityApk, unityApk, w);
    Directory.CreateDirectory(Path.Combine(w, "apk_unzipped"));
    var tar = Command(prompt, null, sysTar)!;
    var (code, output) = Run(tar, 60);
    Check("B.실행", "Unity APK: tar.exe(bsdtar) -xf <apk> -C apk_unzipped", code == 0, $"exit={code} {Tail(output)}");

    var dumpCmd = Command(prompt, ToolId.Il2CppDumper, "Il2CppDumper")!;
    var a = QuotedArgs(dumpCmd);   // [tool, libil2cpp.so, metadata, out]
    Check("B.경로", "Unity APK: 덤프 입력 경로 = 압축 해제 결과", File.Exists(a[1]) && File.Exists(a[2]), $"{File.Exists(a[1])}/{File.Exists(a[2])}");

    var (dcode, dout) = Run(dumpCmd, 60);
    Check("B.실행", "Unity APK: Il2CppDumper 인자 순서 (가짜 바이너리라 덤프 자체는 실패가 정상)",
        dout.Contains("Initializing metadata") && dout.Contains("Metadata Version: 31"), Tail(dout, 160));

    var cppCmd = Command(prompt, ToolId.Cpp2Il, "Cpp2IL")!;
    var (ccode, cout) = Run(cppCmd, 90);
    Check("B.실행", "Unity APK: Cpp2IL 옵션 파싱 통과 (가짜 바이너리라 이후 단계 실패는 정상)",
        cout.Contains("Using force options") && !cout.Contains("GetRuntimeOptionsFromCommandLine") && !cout.Contains("ERROR(S)"), FirstError(cout));

    // il2cpp_asm: 압축 해제한 libil2cpp.so(ARM64)를 dump.cs 오프셋으로 읽어 BL · ADRP+LDR/ADD 이름이 붙는지
    if (Has(ToolId.Il2CppAsm))
    {
        PutFakeDump(Path.Combine(w, "il2cpp_dump"));
        var asmCmd = Command(prompt, ToolId.Il2CppAsm, "il2cpp_asm")!.Replace("<클래스명>", "Fake");
        var (acode, aout) = Run(asmCmd, 60);
        var asmFile = QuotedArgs(asmCmd)[^1];
        var asm = File.Exists(asmFile) ? File.ReadAllText(asmFile) : "";
        Check("B.실행", "Unity APK: il2cpp_asm --class (ARM64) → bl · adrp+ldr · adrp+add 이름 주석",
            acode == 0 && asm.Contains("→ Fake$$Helper") && asm.Contains("[Fake_TypeInfo]") && asm.Contains("StringLiteral \"hello\""),
            $"exit={acode} {Tail(aout)}");
    }
    else Skip("B.실행", "Unity APK: il2cpp_asm", Missing(ToolId.Il2CppAsm));
}
else Skip("B.실행", "Unity APK: bsdtar / Il2CppDumper / Cpp2IL", Missing(ToolId.Il2CppDumper, ToolId.Cpp2Il));

// B4. Unity IL2CPP PC — Il2CppDumper / Cpp2IL 명령
if (Has(ToolId.Il2CppDumper, ToolId.Cpp2Il))
{
    var w = Path.Combine(work, "B4 il2cpp pc");
    var prompt = Prompt(TargetKind.UnityIl2Cpp, il2Exe, w);
    var dumpCmd = Command(prompt, ToolId.Il2CppDumper, "Il2CppDumper")!;
    var a = QuotedArgs(dumpCmd);
    Check("B.경로", "IL2CPP: GameAssembly.dll / global-metadata.dat 경로 존재", File.Exists(a[1]) && File.Exists(a[2]), $"{a[1]} | {a[2]}");
    var (dcode, dout) = Run(dumpCmd, 60);
    Check("B.실행", "IL2CPP: Il2CppDumper 인자 순서 (가짜 바이너리라 덤프 자체는 실패가 정상)",
        dout.Contains("Initializing metadata") && dout.Contains("Metadata Version: 29") && dout.Contains("Initializing il2cpp file"), Tail(dout, 160));

    var cppCmd = Command(prompt, ToolId.Cpp2Il, "Cpp2IL")!;
    var (ccode, cout) = Run(cppCmd, 90);
    Check("B.실행", "IL2CPP: Cpp2IL 옵션 파싱 통과 (가짜 바이너리라 이후 단계 실패는 정상)",
        !cout.Contains("GetRuntimeOptionsFromCommandLine") && !cout.Contains("ERROR(S)") && cout.Contains("MainWithArgs"), FirstError(cout));
}
else Skip("B.실행", "IL2CPP: Il2CppDumper / Cpp2IL", Missing(ToolId.Il2CppDumper, ToolId.Cpp2Il));

// B4-2. Unity IL2CPP PC — pe_slice 조각 PE (가짜 GameAssembly.dll = version.dll 복사본, script.json은 테스트가 만듦)
if (Has(ToolId.PeSlice))
{
    var w = Path.Combine(work, "B4 il2cpp slice");
    var prompt = Prompt(TargetKind.UnityIl2Cpp, il2Exe, w);
    var cmd = Command(prompt, ToolId.PeSlice, "pe_slice")!.Replace("<클래스명>", "Fake");
    var a = QuotedArgs(cmd);   // [0]=도구, [1]=GameAssembly.dll, [2]=script.json, [3]=조각 PE
    var script = new
    {
        ScriptMethod = new[] { new { Address = PeEntryRva(a[1]), Name = "Fake$$Run" } },
        ScriptString = Array.Empty<object>(), ScriptMetadata = Array.Empty<object>(), ScriptMetadataMethod = Array.Empty<object>()
    };
    Put(a[2], JsonSerializer.SerializeToUtf8Bytes(script));
    var (code, output) = Run(cmd, 60);
    var slice = File.Exists(a[3]) ? File.ReadAllBytes(a[3]) : [];
    Check("B.실행", "IL2CPP: pe_slice --class → 조각 PE 생성, export에 script.json 이름",
        code == 0 && slice.Length > 0x400 && slice[0] == 'M' && slice[1] == 'Z' && Encoding.ASCII.GetString(slice).Contains("Fake$$Run"),
        $"exit={code}, {slice.Length} bytes {Tail(output)}");
}
else Skip("B.실행", "IL2CPP: pe_slice", Missing(ToolId.PeSlice));

// B5. APP — asar extract
{
    var w = Path.Combine(work, "B5 electron");
    var cmd = Command(Prompt(TargetKind.App, fixtures[TargetKind.App], w), ToolId.Asar, "asar");
    if (cmd == null || !tools[ToolId.Asar].Found) Skip("B.실행", "APP: asar extract", "asar 미설치");
    else
    {
        var (code, output) = Run(cmd, 60);
        Check("B.실행", "APP: asar extract <resources\\app.asar> extracted", code == 0 && File.Exists(Path.Combine(w, "extracted", "main.js")), $"exit={code} {Tail(output)}");
    }
}

// B6. Unity APP (IPA) — 압축 해제 후 iOS 덤프 명령의 경로가 맞는지
if (Has(ToolId.Il2CppDumper))
{
    var w = Path.Combine(work, "B6 ipa");
    var prompt = Prompt(TargetKind.UnityApp, ipa, w);
    Directory.CreateDirectory(Path.Combine(w, "unpacked"));
    var (code, output) = Run(Command(prompt, null, sysTar)!, 60);
    var dumpCmd = Command(prompt, ToolId.Il2CppDumper, "Il2CppDumper")!;
    var a = QuotedArgs(dumpCmd);
    Check("B.경로", "Unity APP: IPA 압축 해제 후 UnityFramework / metadata 경로 존재", code == 0 && File.Exists(a[1]) && File.Exists(a[2]), $"{a[1]}");

    // 암호화 확인: inspect_macho(macOS 전용) 대신 il2cpp_asm --check-encryption이 같은 UnityFramework를 읽는지
    if (Has(ToolId.Il2CppAsm))
    {
        var encCmd = Command(prompt, ToolId.Il2CppAsm, "il2cpp_asm")!;
        var (ecode, eout) = Run(encCmd, 30);
        Check("B.실행", "Unity APP: il2cpp_asm --check-encryption <UnityFramework> → cryptid=0",
            encCmd.Contains("--check-encryption") && QuotedArgs(encCmd)[1] == a[1] && ecode == 0 && eout.Contains("cryptid=0"), $"exit={ecode} {Tail(eout)}");
    }
    else Skip("B.실행", "Unity APP: il2cpp_asm --check-encryption", Missing(ToolId.Il2CppAsm));
}
else Skip("B.실행", "Unity APP: IPA 압축 해제 경로", Missing(ToolId.Il2CppDumper));

// B7. APK — JADX / Apktool / uber-apk-signer (Java 필요). 가짜 APK라 디컴파일 자체는 실패가 정상이고, 인자 파싱만 확인
if (Has(ToolId.Java, ToolId.Jadx, ToolId.Apktool, ToolId.UberApkSigner))
{
    var w = Path.Combine(work, "B7 apk");
    var prompt = Prompt(TargetKind.Apk, plainApk, w);
    foreach (var (id, name) in new[] { (ToolId.Jadx, "jadx"), (ToolId.Apktool, "apktool"), (ToolId.UberApkSigner, "uber-apk-signer") })
    {
        var (c, o) = Run(Command(prompt, id, name)!, 180);
        var argsOk = !Regex.IsMatch(o, "unknown option|unrecognized option|usage:|is not recognized|JAVA_HOME|TIMEOUT", RegexOptions.IgnoreCase);
        Check("B.실행", $"APK: {name} 인자 파싱 (가짜 APK라 디컴파일 자체는 실패가 정상)", argsOk, Tail(o, 160));
    }
}
else
{
    Skip("B.실행", "APK: jadx -d / apktool d / uber-apk-signer", tools[ToolId.Java].Found
        ? Missing(ToolId.Jadx, ToolId.Apktool, ToolId.UberApkSigner)
        : "Java 미설치 — JDK 17+ 설치 후 JAVA_HOME 확인, 새 터미널에서 다시 실행");
}
Skip("B.실행", "APK/Unity APK: adb install · pm path · logcat", @"녹스·기기 연결이 필요해 자동 테스트하지 않음 (bat\check_android_emulator_env.bat로 확인)");

// ───────── C. ViewModel 흐름 ─────────
var vm = new MainViewModel();
await Until(() => !vm.IsCheckingEnvironment && vm.EnvironmentChecks.Count > 0, 60);

vm.TargetFilePath = il2Exe;   // 직접 입력과 같은 경로
await Until(() => vm.SelectedTargetCategory == "Unity IL2CPP" && vm.StatusMessage.Contains("판별 완료"), 20);
Check("C.VM", "경로 입력 → 자동 판별 Unity IL2CPP + 버튼 선택/🔎 표시",
    vm.SelectedTargetCategory == "Unity IL2CPP" && vm.UnityTargets[0].IsSelected && vm.UnityTargets[0].IsDetected, vm.DetectionSummary);
Check("C.VM", "작업 폴더 자동 이름 = <ReposRoot>\\IlGame-unity-il2cpp",
    vm.WorkDirPath == Path.Combine(MainViewModel.ReposRoot, "IlGame-unity-il2cpp"), vm.WorkDirPath);
Check("C.VM", "프롬프트에 판별된 GameAssembly 경로", vm.PromptText.Contains(Path.Combine(il2Root, "GameAssembly.dll")), "");

vm.UnityTargets[1].SelectCommand.Execute(null);   // Mono 버튼
Check("C.VM", "Mono 버튼 → 판별 결과 불일치 경고 + 폴더 접미사 변경",
    vm.ValidationWarning.Contains("자동 판별 결과는 [Unity IL2CPP]") && vm.WorkDirPath.EndsWith("-unity-mono"), vm.ValidationWarning);

vm.UnityTargets[2].SelectCommand.Execute(null);   // Unity APK 버튼
Check("C.VM", "Unity APK 버튼 + .exe → 확장자 경고", vm.ValidationWarning.Contains("'.exe' 파일이 맞지 않습니다"), vm.ValidationWarning);

var resumeDir = Path.Combine(work, "UnityIl2Cpp-resume");
vm.UnityTargets[0].SelectCommand.Execute(null);
vm.WorkDirPath = resumeDir;   // 사용자가 직접 입력
Check("C.VM", "작업 폴더 직접 입력 → 이어하기 프롬프트", vm.PromptText.Contains("**기존 작업에 이어서**") && vm.WorkspaceSummary.Contains("기존 작업 폴더"), vm.WorkspaceSummary);
vm.GeneralTargets[0].SelectCommand.Execute(null);  // EXE 버튼
Check("C.VM", "직접 고른 작업 폴더는 타겟을 바꿔도 유지", vm.WorkDirPath == resumeDir, vm.WorkDirPath);

vm.PromptText = "사용자가 직접 고친 프롬프트";
await vm.CheckEnvironmentAsync();
Check("C.VM", "환경 재점검이 사용자가 고친 프롬프트를 덮어쓰지 않음", vm.PromptText == "사용자가 직접 고친 프롬프트", "");
vm.RegeneratePromptManually();
Check("C.VM", "🔄 다시 생성은 덮어씀", vm.PromptText.StartsWith("# [EXE]"), "");

Check("C.VM", "기본값: 아카이빙·오프라인 보존 모드 OFF", !vm.IncludePreservationMode && !vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), "");
vm.IncludePreservationMode = true;
Check("C.VM", "보존 모드 토글 ON → 필수 목표·섹션 즉시 반영",
    vm.PromptText.Contains("+ 아카이빙·오프라인 보존 모드 요청") && vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), "");
vm.IncludePreservationMode = false;
Check("C.VM", "보존 모드 토글 OFF → 일반 프롬프트 복귀",
    !vm.PromptText.Contains("+ 아카이빙·오프라인 보존 모드 요청") && !vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), "");

if (alias != null)
{
    var vmAlias = new MainViewModel();
    vmAlias.TargetFilePath = alias;
    await Until(() => vmAlias.StatusMessage.Contains("판별 완료"), 20);
    Check("C.VM", "앱 실행 별칭 입력 → 대상 경로가 실제 exe로 바뀌고 오류 경고 없음",
        File.Exists(vmAlias.TargetFilePath) && !vmAlias.TargetFilePath.Equals(alias, StringComparison.OrdinalIgnoreCase) &&
        !vmAlias.ValidationWarning.Contains("판별 중 오류") && vmAlias.PromptText.Contains($"- 대상 파일: {vmAlias.TargetFilePath}"),
        $"{vmAlias.TargetFilePath} | {vmAlias.ValidationWarning}");
}

// 접미사가 다른 기존 폴더 재사용 (v1.3 폴더 / workspace.json 폴더) — ReposRoot에 임시 폴더를 만들고 정리
var unique = "ReaToolPromptTest" + Guid.NewGuid().ToString("N")[..6];
var legacyExeDir = Path.Combine(fx, unique);
var legacyExe = Path.Combine(legacyExeDir, unique + ".exe");
Copy(nativeExe, legacyExe);
Copy(nativeDll, Path.Combine(legacyExeDir, "GameAssembly.dll"));
Put(Path.Combine(legacyExeDir, unique + "_Data", "il2cpp_data", "Metadata", "global-metadata.dat"), Meta(29));
var legacyWork = Path.Combine(MainViewModel.ReposRoot, unique + "-windows");
var metaExe = Path.Combine(fx, "Libs", unique + "Lib.dll");
Copy(managedDll, metaExe);
var metaWork = Path.Combine(MainViewModel.ReposRoot, unique + "Lib-oldsuffix");
try
{
    Directory.CreateDirectory(legacyWork);
    File.WriteAllText(Path.Combine(legacyWork, "claude_prompt.md"), $"- 대상 바이너리: {legacyExe}\n");
    var vm2 = new MainViewModel();
    vm2.TargetFilePath = legacyExe;
    await Until(() => vm2.StatusMessage.Contains("판별 완료"), 20);
    Check("C.VM", "v1.3 폴더(<이름>-windows, claude_prompt.md) 재사용", vm2.WorkDirPath == legacyWork, vm2.WorkDirPath);

    WorkspaceInspector.SaveMetadata(metaWork, metaExe, TargetKind.Dll);
    vm2.TargetFilePath = metaExe;
    await Until(() => vm2.StatusMessage.Contains("판별 완료") && vm2.SelectedTargetCategory == "DLL", 20);
    Check("C.VM", ".reatool/workspace.json이 같은 대상을 가리키는 폴더 재사용", vm2.WorkDirPath == metaWork, vm2.WorkDirPath);
}
finally
{
    foreach (var d in new[] { legacyWork, metaWork }) if (Directory.Exists(d)) Directory.Delete(d, true);
}
Skip("C.VM", "작업 폴더 선택 시 이전 대상 복원", "폴더 선택 대화상자(UI) 필요 — 같은 로직(LoadMetadata)은 위 재사용 테스트로 확인");

// ───────── D. 내성 및 성능 최적화 검증 (Resilience & Bottlenecks) ─────────
{
    // 1. 파일 잠금 공유 위반 방지 검증 (타 프로세스가 쓰기 잠금 상태여도 판별 성공)
    var lockedExe = Path.Combine(fx, "LockedGame.exe");
    Copy(nativeExe, lockedExe);
    using (var lockStream = new FileStream(lockedExe, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
    {
        var detectResult = TargetDetector.Detect(lockedExe);
        Check("D.내성", "파일 잠금 상태(SafeOpenRead) 동시 접근 판별",
            detectResult.Kind == TargetKind.Exe && detectResult.Warnings.Count == 0,
            string.Join(" · ", detectResult.Evidence));
    }

    // 2. 대용량 PROGRESS.md 역방향 버퍼링 검증 (10만 바이트 / 2,000줄)
    var largeWork = Path.Combine(work, "LargeProgressWork");
    Directory.CreateDirectory(largeWork);
    var progressPath = Path.Combine(largeWork, "PROGRESS.md");
    var sbLines = new StringBuilder();
    for (int i = 1; i <= 2000; i++) sbLines.AppendLine($"[완료] {i}단계 — 메모 내용 {i}");
    File.WriteAllText(progressPath, sbLines.ToString());
    var largeWs = WorkspaceInspector.Inspect(largeWork, lockedExe);
    bool tailOk = largeWs.ProgressTail != null &&
                  largeWs.ProgressTail.Contains("2000단계") &&
                  largeWs.ProgressTail.Contains("1985단계") &&
                  !largeWs.ProgressTail.Contains("1000단계"); // 끝 20줄만 포함
    Check("D.내성", "대용량 PROGRESS.md 역방향 버퍼링 (끝 20줄 추출)", tailOk, $"tail 길이: {largeWs.ProgressTail?.Length ?? 0}");

    // 3. AgentApps 동적 실행 파일 해결 검증
    bool agentOk = AgentApps.Claude != null && AgentApps.Antigravity != null &&
                   AgentApps.Cursor != null && AgentApps.VSCode != null &&
                   AgentApps.All.Count >= 4;
    Check("D.내성", "에이전트 앱(Claude/Antigravity/Cursor/VSCode) 동적 후보 경로 설정", agentOk,
        $"Claude: {AgentApps.Claude?.ExecutablePath ?? "(없음)"} | Antigravity: {AgentApps.Antigravity?.ExecutablePath ?? "(없음)"} | Cursor: {AgentApps.Cursor?.ExecutablePath ?? "(없음)"}");

    // 4. Unreal Engine 게임 프로젝트 구조 및 UE4SS 모드 로더 감지 검증
    var ueRoot = Path.Combine(fx, "FakeUnrealGame");
    var ueEngine = Path.Combine(ueRoot, "Engine", "Binaries", "Win64");
    var ueBin = Path.Combine(ueRoot, "FakeGame", "Binaries", "Win64");
    var uePaks = Path.Combine(ueRoot, "FakeGame", "Content", "Paks");
    Directory.CreateDirectory(ueEngine);
    Directory.CreateDirectory(ueBin);
    Directory.CreateDirectory(uePaks);
    File.WriteAllText(Path.Combine(uePaks, "FakeGame-Windows.pak"), "PAK_DATA");
    File.WriteAllText(Path.Combine(uePaks, "FakeGame-Windows.utoc"), "UTOC_DATA"); // IoStore -> UE5
    var ueExe = Path.Combine(ueBin, "FakeGame-Win64-Shipping.exe");
    Copy(nativeExe, ueExe);
    File.WriteAllText(Path.Combine(ueBin, "ue4ss.dll"), "UE4SS_DLL");
    File.WriteAllText(Path.Combine(ueBin, "dwmapi.dll"), "PROXY_DLL");
    File.WriteAllText(Path.Combine(ueBin, "UE4SS-settings.ini"), "[Settings]");

    var ueDetect = TargetDetector.Detect(ueExe);
    bool ueOk = ueDetect.Kind == TargetKind.Exe &&
                ueDetect.Engine == "UnrealEngine" &&
                ueDetect.UnrealVersion == "UE5" &&
                ueDetect.ModLoaders.Any(m => m.Contains("UE4SS"));
    Check("D.내성", "Unreal Engine(UE5) 및 UE4SS 모드 로더 감지", ueOk,
        $"Engine: {ueDetect.Engine} ({ueDetect.UnrealVersion}), Loaders: {string.Join(", ", ueDetect.ModLoaders)}");

    // 5. Steam API 및 안티치트(Easy Anti-Cheat) 감지 검증
    File.WriteAllText(Path.Combine(ueBin, "steam_api64.dll"), "STEAM_API");
    File.WriteAllText(Path.Combine(ueBin, "steam_appid.txt"), "1234560");
    Directory.CreateDirectory(Path.Combine(ueBin, "EasyAntiCheat"));
    var steamDetect = TargetDetector.Detect(ueExe);
    bool steamOk = steamDetect.HasSteamApi &&
                   steamDetect.SteamAppId == "1234560" &&
                   steamDetect.AntiCheat == "EasyAntiCheat";
    Check("D.내성", "Steam API 런타임, AppID, Easy Anti-Cheat 감지", steamOk,
        $"Steam: {steamDetect.HasSteamApi} (ID: {steamDetect.SteamAppId}), AntiCheat: {steamDetect.AntiCheat}");

    // 6. WorkspaceInspector 산출물 인벤토리(Artifact Inventory) 스캔 검증
    var artWork = Path.Combine(work, "ArtifactTestWork");
    var dumpDir = Path.Combine(artWork, "il2cpp_dump");
    var slicesDir = Path.Combine(artWork, "slices");
    var docsDir = Path.Combine(artWork, "docs");
    Directory.CreateDirectory(dumpDir);
    Directory.CreateDirectory(slicesDir);
    Directory.CreateDirectory(docsDir);
    File.WriteAllText(Path.Combine(dumpDir, "dump.cs"), new string('A', 5000));
    File.WriteAllText(Path.Combine(dumpDir, "script.json"), new string('B', 3000));
    File.WriteAllText(Path.Combine(slicesDir, "PlayerController.dll"), "SLICE");
    File.WriteAllText(Path.Combine(slicesDir, "GameManager.dll"), "SLICE");
    File.WriteAllText(Path.Combine(docsDir, "analysis.md"), "# Analysis");

    var artifacts = WorkspaceInspector.ScanArtifacts(artWork);
    bool artOk = artifacts.HasIl2CppDump &&
                 artifacts.DumpCsSize != null &&
                 artifacts.Slices.Count == 2 &&
                 artifacts.Docs.Contains("analysis.md");
    Check("D.내성", "작업 폴더 산출물 인벤토리(Artifact Inventory) 스캔", artOk,
        $"dump.cs: {artifacts.DumpCsSize}, Slices: {string.Join(", ", artifacts.Slices)}, Docs: {string.Join(", ", artifacts.Docs)}");

    // 7. PromptBuilder에 언리얼 엔진 및 산출물 인벤토리 지침 주입 검증
    var promptCtx = new PromptContext(
        TargetCatalog.Get(TargetKind.Exe),
        ueExe,
        artWork,
        ueDetect,
        new WorkspaceState(true, ["il2cpp_dump\\", "slices\\", "docs\\"], 3, null, null, null, false, false, artifacts),
        ToolLocator.LocateAll());
    var generatedPrompt = PromptBuilder.Build(promptCtx);
    bool promptOk = generatedPrompt.Contains("Unreal Engine") &&
                    generatedPrompt.Contains("UE4SS") &&
                    generatedPrompt.Contains("📦 이미 확보된 핵심 산출물") &&
                    generatedPrompt.Contains("PlayerController.dll");
    Check("D.내성", "PromptBuilder 언리얼 엔진 지침 및 산출물 인벤토리 프롬프트 주입", promptOk,
        $"언리얼/산출물 키워드 포함 확인 (길이: {generatedPrompt.Length}자)");

    // 8. MainViewModel 버전 표기 어셈블리 동기화 검증
    Check("D.내성", "MainViewModel AppVersion/Title 어셈블리 버전 동기화",
        vm.AppVersion == "v1.6.0" && vm.Title.Contains("v1.6.0"),
        $"AppVersion={vm.AppVersion}, Title={vm.Title}");

    // 9. Win32 창 검색 빈/미존재 키워드 안전성 및 EnvironmentChecker 예외 방어
    var missingHwnd = WindowsAutomation.FindOpenWindow("__nonexistent_rea_proc__", "__nonexistent_rea_title__");
    Check("D.내성", "WindowsAutomation 미존재 창 검색 시 IntPtr.Zero 반환",
        missingHwnd == IntPtr.Zero,
        $"hwnd={missingHwnd}");

    // 10. 다수 엔트리 ZIP(1,500개) 1-pass 판별 및 ArrayPool Unity 버전 파싱 검증
    var manyEntries = Enumerable.Range(0, 1500)
        .Select(i => ($"assets/data/chunk_{i:D4}.bin", new byte[] { 1 }))
        .Concat([
            ("classes.dex", new byte[] { 1 }),
            ("lib/arm64-v8a/libil2cpp.so", ArmElf()),
            ("assets/bin/Data/Managed/Metadata/global-metadata.dat", Meta(31)),
            ("assets/bin/Data/globalgamemanagers", ggm)
        ])
        .ToArray();
    var bigApk = Zip(Path.Combine(fx, "many_entries_unity.apk"), manyEntries);
    var bigDetect = TargetDetector.Detect(bigApk);
    Check("D.내성", "다수 엔트리 APK(1,500+) 1-pass 판별 및 Unity 버전 파싱",
        bigDetect.Kind == TargetKind.UnityApk && bigDetect.UnityVersion == "2022.3.10f1" && bigDetect.MetadataVersion == 31,
        $"Kind={bigDetect.Kind}, Unity={bigDetect.UnityVersion}, Meta={bigDetect.MetadataVersion}");

    // 11. PromptBuilder 불완전한 Tools 딕셔너리 방어 및 WorkspaceInspector 깨진 JSON 내성 검증
    var emptyToolsCtx = new PromptContext(
        TargetCatalog.Get(TargetKind.UnityIl2Cpp),
        il2Exe,
        artWork,
        null,
        WorkspaceState.Missing,
        new Dictionary<ToolId, ToolLocation>());
    var fallbackPrompt = PromptBuilder.Build(emptyToolsCtx);
    var corruptWork = Path.Combine(work, "CorruptMetaWork");
    Directory.CreateDirectory(Path.Combine(corruptWork, WorkspaceInspector.MetaDirName));
    File.WriteAllText(Path.Combine(corruptWork, WorkspaceInspector.MetaDirName, "workspace.json"), "{broken json");
    File.WriteAllText(Path.Combine(corruptWork, "PROGRESS.md"), "");
    var corruptWs = WorkspaceInspector.Inspect(corruptWork, il2Exe);
    Check("D.내성", "PromptBuilder 빈 도구 맵 방어 및 WorkspaceInspector 깨진 JSON 내성",
        fallbackPrompt.Contains("도구 정보를 찾을 수 없음") && corruptWs.Metadata == null && corruptWs.ProgressTail == null,
        $"promptLen={fallbackPrompt.Length}");
}

// ───────── 결과 ─────────
var report = new StringBuilder();
report.AppendLine("| 영역 | 항목 | 결과 | 비고 |");
report.AppendLine("|---|---|---|---|");
foreach (var r in results)
    report.AppendLine($"| {r.Area} | {r.Name} | {(r.Status == "PASS" ? "✅" : r.Status == "FAIL" ? "❌" : "⏭️")} {r.Status} | {r.Detail.Replace("|", "/").Replace("\n", " ")} |");
File.WriteAllText(Path.Combine(outDir, "report.md"), report.ToString());

foreach (var r in results.Where(r => r.Status != "PASS" || r.Area != "A.생성"))
    Console.WriteLine($"[{r.Status}] {r.Area} | {r.Name} | {(r.Detail.Length > 220 ? r.Detail[..220] + "…" : r.Detail)}");
Console.WriteLine($"\n상세 결과 · 샘플 프롬프트: {outDir}");
Console.WriteLine($"TOTAL: {results.Count(r => r.Status == "PASS")} pass, {results.Count(r => r.Status == "FAIL")} fail, {results.Count(r => r.Status == "SKIP")} skip");
return results.Any(r => r.Status == "FAIL") ? 1 : 0;

// ───────── helpers ─────────
static (int Code, string Output) Run(string commandLine, int timeoutSec)
{
    var psi = new ProcessStartInfo("cmd.exe", $"/d /s /c \"{commandLine}\"")
    {
        RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
        UseShellExecute = false, CreateNoWindow = true
    };
    psi.Environment["NO_COLOR"] = "1";
    using var p = Process.Start(psi)!;
    p.StandardInput.Close();
    var o = p.StandardOutput.ReadToEndAsync();
    var e = p.StandardError.ReadToEndAsync();
    if (!p.WaitForExit(timeoutSec * 1000)) { p.Kill(true); return (-1, "TIMEOUT " + o.Result + e.Result); }
    return (p.ExitCode, o.Result + e.Result);
}

static int PeEntryRva(string path)
{
    var b = File.ReadAllBytes(path);
    return BitConverter.ToInt32(b, BitConverter.ToInt32(b, 0x3C) + 24 + 16);   // OptionalHeader.AddressOfEntryPoint
}

static string FirstError(string s) =>
    s.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("Exception") || l.StartsWith("[Error]") || l.StartsWith("ERROR")) ?? "(오류 없음)";

static string Tail(string s, int n = 120)
{
    s = Regex.Replace(s, @"\s+", " ").Trim();
    return s.Length > n ? "…" + s[^n..] : s;
}

static async Task Until(Func<bool> cond, int timeoutSec)
{
    var end = DateTime.Now.AddSeconds(timeoutSec);
    while (!cond() && DateTime.Now < end) await Task.Delay(100);
}
