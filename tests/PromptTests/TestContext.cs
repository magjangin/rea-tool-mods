using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ReaToolMods.Models;
using ReaToolMods.Services;

namespace PromptTests;

internal sealed class TestContext
{
    public string FixtureBase { get; }
    public string OutDir { get; }
    public string Fx { get; }
    public string Work { get; }
    public IReadOnlyDictionary<ToolId, ToolLocation> Tools { get; }
    public string SysTar { get; }
    public string NativeExe { get; } = @"C:\Windows\System32\where.exe";
    public string NativeDll { get; } = @"C:\Windows\System32\version.dll";
    public string ManagedDll { get; }
    public byte[] Ggm { get; } = Encoding.ASCII.GetBytes("\0\0\0\0\0\0\0\x16\0\0\0\02022.3.10f1\0rest");

    public string Il2Root { get; private set; } = "";
    public string Il2Exe { get; private set; } = "";
    public string MonoRoot { get; private set; } = "";
    public string MonoExe { get; private set; } = "";
    public string LibDll { get; private set; } = "";
    public string UnityApk { get; private set; } = "";
    public string Ipa { get; private set; } = "";
    public string PlainApk { get; private set; } = "";
    public string? Alias { get; private set; }
    public Dictionary<TargetKind, string> Fixtures { get; } = new();
    public List<(string Area, string Name, string Status, string Detail)> Results { get; } = new();

    public TestContext(string fixtureBase, string outDir)
    {
        FixtureBase = fixtureBase;
        OutDir = outDir;
        Fx = Path.Combine(fixtureBase, "Games With Space");   // 공백 경로로 따옴표 처리 검증
        Work = Path.Combine(fixtureBase, "Work Dirs");
        Tools = ToolLocator.LocateAll();
        SysTar = "\"" + Path.Combine(Environment.SystemDirectory, "tar.exe") + "\"";
        ManagedDll = Path.Combine(AppContext.BaseDirectory, "CommunityToolkit.Mvvm.dll");
    }

    public void Check(string area, string name, bool ok, string detail = "") =>
        Results.Add((area, name, ok ? "PASS" : "FAIL", detail));

    public void Skip(string area, string name, string why) =>
        Results.Add((area, name, "SKIP", why));

    public bool Has(params ToolId[] ids) => ids.All(id => ToolLocator.LocateAll()[id].Found);

    public string Missing(params ToolId[] ids) =>
        "미설치: " + string.Join(", ", ids.Where(id => !ToolLocator.LocateAll()[id].Found).Select(id => ToolLocator.LocateAll()[id].DisplayName)) +
        @" → bat\download_analysis_tools.bat";

