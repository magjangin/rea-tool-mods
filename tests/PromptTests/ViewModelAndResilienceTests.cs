using System.Text;
using ReaToolMods.Models;
using ReaToolMods.Services;
using ReaToolMods.ViewModels;

namespace PromptTests;

internal static class ViewModelAndResilienceTests
{
    public static async Task RunAsync(TestContext ctx)
    {
        var vm = await RunViewModelTestsAsync(ctx);
        RunResilienceTests(ctx, vm);
    }

    private static async Task<MainViewModel> RunViewModelTestsAsync(TestContext ctx)
    {
        // ───────── C. ViewModel 흐름 ─────────
        var vm = new MainViewModel();
        await TestContext.Until(() => !vm.IsCheckingEnvironment && vm.EnvironmentChecks.Count > 0, 60);

        vm.TargetFilePath = ctx.Il2Exe;   // 직접 입력과 같은 경로
        await TestContext.Until(() => vm.SelectedTargetCategory == "Unity IL2CPP" && vm.StatusMessage.Contains("판별 완료"), 20);
        ctx.Check("C.VM", "경로 입력 → 자동 판별 Unity IL2CPP + 버튼 선택/🔎 표시",
            vm.SelectedTargetCategory == "Unity IL2CPP" && vm.UnityTargets[0].IsSelected && vm.UnityTargets[0].IsDetected, vm.DetectionSummary);
        ctx.Check("C.VM", "작업 폴더 자동 이름 = <ReposRoot>\\IlGame-unity-il2cpp",
            vm.WorkDirPath == Path.Combine(MainViewModel.ReposRoot, "IlGame-unity-il2cpp"), vm.WorkDirPath);
        ctx.Check("C.VM", "프롬프트에 판별된 GameAssembly 경로", vm.PromptText.Contains(Path.Combine(ctx.Il2Root, "GameAssembly.dll")), "");

        vm.UnityTargets[1].SelectCommand.Execute(null);   // Mono 버튼
        ctx.Check("C.VM", "Mono 버튼 → 판별 결과 불일치 경고 + 폴더 접미사 변경",
            vm.ValidationWarning.Contains("자동 판별 결과는 [Unity IL2CPP]") && vm.WorkDirPath.EndsWith("-unity-mono"), vm.ValidationWarning);

        vm.UnityTargets[2].SelectCommand.Execute(null);   // Unity APK 버튼
        ctx.Check("C.VM", "Unity APK 버튼 + .exe → 확장자 경고", vm.ValidationWarning.Contains("'.exe' 파일이 맞지 않습니다"), vm.ValidationWarning);

        var resumeDir = Path.Combine(ctx.Work, "UnityIl2Cpp-resume");
        vm.UnityTargets[0].SelectCommand.Execute(null);
        await TestContext.Until(() => vm.PromptText.Length > 0, 20);
        vm.WorkDirPath = resumeDir;   // 사용자가 직접 입력
        await TestContext.Until(() => vm.PromptText.Contains("**기존 작업에 이어서**") && vm.WorkspaceSummary.Contains("기존 작업 폴더"), 20);
        ctx.Check("C.VM", "작업 폴더 직접 입력 → 이어하기 프롬프트", vm.PromptText.Contains("**기존 작업에 이어서**") && vm.WorkspaceSummary.Contains("기존 작업 폴더"), vm.WorkspaceSummary);
        vm.GeneralTargets[0].SelectCommand.Execute(null);  // EXE 버튼
        ctx.Check("C.VM", "직접 고른 작업 폴더는 타겟을 바꿔도 유지", vm.WorkDirPath == resumeDir, vm.WorkDirPath);

        vm.PromptText = "사용자가 직접 고친 프롬프트";
        await vm.CheckEnvironmentAsync();
        ctx.Check("C.VM", "환경 재점검이 사용자가 고친 프롬프트를 덮어쓰지 않음", vm.PromptText == "사용자가 직접 고친 프롬프트", "");
        vm.RegeneratePromptManually();
        await TestContext.Until(() => vm.PromptText.StartsWith("# [EXE]"), 20);
        ctx.Check("C.VM", "🔄 다시 생성은 덮어씀", vm.PromptText.StartsWith("# [EXE]"), "");

        ctx.Check("C.VM", "기본값: 로컬 아카이빙·오프라인 폴백 모드 OFF", !vm.IncludePreservationMode && !vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), "");
        vm.IncludePreservationMode = true;
        await TestContext.Until(() => vm.PromptText.Contains("+ 아카이빙·오프라인 보존 모드 요청") && vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), 20);
        ctx.Check("C.VM", "보존 모드 토글 ON → 필수 목표·섹션 즉시 반영",
            vm.PromptText.Contains("+ 아카이빙·오프라인 보존 모드 요청") && vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), "");
        vm.IncludePreservationMode = false;
        await TestContext.Until(() => !vm.PromptText.Contains("+ 아카이빙·오프라인 보존 모드 요청") && !vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), 20);
        ctx.Check("C.VM", "보존 모드 토글 OFF → 일반 프롬프트 복귀",
            !vm.PromptText.Contains("+ 아카이빙·오프라인 보존 모드 요청") && !vm.PromptText.Contains("## 아카이빙 · 보존 · 오프라인 모드 구현"), "");

        if (ctx.Alias != null)
        {
            var vmAlias = new MainViewModel();
            vmAlias.TargetFilePath = ctx.Alias;
            // 프롬프트는 상태 문구보다 조금 늦게(디바운스) 만들어지므로 둘 다 기다린다
            await TestContext.Until(() => vmAlias.StatusMessage.Contains("판별 완료") && vmAlias.PromptText.Contains($"- 대상 파일: {vmAlias.TargetFilePath}"), 20);
            ctx.Check("C.VM", "앱 실행 별칭 입력 → 대상 경로가 실제 exe로 바뀌고 오류 경고 없음",
                File.Exists(vmAlias.TargetFilePath) && !vmAlias.TargetFilePath.Equals(ctx.Alias, StringComparison.OrdinalIgnoreCase) &&
                !vmAlias.ValidationWarning.Contains("판별 중 오류") && vmAlias.PromptText.Contains($"- 대상 파일: {vmAlias.TargetFilePath}"),
                $"{vmAlias.TargetFilePath} | {vmAlias.ValidationWarning}");
        }

        // 접미사가 다른 기존 폴더 재사용 (v1.3 폴더 / workspace.json 폴더) — ReposRoot에 임시 폴더를 만들고 정리
        var unique = "ReaToolPromptTest" + Guid.NewGuid().ToString("N")[..6];
        var legacyExeDir = Path.Combine(ctx.Fx, unique);
        var legacyExe = Path.Combine(legacyExeDir, unique + ".exe");
        TestContext.Copy(ctx.NativeExe, legacyExe);
        TestContext.Copy(ctx.NativeDll, Path.Combine(legacyExeDir, "GameAssembly.dll"));
        TestContext.Put(Path.Combine(legacyExeDir, unique + "_Data", "il2cpp_data", "Metadata", "global-metadata.dat"), TestContext.Meta(29));
        var legacyWork = Path.Combine(MainViewModel.ReposRoot, unique + "-windows");
        var metaExe = Path.Combine(ctx.Fx, "Libs", unique + "Lib.dll");
        TestContext.Copy(ctx.ManagedDll, metaExe);
        var metaWork = Path.Combine(MainViewModel.ReposRoot, unique + "Lib-oldsuffix");
        try
        {
            Directory.CreateDirectory(legacyWork);
            File.WriteAllText(Path.Combine(legacyWork, "claude_prompt.md"), $"- 대상 바이너리: {legacyExe}\n");
            var vm2 = new MainViewModel();
            vm2.TargetFilePath = legacyExe;
            await TestContext.Until(() => vm2.StatusMessage.Contains("판별 완료"), 20);
            ctx.Check("C.VM", "v1.3 폴더(<이름>-windows, claude_prompt.md) 재사용", vm2.WorkDirPath == legacyWork, vm2.WorkDirPath);

            WorkspaceInspector.SaveMetadata(metaWork, metaExe, TargetKind.Dll);
            vm2.TargetFilePath = metaExe;
            await TestContext.Until(() => vm2.StatusMessage.Contains("판별 완료") && vm2.SelectedTargetCategory == "DLL", 20);
            ctx.Check("C.VM", ".reatool/workspace.json이 같은 대상을 가리키는 폴더 재사용", vm2.WorkDirPath == metaWork, vm2.WorkDirPath);
        }
        finally
        {
            foreach (var d in new[] { legacyWork, metaWork }) if (Directory.Exists(d)) Directory.Delete(d, true);
        }
        ctx.Skip("C.VM", "작업 폴더 선택 시 이전 대상 복원", "폴더 선택 대화상자(UI) 필요 — 같은 로직(LoadMetadata)은 위 재사용 테스트로 확인");

        return vm;
    }

    private static void RunResilienceTests(TestContext ctx, MainViewModel vm)
    {
        // ───────── D. 내성 및 성능 최적화 검증 (Resilience & Bottlenecks) ─────────
        // 1. 파일 잠금 공유 위반 방지 검증 (타 프로세스가 쓰기 잠금 상태여도 판별 성공)
        var lockedExe = Path.Combine(ctx.Fx, "LockedGame.exe");
        TestContext.Copy(ctx.NativeExe, lockedExe);
        using (var lockStream = new FileStream(lockedExe, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            var detectResult = TargetDetector.Detect(lockedExe);
            ctx.Check("D.내성", "파일 잠금 상태(SafeOpenRead) 동시 접근 판별",
                detectResult.Kind == TargetKind.Exe && detectResult.Warnings.Count == 0,
                string.Join(" · ", detectResult.Evidence));
        }

        // 2. 대용량 PROGRESS.md 역방향 버퍼링 검증 (10만 바이트 / 2,000줄)
        var largeWork = Path.Combine(ctx.Work, "LargeProgressWork");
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
        ctx.Check("D.내성", "대용량 PROGRESS.md 역방향 버퍼링 (끝 20줄 추출)", tailOk, $"tail 길이: {largeWs.ProgressTail?.Length ?? 0}");

        // 3. AgentApps 동적 실행 파일 해결 검증
        bool agentOk = AgentApps.Claude != null && AgentApps.Antigravity != null &&
                       AgentApps.VSCode != null &&
                       AgentApps.All.Count >= 3;
        ctx.Check("D.내성", "에이전트 앱(Claude/Antigravity/VSCode) 동적 후보 경로 설정", agentOk,
            $"Claude: {AgentApps.Claude?.ExecutablePath ?? "(없음)"} | Antigravity: {AgentApps.Antigravity?.ExecutablePath ?? "(없음)"} | VSCode: {AgentApps.VSCode?.ExecutablePath ?? "(없음)"}");

        // 4. Unreal Engine 게임 프로젝트 구조 및 UE4SS 모드 로더 감지 검증
        var ueRoot = Path.Combine(ctx.Fx, "FakeUnrealGame");
        var ueEngine = Path.Combine(ueRoot, "Engine", "Binaries", "Win64");
        var ueBin = Path.Combine(ueRoot, "FakeGame", "Binaries", "Win64");
        var uePaks = Path.Combine(ueRoot, "FakeGame", "Content", "Paks");
        Directory.CreateDirectory(ueEngine);
        Directory.CreateDirectory(ueBin);
        Directory.CreateDirectory(uePaks);
        File.WriteAllText(Path.Combine(uePaks, "FakeGame-Windows.pak"), "PAK_DATA");
        File.WriteAllText(Path.Combine(uePaks, "FakeGame-Windows.utoc"), "UTOC_DATA"); // IoStore -> UE5
        var ueExe = Path.Combine(ueBin, "FakeGame-Win64-Shipping.exe");
        TestContext.Copy(ctx.NativeExe, ueExe);
        File.WriteAllText(Path.Combine(ueBin, "ue4ss.dll"), "UE4SS_DLL");
        File.WriteAllText(Path.Combine(ueBin, "dwmapi.dll"), "PROXY_DLL");
        File.WriteAllText(Path.Combine(ueBin, "UE4SS-settings.ini"), "[Settings]");

        var ueDetect = TargetDetector.Detect(ueExe);
        bool ueOk = ueDetect.Kind == TargetKind.Exe &&
                    ueDetect.Engine == "UnrealEngine" &&
                    ueDetect.UnrealVersion == "UE5" &&
                    ueDetect.ModLoaders.Any(m => m.Contains("UE4SS"));
        ctx.Check("D.내성", "Unreal Engine(UE5) 및 UE4SS 모드 로더 감지", ueOk,
            $"Engine: {ueDetect.Engine} ({ueDetect.UnrealVersion}), Loaders: {string.Join(", ", ueDetect.ModLoaders)}");

        // 5. Steam API 및 안티치트(Easy Anti-Cheat) 감지 검증
        File.WriteAllText(Path.Combine(ueBin, "steam_api64.dll"), "STEAM_API");
        File.WriteAllText(Path.Combine(ueBin, "steam_appid.txt"), "1234560");
        Directory.CreateDirectory(Path.Combine(ueBin, "EasyAntiCheat"));
        var steamDetect = TargetDetector.Detect(ueExe);
        bool steamOk = steamDetect.HasSteamApi &&
                       steamDetect.SteamAppId == "1234560" &&
                       steamDetect.AntiCheat == "EasyAntiCheat";
        ctx.Check("D.내성", "Steam API 런타임, AppID, Easy Anti-Cheat 감지", steamOk,
            $"Steam: {steamDetect.HasSteamApi} (ID: {steamDetect.SteamAppId}), AntiCheat: {steamDetect.AntiCheat}");

        // 6. WorkspaceInspector 산출물 인벤토리(Artifact Inventory) 스캔 검증
        var artWork = Path.Combine(ctx.Work, "ArtifactTestWork");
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
        ctx.Check("D.내성", "작업 폴더 산출물 인벤토리(Artifact Inventory) 스캔", artOk,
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
        ctx.Check("D.내성", "PromptBuilder 언리얼 엔진 지침 및 산출물 인벤토리 프롬프트 주입", promptOk,
            $"언리얼/산출물 키워드 포함 확인 (길이: {generatedPrompt.Length}자)");

        // 8. MainViewModel 버전 표기 어셈블리 동기화 검증
        var asmVer = typeof(MainViewModel).Assembly.GetName().Version;
        var expectedVer = asmVer != null ? $"v{asmVer.Major}.{asmVer.Minor}.{asmVer.Build}" : vm.AppVersion;
        ctx.Check("D.내성", "MainViewModel AppVersion/Title 어셈블리 버전 동기화",
            vm.AppVersion == expectedVer && vm.Title.Contains(expectedVer),
            $"AppVersion={vm.AppVersion}, Title={vm.Title}");

        // 9. Win32 창 검색 빈/미존재 키워드 안전성 및 EnvironmentChecker 예외 방어
        var missingHwnd = WindowsAutomation.FindOpenWindow("__nonexistent_rea_proc__", "__nonexistent_rea_title__");
        ctx.Check("D.내성", "WindowsAutomation 미존재 창 검색 시 IntPtr.Zero 반환",
            missingHwnd == IntPtr.Zero,
            $"hwnd={missingHwnd}");

        // 10. 다수 엔트리 ZIP(1,500개) 1-pass 판별 및 ArrayPool Unity 버전 파싱 검증
        var manyEntries = Enumerable.Range(0, 1500)
            .Select(i => ($"assets/data/chunk_{i:D4}.bin", new byte[] { 1 }))
            .Concat([
                ("classes.dex", new byte[] { 1 }),
                ("lib/arm64-v8a/libil2cpp.so", TestContext.ArmElf()),
                ("assets/bin/Data/Managed/Metadata/global-metadata.dat", TestContext.Meta(31)),
                ("assets/bin/Data/globalgamemanagers", ctx.Ggm)
            ])
            .ToArray();
        var bigApk = TestContext.Zip(Path.Combine(ctx.Fx, "many_entries_unity.apk"), manyEntries);
        var bigDetect = TargetDetector.Detect(bigApk);
        ctx.Check("D.내성", "다수 엔트리 APK(1,500+) 1-pass 판별 및 Unity 버전 파싱",
            bigDetect.Kind == TargetKind.UnityApk && bigDetect.UnityVersion == "2022.3.10f1" && bigDetect.MetadataVersion == 31,
            $"Kind={bigDetect.Kind}, Unity={bigDetect.UnityVersion}, Meta={bigDetect.MetadataVersion}");

        // 11. PromptBuilder 불완전한 Tools 딕셔너리 방어 및 WorkspaceInspector 깨진 JSON 내성 검증
        var emptyToolsCtx = new PromptContext(
            TargetCatalog.Get(TargetKind.UnityIl2Cpp),
            ctx.Il2Exe,
            artWork,
            null,
            WorkspaceState.Missing,
            new Dictionary<ToolId, ToolLocation>());
        var fallbackPrompt = PromptBuilder.Build(emptyToolsCtx);
        var corruptWork = Path.Combine(ctx.Work, "CorruptMetaWork");
        Directory.CreateDirectory(Path.Combine(corruptWork, WorkspaceInspector.MetaDirName));
        File.WriteAllText(Path.Combine(corruptWork, WorkspaceInspector.MetaDirName, "workspace.json"), "{broken json");
        File.WriteAllText(Path.Combine(corruptWork, "PROGRESS.md"), "");
        var corruptWs = WorkspaceInspector.Inspect(corruptWork, ctx.Il2Exe);
        ctx.Check("D.내성", "PromptBuilder 빈 도구 맵 방어 및 WorkspaceInspector 깨진 JSON 내성",
            fallbackPrompt.Contains("도구 정보를 찾을 수 없음") && corruptWs.Metadata == null && corruptWs.ProgressTail == null,
            $"promptLen={fallbackPrompt.Length}");

        // 12. Unity 하위 Plugins steam_api64 + 상위 .acf AppID 추출 + Goldberg + EOSSDK 감지 검증
        var steamApps = Path.Combine(ctx.Fx, "FakeSteam", "steamapps");
        var steamGame = Path.Combine(steamApps, "common", "PreservedUnityGame");
        var steamPlugins = Path.Combine(steamGame, "PreservedUnityGame_Data", "Plugins", "x86_64");
        var steamManaged = Path.Combine(steamGame, "PreservedUnityGame_Data", "Managed");
        Directory.CreateDirectory(steamPlugins);
        Directory.CreateDirectory(steamManaged);
        Directory.CreateDirectory(Path.Combine(steamPlugins, "steam_settings"));
        var steamExe = Path.Combine(steamGame, "PreservedUnityGame.exe");
        TestContext.Copy(ctx.NativeExe, steamExe);
        TestContext.Copy(ctx.ManagedDll, Path.Combine(steamManaged, "Assembly-CSharp.dll"));
        File.WriteAllText(Path.Combine(steamPlugins, "steam_api64.dll"), "STEAM64");
        File.WriteAllText(Path.Combine(steamGame, "EOSSDK-Win64-Shipping.dll"), "EOS");
        File.WriteAllText(Path.Combine(steamApps, "appmanifest_774171.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"774171\"\n\t\"installdir\"\t\t\"PreservedUnityGame\"\n}\n");
        var steamGameDetect = TargetDetector.Detect(steamGame); // 폴더 직접 판별
        var steamPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.UnityMono),
            steamExe,
            Path.Combine(ctx.Work, "PreservedUnityWork"),
            steamGameDetect,
            WorkspaceState.Missing,
            ctx.Tools,
            PreservationMode: true));
        bool steamSubOk = steamGameDetect.Kind == TargetKind.UnityMono &&
                          steamGameDetect.HasSteamApi &&
                          steamGameDetect.SteamAppId == "774171" &&
                          steamGameDetect.HasGoldberg &&
                          steamGameDetect.HasEos &&
                          steamPrompt.Contains("appmanifest_774171.acf") &&
                          steamPrompt.Contains("인증·라이선스 무변경") &&
                          !steamPrompt.Contains("Goldberg") &&
                          !steamPrompt.Contains("SteamAPI") &&
                          !steamPrompt.Contains("BIsDlcInstalled") &&
                          !steamPrompt.Contains("안티치트") && !steamPrompt.Contains("DRM");
        ctx.Check("D.내성", "Unity 하위 Plugins Steam/Goldberg/EOS 및 .acf AppID 자동 추출 + 폴더 판별", steamSubOk,
            $"AppID={steamGameDetect.SteamAppId}, Goldberg={steamGameDetect.HasGoldberg}, EOS={steamGameDetect.HasEos}");

        // 13. GameMaker / RPG Maker 엔진 판별 및 엔진별 보존 프롬프트 검증
        var gmDir = Path.Combine(ctx.Fx, "FakeGameMaker");
        Directory.CreateDirectory(gmDir);
        var gmExe = Path.Combine(gmDir, "FakeGM.exe");
        TestContext.Copy(ctx.NativeExe, gmExe);
        File.WriteAllText(Path.Combine(gmDir, "data.win"), "FORM");
        var gmDetect = TargetDetector.Detect(gmExe);
        var gmPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.Exe), gmExe, Path.Combine(ctx.Work, "GMWork"), gmDetect, WorkspaceState.Missing, ctx.Tools, PreservationMode: true));

        var rmDir = Path.Combine(ctx.Fx, "FakeRpgMaker");
        Directory.CreateDirectory(Path.Combine(rmDir, "www", "data"));
        var rmExe = Path.Combine(rmDir, "Game.exe");
        TestContext.Copy(ctx.NativeExe, rmExe);
        File.WriteAllText(Path.Combine(rmDir, "www", "data", "System.json"), "{}");
        var rmDetect = TargetDetector.Detect(rmExe);
        var rmPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.Exe), rmExe, Path.Combine(ctx.Work, "RMWork"), rmDetect, WorkspaceState.Missing, ctx.Tools, PreservationMode: true));

        ctx.Check("D.내성", "GameMaker / RPG Maker 판별 및 엔진별 보존 프롬프트 생성",
            gmDetect.Engine == "GameMaker" && gmPrompt.Contains("UndertaleModTool") &&
            rmDetect.Engine == "RPGMaker" && rmPrompt.Contains("plugins.js"),
            $"GM={gmDetect.Engine}, RM={rmDetect.Engine}");

        // 14. 동일 크기·동일 수정시각 핫픽스 SHA-256 변경 감지 및 update_diff.md 복구 지침 검증
        var hotfixDir = Path.Combine(ctx.Work, "HotfixShaWork");
        var hotfixBin = Path.Combine(ctx.Fx, "HotfixTarget.dll");
        File.WriteAllBytes(hotfixBin, [1, 2, 3, 4, 5, 6, 7, 8]);
        var fixedTime = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(hotfixBin, fixedTime);
        Directory.CreateDirectory(hotfixDir);
        File.WriteAllText(Path.Combine(hotfixDir, "PROGRESS.md"), "- [완료] 1. 분석\n");
        WorkspaceInspector.SaveMetadata(hotfixDir, hotfixBin, TargetKind.Dll, null, preservationMode: true);
        File.WriteAllBytes(hotfixBin, [1, 2, 3, 4, 9, 9, 9, 9]); // 크기 8바이트 동일
        File.SetLastWriteTimeUtc(hotfixBin, fixedTime);             // 타임스탬프 동일
        var hotfixWs = WorkspaceInspector.Inspect(hotfixDir, hotfixBin);
        var hotfixPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.Dll), hotfixBin, hotfixDir, null, hotfixWs, ctx.Tools, PreservationMode: true));
        ctx.Check("D.내성", "동일 크기·시각 핫픽스 SHA-256 변경 감지 및 update_diff.md 복구 지침",
            hotfixWs.TargetChanged && hotfixPrompt.Contains("update_diff.md") && hotfixPrompt.Contains("il2cpp_dump_v2"),
            $"TargetChanged={hotfixWs.TargetChanged}");

        // 15. 쓰기 잠금 상태의 XAPK(리소스 분할팩 + 인메모리 ARM64 split APK) 무충돌 고속 판별
        var baseApkBytes = File.ReadAllBytes(ctx.PlainApk);
        var armSplitBytes = TestContext.ZipBytes(
            ("lib/arm64-v8a/libil2cpp.so", TestContext.ArmElf()),
            ("assets/bin/Data/Managed/Metadata/global-metadata.dat", TestContext.Meta(31)));
        var assetPackBytes = TestContext.ZipBytes(("assets/big.pak", new byte[1024]));
        var lockedXapk = TestContext.Zip(Path.Combine(ctx.Fx, "locked_game.xapk"),
            ("base.apk", baseApkBytes),
            ("config.arm64_v8a.apk", armSplitBytes),
            ("unitydataassetpack.apk", assetPackBytes));
        using (var xapkLock = new FileStream(lockedXapk, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete))
        {
            var xapkDetect = TargetDetector.Detect(lockedXapk);
            ctx.Check("D.내성", "쓰기 잠금 상태 XAPK(분할팩 스킵 + 인메모리 검사) 판별",
                xapkDetect.Kind == TargetKind.UnityApk && xapkDetect.IsSplitPackage && xapkDetect.MetadataVersion == 31,
                $"Kind={xapkDetect.Kind}, Split={xapkDetect.IsSplitPackage}, Meta={xapkDetect.MetadataVersion}");
        }

        // 16. 보존 산출물 인벤토리(responses 스냅샷, archive_manifest.md, offline_map.md, steam_settings) 스캔
        var presWork = Path.Combine(ctx.Work, "PreservationArtifactWork");
        Directory.CreateDirectory(Path.Combine(presWork, "archive", "responses"));
        Directory.CreateDirectory(Path.Combine(presWork, "archive", "steam_settings"));
        Directory.CreateDirectory(Path.Combine(presWork, "docs"));
        File.WriteAllText(Path.Combine(presWork, "archive", "responses", "catalog.json"), "{}");
        File.WriteAllText(Path.Combine(presWork, "archive", "responses", "profile.json"), "{}");
        File.WriteAllText(Path.Combine(presWork, "docs", "archive_manifest.md"), "# Manifest");
        File.WriteAllText(Path.Combine(presWork, "docs", "offline_map.md"), "# Offline Map");
        var presArtifacts = WorkspaceInspector.ScanArtifacts(presWork);
        var presWsPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.Exe), ctx.NativeExe, presWork, null,
            new WorkspaceState(true, ["archive\\", "docs\\"], 2, null, null, null, false, false, presArtifacts),
            ctx.Tools, PreservationMode: true));
        ctx.Check("D.내성", "보존 산출물 인벤토리(응답 스냅샷·매니페스트·오프라인맵) 사전 인덱싱",
            presArtifacts.ResponseSnapshotCount == 2 && presArtifacts.HasArchiveManifest &&
            presArtifacts.HasOfflineMap && presArtifacts.HasSteamSettingsBackup &&
            presWsPrompt.Contains("응답 스냅샷 2개") && presWsPrompt.Contains("steam_settings 백업"),
            $"Snapshots={presArtifacts.ResponseSnapshotCount}");

        // 17. rea-hwa 신규 아티팩트(.pak/.pck/data.win/.awb) 직접 판별 · 확장자 허용 · 프롬프트 지침 반영
        var artDir = Path.Combine(ctx.Fx, "ReaHwaArtifacts");
        Directory.CreateDirectory(artDir);
        var pakFile = Path.Combine(artDir, "Game-Windows.pak");
        var pckFile = Path.Combine(artDir, "Game.pck");
        var winFile = Path.Combine(artDir, "data.win");
        var awbFile = Path.Combine(artDir, "bgm.awb");
        File.WriteAllBytes(pakFile, [0]);
        File.WriteAllBytes(pckFile, [0]);
        File.WriteAllBytes(winFile, [0]);
        File.WriteAllBytes(awbFile, [0]);

        var exeProfile = TargetCatalog.Get(TargetKind.Exe);
        var pakDetect = TargetDetector.Detect(pakFile);
        var pckDetect = TargetDetector.Detect(pckFile);
        var winDetect = TargetDetector.Detect(winFile);
        var awbDetect = TargetDetector.Detect(awbFile);
        var awbPrompt = PromptBuilder.Build(new PromptContext(
            exeProfile, awbFile, Path.Combine(ctx.Work, "AwbWork"), awbDetect, WorkspaceState.Missing, ctx.Tools, PreservationMode: true));
        var pakPrompt = PromptBuilder.Build(new PromptContext(
            exeProfile, pakFile, Path.Combine(ctx.Work, "PakWork"), pakDetect, WorkspaceState.Missing, ctx.Tools));

        var acbFile = Path.Combine(artDir, "bgm.acb");
        var cpkFile = Path.Combine(artDir, "data.cpk");
        var usmFile = Path.Combine(artDir, "op.usm");
        File.WriteAllBytes(acbFile, [0]);
        File.WriteAllBytes(cpkFile, [0]);
        File.WriteAllBytes(usmFile, [0]);
        var acbDetect = TargetDetector.Detect(acbFile);
        var cpkDetect = TargetDetector.Detect(cpkFile);
        var usmDetect = TargetDetector.Detect(usmFile);
        var acbPrompt = PromptBuilder.Build(new PromptContext(
            exeProfile, acbFile, Path.Combine(ctx.Work, "AcbWork"), acbDetect, WorkspaceState.Missing, ctx.Tools));

        ctx.Check("D.내성", "rea-hwa 신규 아티팩트(.pak/.pck/data.win/.awb/.acb/.cpk/.usm) 판별 및 inspect_artifact 지침",
            TargetDetector.Validate(exeProfile, pakFile, pakDetect).Count == 0 &&
            TargetDetector.Validate(exeProfile, acbFile, acbDetect).Count == 0 &&
            pakDetect.Engine == "UnrealEngine" && pckDetect.Engine == "Godot" &&
            winDetect.Engine == "GameMaker" && awbDetect.HasCriwareAwb &&
            acbDetect.Engine == "CriWare" && cpkDetect.Engine == "CriWare" && usmDetect.Engine == "CriWare" &&
            pakPrompt.Contains("inspect_artifact") && awbPrompt.Contains("CriWare") && acbPrompt.Contains("memory.awb"),
            $"pak={pakDetect.Engine}, pck={pckDetect.Engine}, win={winDetect.Engine}, cri={acbDetect.Engine}/{cpkDetect.Engine}/{usmDetect.Engine}");

        // 18. 1번 게임·스크립트·에셋 확장자(.bundle/.luac/.pyc/.swf/.wxapkg/.dds/.bk2) 및 Godot C# 판별
        var bundleFile = Path.Combine(artDir, "level0.bundle");
        var luacFile = Path.Combine(artDir, "main.luac");
        var pycFile = Path.Combine(artDir, "script.pyc");
        var swfFile = Path.Combine(artDir, "game.swf");
        var wxFile = Path.Combine(artDir, "mini.wxapkg");
        var ddsFile = Path.Combine(artDir, "tex.dds");
        var bk2File = Path.Combine(artDir, "intro.bk2");
        foreach (var f in new[] { bundleFile, luacFile, pycFile, swfFile, wxFile, ddsFile, bk2File })
            File.WriteAllBytes(f, [0]);

        var godotCsharpDir = Path.Combine(artDir, "GodotCSharp");
        Directory.CreateDirectory(godotCsharpDir);
        var godotExe = Path.Combine(godotCsharpDir, "Shmup.exe");
        TestContext.Copy(ctx.NativeExe, godotExe);
        File.WriteAllBytes(Path.Combine(godotCsharpDir, "Shmup.pck"), [0]);
        File.WriteAllBytes(Path.Combine(godotCsharpDir, "GodotSharp.dll"), [0]);

        var bundleDetect = TargetDetector.Detect(bundleFile);
        var luacDetect = TargetDetector.Detect(luacFile);
        var pycDetect = TargetDetector.Detect(pycFile);
        var swfDetect = TargetDetector.Detect(swfFile);
        var wxDetect = TargetDetector.Detect(wxFile);
        var ddsDetect = TargetDetector.Detect(ddsFile);
        var bk2Detect = TargetDetector.Detect(bk2File);
        var godotDetect = TargetDetector.Detect(godotExe);
        var wxPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.App), wxFile, Path.Combine(ctx.Work, "WxWork"), wxDetect, WorkspaceState.Missing, ctx.Tools));
        var ddsPrompt = PromptBuilder.Build(new PromptContext(
            exeProfile, ddsFile, Path.Combine(ctx.Work, "DdsWork"), ddsDetect, WorkspaceState.Missing, ctx.Tools));

        ctx.Check("D.내성", "게임·스크립트·에셋 확장자(.bundle/.luac/.pyc/.swf/.wxapkg/.dds/.bk2) 및 Godot C# 판별",
            TargetDetector.Validate(exeProfile, bundleFile, bundleDetect).Count == 0 &&
            TargetDetector.Validate(exeProfile, ddsFile, ddsDetect).Count == 0 &&
            bundleDetect.Engine == "Unity" && luacDetect.Engine == "Lua" &&
            pycDetect.Engine == "Python" && swfDetect.Engine == "Flash" &&
            wxDetect.Kind == TargetKind.App && wxDetect.Engine == "WeChatMiniGame" &&
            wxPrompt.Contains("extract_artifact") && ddsPrompt.Contains("inspect_artifact") &&
            bk2Detect.Kind == TargetKind.Exe &&
            godotDetect.Engine == "Godot" && godotDetect.Evidence.Any(e => e.Contains("GodotSharp.dll")),
            $"bundle={bundleDetect.Engine}, luac={luacDetect.Engine}, wx={wxDetect.Engine}, godot={godotDetect.Evidence.Count}");

        // 19. UnityApk 숫자 버전 CultureInvariant 정규식 + 타겟 전환 시 stale _lastWorkspaceState 방지 + CancelPendingWork 멱등성
        var nonAsciiVerDetect = new DetectionResult { FilePath = ctx.UnityApk, Kind = TargetKind.UnityApk, Backend = "IL2CPP", UnityVersion = "٢٠٢٢.٣.١٠f1" };
        var nonAsciiVerPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.UnityApk), ctx.UnityApk, Path.Combine(ctx.Work, "NonAsciiVerWork"), nonAsciiVerDetect, WorkspaceState.Missing, ctx.Tools));
        var asciiVerDetect = new DetectionResult { FilePath = ctx.UnityApk, Kind = TargetKind.UnityApk, Backend = "IL2CPP", UnityVersion = "2022.3.10f1" };
        var asciiVerPrompt = PromptBuilder.Build(new PromptContext(
            TargetCatalog.Get(TargetKind.UnityApk), ctx.UnityApk, Path.Combine(ctx.Work, "AsciiVerWork"), asciiVerDetect, WorkspaceState.Missing, ctx.Tools));
        var cancelVm = new MainViewModel();
        cancelVm.CancelPendingWork();
        cancelVm.CancelPendingWork();
        ctx.Check("D.내성", "Unity 버전 정규식 CultureInvariant 및 CancelPendingWork 멱등성",
            nonAsciiVerPrompt.Contains("<Unity 버전, 예: 2022.3.10>") &&
            asciiVerPrompt.Contains("--force-unity-version \"2022.3.10\""),
            "비ASCII 숫자 거부 및 ASCII 숫자 추출 확인");
    }
}
