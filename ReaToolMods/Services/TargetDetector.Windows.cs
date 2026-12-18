using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection.PortableExecutable;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

public static partial class TargetDetector
{
    // ───────────────────────── Windows (EXE / DLL / 폴더) ─────────────────────────

    private static void DetectExe(string path, DetectionResult r)
    {
        var dir = Path.GetDirectoryName(path)!;
        var dataDir = FindUnityDataDir(dir, Path.GetFileNameWithoutExtension(path));

        if (dataDir != null && InspectUnityWindows(dir, dataDir, r))
        {
            InspectSteamAndProtections(dir, r);
            return;
        }

        if (InspectUnrealWindows(dir, path, r))
        {
            InspectSteamAndProtections(dir, r);
            return;
        }

        if (InspectGodotWindows(dir, path, r))
        {
            InspectSteamAndProtections(dir, r);
            return;
        }

        if (InspectGameMakerWindows(dir, r) ||
            InspectRpgMakerWindows(dir, r) ||
            InspectNwJsWindows(dir, r))
        {
            InspectSteamAndProtections(dir, r);
            return;
        }

        var asar = Path.Combine(dir, "resources", "app.asar");
        if (File.Exists(asar))
        {
            r.Kind = TargetKind.App;
            r.Engine = "Electron";
            r.AsarPath = asar;
            r.Evidence.Add(@"resources\app.asar 발견 — Electron 앱");
            InspectSteamAndProtections(dir, r);
            return;
        }

        var (managed, machine) = InspectPe(path);
        if (managed)
        {
            r.Kind = TargetKind.Dll;
            r.Evidence.Add($".NET 관리 어셈블리(EXE, {machine}) — ILSpy로 C# 복원 가능");
        }
        else
        {
            r.Kind = TargetKind.Exe;
            r.Evidence.Add($"네이티브 PE 실행 파일 ({machine})");
        }

        InspectSteamAndProtections(dir, r);
    }

    private static void DetectDll(string path, DetectionResult r)
    {
        var dir = Path.GetDirectoryName(path)!;
        var fileName = Path.GetFileName(path);

        if (fileName.Equals("GameAssembly.dll", StringComparison.OrdinalIgnoreCase))
        {
            var dataDir = FindUnityDataDir(dir, null);
            if (dataDir == null || !InspectUnityWindows(dir, dataDir, r))
            {
                r.Kind = TargetKind.UnityIl2Cpp;
                r.Backend = "IL2CPP";
                r.GameRoot = dir;
                r.GameAssemblyPath = path;
                r.Evidence.Add("GameAssembly.dll (IL2CPP 네이티브 코드)");
                r.Warnings.Add("같은 폴더에서 *_Data\\il2cpp_data를 찾지 못했습니다 — global-metadata.dat 위치를 직접 확인하세요.");
            }
            return;
        }

        var (managed, machine) = InspectPe(path);
        if (!managed)
        {
            r.Kind = TargetKind.Exe;
            r.Evidence.Add($"네이티브 DLL ({machine}) — 네이티브 분석(REA)으로 처리");
            return;
        }

        var parent = Directory.GetParent(dir);
        if (Path.GetFileName(dir).Equals("Managed", StringComparison.OrdinalIgnoreCase) &&
            parent != null && parent.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase) &&
            parent.Parent != null)
        {
            if (InspectUnityWindows(parent.Parent.FullName, parent.FullName, r)) return;
        }

        var interopRoot = FindAncestorWith(dir, "BepInEx", "interop") ?? FindAncestorWith(dir, "MelonLoader", "Il2CppAssemblies");
        if (interopRoot != null)
        {
            r.Kind = TargetKind.UnityIl2Cpp;
            r.Backend = "IL2CPP";
            r.GameRoot = interopRoot;
            r.Evidence.Add("모드 로더가 생성한 IL2CPP interop 어셈블리");
            var dataDir = FindUnityDataDir(interopRoot, null);
            if (dataDir != null) InspectUnityWindows(interopRoot, dataDir, r);
            return;
        }

