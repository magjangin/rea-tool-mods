using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using ReaToolMods.Models;
using ReaToolMods.Services;

namespace ReaToolMods.ViewModels;

public partial class MainViewModel
{
    // ───────────────────────── 대상 파일 / 작업 폴더 ─────────────────────────

    [RelayCommand]
    public async Task BrowseFileAsync()
    {
        try
        {
            if (MainWindow is not { } window) return;

            var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "분석 대상 파일 선택 (EXE, DLL, APK, APP/ASAR, Unity 게임)",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("분석 대상")
                    {
                        Patterns =
                        [
                            "*.exe", "*.dll", "*.apk", "*.xapk", "*.apks", "*.aab", "*.ipa", "*.asar", "*.zip", "*.dat",
                            "*.pak", "*.pck", "*.win", "*.unx", "*.awb", "*.acb", "*.cpk", "*.usm",
                            "*.bundle", "*.unity3d", "*.assets", "*.luac", "*.pyc", "*.swf", "*.wxapkg",
                            "*.dds", "*.glb", "*.ktx", "*.ktx2", "*.bk2", "*.opus", "*.xma"
                        ]
                    },
                    FilePickerFileTypes.All
                ]
            });

            if (files.Count > 0)
            {
                var path = files[0].TryGetLocalPath() ?? (files[0].Path.IsAbsoluteUri ? files[0].Path.LocalPath : null);
                if (string.IsNullOrWhiteSpace(path)) return;
                SetTarget(path);
                await LoadTargetAsync(path);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"파일 선택 중 오류 발생: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task BrowseFolderAsync()
    {
        try
        {
            if (MainWindow is not { } window) return;

            var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "디컴파일 및 작업 폴더 선택",
                AllowMultiple = false
            });
            if (folders.Count == 0) return;

            var folder = folders[0].TryGetLocalPath() ?? (folders[0].Path.IsAbsoluteUri ? folders[0].Path.LocalPath : null);
            if (string.IsNullOrWhiteSpace(folder)) return;
            SetWorkDir(folder);
            _workDirPinned = true;

            // 이전에 이 도구로 만든 작업 폴더면 대상 파일·타겟 종류·보존 모드를 복원
            var meta = WorkspaceInspector.LoadMetadata(folder);
            if (meta != null && File.Exists(meta.TargetPath) && !SamePath(meta.TargetPath, CleanPath(TargetFilePath)))
            {
                if (meta.PreservationMode is { } savedPreservation)
                    IncludePreservationMode = savedPreservation;
                SetTarget(meta.TargetPath);
                await LoadTargetAsync(meta.TargetPath, keepWorkDir: true, preferredKind: meta.Kind);
                StatusMessage = $"♻️ 이전 작업 정보를 복원했습니다: {Path.GetFileName(meta.TargetPath)} [{TargetCatalog.Get(meta.Kind).ShortName}]";
                return;
            }

            RefreshValidation();
            RegeneratePrompt();
            StatusMessage = $"작업 폴더 설정 완료: {WorkDirPath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"폴더 선택 중 오류 발생: {ex.Message}";
        }
    }

    [RelayCommand]
    public void OpenWorkDir()
    {
        if (Directory.Exists(WorkDirPath))
        {
            OpenShell(WorkDirPath);
            StatusMessage = $"작업 폴더를 열었습니다: {WorkDirPath}";
        }
        else
        {
            StatusMessage = "작업 폴더가 아직 없습니다. 프롬프트를 전송하면 생성됩니다.";
        }
    }

    partial void OnTargetFilePathChanged(string value)
    {
        if (_settingTarget) return;
        _ = DebounceLoadTargetAsync(value);
    }

    private async Task DebounceLoadTargetAsync(string value)
    {
        if (IsClosed) return;
        var cts = new System.Threading.CancellationTokenSource();
        var token = cts.Token;
        CancelSafe(Interlocked.Exchange(ref _targetDebounceCts, cts));

        try
        {
            await Task.Delay(200, token);
            if (IsClosed) return;
            var path = CleanPath(value);
            if (string.IsNullOrEmpty(path)) return;

            var exists = await Task.Run(
                () => File.Exists(path) || (path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(path)),
                token);

            if (exists && !token.IsCancellationRequested && !IsClosed)
                await LoadTargetSafeAsync(path);
        }
        catch (OperationCanceledException) { }
        finally
        {
            Interlocked.CompareExchange(ref _targetDebounceCts, null, cts);
            cts.Dispose();
        }
    }

    private async Task LoadTargetSafeAsync(string path)
    {
        try
        {
            await LoadTargetAsync(path);
        }
        catch (Exception ex)
        {
            await RunOnUiAsync(() => StatusMessage = $"❌ 대상 판별 오류: {ex.Message}");
        }
    }

    partial void OnWorkDirPathChanged(string value)
    {
        if (_settingWorkDir) return;
        _workDirPinned = true;
        _ = DebounceRegeneratePromptAsync();
    }

    private async Task DebounceRegeneratePromptAsync()
    {
        if (IsClosed) return;
        var cts = new System.Threading.CancellationTokenSource();
        var token = cts.Token;
        CancelSafe(Interlocked.Exchange(ref _workDirDebounceCts, cts));

        try
        {
            await Task.Delay(200, token);
            if (!token.IsCancellationRequested && !IsClosed)
                await RegeneratePromptAsync();
        }
        catch (OperationCanceledException) { }
        finally
        {
            Interlocked.CompareExchange(ref _workDirDebounceCts, null, cts);
            cts.Dispose();
        }
    }

    partial void OnPromptTextChanged(string value)
    {
        if (_settingPrompt) return;
        ++_promptVersion;
        CancelSafe(_workDirDebounceCts);
    }

    partial void OnIncludePreservationModeChanged(bool value)
    {
        RegeneratePrompt();
        StatusMessage = value
            ? $"[{_profile.ShortName}] 로컬 아카이빙·오프라인 폴백 지침이 포함되었습니다."
            : $"[{_profile.ShortName}] 일반 분석·모딩 프롬프트로 전환되었습니다.";
    }

    /// <summary>
    /// 대상 파일 내용을 판별해 타겟 버튼, 작업 폴더, 프롬프트를 갱신합니다.
    /// </summary>
    private async Task LoadTargetAsync(string path, bool keepWorkDir = false, TargetKind? preferredKind = null)
    {
        var version = ++_detectVersion;
        StatusMessage = $"🔎 대상 파일 분석 중: {Path.GetFileName(path)}";

        var detection = await Task.Run(() => TargetDetector.Detect(path));
        if (version != _detectVersion || IsClosed) return; // 그 사이 다른 파일이 선택되거나 창이 닫힘

        if (!SamePath(detection.FilePath, path))
        {
            // 앱 실행 별칭처럼 실제 파일이 다른 곳에 있으면 대상 경로를 실제 파일로 바꿈
            path = detection.FilePath;
            SetTarget(path);
        }

        _detection = detection;
        if (!keepWorkDir) _workDirPinned = false;

        foreach (var b in _targetButtons) b.IsDetected = b.Profile.Kind == detection.Kind;

        var kindName = TargetCatalog.Get(detection.Kind).ShortName;
        DetectionSummary = $"🔎 자동 판별: {kindName}" +
                           (detection.Evidence.Count > 0 ? " — " + string.Join(" · ", detection.Evidence) : "");

        SelectTarget(TargetCatalog.Get(preferredKind ?? detection.Kind));
        ReplaceGameChecks(detection);

        var currentWorkDir = WorkDirPath;
        var ws = await Task.Run(() => WorkspaceInspector.Inspect(currentWorkDir, path));
        if (version != _detectVersion || IsClosed) return;
        StatusMessage = ws.HasContent
            ? $"♻️ [{kindName}] 판별 완료 — 기존 작업 폴더를 찾았습니다. 이어서 진행하는 프롬프트를 만들었습니다: {currentWorkDir}"
            : $"[{kindName}] 판별 완료 — 작업 폴더: {currentWorkDir}";
    }

    // ───────────────────────── 타겟 선택 / 프롬프트 ─────────────────────────

    private void SelectTarget(TargetProfile profile)
    {
        _profile = profile;
        SelectedTargetCategory = profile.ShortName;
        foreach (var b in _targetButtons) b.IsSelected = b.Profile == profile;

        UpdateWorkDirPath();
        RefreshValidation();
        RegeneratePrompt();
        UpdateEnvironmentSummary();

        StatusMessage = string.IsNullOrEmpty(ValidationWarning)
            ? $"[{profile.ShortName}] 워크플로우 프롬프트가 적용되었습니다. (폴더: {Path.GetFileName(WorkDirPath)})"
            : $"[{profile.ShortName}] 프롬프트 적용 — 대상 파일 확인 필요 (아래 경고 참고)";
    }

    [RelayCommand]
    public void RegeneratePromptManually()
    {
        RefreshValidation();
        RegeneratePrompt();
        StatusMessage = "현재 대상/작업 폴더 상태로 프롬프트를 다시 생성했습니다.";
    }

    /// <param name="onlyIfUnmodified">true면 사용자가 프롬프트를 직접 고친 경우 덮어쓰지 않음</param>
    private void RegeneratePrompt(bool onlyIfUnmodified = false)
    {
        _ = RegeneratePromptAsync(onlyIfUnmodified);
    }

    private async Task RegeneratePromptAsync(bool onlyIfUnmodified = false)
    {
        if (IsClosed) return;
        var version = ++_promptVersion;
        var profile = _profile;
        var target = CleanPath(TargetFilePath);
        var workDir = WorkDirPath;
        var detection = _detection;
        var includePreservation = IncludePreservationMode;
        var toolsSnapshot = _cachedTools;

        try
        {
            var (ws, tools) = await Task.Run(() =>
            {
                var inspected = WorkspaceInspector.Inspect(workDir, target);
                var t = toolsSnapshot ?? ToolLocator.LocateAll();
                return (inspected, t);
            });

            if (version != _promptVersion || IsClosed) return;

            _cachedTools ??= tools;
            _lastWorkspaceState = ws;
            WorkspaceSummary = DescribeWorkspace(ws);

            if (onlyIfUnmodified && PromptText != _lastGeneratedPrompt) return;

            var ctx = new PromptContext(profile, target, workDir, detection, ws, tools, includePreservation);
            _settingPrompt = true;
            try
            {
                PromptText = _lastGeneratedPrompt = PromptBuilder.Build(ctx);
            }
            finally
            {
                _settingPrompt = false;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MainViewModel.RegeneratePromptAsync] 프롬프트 생성 오류: {ex}");
            if (!IsClosed && version == _promptVersion)
                StatusMessage = $"❌ 프롬프트 생성 오류: {ex.Message}";
        }
    }

    private void RefreshValidation()
    {
        var warnings = TargetDetector.Validate(_profile, CleanPath(TargetFilePath), _detection);
        ValidationWarning = string.Join(Environment.NewLine, warnings.Select(w => "⚠️ " + w));
    }

    /// <summary>
    /// 대상 파일 이름 + 타겟 접미사로 작업 폴더를 정합니다. 같은 대상의 기존 작업 폴더가 있으면 그 폴더를 이어서 씁니다.
    /// </summary>
    private void UpdateWorkDirPath()
    {
        if (_workDirPinned) return;

        var target = CleanPath(TargetFilePath);
        var baseName = "target";
        try
        {
            var name = Path.GetFileNameWithoutExtension(target.TrimEnd('\\', '/'));
            if (!string.IsNullOrWhiteSpace(name)) baseName = name;
        }
        catch (Exception ex) { Debug.WriteLine($"[MainViewModel] 대상 이름 추출 실패: {ex.Message}"); }

        var auto = Path.Combine(ReposRoot, baseName + _profile.FolderSuffix);
        SetWorkDir(Directory.Exists(auto) ? auto : FindExistingWorkspace(baseName, target) ?? auto);
    }

    /// <summary>
    /// 파일이나 폴더를 창으로 드래그 앤 드롭했을 때 대상을 판별하거나 작업 폴더로 지정합니다.
    /// </summary>
    public async Task HandleDroppedPathAsync(string rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return;
        var path = CleanPath(rawPath);

        if (Directory.Exists(path) && !path.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            var exeInDir = TargetDetector.TryFindGameExecutableInDirectory(path);
            if (exeInDir != null)
            {
                SetTarget(exeInDir);
                await LoadTargetAsync(exeInDir);
                return;
            }

            SetWorkDir(path);
            _workDirPinned = true;
            RefreshValidation();
            RegeneratePrompt();
            StatusMessage = $"📂 작업 폴더 설정 완료: {path}";
        }
        else if (File.Exists(path) || Directory.Exists(path))
        {
            SetTarget(path);
            await LoadTargetAsync(path);
        }
    }

    /// <summary>
    /// 접미사가 다른 기존 작업 폴더(예: 예전에 -windows로 만든 Unity 게임 폴더) 중 같은 대상을 다루던 폴더를 찾습니다.
    /// </summary>
    private static string? FindExistingWorkspace(string baseName, string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return null;

        var searchRoots = new List<string>();
        if (Directory.Exists(ReposRoot)) searchRoots.Add(ReposRoot);

        // 대상 파일의 디렉터리 및 부모 디렉터리도 탐색 후보에 포함
        try
        {
            if (File.Exists(target) || Directory.Exists(target))
            {
                var parent = Path.GetDirectoryName(Path.GetFullPath(target));
                if (parent != null && Directory.Exists(parent) && !searchRoots.Contains(parent, StringComparer.OrdinalIgnoreCase))
                    searchRoots.Add(parent);
                var grandParent = parent != null ? Path.GetDirectoryName(parent) : null;
                if (grandParent != null && Directory.Exists(grandParent) && !searchRoots.Contains(grandParent, StringComparer.OrdinalIgnoreCase))
                    searchRoots.Add(grandParent);
            }
        }
        catch (Exception ex) { Debug.WriteLine($"[MainViewModel] 상위 폴더 탐색 실패: {ex.Message}"); }

        foreach (var root in searchRoots)
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root, baseName + "-*"))
                {
                    var meta = WorkspaceInspector.LoadMetadata(dir);
                    if (meta != null)
                    {
                        if (SamePath(meta.TargetPath, target)) return dir;
                        continue;
                    }

                    // v1.3 이전 버전이 남긴 프롬프트 파일 (앞 8KB만 읽어 대용량 파일 전체 로딩 방지)
                    foreach (var legacy in LegacyPromptFiles)
                    {
                        var file = Path.Combine(dir, legacy);
                        if (File.Exists(file) && ReadHeadContains(file, target))
                            return dir;
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine($"[MainViewModel] 기존 작업 폴더 탐색 실패 ({root}): {ex.Message}"); }
        }

        return null;
    }

    private static string DescribeWorkspace(WorkspaceState ws)
    {
        if (!ws.Exists) return "🆕 새 작업 폴더 — 프롬프트 전송 시 생성되고, 에이전트가 PROGRESS.md로 진행 상황을 기록합니다.";
        if (!ws.HasContent) return "📂 빈 작업 폴더 — 여기서 새로 시작합니다.";

        var progress = ws.ProgressFile != null ? $", {Path.GetFileName(ws.ProgressFile)} 있음" : ", PROGRESS.md 없음";
        var summary = $"♻️ 기존 작업 폴더 (항목 {ws.TotalEntries}개{progress}) — '이어서 진행' 프롬프트로 생성됩니다.";
        if (ws.TargetDiffers) summary += " ⚠️ 다른 대상 파일로 만든 폴더입니다.";
        else if (ws.TargetChanged) summary += " ⚠️ 이전 작업 이후 대상 파일이 바뀌었습니다.";
        return summary;
    }

    private static bool ReadHeadContains(string path, string needle)
    {
        try
        {
            using var fs = TargetDetector.SafeOpenRead(path);
            using var reader = new StreamReader(fs);
            var buf = new char[8192];
            var read = reader.ReadBlock(buf, 0, buf.Length);
            return read > 0 && buf.AsSpan(0, read).Contains(needle.AsSpan(), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
