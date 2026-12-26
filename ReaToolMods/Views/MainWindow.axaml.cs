using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ReaToolMods.ViewModels;

namespace ReaToolMods.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;

        try
        {
            var files = e.DataTransfer.TryGetFiles();
            if (files == null || files.Length == 0) return;

            var first = files[0].TryGetLocalPath() ?? (files[0].Path.IsAbsoluteUri ? files[0].Path.LocalPath : null);
            if (!string.IsNullOrWhiteSpace(first))
            {
                await vm.HandleDroppedPathAsync(first);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[MainWindow.OnDrop] 드롭 처리 오류: {ex}");
            vm.StatusMessage = $"❌ 드롭 처리 오류: {ex.Message}";
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.CancelPendingWork();
        base.OnClosed(e);
    }
}