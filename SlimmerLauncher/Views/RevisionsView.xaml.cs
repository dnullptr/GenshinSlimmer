using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;
using Windows.UI;

namespace SlimmerLauncher.Views;

public sealed partial class RevisionsView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };

    public RevisionsView()
    {
        InitializeComponent();
    }

    public void BindInstall(GameInstallStatus install)
    {
        _install = install;
        if (!install.IsValid)
        {
            LblVersionString.Text = "No valid game install detected";
            LblLocalR.Text = "--";
            LblLocalEternal.Text = "--";
            LblLocalS.Text = "--";
            LblLocalD.Text = "--";
            return;
        }

        LblVersionString.Text = install.FullVersionString;
        LblLocalR.Text = install.LocalResRevision;
        LblLocalEternal.Text = install.LocalResRevisionEternal;
        LblLocalS.Text = install.LocalSilenceRevision;
        LblLocalD.Text = install.LocalDataRevision;
        if (string.IsNullOrWhiteSpace(TxtManualR.Text) && install.LocalResRevision != "?")
        {
            TxtManualR.Text = install.LocalResRevision;
        }
    }

    private async Task<LiveRevisionResult?> RunServerQueryAsync()
    {
        if (!_install.IsValid) return null;
        BtnQueryServer.IsEnabled = false;
        BtnAutoFetchSync.IsEnabled = false;
        LblServerSource.Text = "Querying HoYoverse live dispatch server...";

        try
        {
            var customSeed = string.IsNullOrWhiteSpace(TxtCustomSeed.Text) ? null : TxtCustomSeed.Text.Trim();
            var live = await DispatchRevisionService.FetchLiveRevisionsAsync(_install.GamePath, customSeed);
            if (live.Success)
            {
                bool match = _install.LocalResRevision == live.ResRevision && _install.LocalResRevisionEternal == live.ResRevision;
                LblServerSource.Text = $"{live.Source} — {(match ? "UP TO DATE" : "NEW SILENT UPDATE DETECTED!")}";
                LblServerSource.Foreground = new SolidColorBrush(match ? Color.FromArgb(255, 63, 185, 80) : Color.FromArgb(255, 227, 179, 65));
                LblServerNumbers.Text = $"Server R: {live.ResRevision}  |  Server S: {live.SilenceRevision}  |  Server D: {live.DataRevision}";
                TxtManualR.Text = live.ResRevision;
                App.Logger.Info($"Live Dispatch ({live.Source}): R={live.ResRevision}, S={live.SilenceRevision}, D={live.DataRevision}");
                return live;
            }
            else
            {
                LblServerSource.Text = live.ErrorMessage;
                LblServerSource.Foreground = new SolidColorBrush(Color.FromArgb(255, 255, 123, 114));
                LblServerNumbers.Text = $"Local R: {_install.LocalResRevision}  |  Live R: unavailable (seed rejected) — use custom seed, cache_versions_*, or Manual R";
                App.Logger.Info($"Live Dispatch failed: {live.ErrorMessage}");
                return null;
            }
        }
        finally
        {
            BtnQueryServer.IsEnabled = true;
            BtnAutoFetchSync.IsEnabled = true;
        }
    }

    private async void BtnQueryServer_Click(object sender, RoutedEventArgs e) => await RunServerQueryAsync();

    private async void BtnAutoFetchSync_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        var live = await RunServerQueryAsync();
        if (live == null || !live.Success)
        {
            await new ContentDialog
            {
                Title = "Auto-Fetch Failed",
                Content = live?.ErrorMessage ?? "Could not retrieve live revision automatically. Check connection or enter an R-number manually below.",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            }.ShowAsync();
            return;
        }

        int synced = await Task.Run(() =>
        {
            DispatchRevisionService.ApplyResourceRevision(_install.GamePath, live.ResRevision, live.SilenceRevision, live.DataRevision, live.AudioRevision);
            return SlimmerEngine.SyncManifests(_install.GamePath);
        });

        App.Logger.Info($"Auto-Synced R{live.ResRevision} (+ res_revision_eternal), cleared .tmp/remote files, synced {synced} manifest entries.");
        App.MainWin?.RefreshAllViews();
    }

    private async void BtnManualApply_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        try
        {
            string val = TxtManualR.Text.Trim().TrimStart('R', 'r');
            int synced = await Task.Run(() =>
            {
                DispatchRevisionService.ApplyResourceRevision(_install.GamePath, val, null, null, val);
                return SlimmerEngine.SyncManifests(_install.GamePath);
            });
            App.Logger.Info($"Manually set R{val} (+ res_revision_eternal), cleared .tmp/remote files, synced {synced} manifest entries.");
            App.MainWin?.RefreshAllViews();
        }
        catch (Exception ex)
        {
            await new ContentDialog { Title = "Invalid Revision", Content = ex.Message, CloseButtonText = "OK", XamlRoot = this.XamlRoot }.ShowAsync();
        }
    }

    private async void BtnCleanTmp_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        await Task.Run(() => SlimmerEngine.PurgeDownloadArtifacts(_install.GamePath));
        App.Logger.Info("Cleaned Persistent\\VideoAssets\\*.tmp and *versions_remote* files.");
    }
}