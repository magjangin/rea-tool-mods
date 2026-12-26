using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using System.Threading;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReaToolMods.Models;
using ReaToolMods.Services;

namespace ReaToolMods.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private const string PreferredReposRoot = @"H:\source\repos";
    private static readonly string[] LegacyPromptFiles = ["claude_prompt.md", "antigravity_prompt.md"];

    private readonly List<TargetButtonViewModel> _targetButtons;
    private TargetProfile _profile = TargetCatalog.Get(TargetKind.Exe);
    private DetectionResult? _detection;
    private WorkspaceState? _lastWorkspaceState;
    private IReadOnlyDictionary<ToolId, ToolLocation>? _cachedTools;
    private CancellationTokenSource? _targetDebounceCts;
    private CancellationTokenSource? _workDirDebounceCts;
    private int _promptVersion;
    private int _detectVersion;
    private int _isClosed;
    private string _lastGeneratedPrompt = "";

    // 사용자가 직접 고르거나 입력한 작업 폴더는 자동 네이밍으로 덮어쓰지 않음
    private bool _workDirPinned;
    // 코드에서 경로를 바꾸는 중인지 (사용자 입력과 구분)
    private bool _settingWorkDir;
    private bool _settingTarget;
    private bool _settingPrompt;

    /// <summary>작업 폴더 상위 경로 (H 드라이브가 없으면 %USERPROFILE%\source\repos)</summary>
    public static string ReposRoot { get; } =
        Directory.Exists(Path.GetPathRoot(PreferredReposRoot))
            ? PreferredReposRoot
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos");

    [ObservableProperty]
    public partial string Title { get; set; } = $"REA Tool Mods {ResolveAppVersion()}";

    [ObservableProperty]
    public partial string AppVersion { get; set; } = ResolveAppVersion();

    [ObservableProperty]
    public partial string ReaRepoUrl { get; set; } = "https://github.com/magjangin/rea-hwa";

    [ObservableProperty]
    public partial string ReaReleasesUrl { get; set; } = "https://github.com/magjangin/rea-hwa/releases";

    [ObservableProperty]
    public partial string TargetFilePath { get; set; } = "";

    [ObservableProperty]
    public partial string WorkDirPath { get; set; } = "";

    [ObservableProperty]
    public partial string SelectedTargetCategory { get; set; } = "EXE";

    /// <summary>로컬 아카이빙 · 오프라인 캐시 폴백 지침을 프롬프트에 포함할지 여부 (기본값 OFF)</summary>
    [ObservableProperty]
    public partial bool IncludePreservationMode { get; set; } = false;

    [ObservableProperty]
    public partial string PromptText { get; set; } = "";

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = "준비 완료";

    /// <summary>파일 내용 기반 자동 판별 결과 요약</summary>
    [ObservableProperty]
    public partial string DetectionSummary { get; set; } = "";

    /// <summary>선택한 타겟과 파일이 맞지 않을 때의 경고</summary>
    [ObservableProperty]
    public partial string ValidationWarning { get; set; } = "";

    /// <summary>작업 폴더 상태 (새 폴더 / 이어서 진행)</summary>
    [ObservableProperty]
    public partial string WorkspaceSummary { get; set; } = "";

    [ObservableProperty]
    public partial string EnvironmentSummary { get; set; } = "환경 점검을 실행하세요.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckEnvironmentCommand))]
    public partial bool IsCheckingEnvironment { get; set; }

    public IReadOnlyList<TargetButtonViewModel> GeneralTargets { get; }
    public IReadOnlyList<TargetButtonViewModel> UnityTargets { get; }
    public AvaloniaList<EnvironmentCheck> EnvironmentChecks { get; } = [];

    public MainViewModel()
    {
        _targetButtons = TargetCatalog.All.Select(p => new TargetButtonViewModel(p, SelectTarget)).ToList();
        GeneralTargets = _targetButtons.Where(b => !b.Profile.IsUnity).ToList();
        UnityTargets = _targetButtons.Where(b => b.Profile.IsUnity).ToList();

        SelectTarget(_profile);

        if (!Design.IsDesignMode)
        {
            _ = CheckEnvironmentAsync();
        }
    }

    // ───────────────────────── 링크 ─────────────────────────

    [RelayCommand]
    public void OpenGitHubRepo()
    {
        OpenShell(ReaRepoUrl);
        StatusMessage = "GitHub 저장소 페이지를 브라우저에서 열었습니다.";
    }

    [RelayCommand]
    public void OpenReleases()
    {
        OpenShell(ReaReleasesUrl);
        StatusMessage = "GitHub Releases 다운로드 페이지를 브라우저에서 열었습니다.";
    }

    // ───────────────────────── 헬퍼 ─────────────────────────

    private static string ResolveAppVersion()
    {
        var raw = typeof(MainViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            var plus = raw.IndexOf('+');
            var clean = plus > 0 ? raw[..plus] : raw;
            return clean.StartsWith('v') ? clean : "v" + clean;
        }

        var v = typeof(MainViewModel).Assembly.GetName().Version;
        return v != null ? $"v{v.Major}.{v.Minor}.{v.Build}" : "v1.12.4";
    }

    private bool IsClosed => Volatile.Read(ref _isClosed) != 0;

    /// <summary>창이 닫힐 때 대기 중인 디바운스·비동기 갱신 작업을 중단합니다.</summary>
    public void CancelPendingWork()
    {
        Volatile.Write(ref _isClosed, 1);
        CancelSafe(Interlocked.Exchange(ref _targetDebounceCts, null));
        CancelSafe(Interlocked.Exchange(ref _workDirDebounceCts, null));
    }

    private static void CancelSafe(CancellationTokenSource? cts)
    {
        if (cts == null) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private static Task RunOnUiAsync(Action action)
    {
        if (Application.Current == null || Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return Dispatcher.UIThread.InvokeAsync(action).GetTask();
    }

    private static Window? MainWindow =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null;

    private void SetTarget(string path)
    {
        _settingTarget = true;
        TargetFilePath = path;
        _settingTarget = false;
    }

    private void SetWorkDir(string path)
    {
        _settingWorkDir = true;
        WorkDirPath = path;
        _settingWorkDir = false;
    }

    private static string CleanPath(string? path) => (path ?? "").Trim().Trim('"');

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void OpenShell(string target)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }
        catch
        {
            if (OperatingSystem.IsWindows())
            {
                // 따옴표 안에서는 ^가 그대로 남아 cmd의 "^&" 방식은 주소를 망가뜨린다. 탐색기에 바로 넘긴다.
                try
                {
                    using var _ = Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        ArgumentList = { target.Trim('"') }
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[MainViewModel.OpenShell] 실행 실패: {ex.Message}");
                }
            }
        }
    }
}
