using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using ReaToolMods.Models;

namespace ReaToolMods.Services;

public static partial class TargetDetector
{
    // ───────────────────────── 압축 패키지 (APK / IPA / ZIP) ─────────────────────────

    private static void DetectAndroidPackage(string path, DetectionResult r)
    {
        r.Kind = TargetKind.Apk;
        var names = CollectZipEntries(path, r);

        foreach (var name in names)
        {
            // lib/<abi>/x.so, base/lib/<abi>/x.so (AAB), split 이름 config.arm64_v8a.apk
            var parts = name.Split('/');
            var libIndex = Array.FindIndex(parts, p => p == "lib");
            if (libIndex >= 0 && libIndex + 2 < parts.Length && parts[^1].EndsWith(".so"))
                AddAbi(r, parts[libIndex + 1]);
            if (parts[^1].StartsWith("config.") && name.EndsWith(".apk"))
            {
                var split = parts[^1]["config.".Length..^".apk".Length];
                AddAbi(r, split == "x86_64" ? split : split.Replace('_', '-'));
            }
        }

        if (ApplyUnityMarkers(names, r, TargetKind.UnityApk))
        {
            r.Evidence.Add("Unity 안드로이드 빌드");
        }
        else
        {
            r.Evidence.Add("일반 안드로이드 패키지 (Unity 흔적 없음)");
        }

        if (r.Abis.Count > 0) r.Evidence.Add("ABI: " + string.Join(", ", r.Abis));
    }

    private static void AddAbi(DetectionResult r, string abi)
    {
        string[] known = ["arm64-v8a", "armeabi-v7a", "armeabi", "x86", "x86_64"];
        if (known.Contains(abi) && !r.Abis.Contains(abi)) r.Abis.Add(abi);
    }

    private static void DetectApplePackage(string path, DetectionResult r)
    {
        r.Kind = TargetKind.UnityApp;
        var names = CollectZipEntries(path, r);
        if (!ApplyUnityMarkers(names, r, TargetKind.UnityApp))
            r.Warnings.Add("Unity 흔적이 없습니다 — 일반 iOS 앱일 수 있습니다.");
    }

    private static void DetectZip(string path, DetectionResult r)
    {
        var names = CollectZipEntries(path, r);

        var asar = names.FirstOrDefault(n => n.EndsWith(".asar"));
        if (asar != null)
        {
            r.Kind = TargetKind.App;
            r.Evidence.Add($"ZIP 안에 {asar} — Electron 앱 패키지");
            return;
        }

        if (names.Any(n => n.StartsWith("payload/") || n.Contains(".app/contents/")))
        {
            r.Kind = TargetKind.UnityApp;
            if (!ApplyUnityMarkers(names, r, TargetKind.UnityApp))
                r.Warnings.Add("Apple 앱 번들이지만 Unity 흔적이 없습니다.");
            return;
        }

        if (ApplyUnityMarkers(names, r, TargetKind.UnityIl2Cpp))
        {
            if (r.Backend == "Mono") r.Kind = TargetKind.UnityMono;
            r.Warnings.Add("압축된 Unity PC 게임입니다 — 압축을 푼 뒤 게임 exe를 다시 선택하면 경로까지 자동으로 채워집니다.");
            return;
        }

        r.Kind = TargetKind.App;
        r.Evidence.Add("ZIP 패키지 — 앱 패키지로 간주");
    }

    /// <summary>
    /// ZIP 엔트리 이름을 소문자/슬래시로 정규화해 수집합니다.
    /// XAPK/APKS처럼 안에 APK가 들어 있는 분할 패키지는 한 단계 더 열어 봅니다.
    /// </summary>
    private static List<string> CollectZipEntries(string path, DetectionResult r)
    {
        var names = new List<string>();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        using var fs = SafeOpenRead(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
        CollectZipEntries(zip, "", names, r, expandNestedApks: ext is ".xapk" or ".apks");
        return names;
    }

    private static void CollectZipEntries(ZipArchive zip, string prefix, List<string> names, DetectionResult r, bool expandNestedApks)
    {
        const long maxInMemoryApkBytes = 32L * 1024 * 1024;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/').ToLowerInvariant();
            names.Add(prefix + name);

            if (name.EndsWith("global-metadata.dat") && r.MetadataVersion == null)
            {
                r.MetadataPath ??= prefix + entry.FullName;
                using var s = entry.Open();
                r.MetadataVersion = ReadMetadataVersion(s);
            }
            else if ((name.EndsWith("data/globalgamemanagers") || name.EndsWith("data/data.unity3d")) && r.UnityVersion == null)
            {
                using var s = entry.Open();
                r.UnityVersion = ReadUnityVersion(s);
            }
            else if (expandNestedApks && name.EndsWith(".apk"))
            {
                r.IsSplitPackage = true;
                if (!ShouldInspectNestedApk(name)) continue;

                try
                {
                    if (entry.Length is > 0 and <= maxInMemoryApkBytes)
                    {
                        using var es = entry.Open();
                        using var ms = new MemoryStream((int)entry.Length);
                        es.CopyTo(ms);
                        ms.Position = 0;
                        using var inner = new ZipArchive(ms, ZipArchiveMode.Read);
                        CollectZipEntries(inner, name + "!/", names, r, expandNestedApks: false);
                        continue;
                    }

                    var temp = Path.Combine(Path.GetTempPath(), $"reatool-{Guid.NewGuid():N}.apk");
                    try
                    {
                        entry.ExtractToFile(temp);
                        using var innerFs = SafeOpenRead(temp);
                        using var inner = new ZipArchive(innerFs, ZipArchiveMode.Read);
                        CollectZipEntries(inner, name + "!/", names, r, expandNestedApks: false);
                    }
                    finally
                    {
                        try { File.Delete(temp); } catch { }
                    }
                }
                catch (InvalidDataException)
                {
                    r.Warnings.Add($"내부 APK를 열 수 없습니다: {entry.FullName}");
                }
            }
        }
    }

