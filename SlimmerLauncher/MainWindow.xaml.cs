using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace SlimmerLauncher;

public sealed partial class MainWindow : Window
{
    public string CurrentGamePath { get; private set; } = "";
    public GameInstallStatus CurrentInstall { get; private set; } = new() { IsValid = false };

    public MainWindow()
    {
        InitializeComponent();
        App.Logger.AttachDispatcher(DispatcherQueue);

        // Window sizing, Mica backdrop & Dark Titlebar
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        TrySetMicaBackdrop();

        var hwnd = WindowNative.GetWindowHandle(this);
        var winId = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWin = AppWindow.GetFromWindowId(winId);
        appWin.Resize(new SizeInt32(1180, 840));
        var icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
        if (File.Exists(icoPath)) appWin.SetIcon(icoPath);
        if (appWin.TitleBar != null)
        {
            appWin.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            appWin.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            appWin.TitleBar.ButtonForegroundColor = Color.FromArgb(255, 230, 237, 243);
        }

        // Auto-detect game folder anywhere on the machine (no need to put launcher inside game dir)
        var detected = GameLocatorService.AutoDetectGamePath();
        CurrentGamePath = detected ?? "";
        TxtGamePath.Text = CurrentGamePath;

        App.Logger.Info("SlimmerLauncher v1.1 (GenshinSlimmer v15 Engine) initialized.");
        if (!string.IsNullOrEmpty(CurrentGamePath))
        {
            App.Logger.Info($"Auto-detected Genshin Impact directory: {CurrentGamePath}");
        }
        else
        {
            App.Logger.Info("Could not auto-detect game directory. Click Browse... to select 'Genshin Impact game'.");
        }

        RefreshAllViews();
    }

    private void TrySetMicaBackdrop()
    {
        try
        {
            if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported())
            {
                SystemBackdrop = new MicaBackdrop();
            }
        }
        catch { }
    }

    public void RefreshAllViews()
    {
        CurrentGamePath = TxtGamePath.Text.Trim().Trim('"');
        CurrentInstall = GameLocatorService.InspectInstall(CurrentGamePath);

        if (CurrentInstall.IsValid)
        {
            LblPathStatus.Text = $"Verified ({CurrentInstall.GameVersion})";
            LblPathStatus.Foreground = new SolidColorBrush(Color.FromArgb(255, 63, 185, 80));
            BadgePathStatus.Background = new SolidColorBrush(Color.FromArgb(255, 18, 38, 30));

            var (_, gMode, skipUgc) = GameLocatorService.LoadSavedSettings();
            GameLocatorService.SaveSettings(CurrentGamePath, gMode, skipUgc);
        }
        else
        {
            LblPathStatus.Text = "Not Found";
            LblPathStatus.Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 123, 114));
            BadgePathStatus.Background = new SolidColorBrush(Color.FromArgb(255, 52, 26, 32));
        }

        LauncherPage.BindInstall(CurrentInstall);
        SlimmerPage.BindInstall(CurrentInstall);
        RevisionsPage.BindInstall(CurrentInstall);
    }

    private async void BtnBrowse_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.FileTypeFilter.Add("*");
        var hwnd = WindowNative.GetWindowHandle(this);
        InitializeWithWindow.Initialize(picker, hwnd);
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            TxtGamePath.Text = folder.Path;
            RefreshAllViews();
        }
    }

    private void TxtGamePath_LostFocus(object sender, RoutedEventArgs e)
    {
        if (!string.Equals(TxtGamePath.Text.Trim(), CurrentGamePath, StringComparison.OrdinalIgnoreCase))
        {
            RefreshAllViews();
        }
    }

    private void BtnRefreshAll_Click(object sender, RoutedEventArgs e) => RefreshAllViews();

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item) return;
        var tag = item.Tag?.ToString() ?? "launcher";
        LauncherPage.Visibility = tag == "launcher" ? Visibility.Visible : Visibility.Collapsed;
        SlimmerPage.Visibility = tag == "slimmer" ? Visibility.Visible : Visibility.Collapsed;
        RevisionsPage.Visibility = tag == "revisions" ? Visibility.Visible : Visibility.Collapsed;
        LogsPage.Visibility = tag == "logs" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnKofi_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://ko-fi.com/dnullptr") { UseShellExecute = true });
    }

    private void BtnPaypal_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://paypal.me/dnullptr") { UseShellExecute = true });
    }
}