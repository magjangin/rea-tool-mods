using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Threading;

namespace ReaToolMods.Services;

public static class ClipboardService
{
    /// <summary>
    /// Avalonia 클립보드로 복사하고, 잠금 충돌 시 재시도하며, 실패하면 Windows clip 명령으로 대체합니다.
    /// </summary>
    public static async Task<bool> SetTextAsync(string text)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                if (Application.Current != null)
                {
                    var copied = await TrySetAvaloniaClipboardAsync(text);
                    if (copied) return true;
                }
            }
            catch
            {
                if (attempt < 3) await Task.Delay(attempt * 50);
            }
        }

        if (!OperatingSystem.IsWindows()) return false;

        try
        {
            var psi = new ProcessStartInfo("clip.exe")
            {
                RedirectStandardInput = true,
                StandardInputEncoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return false;

            using var cts = new CancellationTokenSource(5000);
            try
            {
                await proc.StandardInput.WriteAsync(text.AsMemory(), cts.Token);
                proc.StandardInput.Close();
                await proc.WaitForExitAsync(cts.Token);
                return proc.ExitCode == 0;
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return false;
            }
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TrySetAvaloniaClipboardAsync(string text)
    {
        static async Task<bool> SetOnUiAsync(string value)
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow.Clipboard: { } clipboard })
            {
                await clipboard.SetTextAsync(value);
                return true;
            }
            return false;
        }

        if (Dispatcher.UIThread.CheckAccess())
            return await SetOnUiAsync(text);

        return await Dispatcher.UIThread.InvokeAsync(() => SetOnUiAsync(text));
    }
}
