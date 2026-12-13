using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

public static partial class TargetDetector
{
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
            paksDir ??= Directory.EnumerateDirectories(root, "Paks", SearchOption.AllDirectories).FirstOrDefault();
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
        if (!Directory.Exists(dir)) return 0;
        var count = 0;
        foreach (var _ in Directory.EnumerateDirectories(dir)) count++;
        return count;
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
                r.Evidence.Add($"Godot 엔진 게임 ({Path.GetFileName(pck)} 발견) — GDRE 도구 또는 gdsdecomp로 스크립트 복원 가능");
                return true;
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] Godot 검사 실패: {ex.Message}"); }
        return false;
    }

    /// <summary>
    /// Steam API 런타임 및 안티치트(Easy Anti-Cheat, BattlEye) 솔루션을 검사합니다.
    /// </summary>
    private static void InspectSteamAndProtections(string dir, DetectionResult r)
    {
        try
        {
            // Steam API DLL 검사
            var hasSteamApi = File.Exists(Path.Combine(dir, "steam_api64.dll")) ||
                              File.Exists(Path.Combine(dir, "steam_api.dll"));
            if (hasSteamApi)
            {
                r.HasSteamApi = true;
                r.Evidence.Add("Steam API 런타임 (steam_api*.dll) — Steam DRM/DLC 연동");

                var appidFile = Path.Combine(dir, "steam_appid.txt");
                if (File.Exists(appidFile))
                {
                    var txt = File.ReadAllText(appidFile).Trim();
                    if (uint.TryParse(txt, out _))
                    {
                        r.SteamAppId = txt;
                        r.Evidence.Add($"Steam AppID: {txt}");
                    }
                }
            }

            // 안티치트 검사
            if (Directory.Exists(Path.Combine(dir, "EasyAntiCheat")) ||
                File.Exists(Path.Combine(dir, "EasyAntiCheat_EOS_Setup.exe")) ||
                Directory.EnumerateFiles(dir, "*EasyAntiCheat*.dll").Any())
            {
                r.AntiCheat = "EasyAntiCheat";
                r.Warnings.Add("Easy Anti-Cheat(EAC) 감지 — 단절 환경/오프라인 모딩 시 안티치트 비활성화 또는 바이패스 필요");
            }
            else if (Directory.Exists(Path.Combine(dir, "BattlEye")) ||
                     File.Exists(Path.Combine(dir, "BEService.exe")) ||
                     Directory.EnumerateFiles(dir, "*BattlEye*.dll").Any())
            {
                r.AntiCheat = "BattlEye";
                r.Warnings.Add("BattlEye 감지 — 오프라인 모드 실행 시 안티치트 우회 필요");
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[TargetDetector] Steam/안티치트 검사 실패: {ex.Message}"); }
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
            var count = 0;
            foreach (var _ in Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories)) count++;
            return count;
        }
        catch
        {
            return 0;
        }
    }

    private static string FileVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        var v = info.ProductVersion ?? info.FileVersion ?? "";
        var plus = v.IndexOf('+');
        return plus > 0 ? v[..plus] : v;
    }
}
