using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public sealed partial class LauncherView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    private SophonBranchDescriptor? _mainBranch;
    private SophonBranchDescriptor? _preBranch;
    private UpdatePlan? _currentPlan;
    private CancellationTokenSource? _updateCts;
    private readonly DispatcherTimer _processPollTimer;
    private bool _isInitializing = true;
    private bool _isLaunching;

    public LauncherView()
    {
        InitializeComponent();
        var (_, gMode, skipUgc) = GameLocatorService.LoadSavedSettings();
        CmbGenderMode.SelectedIndex = (int)gMode;
        ChkSkipMissingUgc.IsChecked = skipUgc;
        _isInitializing = false;

        _processPollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _processPollTimer.Tick += (_, _) => RefreshLaunchButtonState();
        Loaded += (_, _) => { RefreshLaunchButtonState(); _processPollTimer.Start(); };
        Unloaded += (_, _) => _processPollTimer.Stop();
    }

    public async void BindInstall(GameInstallStatus install)
    {
        _install = install;
        if (!install.IsValid)
        {
            LblInstallSummary.Text = "Game installation not found. Use Browse... above to locate your 'Genshin Impact game' directory.";
            LblInstalledVer.Text = "Installed: --";
            LblAudioPacks.Text = "Audio: --";
            RefreshLaunchButtonState();
            BtnOpenFolder.IsEnabled = false;
            BtnCheckUpdate.IsEnabled = false;
            BtnStartUpdate.IsEnabled = false;
            return;
        }

        RefreshLaunchButtonState();
        BtnOpenFolder.IsEnabled = true;
        BtnCheckUpdate.IsEnabled = true;

        LblInstalledVer.Text = $"Installed: {install.GameVersion}";
        LblAudioPacks.Text = $"Audio: {string.Join(", ", install.InstalledAudioLangs)}";
        LblInstallSummary.Text = $"Detected valid install at '{install.GamePath}'. Ready to check Sophon updates or launch directly.";

        await RefreshServerBranchSummaryAsync();
    }

    private async Task RefreshServerBranchSummaryAsync()
    {
        try
        {
            var (main, pre) = await SophonUpdaterService.FetchGameBranchesAsync();
            _mainBranch = main;
            _preBranch = pre;

            if (!_install.IsValid) return;

            if (!string.Equals(_install.GameVersion, main.Tag, StringComparison.OrdinalIgnoreCase))
            {
                LblServerVer.Text = $"Update Available: {main.Tag}";
            }
            else if (pre != null)
            {
                LblServerVer.Text = $"Latest: {main.Tag} (Pre-Download: {pre.Tag} Ready!)";
            }
            else
            {
                LblServerVer.Text = $"Latest Server: {main.Tag} (Up to Date)";
            }
            App.Logger.Info($"Sophon server check: Installed={_install.GameVersion}, Latest={main.Tag}" + (pre != null ? $", PreDownload={pre.Tag}" : ""));
        }
        catch (Exception ex)
        {
            LblServerVer.Text = "Server check offline";
            App.Logger.Info($"Failed to query HoYoPlay branches: {ex.Message}");
        }
    }

    private GenderSkipMode SelectedGenderMode => CmbGenderMode.SelectedIndex switch
    {
        1 => GenderSkipMode.SkipGirlKeepBoy,
        2 => GenderSkipMode.SkipBoyKeepGirl,
        _ => GenderSkipMode.KeepAll
    };

    private void UpdateOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || !_install.IsValid) return;
        GameLocatorService.SaveSettings(_install.GamePath, SelectedGenderMode, ChkSkipMissingUgc.IsChecked == true);
        if (_currentPlan != null && _updateCts == null)
        {
            BtnCheckUpdate_Click(this, new RoutedEventArgs());
        }
    }

    private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        BtnCheckUpdate.IsEnabled = false;
        BtnStartUpdate.IsEnabled = false;
        LblProgressStatus.Text = "Querying Sophon update manifests (getGameBranches + getPatchBuild)...";

        try
        {
            if (_mainBranch == null)
            {
                (_mainBranch, _preBranch) = await SophonUpdaterService.FetchGameBranchesAsync();
            }

            var targetBranch = _mainBranch!;
            if (string.Equals(_install.GameVersion, _mainBranch!.Tag, StringComparison.OrdinalIgnoreCase) && _preBranch != null)
            {
                targetBranch = _preBranch;
            }

            var plan = await SophonUpdaterService.BuildUpdatePlanAsync(
                _install, targetBranch, SelectedGenderMode, ChkSkipMissingUgc.IsChecked == true);
            _currentPlan = plan;

            if (!plan.UpdateAvailable)
            {
                LblPlanDownload.Text = "0 MB";
                LblPlanFiles.Text = $"Already on {plan.TargetVersion}";
                LblPlanStubsSaved.Text = "Up to date";
                LblPlanStubsCount.Text = "No update pending";
                LblPlanGenderSaved.Text = "0 GB";
                LblPlanGenderCount.Text = "No pending cutscenes";
                LblPlanUnused.Text = "0 files";
                LblProgressStatus.Text = $"Game is up to date ({plan.CurrentVersion}).";
                BtnStartUpdate.IsEnabled = false;
                return;
            }

            LblPlanDownload.Text = SlimmerEngine.FormatBytes(plan.TotalDownloadBytes);
            LblPlanFiles.Text = $"{plan.PatchCount} HDiffs + {plan.NewFileCount} new ({plan.AlreadyUpToDateCount} verified)";
            LblPlanStubsSaved.Text = SlimmerEngine.FormatBytes(plan.SavedStubBytes);
            LblPlanStubsCount.Text = $"{plan.SkippedExistingStubsCount} stubs/UGC skipped";
            LblPlanGenderSaved.Text = SlimmerEngine.FormatBytes(plan.SavedGenderBytes);
            LblPlanGenderCount.Text = $"{plan.SkippedGenderCutscenesCount} opposite-gender skipped";
            LblPlanUnused.Text = $"{plan.UnusedFilesToDelete.Count} files";
            LblPlanMode.Text = plan.IsPreDownload ? $"Pre-Download ({plan.TargetVersion})"
                : (plan.SupportsDeltaPatch ? "Fast HDiff Delta" : "Chunked Update (Skip Stubs)");

            BtnStartUpdate.Content = plan.IsPreDownload ? $"Pre-Download {plan.TargetVersion}" : $"Update {_install.GameVersion} -> {plan.TargetVersion}";
            BtnStartUpdate.IsEnabled = true;
            LblProgressStatus.Text = $"Ready: {plan.CurrentVersion} -> {plan.TargetVersion}. Download size: {SlimmerEngine.FormatBytes(plan.TotalDownloadBytes)} (Saved {SlimmerEngine.FormatBytes(plan.SavedStubBytes + plan.SavedGenderBytes)} vs HoYoPlay!).";
            App.Logger.Info($"Update plan ready ({plan.CurrentVersion} -> {plan.TargetVersion}): Download {SlimmerEngine.FormatBytes(plan.TotalDownloadBytes)}, skipped {plan.SkippedExistingStubsCount} stubs & {plan.SkippedGenderCutscenesCount} gender files.");
        }
        catch (Exception ex)
        {
            LblProgressStatus.Text = $"Update check failed: {ex.Message}";
            App.Logger.Info($"Update check error: {ex}");
        }
        finally
        {
            BtnCheckUpdate.IsEnabled = true;
        }
    }

    private async void BtnStartUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid || _currentPlan == null || !_currentPlan.UpdateAvailable) return;

        BtnStartUpdate.IsEnabled = false;
        BtnCheckUpdate.IsEnabled = false;
        BtnLaunchGame.IsEnabled = false;
        BtnCancelUpdate.IsEnabled = true;
        _updateCts = new CancellationTokenSource();

        var prog = new Progress<UpdateProgressReport>(r =>
        {
            double pct = r.TotalBytesToDownload > 0 ? Math.Clamp(100.0 * r.BytesDownloaded / r.TotalBytesToDownload, 0, 100) : 0;
            ProgUpdate.Value = pct;
            LblProgressStatus.Text = $"{r.Stage} ({r.CompletedItems}/{r.TotalItems}): {Path.GetFileName(r.CurrentFile)}";
            string mbps = r.SpeedBytesPerSec > 0 ? $"{r.SpeedBytesPerSec / (1024.0 * 1024.0):F1} MB/s" : "";
            string eta = "";
            if (r.SpeedBytesPerSec > 1024 * 50 && r.TotalBytesToDownload > r.BytesDownloaded)
            {
                var rem = TimeSpan.FromSeconds((r.TotalBytesToDownload - r.BytesDownloaded) / r.SpeedBytesPerSec);
                eta = rem.TotalHours >= 1 ? $"  |  ETA {(int)rem.TotalHours}h {rem.Minutes:D2}m" : $"  |  ETA {rem.Minutes:D2}:{rem.Seconds:D2}";
            }
            LblProgressSpeed.Text = $"{SlimmerEngine.FormatBytes(r.BytesDownloaded)} / {SlimmerEngine.FormatBytes(r.TotalBytesToDownload)}  {mbps}{eta}";
        });

        try
        {
            App.Logger.Info($"Starting Sophon Delta Update {_currentPlan.CurrentVersion} -> {_currentPlan.TargetVersion}...");
            await SophonUpdaterService.ExecuteUpdatePlanAsync(_install, _currentPlan, prog, App.Logger.Info, _updateCts.Token);
            ProgUpdate.Value = 100;
            LblProgressStatus.Text = _currentPlan.IsPreDownload
                ? $"Pre-Download {_currentPlan.TargetVersion} complete!"
                : $"Successfully updated to {_currentPlan.TargetVersion}! Manifests & stubs are synced.";
            _currentPlan = null;
            App.MainWin?.RefreshAllViews();

            var dlg = new ContentDialog
            {
                Title = "Update Complete",
                Content = "Genshin Impact has been updated and synchronized by GenshinSlimmer v15 Core.\n\nIf you launch the game and a minor hotfix starts downloading at the door, close the game and run 'Auto-Fetch & Sync' in the Revisions tab.",
                CloseButtonText = "Awesome!",
                XamlRoot = this.XamlRoot
            };
            await dlg.ShowAsync();
        }
        catch (OperationCanceledException)
        {
            LblProgressStatus.Text = "Update cancelled. Any verified files remain staged for resume.";
            App.Logger.Info("Update cancelled by user.");
        }
        catch (Exception ex)
        {
            LblProgressStatus.Text = $"Update error: {ex.Message}";
            App.Logger.Info($"Update failed: {ex}");
            var dlg = new ContentDialog
            {
                Title = "Update Error",
                Content = ex.Message,
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            await dlg.ShowAsync();
        }
        finally
        {
            _updateCts.Dispose();
            _updateCts = null;
            BtnCancelUpdate.IsEnabled = false;
            BtnCheckUpdate.IsEnabled = true;
            RefreshLaunchButtonState();
        }
    }

    private void BtnCancelUpdate_Click(object sender, RoutedEventArgs e)
    {
        _updateCts?.Cancel();
        BtnCancelUpdate.IsEnabled = false;
    }

    private static bool IsGameRunning()
    {
        foreach (var procName in new[] { "GenshinImpact", "YuanShen" })
        {
            Process[] procs = [];
            try
            {
                procs = Process.GetProcessesByName(procName);
                foreach (var p in procs)
                {
                    try
                    {
                        if (!p.HasExited) return true;
                    }
                    catch { return true; }
                }
            }
            catch { }
            finally
            {
                foreach (var p in procs)
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }
        return false;
    }

    private void RefreshLaunchButtonState()
    {
        bool exeExists = _install.IsValid && File.Exists(Path.Combine(_install.GamePath, "GenshinImpact.exe"));
        bool gameRunning = IsGameRunning();

        if (_isLaunching)
        {
            BtnLaunchGame.IsEnabled = false;
            BtnLaunchGame.Content = "Launching...";
        }
        else if (_updateCts != null)
        {
            BtnLaunchGame.IsEnabled = false;
            BtnLaunchGame.Content = "Updating...";
        }
        else if (gameRunning)
        {
            BtnLaunchGame.IsEnabled = false;
            BtnLaunchGame.Content = "Game Running";
        }
        else
        {
            BtnLaunchGame.IsEnabled = exeExists;
            BtnLaunchGame.Content = "Launch Game";
        }
    }

    private async void BtnLaunchGame_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid || _isLaunching || _updateCts != null) return;
        string exe = Path.Combine(_install.GamePath, "GenshinImpact.exe");
        if (!File.Exists(exe)) return;

        if (IsGameRunning())
        {
            RefreshLaunchButtonState();
            App.Logger.Info("Launch blocked: Genshin Impact is already running.");
            await new ContentDialog
            {
                Title = "Game Already Running",
                Content = "Genshin Impact is already running on this PC.",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            }.ShowAsync();
            return;
        }

        _isLaunching = true;
        RefreshLaunchButtonState();
        PnlLaunchAnim.Visibility = Visibility.Visible;
        ProgLaunchAnim.Value = 0;
        LblLaunchAnimPct.Text = "0%";
        LblLaunchAnimText.Text = "Preparing Genshin Impact launch...";

        try
        {
            const int totalSteps = 50; // ~2.5 seconds total launch animation
            for (int step = 1; step <= totalSteps; step++)
            {
                await Task.Delay(50);
                double pct = step * (100.0 / totalSteps);
                ProgLaunchAnim.Value = pct;
                LblLaunchAnimPct.Text = $"{(int)pct}%";

                if (step == 18) LblLaunchAnimText.Text = "Syncing Persistent environment & stubs...";
                else if (step == 38) LblLaunchAnimText.Text = "Starting GenshinImpact.exe...";
            }

            if (IsGameRunning())
            {
                App.Logger.Info("Launch skipped: Genshin Impact was started externally during countdown.");
                return;
            }

            Process.Start(new ProcessStartInfo(exe)
            {
                WorkingDirectory = _install.GamePath,
                UseShellExecute = true
            });
            App.Logger.Info($"Launched {exe}");
            await Task.Delay(350);
        }
        catch (Exception ex)
        {
            App.Logger.Info($"Failed to launch game: {ex.Message}");
            await new ContentDialog
            {
                Title = "Launch Failed",
                Content = ex.Message,
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            }.ShowAsync();
        }
        finally
        {
            PnlLaunchAnim.Visibility = Visibility.Collapsed;
            ProgLaunchAnim.Value = 0;
            _isLaunching = false;
            RefreshLaunchButtonState();
        }
    }

    private async void BtnCreateShortcut_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? launcherExe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(launcherExe) || !File.Exists(launcherExe))
                throw new FileNotFoundException("Could not locate SlimmerLauncher executable path.");

            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string shortcutPath = Path.Combine(desktopDir, "SlimmerLauncher.lnk");
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (!File.Exists(iconPath)) iconPath = $"{launcherExe},0";

            Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new InvalidOperationException("Windows Script Host COM is unavailable.");

            object shell = Activator.CreateInstance(shellType)!;
            try
            {
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [shortcutPath])!;
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [launcherExe]);
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, [Path.GetDirectoryName(launcherExe) ?? AppContext.BaseDirectory]);
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, [iconPath]);
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, ["SlimmerLauncher v1.1 (GenshinSlimmer v15 Engine)"]);
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); } catch { }
            }

            App.Logger.Info($"Created Desktop shortcut: {shortcutPath}");
            await new ContentDialog
            {
                Title = "Desktop Shortcut Created",
                Content = $"Shortcut created at:\n{shortcutPath}",
                CloseButtonText = "Awesome!",
                XamlRoot = this.XamlRoot
            }.ShowAsync();
        }
        catch (Exception ex)
        {
            App.Logger.Info($"Failed to create Desktop shortcut: {ex.Message}");
            await new ContentDialog
            {
                Title = "Shortcut Failed",
                Content = ex.Message,
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            }.ShowAsync();
        }
    }

    private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_install.GamePath}\"") { UseShellExecute = true });
    }
}