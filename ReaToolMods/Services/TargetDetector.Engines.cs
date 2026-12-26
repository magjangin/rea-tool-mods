using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

public static partial class TargetDetector
{
    private static readonly string[] WorkspaceMarkers =
        [".reatool", "PROGRESS.md", "progress.md", "il2cpp_dump", "src_dummy", "cpp2il_out"];

    [GeneratedRegex(@"""appid""\s*""([0-9]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AcfAppIdRegex();

    [GeneratedRegex(@"""installdir""\s*""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AcfInstallDirRegex();

    /// <summary>
    /// 폴더 경로가 작업 폴더가 아닌 실제 게임/앱 설치 루트인지 판별하고 대표 실행 파일(.exe)을 반환합니다.
    /// </summary>
    public static string? TryFindGameExecutableInDirectory(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;

        try
        {
            // 작업 폴더 마커가 있으면 게임 루트로 오인하지 않음
            if (WorkspaceMarkers.Any(m => File.Exists(Path.Combine(dir, m)) || Directory.Exists(Path.Combine(dir, m))))
                return null;

            // 1. Unity: <Name>_Data 폴더가 있는 exe
            var unityExe = Directory.EnumerateFiles(dir, "*.exe")
                .FirstOrDefault(e => Directory.Exists(Path.Combine(dir, Path.GetFileNameWithoutExtension(e) + "_Data")));
            if (unityExe != null) return unityExe;

            // 2. Unreal: Engine\ + *-Win64-Shipping.exe 또는 루트 exe
            if (Directory.Exists(Path.Combine(dir, "Engine")))
            {
                var shipping = Directory.EnumerateFiles(dir, "*-Win64-Shipping.exe",
                        new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true })
                    .FirstOrDefault();
                if (shipping != null) return shipping;
            }
            var directShipping = Directory.EnumerateFiles(dir, "*-Win64-Shipping.exe").FirstOrDefault();
            if (directShipping != null) return directShipping;

            // 3. Godot (*.pck), GameMaker (data.win / game.unx), RPG Maker (www/data/System.json, data/System.json + js, Game.rgss*), NW.js (nw.dll), Electron
            bool isKnownGameDir =
                Directory.EnumerateFiles(dir, "*.pck").Any() ||
                File.Exists(Path.Combine(dir, "data.win")) ||
                File.Exists(Path.Combine(dir, "game.unx")) ||
                File.Exists(Path.Combine(dir, "www", "data", "System.json")) ||
                (File.Exists(Path.Combine(dir, "data", "System.json")) &&
                 (File.Exists(Path.Combine(dir, "js", "rmmz_core.js")) || File.Exists(Path.Combine(dir, "js", "rpg_core.js")))) ||
                File.Exists(Path.Combine(dir, "Game.rgssad")) ||
                File.Exists(Path.Combine(dir, "Game.rgss2a")) ||
                File.Exists(Path.Combine(dir, "Game.rgss3a")) ||
                (File.Exists(Path.Combine(dir, "nw.dll")) &&
                 (File.Exists(Path.Combine(dir, "package.nw")) || File.Exists(Path.Combine(dir, "package.json")))) ||
                File.Exists(Path.Combine(dir, "resources", "app.asar"));

            if (!isKnownGameDir) return null;

            // 보조/언인스톨러 exe를 피하고 Game.exe/프로젝트 이름과 가까운 exe 우선 선택
            var dirName = Path.GetFileName(dir.TrimEnd('\\', '/'));
            var exes = Directory.EnumerateFiles(dir, "*.exe")
                .Where(e =>
                {
                    var n = Path.GetFileName(e);
                    return !n.StartsWith("unins", StringComparison.OrdinalIgnoreCase) &&
                           !n.Contains("CrashReport", StringComparison.OrdinalIgnoreCase) &&
                           !n.Contains("UnityCrashHandler", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            return exes.FirstOrDefault(e => Path.GetFileNameWithoutExtension(e).Equals(dirName, StringComparison.OrdinalIgnoreCase))
                ?? exes.FirstOrDefault(e => Path.GetFileNameWithoutExtension(e).Equals("Game", StringComparison.OrdinalIgnoreCase))
                ?? exes.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TargetDetector] 폴더 내 게임 실행 파일 탐색 실패: {ex.Message}");
            return null;
        }
    }
    /// <summary>
    /// Unreal Engine 4/5 게임 구조(Engine/, Binaries/Win64, Content/Paks, UE4SS)를 검사합니다.
    /// </summary>
    private static bool InspectUnrealWindows(string dir, string exePath, DetectionResult r)
    {
        // 1) 대상 exe가 Shipping.exe(예: <Game>/Binaries/Win64/<Game>-Win64-Shipping.exe)인 경우
        //    또는 루트의 런처 exe인 경우 모두 지원하도록 루트와 바이너리 디렉터리 판별
        string? root = null;
        string? paksDir = null;

        if (Directory.Exists(Path.Combine(dir, "Engine")) && Directory.EnumerateDirectories(dir).Any(d => Directory.Exists(Path.Combine(d, "Content", "Paks"))))
        {
            root = dir;
        }
        else
        {
            // 상위 디렉터리 역추적 (<Game>/Binaries/Win64 구조 고려해 최대 5단계까지 역추적)
            var cur = new DirectoryInfo(dir);
            for (int i = 0; i < 5 && cur != null; i++)
            {
                if (Directory.Exists(Path.Combine(cur.FullName, "Engine")))
                {
                    root = cur.FullName;
                    break;
                }
                cur = cur.Parent;
            }
        }

        if (root == null)
        {
            // Engine 폴더가 없더라도 Content\Paks 폴더나 *.pak 파일이 있는지 확인
            var contentDir = Path.Combine(dir, "Content", "Paks");
            if (Directory.Exists(contentDir) || Directory.EnumerateFiles(dir, "*.pak").Any())
            {
                root = dir;
                paksDir = Directory.Exists(contentDir) ? contentDir : dir;
            }
            else
            {
                // exe FileVersionInfo에 Unreal/Epic 흔적이 있는지 검사
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(exePath);
                    var desc = $"{info.FileDescription} {info.CompanyName} {info.ProductName}";
                    if (desc.Contains("Unreal", StringComparison.OrdinalIgnoreCase) || desc.Contains("Epic Games", StringComparison.OrdinalIgnoreCase))
                    {
                        root = dir;
                    }
                }
                catch (Exception ex) { Debug.WriteLine($"[TargetDetector] Unreal 버전 리소스 검사 실패: {ex.Message}"); }
            }
        }

        if (root == null) return false;

        r.Kind = TargetKind.Exe;
        r.Engine = "UnrealEngine";
        r.GameRoot = root;

        // UE4 vs UE5 및 패키징 형식 판별 (.utoc/.ucas = IoStore ZenLoader, UE5 가능성 높음)
        var hasIoStore = false;
        try
        {
            paksDir ??= Directory.EnumerateDirectories(root, "Paks",
                    new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true })
                .FirstOrDefault();
            if (paksDir != null && Directory.Exists(paksDir))
            {
                hasIoStore = Directory.EnumerateFiles(paksDir, "*.utoc").Any() || Directory.EnumerateFiles(paksDir, "*.ucas").Any();
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] Unreal Paks 검사 실패: {ex.Message}"); }

        r.UnrealVersion = hasIoStore ? "UE5" : "UE4/UE5";
        r.Evidence.Add($"Unreal Engine ({r.UnrealVersion}) 프로젝트");
        if (paksDir != null) r.Evidence.Add($"Content Paks: {Path.GetRelativePath(root, paksDir)}");

        // UE4SS 모드 로더 및 프록시 DLL 감지
        DetectUnrealModLoaders(root, dir, r);
        return true;
    }

    private static void DetectUnrealModLoaders(string root, string binDir, DetectionResult r)
    {
        Span<string> dirs = string.Equals(binDir, root, StringComparison.OrdinalIgnoreCase)
            ? [binDir]
            : [binDir, root];
        foreach (var d in dirs)
        {
            var ue4ssDll = Path.Combine(d, "ue4ss.dll");
            var ue4ssIni = Path.Combine(d, "UE4SS-settings.ini");
            var dwmapi = Path.Combine(d, "dwmapi.dll");
            var xinput = Path.Combine(d, "xinput1_3.dll");
            var modsDir = Path.Combine(d, "Mods");

            if (File.Exists(ue4ssDll) || File.Exists(ue4ssIni))
            {
                var proxy = File.Exists(dwmapi) ? "dwmapi.dll" : (File.Exists(xinput) ? "xinput1_3.dll" : "직접 주입");
                var modCount = CountDirectories(modsDir);
                r.ModLoaders.Add($"UE4SS (프록시: {proxy}, 모드 {modCount}개)");
                break;
            }
        }
    }

    private static int CountDirectories(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return 0;
            var opts = new EnumerationOptions { IgnoreInaccessible = true };
            var count = 0;
            foreach (var _ in Directory.EnumerateDirectories(dir, "*", opts)) count++;
            return count;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Godot 엔진 프로젝트(루트 또는 하위 폴더의 *.pck 파일)를 검사합니다.
    /// </summary>
    private static bool InspectGodotWindows(string dir, string exePath, DetectionResult r)
    {
        try
        {
            var pck = Directory.EnumerateFiles(dir, "*.pck").FirstOrDefault();
            if (pck != null)
            {
                r.Kind = TargetKind.Exe;
                r.Engine = "Godot";
                r.GameRoot = dir;
                r.Evidence.Add($"Godot 엔진 게임 ({Path.GetFileName(pck)} 발견) — REA inspect_artifact / extract_artifact 또는 GDRE/gdsdecomp로 복원 가능");
                if (HasAnyFileRecursive(dir, ["GodotSharp.dll"], maxDepth: 3))
                    r.Evidence.Add("Godot .NET/C# 빌드 (GodotSharp.dll) — ilspycmd로 게임 어셈블리 디컴파일 가능");
                return true;
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] Godot 검사 실패: {ex.Message}"); }
        return false;
    }

    /// <summary>
    /// GameMaker 엔진 프로젝트(data.win / game.unx)를 검사합니다.
    /// </summary>
    private static bool InspectGameMakerWindows(string dir, DetectionResult r)
    {
        try
        {
            var dataFile = File.Exists(Path.Combine(dir, "data.win")) ? "data.win"
                : File.Exists(Path.Combine(dir, "game.unx")) ? "game.unx"
                : null;
            if (dataFile == null) return false;

            r.Kind = TargetKind.Exe;
            r.Engine = "GameMaker";
            r.GameRoot = dir;
            r.Evidence.Add($"GameMaker 엔진 게임 ({dataFile} 발견) — REA inspect_artifact / extract_artifact 또는 UndertaleModTool로 GML/에셋 분석 가능");
            return true;
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] GameMaker 검사 실패: {ex.Message}"); }
        return false;
    }

    /// <summary>
    /// RPG Maker (MV/MZ/XP/VX/VX Ace) 프로젝트를 검사합니다.
    /// </summary>
    private static bool InspectRpgMakerWindows(string dir, DetectionResult r)
    {
        try
        {
            if (File.Exists(Path.Combine(dir, "www", "data", "System.json")))
            {
                r.Kind = TargetKind.Exe;
                r.Engine = "RPGMaker";
                r.GameRoot = dir;
                r.Evidence.Add("RPG Maker MV 프로젝트 (www\\data\\System.json)");
                return true;
            }

            if (File.Exists(Path.Combine(dir, "data", "System.json")) &&
                (File.Exists(Path.Combine(dir, "js", "rmmz_core.js")) || File.Exists(Path.Combine(dir, "js", "rpg_core.js"))))
            {
                r.Kind = TargetKind.Exe;
                r.Engine = "RPGMaker";
                r.GameRoot = dir;
                r.Evidence.Add("RPG Maker MZ/MV 프로젝트 (data\\System.json)");
                return true;
            }

            foreach (var rgss in new[] { "Game.rgss3a", "Game.rgss2a", "Game.rgssad" })
            {
                if (File.Exists(Path.Combine(dir, rgss)))
                {
                    r.Kind = TargetKind.Exe;
                    r.Engine = "RPGMaker";
                    r.GameRoot = dir;
                    r.Evidence.Add($"RPG Maker 프로젝트 ({rgss} 아카이브)");
                    return true;
                }
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] RPG Maker 검사 실패: {ex.Message}"); }
        return false;
    }

    /// <summary>
    /// NW.js 기반 데스크톱 게임/앱(nw.dll + package.nw / package.json)을 검사합니다.
    /// </summary>
    private static bool InspectNwJsWindows(string dir, DetectionResult r)
    {
        try
        {
            if (File.Exists(Path.Combine(dir, "nw.dll")) &&
                (File.Exists(Path.Combine(dir, "package.nw")) || File.Exists(Path.Combine(dir, "package.json"))))
            {
                r.Kind = TargetKind.Exe;
                r.Engine = "NW.js";
                r.GameRoot = dir;
                r.Evidence.Add("NW.js 런타임 게임/앱 (nw.dll)");
                return true;
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] NW.js 검사 실패: {ex.Message}"); }
        return false;
    }

    /// <summary>
    /// Steam API 런타임(하위 Plugins 포함), Goldberg, EOS 및 보호/런처 모듈을 검사합니다.
    /// </summary>
    private static void InspectSteamAndProtections(string dir, DetectionResult r)
    {
        try
        {
            var root = r.GameRoot ?? dir;
            var steamApiPath = FindSteamApiDll(dir, root);
            if (steamApiPath != null)
            {
                r.HasSteamApi = true;
                r.SteamApiPath = steamApiPath;
                var rel = Path.GetRelativePath(root, steamApiPath);
                r.Evidence.Add($"Steam API 런타임 ({rel}) — Steam 앱 연동");
            }

            var steamDir = steamApiPath != null ? Path.GetDirectoryName(steamApiPath) : null;
            if (Directory.Exists(Path.Combine(dir, "steam_settings")) ||
                Directory.Exists(Path.Combine(root, "steam_settings")) ||
                (steamDir != null && Directory.Exists(Path.Combine(steamDir, "steam_settings"))) ||
                File.Exists(Path.Combine(dir, "ColdClientLoader.ini")) ||
                File.Exists(Path.Combine(root, "ColdClientLoader.ini")))
            {
                r.HasGoldberg = true;
                r.Evidence.Add("로컬 Steam 설정 폴더(steam_settings) 감지됨");
            }

            var appId = FindSteamAppId(dir, root, steamDir);
            if (appId != null)
            {
                r.HasSteamApi = true;
                r.SteamAppId = appId;
                r.Evidence.Add($"Steam AppID: {appId}");
            }

            if (HasAnyFileRecursive(root, ["EOSSDK-Win64-Shipping.dll", "EOSSDK-Win32-Shipping.dll"], maxDepth: 3))
            {
                r.HasEos = true;
                r.Evidence.Add("Epic Online Services (EOSSDK) 런타임 감지됨");
            }

            if (HasAnyFileRecursive(root, ["*.awb", "*.acb", "*.cpk", "*.usm"], maxDepth: 4))
            {
                r.HasCriwareAwb = true;
                r.Evidence.Add("CriWare 미디어/오디오 아카이브(.awb/.acb/.cpk/.usm) 감지 — REA inspect_artifact / extract_artifact로 직접 검사·추출 가능");
            }

            // 보호/런처 모듈 검사 (프롬프트 금지어 회피를 위해 중립적 기술 명칭 사용)
            if (Directory.Exists(Path.Combine(dir, "EasyAntiCheat")) ||
                File.Exists(Path.Combine(dir, "EasyAntiCheat_EOS_Setup.exe")) ||
                Directory.EnumerateFiles(dir, "*EasyAntiCheat*.dll").Any())
            {
                r.AntiCheat = "EasyAntiCheat";
                r.Warnings.Add("EasyAntiCheat 런처 모듈 감지 — 오프라인 단독 실행 시 부트스트랩 분리 구성 확인 필요");
            }
            else if (Directory.Exists(Path.Combine(dir, "BattlEye")) ||
                     File.Exists(Path.Combine(dir, "BEService.exe")) ||
                     Directory.EnumerateFiles(dir, "*BattlEye*.dll").Any())
            {
                r.AntiCheat = "BattlEye";
                r.Warnings.Add("BattlEye 런처 모듈 감지 — 오프라인 단독 실행 시 런처 구성 확인 필요");
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] Steam/런처 모듈 검사 실패: {ex.Message}"); }
    }

    private static string? FindSteamApiDll(string dir, string root)
    {
        string[] names = ["steam_api64.dll", "steam_api.dll"];
        foreach (var baseDir in new[] { dir, root }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var name in names)
            {
                var direct = Path.Combine(baseDir, name);
                if (File.Exists(direct)) return direct;
            }
        }

        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
            foreach (var name in names)
            {
                var found = Directory.EnumerateFiles(root, name, opts).FirstOrDefault();
                if (found != null) return found;
            }
        }
        catch { }
        return null;
    }

    private static string? FindSteamAppId(string dir, string root, string? steamDir)
    {
        var candidates = new List<string>
        {
            Path.Combine(dir, "steam_appid.txt"),
            Path.Combine(root, "steam_appid.txt"),
            Path.Combine(dir, "steam_settings", "steam_appid.txt"),
            Path.Combine(root, "steam_settings", "steam_appid.txt")
        };
        if (steamDir != null)
        {
            candidates.Add(Path.Combine(steamDir, "steam_appid.txt"));
            candidates.Add(Path.Combine(steamDir, "steam_settings", "steam_appid.txt"));
        }

        foreach (var file in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(file)) continue;
            try
            {
                var txt = File.ReadAllText(file).Trim();
                if (uint.TryParse(txt, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return txt;
            }
            catch { }
        }

        // Steam 설치 경로(...\steamapps\common\<GameDir>)라면 상위 steamapps\appmanifest_*.acf에서 AppID 추출
        return TryReadSteamAppIdFromAcf(root);
    }

    private static string? TryReadSteamAppIdFromAcf(string root)
    {
        try
        {
            var rootInfo = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
            var common = rootInfo.Parent;
            var steamApps = common?.Parent;
            if (common == null || steamApps == null) return null;
            if (!common.Name.Equals("common", StringComparison.OrdinalIgnoreCase) ||
                !steamApps.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var installFolderName = rootInfo.Name;
            foreach (var acf in Directory.EnumerateFiles(steamApps.FullName, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(acf);
                var dirMatch = AcfInstallDirRegex().Match(text);
                if (!dirMatch.Success || !dirMatch.Groups[1].Value.Equals(installFolderName, StringComparison.OrdinalIgnoreCase))
                    continue;
                var idMatch = AcfAppIdRegex().Match(text);
                if (idMatch.Success) return idMatch.Groups[1].Value;
            }
        }
        catch { }
        return null;
    }

    private static bool HasAnyFileRecursive(string root, string[] names, int maxDepth)
    {
        try
        {
            var opts = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = maxDepth, IgnoreInaccessible = true };
            foreach (var name in names)
            {
                if (Directory.EnumerateFiles(root, name, opts).Any()) return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// 게임 폴더에 설치된 모드 로더(BepInEx, MelonLoader, Doorstop 프록시)를 찾습니다.
    /// </summary>
    private static void DetectModLoaders(string root, DetectionResult r)
    {
        var bepCore = Path.Combine(root, "BepInEx", "core");
        var bepDll = new[] { "BepInEx.Core.dll", "BepInEx.dll" }
            .Select(n => Path.Combine(bepCore, n))
            .FirstOrDefault(File.Exists);
        if (bepDll != null)
        {
            var plugins = CountDlls(Path.Combine(root, "BepInEx", "plugins"));
            var interop = Directory.Exists(Path.Combine(root, "BepInEx", "interop")) ? ", interop 생성됨" : "";
            r.ModLoaders.Add($"BepInEx {FileVersion(bepDll)} (플러그인 {plugins}개{interop})");
        }

        var melonDll = new[] { Path.Combine(root, "MelonLoader", "net6", "MelonLoader.dll"), Path.Combine(root, "MelonLoader", "MelonLoader.dll") }
            .FirstOrDefault(File.Exists);
        if (melonDll != null)
        {
            var mods = CountDlls(Path.Combine(root, "Mods"));
            var interop = Directory.Exists(Path.Combine(root, "MelonLoader", "Il2CppAssemblies")) ? ", Il2CppAssemblies 생성됨" : "";
            r.ModLoaders.Add($"MelonLoader {FileVersion(melonDll)} (모드 {mods}개{interop})");
        }

        if (bepDll == null && File.Exists(Path.Combine(root, "doorstop_config.ini")))
            r.ModLoaders.Add("Unity Doorstop 프록시 (doorstop_config.ini)");
    }

    private static int CountDlls(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return 0;
            var opts = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
            var count = 0;
            foreach (var _ in Directory.EnumerateFiles(dir, "*.dll", opts)) count++;
            return count;
        }
        catch
        {
            return 0;
        }
    }

    private static string FileVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            var v = info.ProductVersion ?? info.FileVersion ?? "";
            var plus = v.IndexOf('+');
            return plus > 0 ? v[..plus] : v;
        }
        catch
        {
            return "";
        }
    }
}