    public void SetupFixtures()
    {
        if (Directory.Exists(FixtureBase)) Directory.Delete(FixtureBase, true);
        if (Directory.Exists(OutDir)) Directory.Delete(OutDir, true);
        Directory.CreateDirectory(OutDir);
        Directory.CreateDirectory(Fx);
        Directory.CreateDirectory(Work);

        Il2Root = Path.Combine(Fx, "IlGame");
        Il2Exe = Path.Combine(Il2Root, "IlGame.exe");
        Copy(NativeExe, Il2Exe);
        Copy(NativeDll, Path.Combine(Il2Root, "GameAssembly.dll"));
        Copy(NativeDll, Path.Combine(Il2Root, "UnityPlayer.dll"));
        Put(Path.Combine(Il2Root, "IlGame_Data", "il2cpp_data", "Metadata", "global-metadata.dat"), Meta(29));
        Put(Path.Combine(Il2Root, "IlGame_Data", "globalgamemanagers"), Ggm);

        MonoRoot = Path.Combine(Fx, "MonoGame");
        MonoExe = Path.Combine(MonoRoot, "MonoGame.exe");
        Copy(NativeExe, MonoExe);
        Copy(ManagedDll, Path.Combine(MonoRoot, "MonoGame_Data", "Managed", "Assembly-CSharp.dll"));
        Directory.CreateDirectory(Path.Combine(MonoRoot, "MonoBleedingEdge"));

        LibDll = Path.Combine(Fx, "Libs", "Sample.Library.dll");
        Copy(ManagedDll, LibDll);

        UnityApk = Zip(Path.Combine(Fx, "unity game.apk"),
            ("classes.dex", [1]), ("lib/arm64-v8a/libil2cpp.so", ArmElf()), ("lib/arm64-v8a/libunity.so", [1]),
            ("assets/bin/Data/Managed/Metadata/global-metadata.dat", Meta(31)), ("assets/bin/Data/globalgamemanagers", Ggm));

        Ipa = Zip(Path.Combine(Fx, "unity game.ipa"),
            ("Payload/Game.app/Frameworks/UnityFramework.framework/UnityFramework", MachO(cryptid: 0)),
            ("Payload/Game.app/Data/Managed/Metadata/global-metadata.dat", Meta(29)));

        PlainApk = Zip(Path.Combine(Fx, "plain app.apk"), ("classes.dex", [1]), ("AndroidManifest.xml", [3, 0, 8, 0]));

        // Electron: real asar built with the installed asar CLI
        var electronRoot = Path.Combine(Fx, "ElectronApp");
        Copy(NativeExe, Path.Combine(electronRoot, "ElectronApp.exe"));
        var asarSrc = Path.Combine(FixtureBase, "asar-src");
        Put(Path.Combine(asarSrc, "package.json"), Encoding.UTF8.GetBytes("{\"name\":\"fixture\",\"main\":\"main.js\"}"));
        Put(Path.Combine(asarSrc, "main.js"), Encoding.UTF8.GetBytes("console.log('fixture');"));
        var asarFile = Path.Combine(electronRoot, "resources", "app.asar");
        Directory.CreateDirectory(Path.GetDirectoryName(asarFile)!);
        if (Tools[ToolId.Asar].Found) Run($"\"{Tools[ToolId.Asar].Path}\" pack \"{asarSrc}\" \"{asarFile}\"", 60);

        Fixtures[TargetKind.Exe] = NativeExe;
        Fixtures[TargetKind.Dll] = LibDll;
        Fixtures[TargetKind.Apk] = PlainApk;
        Fixtures[TargetKind.App] = Path.Combine(electronRoot, "ElectronApp.exe");
        Fixtures[TargetKind.UnityIl2Cpp] = Il2Exe;
        Fixtures[TargetKind.UnityMono] = MonoExe;
        Fixtures[TargetKind.UnityApk] = UnityApk;
        Fixtures[TargetKind.UnityApp] = Ipa;

        var aliasDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
        Alias = Directory.Exists(aliasDir)
            ? Directory.EnumerateFiles(aliasDir, "*.exe").FirstOrDefault(f => AppExecutionAlias.TryResolve(f, out var t) && File.Exists(t))
            : null;
    }

    public static byte[] Meta(int v)
    {
        var b = new byte[8192];
        new byte[] { 0xAF, 0x1B, 0xB1, 0xFA, (byte)v, 0, 0, 0 }.CopyTo(b, 0);
        return b;
    }

    public static void Put(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    public static void Copy(string src, string dst)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        File.Copy(src, dst, true);
    }

    public static string Zip(string path, params (string Name, byte[] Data)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var z = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (n, d) in entries) { using var s = z.CreateEntry(n).Open(); s.Write(d); }
        return path;
    }

    public static byte[] ZipBytes(params (string Name, byte[] Data)[] entries)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (n, d) in entries) { using var s = z.CreateEntry(n).Open(); s.Write(d); }
        }
        return ms.ToArray();
    }

    // AArch64 ELF: 0x1000 Fake$$Run = adrp/ldr(Fake_TypeInfo @0x5010) · adrp/add("hello" @0x5018) · bl Fake$$Helper(0x1040) · ret
    public static byte[] ArmElf()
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
    public static byte[] MachO(uint cryptid)
    {
        var m = new byte[32 + 24];
        uint[] header = [0xFEEDFACF, 0x0100000C, 0, 6, 1, 24, 0, 0];
        uint[] enc = [0x2C, 24, 0x4000, 0x1000, cryptid, 0];
        for (var i = 0; i < header.Length; i++) BitConverter.GetBytes(header[i]).CopyTo(m, 4 * i);
        for (var i = 0; i < enc.Length; i++) BitConverter.GetBytes(enc[i]).CopyTo(m, 32 + 4 * i);
        return m;
    }

    // ArmElf()에 맞춘 dump.cs · script.json
    public static void PutFakeDump(string dumpDir)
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

    public static (int Code, string Output) Run(string commandLine, int timeoutSec)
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

    public static int PeEntryRva(string path)
    {
        var b = File.ReadAllBytes(path);
        return BitConverter.ToInt32(b, BitConverter.ToInt32(b, 0x3C) + 24 + 16);   // OptionalHeader.AddressOfEntryPoint
    }

    public static string FirstError(string s) =>
        s.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Contains("Exception") || l.StartsWith("[Error]") || l.StartsWith("ERROR")) ?? "(오류 없음)";

    public static string Tail(string s, int n = 120)
    {
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s.Length > n ? "…" + s[^n..] : s;
    }

    public static async Task Until(Func<bool> cond, int timeoutSec)
    {
        var end = DateTime.Now.AddSeconds(timeoutSec);
        while (!cond() && DateTime.Now < end) await Task.Delay(100);
    }
}
