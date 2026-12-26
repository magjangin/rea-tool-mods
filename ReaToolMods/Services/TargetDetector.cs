using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

/// <summary>
/// 확장자만이 아니라 파일 시그니처, 주변 폴더 구조, 압축 엔트리를 보고 타겟 종류를 판별합니다.
/// (예: .exe 옆에 GameAssembly.dll이 있으면 Unity IL2CPP, .apk 안에 libil2cpp.so가 있으면 Unity APK)
/// </summary>
public static partial class TargetDetector
{
    private const uint Il2CppMetadataMagic = 0xFAB11BAF;

    private enum Signature { Unknown, Pe, Zip, Il2CppMetadata, Elf, MachO, Asar }

    [GeneratedRegex(@"(?<![0-9.])([0-9]{1,4}\.[0-9]{1,2}\.[0-9]{1,3}[abfpx][0-9]{1,3})", RegexOptions.CultureInvariant)]
    private static partial Regex UnityVersionRegex();

    public static DetectionResult Detect(string path)
    {
        var r = new DetectionResult { FilePath = path };
        try
        {
            if (Directory.Exists(path))
            {
                DetectDirectory(path, r);
                return r;
            }

            if (!File.Exists(path))
            {
                r.Warnings.Add("파일을 찾을 수 없습니다.");
                return r;
            }

            if (AppExecutionAlias.TryResolve(path, out var aliasTarget))
            {
                // WindowsApps\*.exe는 0바이트 별칭이라 열 수 없음 → 실제 exe를 판별 (FilePath도 실제 경로로 바뀜)
                if (aliasTarget != null && File.Exists(aliasTarget))
                {
                    var real = Detect(aliasTarget);
                    real.Evidence.Insert(0, "앱 실행 별칭 → 실제 exe로 대체");
                    return real;
                }

                r.Warnings.Add("Microsoft Store 앱 실행 별칭(0바이트 바로가기)이라 직접 열 수 없습니다 — " +
                               (aliasTarget != null ? $"실제 파일: {aliasTarget}" : @"C:\Program Files\WindowsApps 아래의 실제 exe를 선택하세요."));
                return r;
            }

            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (!CheckSignature(path, ext, r) && ext is ".apk" or ".xapk" or ".apks" or ".aab" or ".ipa" or ".zip")
            {
                // ZIP이 아닌 파일은 내부를 열 수 없으므로 확장자 기준으로만 분류
                r.Kind = ext switch { ".ipa" => TargetKind.UnityApp, ".zip" => TargetKind.App, _ => TargetKind.Apk };
                return r;
            }

            switch (ext)
            {
                case ".apk" or ".xapk" or ".apks" or ".aab":
                    DetectAndroidPackage(path, r);
                    break;
                case ".ipa":
                    DetectApplePackage(path, r);
                    break;
                case ".zip":
                    DetectZip(path, r);
                    break;
                case ".asar":
                    r.Kind = TargetKind.App;
                    r.AsarPath = path;
                    r.Evidence.Add("Electron ASAR 아카이브");
                    break;
                case ".dat":
                    DetectMetadataFile(path, r);
                    break;
                case ".dll":
                    DetectDll(path, r);
                    break;
                case ".exe":
                    DetectExe(path, r);
                    break;
                case ".win" or ".unx":
                    if (!InspectGameMakerWindows(Path.GetDirectoryName(path)!, r))
                    {
                        r.Kind = TargetKind.Exe;
                        r.Engine = "GameMaker";
                        r.GameRoot = Path.GetDirectoryName(path);
                        r.Evidence.Add($"GameMaker 데이터 아카이브 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 직접 검사 가능");
                    }
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".pck":
                    if (!InspectGodotWindows(Path.GetDirectoryName(path)!, path, r))
                    {
                        r.Kind = TargetKind.Exe;
                        r.Engine = "Godot";
                        r.GameRoot = Path.GetDirectoryName(path);
                        r.Evidence.Add($"Godot PCK 아카이브 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 직접 검사·추출 가능");
                    }
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".pak":
                    if (!InspectUnrealWindows(Path.GetDirectoryName(path)!, path, r))
                    {
                        r.Kind = TargetKind.Exe;
                        r.Engine = "UnrealEngine";
                        r.GameRoot = Path.GetDirectoryName(path);
                        r.Evidence.Add($"Unreal Engine Pak 아카이브 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 직접 검사·추출 가능");
                    }
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".awb":
                    r.Kind = TargetKind.Exe;
                    r.HasCriwareAwb = true;
                    r.Engine = "CriWare";
                    r.GameRoot = Path.GetDirectoryName(path);
                    r.Evidence.Add($"CriWare AWB (AFS2) 오디오 아카이브 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 코덱(HCA/ADX/WAV/OGG)·암호화 여부 확인 및 추출 가능");
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".acb":
                    r.Kind = TargetKind.Exe;
                    r.HasCriwareAwb = true;
                    r.Engine = "CriWare";
                    r.GameRoot = Path.GetDirectoryName(path);
                    r.Evidence.Add($"CriWare ACB (@UTF) 큐/사운드뱅크 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 큐·파형 메타데이터 및 내장 memory.awb 추출 가능");
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".cpk":
                    r.Kind = TargetKind.Exe;
                    r.HasCriwareAwb = true;
                    r.Engine = "CriWare";
                    r.GameRoot = Path.GetDirectoryName(path);
                    r.Evidence.Add($"CriWare CPK 패키지 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 @UTF TOC 검사 및 무압축 멤버 추출 가능");
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".usm":
                    r.Kind = TargetKind.Exe;
                    r.HasCriwareAwb = true;
                    r.Engine = "CriWare";
                    r.GameRoot = Path.GetDirectoryName(path);
                    r.Evidence.Add($"CriWare Sofdec2 USM 무비 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 CRID/@SFV/@SFA 메타데이터 및 비디오·오디오·알파 청크 추출 가능");
                    InspectSteamAndProtections(Path.GetDirectoryName(path)!, r);
                    break;
                case ".bundle" or ".unity3d" or ".assets":
                    DetectUnityAssetFile(path, r);
                    break;
                case ".luac":
                    SetArtifact(r, path, TargetKind.Exe, "Lua", "Lua 바이트코드 (.luac) — REA inspect_artifact / extract_artifact로 청크·함수 구조 검사 가능");
                    break;
                case ".pyc":
                    SetArtifact(r, path, TargetKind.Exe, "Python", "Python 바이트코드 (.pyc) — REA inspect_artifact로 코드 객체·상수 검사 가능");
                    break;
                case ".swf":
                    SetArtifact(r, path, TargetKind.Exe, "Flash", "Flash SWF 아카이브 (.swf) — REA inspect_artifact / extract_artifact로 태그·리소스 추출 가능");
                    break;
                case ".wxapkg":
                    SetArtifact(r, path, TargetKind.App, "WeChatMiniGame", "위챗 미니게임 패키지 (.wxapkg) — REA inspect_artifact / extract_artifact로 언팩 가능");
                    break;
                case ".dds" or ".glb" or ".ktx" or ".ktx2" or ".bk2" or ".opus" or ".xma":
                    SetArtifact(r, path, TargetKind.Exe, null, $"게임 GPU/미디어 에셋 ({ext}) — REA inspect_artifact / extract_artifact로 헤더·메타데이터 직접 검사 가능");
                    break;
                default:
                    r.Evidence.Add($"알 수 없는 확장자({ext}) — 네이티브 바이너리로 간주");
                    break;
            }
        }
        catch (InvalidDataException)
        {
            r.Warnings.Add("압축 구조를 읽을 수 없습니다 — 손상되었거나 일부만 받은 파일일 수 있습니다.");
        }
        catch (Exception ex)
        {
            r.Warnings.Add($"판별 중 오류: {ex.Message}");
        }

        return r;
    }