        if (fileName.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase))
        {
            r.Kind = TargetKind.UnityMono;
            r.Backend = "Mono";
            r.ManagedDir = dir;
            r.Evidence.Add("Unity 스크립트 어셈블리(Assembly-CSharp) — 게임 폴더 밖에 복사된 파일");
            return;
        }

        r.Kind = TargetKind.Dll;
        r.Evidence.Add($".NET 관리 어셈블리 ({machine})");
    }

    private static void DetectMetadataFile(string path, DetectionResult r)
    {
        // ...\<Game>_Data\il2cpp_data\Metadata\global-metadata.dat → 게임 루트를 역추적해 폴더 전체를 검사
        var dataDir = Directory.GetParent(path)?.Parent?.Parent;
        if (dataDir != null && dataDir.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase) && dataDir.Parent != null &&
            InspectUnityWindows(dataDir.Parent.FullName, dataDir.FullName, r))
        {
            return;
        }

        r.Kind = TargetKind.UnityIl2Cpp;
        r.Backend = "IL2CPP";
        r.MetadataPath = path;
        r.MetadataVersion = ReadMetadataVersion(SafeOpenRead(path));
        r.Evidence.Add(MetadataEvidence(r.MetadataVersion));
        if (r.MetadataVersion == null)
            r.Warnings.Add("global-metadata.dat의 시그니처가 표준(0xFAB11BAF)이 아닙니다 — 암호화/보호된 메타데이터일 수 있습니다.");

        if (path.Replace('/', '\\').Contains(@"assets\bin\Data\", StringComparison.OrdinalIgnoreCase))
        {
            r.Kind = TargetKind.UnityApk;
            r.Evidence.Add(@"APK에서 추출된 경로 (assets\bin\Data)");
        }
    }

    private static void DetectDirectory(string path, DetectionResult r)
    {
        if (path.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            r.Kind = TargetKind.UnityApp;
            r.GameRoot = path;
            var files = Directory.EnumerateFiles(path, "*",
                    new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 8 })
                .Take(50_000)
                .ToList();
            string? Find(string suffix) => files.FirstOrDefault(f =>
                f.Replace('\\', '/').EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            if (Find("metadata/global-metadata.dat") is { } meta)
            {
                r.MetadataPath = meta;
                r.MetadataVersion = ReadMetadataVersion(SafeOpenRead(meta));
            }
            r.GameAssemblyPath = Find("/GameAssembly.dylib");
            r.ManagedDir = Find("/Managed/Assembly-CSharp.dll") is { } asm ? Path.GetDirectoryName(asm) : null;
            if (Find("/Data/globalgamemanagers") is { } ggm) r.UnityVersion = ReadUnityVersion(SafeOpenRead(ggm));

            var names = files.Select(f => Path.GetRelativePath(path, f).Replace('\\', '/')).ToList();
            if (!ApplyUnityMarkers(names, r, TargetKind.UnityApp))
                r.Warnings.Add("Unity 흔적이 없습니다 — 일반 macOS 앱일 수 있습니다.");
            return;
        }

        var exe = TryFindGameExecutableInDirectory(path);
        if (exe != null)
        {
            r.FilePath = exe;
            r.Evidence.Add($"폴더 안의 게임 실행 파일: {Path.GetFileName(exe)}");
            DetectExe(exe, r);
            return;
        }

        if (File.Exists(Path.Combine(path, "resources", "app.asar")))
        {
            r.Kind = TargetKind.App;
            r.AsarPath = Path.Combine(path, "resources", "app.asar");
            r.Evidence.Add(@"폴더 안에 resources\app.asar — Electron 앱");
            return;
        }

        r.Warnings.Add("폴더가 선택되었습니다 — 분석할 파일을 직접 선택하면 더 정확하게 판별합니다.");
    }

    /// <summary>
    /// Windows용 Unity 빌드 구조 검사. Unity로 확인되면 true.
    /// </summary>
    private static bool InspectUnityWindows(string root, string dataDir, DetectionResult r)
    {
        var gameAssembly = Path.Combine(root, "GameAssembly.dll");
        var metadata = Path.Combine(dataDir, "il2cpp_data", "Metadata", "global-metadata.dat");
        var managed = Path.Combine(dataDir, "Managed");
        var hasUnityPlayer = File.Exists(Path.Combine(root, "UnityPlayer.dll"));
        var hasGgm = File.Exists(Path.Combine(dataDir, "globalgamemanagers")) ||
                     File.Exists(Path.Combine(dataDir, "data.unity3d"));

        if (File.Exists(gameAssembly) || File.Exists(metadata))
        {
            r.Kind = TargetKind.UnityIl2Cpp;
            r.Backend = "IL2CPP";
            if (File.Exists(gameAssembly))
            {
                r.GameAssemblyPath = gameAssembly;
                r.Evidence.Add("GameAssembly.dll");
            }

            if (File.Exists(metadata))
            {
                r.MetadataPath = metadata;
                r.MetadataVersion = ReadMetadataVersion(SafeOpenRead(metadata));
                r.Evidence.Add(MetadataEvidence(r.MetadataVersion));
                if (r.MetadataVersion == null)
                    r.Warnings.Add("global-metadata.dat의 시그니처가 표준이 아닙니다 — 암호화/보호된 메타데이터일 수 있습니다.");
            }
            else
            {
                r.Warnings.Add(@"il2cpp_data\Metadata\global-metadata.dat가 없습니다 — 위치가 바뀌었거나 보호된 빌드일 수 있습니다.");
            }
        }
        else if (File.Exists(Path.Combine(managed, "Assembly-CSharp.dll")))
        {
            r.Kind = TargetKind.UnityMono;
            r.Backend = "Mono";
            r.ManagedDir = managed;
            r.Evidence.Add(@"Managed\Assembly-CSharp.dll");
            if (Directory.Exists(Path.Combine(root, "MonoBleedingEdge")))
                r.Evidence.Add("MonoBleedingEdge 런타임");
        }
        else if (hasUnityPlayer || hasGgm)
        {
            r.Kind = Directory.Exists(managed) ? TargetKind.UnityMono : TargetKind.UnityIl2Cpp;
            r.Warnings.Add("Unity 빌드지만 스크립팅 백엔드(IL2CPP/Mono)를 확정하지 못했습니다.");
        }
        else
        {
            return false;
        }

        if (hasUnityPlayer) r.Evidence.Add("UnityPlayer.dll");
        r.GameRoot = root;
        r.DataDir = dataDir;
        r.UnityVersion = DetectUnityVersionWindows(root, dataDir);
        DetectModLoaders(root, r);
        return true;
    }

    private static string? FindUnityDataDir(string root, string? exeName)
    {
        if (exeName != null)
        {
            var exact = Path.Combine(root, exeName + "_Data");
            if (Directory.Exists(exact)) return exact;
        }

        try
        {
            return Directory.EnumerateDirectories(root, "*_Data").FirstOrDefault(d =>
                Directory.Exists(Path.Combine(d, "Managed")) ||
                Directory.Exists(Path.Combine(d, "il2cpp_data")) ||
                File.Exists(Path.Combine(d, "globalgamemanagers")) ||
                File.Exists(Path.Combine(d, "data.unity3d")));
        }
        catch
        {
            return null;
        }
    }

    private static string? DetectUnityVersionWindows(string root, string dataDir)
    {
        var player = Path.Combine(root, "UnityPlayer.dll");
        if (File.Exists(player))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(player);
                var m = UnityVersionRegex().Match(info.ProductVersion ?? info.FileVersion ?? "");
                if (m.Success) return m.Groups[1].Value;
            }
            catch (Exception ex) { Debug.WriteLine($"[TargetDetector] UnityPlayer 버전 리소스 검사 실패: {ex.Message}"); }
        }

        // exe 자체 버전 리소스에서도 검사
        try
        {
            var exe = Directory.EnumerateFiles(root, "*.exe").FirstOrDefault();
            if (exe != null)
            {
                var info = FileVersionInfo.GetVersionInfo(exe);
                var m = UnityVersionRegex().Match(info.ProductVersion ?? info.FileVersion ?? "");
                if (m.Success) return m.Groups[1].Value;
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] exe 버전 리소스 검사 실패: {ex.Message}"); }

        foreach (var name in new[] { "globalgamemanagers", "data.unity3d", "mainData" })
        {
            var file = Path.Combine(dataDir, name);
            if (!File.Exists(file)) continue;
            var ver = ReadUnityVersion(SafeOpenRead(file));
            if (ver != null) return ver;
        }

        return null;
    }

    private static (bool Managed, string Machine) InspectPe(string path)
    {
        try
        {
            using var fs = SafeOpenRead(path);
            using var pe = new PEReader(fs);
            var headers = pe.PEHeaders;
            var anyCpu = pe.HasMetadata && headers.CorHeader is { } cor &&
                         (cor.Flags & CorFlags.ILOnly) != 0 && (cor.Flags & CorFlags.Requires32Bit) == 0;
            var machine = headers.CoffHeader.Machine switch
            {
                Machine.I386 when anyCpu => "AnyCPU",
                Machine.Amd64 => "x64",
                Machine.I386 => "x86",
                Machine.Arm64 => "ARM64",
                var m => m.ToString()
            };
            return (pe.HasMetadata, machine);
        }
        catch
        {
            return (false, "PE 아님");
        }
    }

    private static string? FindAncestorWith(string dir, string folder, string child)
    {
        var current = new DirectoryInfo(dir);
        while (current != null)
        {
            if (current.Name.Equals(child, StringComparison.OrdinalIgnoreCase) &&
                current.Parent?.Name.Equals(folder, StringComparison.OrdinalIgnoreCase) == true)
            {
                return current.Parent.Parent?.FullName;
            }
            current = current.Parent;
        }

        return null;
    }
}