    /// <summary>리소스·언어·해상도 분할 APK는 임시 추출을 건너뛰어 대용량 XAPK 판별 병목을 방지합니다.</summary>
    private static bool ShouldInspectNestedApk(string normalizedLowerName)
    {
        var file = Path.GetFileName(normalizedLowerName);
        if (file.Contains("assetpack", StringComparison.Ordinal) || file.Contains("asset_pack", StringComparison.Ordinal))
            return false;
        if (file.StartsWith("config.", StringComparison.Ordinal) &&
            !file.Contains("arm", StringComparison.Ordinal) &&
            !file.Contains("x86", StringComparison.Ordinal))
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// 경로 목록에서 Unity 흔적을 찾아 r에 기록합니다. Unity면 true.
    /// </summary>
    private static bool ApplyUnityMarkers(IReadOnlyCollection<string> names, DetectionResult r, TargetKind unityKind)
    {
        bool il2cppLib = false, metadata = false, monoAssembly = false, unityRuntime = false;

        foreach (var n in names)
        {
            if (!il2cppLib && (n.EndsWith("/libil2cpp.so", StringComparison.OrdinalIgnoreCase) ||
                               n.EndsWith("gameassembly.dll", StringComparison.OrdinalIgnoreCase) ||
                               n.EndsWith("gameassembly.dylib", StringComparison.OrdinalIgnoreCase) ||
                               n.EndsWith("unityframework.framework/unityframework", StringComparison.OrdinalIgnoreCase)))
                il2cppLib = true;

            if (!metadata && n.EndsWith("metadata/global-metadata.dat", StringComparison.OrdinalIgnoreCase))
                metadata = true;

            if (!monoAssembly && n.EndsWith("managed/assembly-csharp.dll", StringComparison.OrdinalIgnoreCase))
                monoAssembly = true;

            if (!unityRuntime && (n.EndsWith("/libunity.so", StringComparison.OrdinalIgnoreCase) ||
                                  n.EndsWith("unityplayer.dll", StringComparison.OrdinalIgnoreCase) ||
                                  n.EndsWith("unityplayer.dylib", StringComparison.OrdinalIgnoreCase) ||
                                  n.EndsWith("data/globalgamemanagers", StringComparison.OrdinalIgnoreCase) ||
                                  n.EndsWith("data/data.unity3d", StringComparison.OrdinalIgnoreCase)))
                unityRuntime = true;

            if (il2cppLib && metadata && monoAssembly && unityRuntime) break;
        }

        if (!il2cppLib && !metadata && !monoAssembly && !unityRuntime) return false;

        r.Kind = unityKind;
        if (il2cppLib || metadata)
        {
            r.Backend = "IL2CPP";
            if (il2cppLib) r.Evidence.Add("IL2CPP 네이티브 라이브러리 (libil2cpp / GameAssembly / UnityFramework)");
            if (metadata) r.Evidence.Add(MetadataEvidence(r.MetadataVersion));
            if (metadata && r.MetadataVersion == null)
                r.Warnings.Add("global-metadata.dat의 시그니처가 표준이 아닙니다 — 암호화/보호된 메타데이터일 수 있습니다.");
        }
        else if (monoAssembly)
        {
            r.Backend = "Mono";
            r.Evidence.Add("Managed/Assembly-CSharp.dll (Mono)");
        }
        else
        {
            r.Warnings.Add("Unity 빌드지만 스크립팅 백엔드(IL2CPP/Mono)를 확정하지 못했습니다.");
        }

        return true;
    }
}