    /// <summary>
    /// 사용자가 고른 타겟 버튼과 실제 파일이 맞는지 검사해 경고 목록을 돌려줍니다.
    /// </summary>
    public static List<string> Validate(TargetProfile profile, string path, DetectionResult? detection)
    {
        var warnings = new List<string>();
        if (string.IsNullOrWhiteSpace(path)) return warnings;

        var ext = Directory.Exists(path) && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            ? ".app"
            : Path.GetExtension(path).ToLowerInvariant();

        if (!profile.AcceptsExtension(ext))
        {
            warnings.Add($"[{profile.ShortName}] 타겟에는 '{(ext.Length == 0 ? "(확장자 없음)" : ext)}' 파일이 맞지 않습니다. " +
                         $"(허용: {string.Join(", ", profile.Extensions)})");
        }

        if (detection != null && string.Equals(detection.FilePath, path, StringComparison.OrdinalIgnoreCase))
        {
            if (detection.Kind != profile.Kind)
            {
                warnings.Add($"자동 판별 결과는 [{TargetCatalog.Get(detection.Kind).ShortName}]입니다 — 의도한 선택인지 확인하세요.");
            }

            warnings.AddRange(detection.Warnings);
        }

        return warnings;
    }

    /// <summary>
    /// 다른 프로세스(게임 실행 파일, 에디터 등)가 파일을 열고 있어도 공유 잠금 충돌 없이 안전하게 읽습니다.
    /// </summary>
    public static FileStream SafeOpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    // ───────────────────────── 파일 시그니처 ─────────────────────────

