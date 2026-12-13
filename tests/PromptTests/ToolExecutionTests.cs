using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ReaToolMods.Models;
using ReaToolMods.Services;

namespace PromptTests;

internal static class ToolExecutionTests
{
    public static void Run(TestContext ctx)
    {
        // ───────── B. 프롬프트의 명령을 그대로 실행 ─────────
        string Prompt(TargetKind kind, string target, string w) =>
            PromptBuilder.Build(new PromptContext(TargetCatalog.Get(kind), target, w, TargetDetector.Detect(target), WorkspaceState.Missing, ctx.Tools));

        // 프롬프트에서 `도구이름 ...` 형태의 명령을 찾아 도구 이름을 실제 경로로 바꿔 줌
        string? Command(string prompt, ToolId? id, string commandName)
        {
            foreach (Match m in Regex.Matches(prompt, "`([^`]+)`"))
            {
                var cmd = m.Groups[1].Value;
                if (!cmd.StartsWith(commandName + " ")) continue;
                return id is { } t ? $"\"{ctx.Tools[t].Path}\"" + cmd[commandName.Length..] : cmd;
            }
            return null;
        }
        static List<string> QuotedArgs(string cmd) => Regex.Matches(cmd, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

        // B1. DLL — ilspycmd 프로젝트 복원
        if (ctx.Has(ToolId.Ilspy))
        {
            var w = Path.Combine(ctx.Work, "B1 dll");
            var cmd = Command(Prompt(TargetKind.Dll, ctx.LibDll, w), ToolId.Ilspy, "ilspycmd");
            var (code, output) = TestContext.Run(cmd!, 180);
            var csproj = Directory.Exists(Path.Combine(w, "src")) ? Directory.GetFiles(Path.Combine(w, "src"), "*.csproj", SearchOption.AllDirectories) : [];
            var cs = Directory.Exists(Path.Combine(w, "src")) ? Directory.GetFiles(Path.Combine(w, "src"), "*.cs", SearchOption.AllDirectories).Length : 0;
            ctx.Check("B.실행", "DLL: ilspycmd -p -o src -r <dir> <dll>", code == 0 && csproj.Length > 0 && cs > 0, $"exit={code}, csproj={csproj.Length}, .cs={cs} {TestContext.Tail(output)}");
        }
        else ctx.Skip("B.실행", "DLL: ilspycmd", ctx.Missing(ToolId.Ilspy));

        // B2. Unity Mono — Managed 참조 경로 포함 디컴파일
        if (ctx.Has(ToolId.Ilspy))
        {
            var w = Path.Combine(ctx.Work, "B2 mono");
            var cmd = Command(Prompt(TargetKind.UnityMono, ctx.MonoExe, w), ToolId.Ilspy, "ilspycmd");
            var (code, output) = TestContext.Run(cmd!, 180);
            var cs = Directory.Exists(Path.Combine(w, "src")) ? Directory.GetFiles(Path.Combine(w, "src"), "*.cs", SearchOption.AllDirectories).Length : 0;
            ctx.Check("B.실행", "Unity Mono: ilspycmd (Managed\\Assembly-CSharp.dll)", code == 0 && cs > 0, $"exit={code}, .cs={cs} {TestContext.Tail(output)}");
        }
        else ctx.Skip("B.실행", "Unity Mono: ilspycmd", ctx.Missing(ToolId.Ilspy));

        // B3. Unity APK — tar 압축 해제 후, 다음 단계(Il2CppDumper)가 가리키는 경로가 실제로 존재하는지
        if (ctx.Has(ToolId.Il2CppDumper, ToolId.Cpp2Il))
        {
            var w = Path.Combine(ctx.Work, "B3 unity apk");
            var prompt = Prompt(TargetKind.UnityApk, ctx.UnityApk, w);
            Directory.CreateDirectory(Path.Combine(w, "apk_unzipped"));
            var tar = Command(prompt, null, ctx.SysTar)!;
            var (code, output) = TestContext.Run(tar, 60);
            ctx.Check("B.실행", "Unity APK: tar.exe(bsdtar) -xf <apk> -C apk_unzipped", code == 0, $"exit={code} {TestContext.Tail(output)}");

            var dumpCmd = Command(prompt, ToolId.Il2CppDumper, "Il2CppDumper")!;
            var a = QuotedArgs(dumpCmd);   // [tool, libil2cpp.so, metadata, out]
            ctx.Check("B.경로", "Unity APK: 덤프 입력 경로 = 압축 해제 결과", File.Exists(a[1]) && File.Exists(a[2]), $"{File.Exists(a[1])}/{File.Exists(a[2])}");

            var (dcode, dout) = TestContext.Run(dumpCmd, 60);
            ctx.Check("B.실행", "Unity APK: Il2CppDumper 인자 순서 (가짜 바이너리라 덤프 자체는 실패가 정상)",
                dout.Contains("Initializing metadata") && dout.Contains("Metadata Version: 31"), TestContext.Tail(dout, 160));

            var cppCmd = Command(prompt, ToolId.Cpp2Il, "Cpp2IL")!;
            var (ccode, cout) = TestContext.Run(cppCmd, 90);
            ctx.Check("B.실행", "Unity APK: Cpp2IL 옵션 파싱 통과 (가짜 바이너리라 이후 단계 실패는 정상)",
                cout.Contains("Using force options") && !cout.Contains("GetRuntimeOptionsFromCommandLine") && !cout.Contains("ERROR(S)"), TestContext.FirstError(cout));

            // il2cpp_asm: 압축 해제한 libil2cpp.so(ARM64)를 dump.cs 오프셋으로 읽어 BL · ADRP+LDR/ADD 이름이 붙는지
            if (ctx.Has(ToolId.Il2CppAsm))
            {
                TestContext.PutFakeDump(Path.Combine(w, "il2cpp_dump"));
                var asmCmd = Command(prompt, ToolId.Il2CppAsm, "il2cpp_asm")!.Replace("<클래스명>", "Fake");
                var (acode, aout) = TestContext.Run(asmCmd, 60);
                var asmFile = QuotedArgs(asmCmd)[^1];
                var asm = File.Exists(asmFile) ? File.ReadAllText(asmFile) : "";
                ctx.Check("B.실행", "Unity APK: il2cpp_asm --class (ARM64) → bl · adrp+ldr · adrp+add 이름 주석",
                    acode == 0 && asm.Contains("→ Fake$$Helper") && asm.Contains("[Fake_TypeInfo]") && asm.Contains("StringLiteral \"hello\""),
                    $"exit={acode} {TestContext.Tail(aout)}");
            }
            else ctx.Skip("B.실행", "Unity APK: il2cpp_asm", ctx.Missing(ToolId.Il2CppAsm));
        }
        else ctx.Skip("B.실행", "Unity APK: bsdtar / Il2CppDumper / Cpp2IL", ctx.Missing(ToolId.Il2CppDumper, ToolId.Cpp2Il));

        // B4. Unity IL2CPP PC — Il2CppDumper / Cpp2IL 명령
        if (ctx.Has(ToolId.Il2CppDumper, ToolId.Cpp2Il))
        {
            var w = Path.Combine(ctx.Work, "B4 il2cpp pc");
            var prompt = Prompt(TargetKind.UnityIl2Cpp, ctx.Il2Exe, w);
            var dumpCmd = Command(prompt, ToolId.Il2CppDumper, "Il2CppDumper")!;
            var a = QuotedArgs(dumpCmd);
            ctx.Check("B.경로", "IL2CPP: GameAssembly.dll / global-metadata.dat 경로 존재", File.Exists(a[1]) && File.Exists(a[2]), $"{a[1]} | {a[2]}");
            var (dcode, dout) = TestContext.Run(dumpCmd, 60);
            ctx.Check("B.실행", "IL2CPP: Il2CppDumper 인자 순서 (가짜 바이너리라 덤프 자체는 실패가 정상)",
                dout.Contains("Initializing metadata") && dout.Contains("Metadata Version: 29") && dout.Contains("Initializing il2cpp file"), TestContext.Tail(dout, 160));

            var cppCmd = Command(prompt, ToolId.Cpp2Il, "Cpp2IL")!;
            var (ccode, cout) = TestContext.Run(cppCmd, 90);
            ctx.Check("B.실행", "IL2CPP: Cpp2IL 옵션 파싱 통과 (가짜 바이너리라 이후 단계 실패는 정상)",
                !cout.Contains("GetRuntimeOptionsFromCommandLine") && !cout.Contains("ERROR(S)") && cout.Contains("MainWithArgs"), TestContext.FirstError(cout));
        }
        else ctx.Skip("B.실행", "IL2CPP: Il2CppDumper / Cpp2IL", ctx.Missing(ToolId.Il2CppDumper, ToolId.Cpp2Il));

        // B4-2. Unity IL2CPP PC — pe_slice 조각 PE (가짜 GameAssembly.dll = version.dll 복사본, script.json은 테스트가 만듦)
        if (ctx.Has(ToolId.PeSlice))
        {
            var w = Path.Combine(ctx.Work, "B4 il2cpp slice");
            var prompt = Prompt(TargetKind.UnityIl2Cpp, ctx.Il2Exe, w);
            var cmd = Command(prompt, ToolId.PeSlice, "pe_slice")!.Replace("<클래스명>", "Fake");
            var a = QuotedArgs(cmd);   // [0]=도구, [1]=GameAssembly.dll, [2]=script.json, [3]=조각 PE
            var script = new
            {
                ScriptMethod = new[] { new { Address = TestContext.PeEntryRva(a[1]), Name = "Fake$$Run" } },
                ScriptString = Array.Empty<object>(), ScriptMetadata = Array.Empty<object>(), ScriptMetadataMethod = Array.Empty<object>()
            };
            TestContext.Put(a[2], JsonSerializer.SerializeToUtf8Bytes(script));
            var (code, output) = TestContext.Run(cmd, 60);
            var slice = File.Exists(a[3]) ? File.ReadAllBytes(a[3]) : [];
            ctx.Check("B.실행", "IL2CPP: pe_slice --class → 조각 PE 생성, export에 script.json 이름",
                code == 0 && slice.Length > 0x400 && slice[0] == 'M' && slice[1] == 'Z' && Encoding.ASCII.GetString(slice).Contains("Fake$$Run"),
                $"exit={code}, {slice.Length} bytes {TestContext.Tail(output)}");
        }
        else ctx.Skip("B.실행", "IL2CPP: pe_slice", ctx.Missing(ToolId.PeSlice));

        // B5. APP — asar extract
        {
            var w = Path.Combine(ctx.Work, "B5 electron");
            var cmd = Command(Prompt(TargetKind.App, ctx.Fixtures[TargetKind.App], w), ToolId.Asar, "asar");
            if (cmd == null || !ctx.Tools[ToolId.Asar].Found) ctx.Skip("B.실행", "APP: asar extract", "asar 미설치");
            else
            {
                var (code, output) = TestContext.Run(cmd, 60);
                ctx.Check("B.실행", "APP: asar extract <resources\\app.asar> extracted", code == 0 && File.Exists(Path.Combine(w, "extracted", "main.js")), $"exit={code} {TestContext.Tail(output)}");
            }
        }

        // B6. Unity APP (IPA) — 압축 해제 후 iOS 덤프 명령의 경로가 맞는지
        if (ctx.Has(ToolId.Il2CppDumper))
        {
            var w = Path.Combine(ctx.Work, "B6 ipa");
            var prompt = Prompt(TargetKind.UnityApp, ctx.Ipa, w);
            Directory.CreateDirectory(Path.Combine(w, "unpacked"));
            var (code, output) = TestContext.Run(Command(prompt, null, ctx.SysTar)!, 60);
            var dumpCmd = Command(prompt, ToolId.Il2CppDumper, "Il2CppDumper")!;
            var a = QuotedArgs(dumpCmd);
            ctx.Check("B.경로", "Unity APP: IPA 압축 해제 후 UnityFramework / metadata 경로 존재", code == 0 && File.Exists(a[1]) && File.Exists(a[2]), $"{a[1]}");

            // 암호화 확인: inspect_macho(macOS 전용) 대신 il2cpp_asm --check-encryption이 같은 UnityFramework를 읽는지
            if (ctx.Has(ToolId.Il2CppAsm))
            {
                var encCmd = Command(prompt, ToolId.Il2CppAsm, "il2cpp_asm")!;
                var (ecode, eout) = TestContext.Run(encCmd, 30);
                ctx.Check("B.실행", "Unity APP: il2cpp_asm --check-encryption <UnityFramework> → cryptid=0",
                    encCmd.Contains("--check-encryption") && QuotedArgs(encCmd)[1] == a[1] && ecode == 0 && eout.Contains("cryptid=0"), $"exit={ecode} {TestContext.Tail(eout)}");
            }
            else ctx.Skip("B.실행", "Unity APP: il2cpp_asm --check-encryption", ctx.Missing(ToolId.Il2CppAsm));
        }
        else ctx.Skip("B.실행", "Unity APP: IPA 압축 해제 경로", ctx.Missing(ToolId.Il2CppDumper));

        // B7. APK — JADX / Apktool / uber-apk-signer (Java 필요). 가짜 APK라 디컴파일 자체는 실패가 정상이고, 인자 파싱만 확인
        if (ctx.Has(ToolId.Java, ToolId.Jadx, ToolId.Apktool, ToolId.UberApkSigner))
        {
            var w = Path.Combine(ctx.Work, "B7 apk");
            var prompt = Prompt(TargetKind.Apk, ctx.PlainApk, w);
            foreach (var (id, name) in new[] { (ToolId.Jadx, "jadx"), (ToolId.Apktool, "apktool"), (ToolId.UberApkSigner, "uber-apk-signer") })
            {
                var (c, o) = TestContext.Run(Command(prompt, id, name)!, 180);
                var argsOk = !Regex.IsMatch(o, "unknown option|unrecognized option|usage:|is not recognized|JAVA_HOME|TIMEOUT", RegexOptions.IgnoreCase);
                ctx.Check("B.실행", $"APK: {name} 인자 파싱 (가짜 APK라 디컴파일 자체는 실패가 정상)", argsOk, TestContext.Tail(o, 160));
            }
        }
        else
        {
            ctx.Skip("B.실행", "APK: jadx -d / apktool d / uber-apk-signer", ctx.Tools[ToolId.Java].Found
                ? ctx.Missing(ToolId.Jadx, ToolId.Apktool, ToolId.UberApkSigner)
                : "Java 미설치 — JDK 17+ 설치 후 JAVA_HOME 확인, 새 터미널에서 다시 실행");
        }
        ctx.Skip("B.실행", "APK/Unity APK: adb install · pm path · logcat", @"녹스·기기 연결이 필요해 자동 테스트하지 않음 (bat\check_android_emulator_env.bat로 확인)");
    }
}
