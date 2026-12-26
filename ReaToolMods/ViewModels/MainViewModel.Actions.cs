using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using ReaToolMods.Models;
using ReaToolMods.Services;

namespace ReaToolMods.ViewModels;

public partial class MainViewModel
{
    // ───────────────────────── 환경 점검 ─────────────────────────

    [RelayCommand(CanExecute = nameof(CanCheckEnvironment))]
    public async Task CheckEnvironmentAsync()
    {
        IsCheckingEnvironment = true;
        EnvironmentSummary = "🔍 도구 · 플러그인 · 시스템 설정을 점검하는 중...";
        try
        {
            var results = await EnvironmentChecker.RunAsync(_detection);
            var tools = await Task.Run(ToolLocator.LocateAll);
            if (IsClosed) return;
            await RunOnUiAsync(() =>
            {
                if (IsClosed) return;
                _cachedTools = tools;
                EnvironmentChecks.Clear();
                EnvironmentChecks.AddRange(results);

                UpdateEnvironmentSummary();
                RegeneratePrompt(onlyIfUnmodified: true); // 새로 설치된 도구 경로 반영
            });
        }
        catch (Exception ex)
        {
            if (!IsClosed)
                await RunOnUiAsync(() => EnvironmentSummary = $"환경 점검 중 오류: {ex.Message}");
        }
        finally
        {
            if (!IsClosed)
                await RunOnUiAsync(() => IsCheckingEnvironment = false);
        }
    }

    private bool CanCheckEnvironment() => !IsCheckingEnvironment;

    private void UpdateEnvironmentSummary()
    {
        if (EnvironmentChecks.Count == 0) return;

        var ok = EnvironmentChecks.Count(c => c.Status == CheckStatus.Ok);
        var warn = EnvironmentChecks.Count(c => c.Status == CheckStatus.Warning);
        var missing = EnvironmentChecks.Count(c => c.Status == CheckStatus.Missing);

        var tools = _cachedTools;
        if (tools is null)
        {
            EnvironmentSummary = $"✅ {ok}  ⚠️ {warn}  ❌ {missing}";
            return;
        }
        var missingForTarget = _profile.RequiredTools
            .Select(id => tools.TryGetValue(id, out var t) ? t : null)
            .Where(t => t is { Found: false })
            .Select(t => t!.DisplayName)
            .ToList();
        var targetPart = missingForTarget.Count == 0
            ? $"[{_profile.ShortName}]에 필요한 도구 모두 준비됨"
            : $"[{_profile.ShortName}]에 필요한 도구 누락: {string.Join(", ", missingForTarget)}";

        EnvironmentSummary = $"✅ {ok}  ⚠️ {warn}  ❌ {missing}  ·  {targetPart}";
    }

    private void ReplaceGameChecks(DetectionResult detection)
    {
        for (var i = EnvironmentChecks.Count - 1; i >= 0; i--)
        {
            if (EnvironmentChecks[i].Group == EnvironmentChecker.GroupGame) EnvironmentChecks.RemoveAt(i);
        }

        if (EnvironmentChecks.Count == 0) return; // 아직 점검 전이면 점검 완료 시 함께 표시됨
        foreach (var c in EnvironmentChecker.GameChecks(detection)) EnvironmentChecks.Add(c);
        UpdateEnvironmentSummary();
    }

    [RelayCommand]
    public void RunToolDownloader() => RunBat("download_analysis_tools.bat");

    [RelayCommand]
    public void RunEmulatorCheck() => RunBat("check_android_emulator_env.bat");

    [RelayCommand]
    public void RunReaSetup() => RunBat("setup_rea_workflows.bat");

    private void RunBat(string fileName)
    {
        var path = ToolLocator.BatPath(fileName);
        if (path == null || !File.Exists(path))
        {
            StatusMessage = $"{fileName}을(를) 찾을 수 없습니다. (저장소의 bat 폴더 확인)";
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path)!
            });
            StatusMessage = $"{fileName} 실행 — 끝나면 '환경 점검'을 다시 눌러 결과를 갱신하세요.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"{fileName} 실행 실패: {ex.Message}";
        }
    }

    // ───────────────────────── 프롬프트 편집 / 전송 ─────────────────────────

    [RelayCommand]
    public void ClearPrompt()
    {
        PromptText = string.Empty;
        StatusMessage = "프롬프트 입력창이 초기화되었습니다.";
    }

    [RelayCommand]
    public async Task CopyPromptAsync()
    {
        if (string.IsNullOrWhiteSpace(PromptText))
        {
            StatusMessage = "복사할 프롬프트 내용이 없습니다.";
            return;
        }

        StatusMessage = await ClipboardService.SetTextAsync(PromptText)
            ? "프롬프트가 클립보드에 복사되었습니다! (에이전트에 바로 붙여넣기 가능)"
            : "클립보드 복사에 실패했습니다.";
    }

    [RelayCommand]
    public Task SendToClaudeAsync() => SendToAgentAsync(AgentApps.Claude);

    [RelayCommand]
    public Task SendToAntigravityAsync() => SendToAgentAsync(AgentApps.Antigravity);

    private async Task SendToAgentAsync(AgentApp app)
    {
        if (string.IsNullOrWhiteSpace(PromptText))
        {
            StatusMessage = "전송할 프롬프트 내용이 비어 있습니다.";
            return;
        }

        try
        {
            StatusMessage = await AgentLauncher.SendAsync(app, PromptText, WorkDirPath, CleanPath(TargetFilePath), _profile.Kind, _detection, IncludePreservationMode);
            var workDir = WorkDirPath;
            var target = CleanPath(TargetFilePath);
            var ws = await Task.Run(() => WorkspaceInspector.Inspect(workDir, target));
            if (IsClosed) return;
            _lastWorkspaceState = ws;
            WorkspaceSummary = DescribeWorkspace(ws);
        }
        catch (Exception ex)
        {
            StatusMessage = $"{app.DisplayName} 연동 오류: {ex.Message}";
        }
    }
}