    private static Signature ReadSignature(string path)
    {
        Span<byte> head = stackalloc byte[16];
        using var fs = SafeOpenRead(path);
        var n = fs.ReadAtLeast(head, 8, throwOnEndOfStream: false);
        if (n < 4) return Signature.Unknown;

        if (head[0] == 'M' && head[1] == 'Z') return Signature.Pe;
        if (head[0] == 'P' && head[1] == 'K' && (head[2] == 3 || head[2] == 5)) return Signature.Zip;
        if (BitConverter.ToUInt32(head) == Il2CppMetadataMagic) return Signature.Il2CppMetadata;
        if (head[0] == 0x7F && head[1] == 'E' && head[2] == 'L' && head[3] == 'F') return Signature.Elf;

        var be = (uint)(head[0] << 24 | head[1] << 16 | head[2] << 8 | head[3]);
        if (be is 0xFEEDFACE or 0xFEEDFACF or 0xCEFAEDFE or 0xCFFAEDFE or 0xCAFEBABE) return Signature.MachO;
        if (BitConverter.ToUInt32(head) == 4) return Signature.Asar;

        return Signature.Unknown;
    }

    /// <summary>확장자에 맞는 파일 시그니처인지 검사. 불일치면 경고를 남기고 false.</summary>
    private static bool CheckSignature(string path, string ext, DetectionResult r)
    {
        Signature? expected = ext switch
        {
            ".exe" or ".dll" => Signature.Pe,
            ".apk" or ".xapk" or ".apks" or ".aab" or ".ipa" or ".zip" => Signature.Zip,
            ".asar" => Signature.Asar,
            ".dat" => Signature.Il2CppMetadata,
            ".so" => Signature.Elf,
            ".dylib" => Signature.MachO,
            _ => null
        };
        if (expected == null) return true;

        var actual = ReadSignature(path);
        if (actual == expected) return true;

        if (expected == Signature.Il2CppMetadata)
        {
            // 판별 단계(MetadataEvidence)에서 비표준 헤더 경고를 따로 남김
            return false;
        }

        r.Warnings.Add($"확장자는 {ext}인데 파일 시그니처는 {Describe(actual)}입니다 — 확장자가 잘못되었거나 손상된 파일일 수 있습니다.");
        return false;
    }

    private static string Describe(Signature s) => s switch
    {
        Signature.Pe => "PE(EXE/DLL)",
        Signature.Zip => "ZIP",
        Signature.Il2CppMetadata => "IL2CPP 메타데이터",
        Signature.Elf => "ELF",
        Signature.MachO => "Mach-O",
        Signature.Asar => "ASAR",
        _ => "알 수 없음"
    };

    // ───────────────────────── 헤더 파싱 ─────────────────────────

    /// <summary>global-metadata.dat 헤더(매직 + 버전) 파싱. 표준 시그니처가 아니면 null.</summary>
    private static int? ReadMetadataVersion(Stream stream)
    {
        using (stream)
        {
            Span<byte> head = stackalloc byte[8];
            if (stream.ReadAtLeast(head, 8, throwOnEndOfStream: false) < 8) return null;
            if (BitConverter.ToUInt32(head) != Il2CppMetadataMagic) return null;
            return BitConverter.ToInt32(head[4..]);
        }
    }

    private static string? ReadUnityVersion(Stream stream)
    {
        using (stream)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(16384);
            try
            {
                var n = stream.Read(buffer, 0, 16384);
                if (n <= 0) return null;
                var m = UnityVersionRegex().Match(Encoding.ASCII.GetString(buffer, 0, n));
                return m.Success ? m.Groups[1].Value : null;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    private static string MetadataEvidence(int? version) =>
        version is { } v ? $"global-metadata.dat (v{v})" : "global-metadata.dat (비표준 헤더)";

    private static void SetArtifact(DetectionResult r, string path, TargetKind kind, string? engine, string evidence)
    {
        var dir = Path.GetDirectoryName(path)!;
        r.Kind = kind;
        r.Engine = engine;
        r.GameRoot = dir;
        r.Evidence.Add(evidence);
        InspectSteamAndProtections(dir, r);
    }

    private static void DetectUnityAssetFile(string path, DetectionResult r)
    {
        var cur = new DirectoryInfo(Path.GetDirectoryName(path)!);
        for (int i = 0; i < 4 && cur != null; i++)
        {
            if (cur.Name.EndsWith("_Data", StringComparison.OrdinalIgnoreCase) && cur.Parent != null &&
                InspectUnityWindows(cur.Parent.FullName, cur.FullName, r))
            {
                InspectSteamAndProtections(cur.Parent.FullName, r);
                return;
            }
            cur = cur.Parent;
        }

        SetArtifact(r, path, TargetKind.Exe, "Unity",
            $"UnityFS 에셋 번들 ({Path.GetFileName(path)}) — REA inspect_artifact / extract_artifact로 직접 검사·추출 가능");
    }
}
