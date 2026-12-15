using System;
using System.Collections.Generic;
using System.Linq;

namespace ReaToolMods.Models;

public enum TargetKind
{
    Exe,
    Dll,
    Apk,
    App,
    UnityIl2Cpp,
    UnityMono,
    UnityApk,
    UnityApp
}

/// <summary>
/// 분석 타겟 한 종류에 대한 정의 (버튼 표시, 작업 폴더 접미사, 허용 확장자, 필요한 도구)
/// </summary>
public sealed record TargetProfile(
    TargetKind Kind,
    string ShortName,
    string Icon,
    string ButtonLabel,
    string FolderSuffix,
    string[] Extensions,
    bool IsUnity,
    ToolId[] RequiredTools)
{
    public bool AcceptsExtension(string extension) =>
        Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
}

public static class TargetCatalog
{
    public static readonly IReadOnlyList<TargetProfile> All =
    [
        new(TargetKind.Exe, "EXE", "🖥️", "EXE (디컴파일 & 스켈레톤)", "-windows",
            [".exe", ".dll", ".sys", ".so", ".dylib", ".pak", ".pck", ".win", ".unx", ".awb", ".acb", ".cpk", ".usm",
             ".bundle", ".unity3d", ".assets", ".luac", ".pyc", ".swf", ".wxapkg",
             ".dds", ".glb", ".ktx", ".ktx2", ".bk2", ".opus", ".xma"], false,
            [ToolId.ReaCli, ToolId.PeSlice]),
        new(TargetKind.Dll, "DLL", "⚙️", "DLL (C# 디컴파일 & 빌드)", "-dotnet",
            [".dll", ".exe"], false,
            [ToolId.DotnetSdk, ToolId.Ilspy]),
        new(TargetKind.Apk, "APK", "📱", "APK (Java 디컴파일 & ADB)", "-android",
            [".apk", ".xapk", ".apks", ".aab"], false,
            [ToolId.Java, ToolId.Jadx, ToolId.Apktool, ToolId.Adb, ToolId.UberApkSigner]),
        new(TargetKind.App, "APP", "📦", "APP (ASAR 언팩 & 앱 실행)", "-electron",
            [".asar", ".zip", ".exe", ".wxapkg"], false,
            [ToolId.Node, ToolId.Asar]),

        new(TargetKind.UnityIl2Cpp, "Unity IL2CPP", "⚡", "IL2CPP (메타 덤프 & 후킹)", "-unity-il2cpp",
            [".exe", ".dll", ".dat", ".bundle", ".unity3d", ".assets"], true,
            [ToolId.Il2CppDumper, ToolId.Cpp2Il, ToolId.Ilspy, ToolId.DotnetSdk, ToolId.ReaCli, ToolId.PeSlice, ToolId.Il2CppAsm]),
        new(TargetKind.UnityMono, "Unity Mono", "🐵", "Mono (C# 디컴파일 & 모드)", "-unity-mono",
            [".exe", ".dll", ".bundle", ".unity3d", ".assets"], true,
            [ToolId.Ilspy, ToolId.DotnetSdk]),
        new(TargetKind.UnityApk, "Unity APK", "📲", "Unity APK (녹스 · ADB)", "-unity-android",
            [".apk", ".xapk", ".apks", ".aab"], true,
            [ToolId.Java, ToolId.Il2CppDumper, ToolId.Cpp2Il, ToolId.Ilspy, ToolId.Jadx, ToolId.Apktool, ToolId.Adb, ToolId.Il2CppAsm, ToolId.UberApkSigner]),
        // Windows REA는 Mach-O를 열지 못하고 inspect_macho도 macOS 전용이라, 암호화 확인과 로직 분석은 il2cpp_asm으로
        new(TargetKind.UnityApp, "Unity APP", "🍎", "Unity APP (iOS IPA · macOS)", "-unity-app",
            [".ipa", ".app", ".zip"], true,
            [ToolId.Il2CppDumper, ToolId.Ilspy, ToolId.Il2CppAsm]),
    ];

    public static TargetProfile Get(TargetKind kind) => All.First(p => p.Kind == kind);
}
