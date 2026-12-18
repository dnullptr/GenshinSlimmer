using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SlimmerLauncher.Models;
using SlimmerLauncher.Services;

namespace SlimmerLauncher.Views;

public sealed partial class SlimmerView : UserControl
{
    private GameInstallStatus _install = new() { IsValid = false };
    public ObservableCollection<RegionCategoryRow> Rows { get; } = [];

    public SlimmerView()
    {
        InitializeComponent();
        CategoryList.ItemsSource = Rows;
    }

    public async void BindInstall(GameInstallStatus install)
    {
        _install = install;
        if (!install.IsValid)
        {
            Rows.Clear();
            LblTotalActive.Text = "0 MB";
            LblSelectedSize.Text = "(0 MB selected)";
            LblFilesSummary.Text = "No valid game path";
            LblManifestSynced.Text = "0 synced";
            LblPkgStatus.Text = "0 entries patched";
            return;
        }

        var prevChecks = Rows.ToDictionary(r => r.Definition.Id, r => r.IsSelected);
        var (scanned, activeTotalBytes, activeCount, stubCount) = await Task.Run(() =>
        {
            var sc = SlimmerEngine.ScanCategories(install.GamePath, prevChecks.Count > 0 ? prevChecks : null);
            var dActive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var dStub = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long actBytes = 0;
            foreach (var row in sc)
            {
                foreach (var f in row.MatchedFiles)
                {
                    long sz = new FileInfo(f).Length;
                    if (sz == 0) dStub.Add(f);
                    else if (dActive.Add(f)) actBytes += sz;
                }
            }
            return (sc, actBytes, dActive.Count, dStub.Count);
        });

        Rows.Clear();
        foreach (var row in scanned) Rows.Add(row);

        LblTotalActive.Text = SlimmerEngine.FormatBytes(activeTotalBytes);
        LblFilesSummary.Text = $"{activeCount} active files / {stubCount} stubbed (0KB)";
        LblManifestSynced.Text = $"{install.ManifestSyncedCount} synced";
        LblPkgStatus.Text = $"{install.PkgVersionSyncedCount} entries patched";
        UpdateSelectedTotal();
    }

    private List<string> GetSelectedDistinctFiles()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var row in Rows)
        {
            if (!row.IsSelected) continue;
            foreach (var f in row.MatchedFiles)
            {
                if (seen.Add(f)) list.Add(f);
            }
        }
        return list;
    }

    private void UpdateSelectedTotal()
    {
        long bytes = 0;
        foreach (var f in GetSelectedDistinctFiles())
        {
            try { bytes += new FileInfo(f).Length; } catch { }
        }
        LblSelectedSize.Text = $"({SlimmerEngine.FormatBytes(bytes)} selected)";
    }

    private void RowCheck_Click(object sender, RoutedEventArgs e) => UpdateSelectedTotal();

    private void BtnPresetBoy_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in Rows) r.IsSelected = r.Definition.SafePreset || r.Definition.Id == "Boy";
        UpdateSelectedTotal();
        App.Logger.Info("Applied preset: Up to 7.2 + Boy cutscenes (keeps 7.3 AQ).");
    }

    private void BtnPresetGirl_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in Rows) r.IsSelected = r.Definition.SafePreset || r.Definition.Id == "Girl";
        UpdateSelectedTotal();
        App.Logger.Info("Applied preset: Up to 7.2 + Girl cutscenes (keeps 7.3 AQ).");
    }

    private void BtnPresetNoGender_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in Rows) r.IsSelected = r.Definition.SafePreset;
        UpdateSelectedTotal();
        App.Logger.Info("Applied preset: Up to 7.2 (without gender cutscenes; keeps 7.3 AQ).");
    }

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in Rows) r.IsSelected = !r.Definition.IsGenderOption;
        UpdateSelectedTotal();
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in Rows) r.IsSelected = false;
        UpdateSelectedTotal();
    }

    private async void BtnStubSelected_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        var selected = GetSelectedDistinctFiles();
        var active = selected.Where(f => File.Exists(f) && new FileInfo(f).Length > 0).ToList();

        if (active.Count == 0)
        {
            int s = await Task.Run(() => SlimmerEngine.SyncManifests(_install.GamePath));
            App.Logger.Info($"Selected files already 0KB. Re-synced {s} manifest entries & cleared .tmp/remote files.");
            App.MainWin?.RefreshAllViews();
            return;
        }

        long bytes = active.Sum(f => new FileInfo(f).Length);
        bool warn73 = Rows.Any(r => r.Definition.Id == "Snezhnaya73" && r.IsSelected);
        string warnMsg = warn73 ? "\n\nWARNING: 'Snezhnaya 7.3' is checked! Ensure you finished the 7.3 Archon Quest first." : "";

        var dlg = new ContentDialog
        {
            Title = "Confirm Stub & Manifest Sync",
            Content = $"Stub {active.Count} active files ({SlimmerEngine.FormatBytes(bytes)}) to 0KB and synchronize res_versions_persist?{warnMsg}",
            PrimaryButtonText = "Stub & Sync",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;

        var (count, freed, synced) = await Task.Run(() =>
        {
            var (c, fr) = SlimmerEngine.StubFiles(active);
            var sy = SlimmerEngine.SyncManifests(_install.GamePath);
            return (c, fr, sy);
        });

        App.Logger.Info($"Stubbed {count} files (freed {SlimmerEngine.FormatBytes(freed)}) and synchronized {synced} manifest entries.");
        App.MainWin?.RefreshAllViews();
    }

    private async void BtnSyncManifest_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        int synced = await Task.Run(() => SlimmerEngine.SyncManifests(_install.GamePath));
        App.Logger.Info($"Manifest sync complete: {synced} entries synced & .tmp/*versions_remote* cleaned.");
        App.MainWin?.RefreshAllViews();
    }

    private async void BtnSyncPkg_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        var dlg = new ContentDialog
        {
            Title = "Launcher pkg_version Sync",
            Content = "Register 0KB stubs in local pkg_version (backup kept at pkg_version.bak).\nClose HoYoPlay launcher before syncing or reverting.",
            PrimaryButtonText = "Sync pkg_version",
            SecondaryButtonText = "Revert from .bak",
            CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot
        };
        var res = await dlg.ShowAsync();
        if (res == ContentDialogResult.Primary)
        {
            int n = await Task.Run(() => SlimmerEngine.SyncPkgVersion(_install.GamePath));
            App.Logger.Info($"Synced {n} stubbed entries in pkg_version.");
            App.MainWin?.RefreshAllViews();
        }
        else if (res == ContentDialogResult.Secondary)
        {
            int n = await Task.Run(() => SlimmerEngine.RestorePkgVersion(_install.GamePath));
            App.Logger.Info($"Reverted {n} entries in pkg_version from pkg_version.bak.");
            App.MainWin?.RefreshAllViews();
        }
    }

    private async void BtnUnlock_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        var selected = GetSelectedDistinctFiles();
        if (selected.Count == 0)
        {
            await new ContentDialog { Title = "Nothing Selected", Content = "Check at least one category first.", CloseButtonText = "OK", XamlRoot = this.XamlRoot }.ShowAsync();
            return;
        }

        var dlg = new ContentDialog
        {
            Title = "Unlock / Restore Selected Categories",
            Content = $"Selected {selected.Count} files.\n• Delete Stubs & Restore Manifest: deletes 0KB files & restores manifest entries so the game can re-download originals.\n• Strip Legacy ACLs Only: removes old Deny Write permissions and re-syncs manifests.",
            PrimaryButtonText = "Delete & Restore",
            SecondaryButtonText = "Strip ACLs Only",
            CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot
        };
        var res = await dlg.ShowAsync();
        if (res == ContentDialogResult.Primary)
        {
            var (rmM, rmP) = await Task.Run(() =>
            {
                var names = new List<string>();
                foreach (var f in selected)
                {
                    try
                    {
                        SlimmerEngine.RemoveFileLock(f);
                        if (File.Exists(f)) File.Delete(f);
                        names.Add(Path.GetFileName(f));
                    }
                    catch { }
                }
                int m = SlimmerEngine.RestoreManifestEntries(_install.GamePath, names);
                int p = SlimmerEngine.RestorePkgVersion(_install.GamePath, names);
                return (m, p);
            });
            App.Logger.Info($"Removed {selected.Count} files, restored {rmM} manifest entries and {rmP} pkg_version entries.");
            App.MainWin?.RefreshAllViews();
        }
        else if (res == ContentDialogResult.Secondary)
        {
            int s = await Task.Run(() =>
            {
                foreach (var f in selected) SlimmerEngine.RemoveFileLock(f);
                return SlimmerEngine.SyncManifests(_install.GamePath);
            });
            App.Logger.Info($"Stripped legacy ACLs from {selected.Count} files and synced {s} manifest entries.");
            App.MainWin?.RefreshAllViews();
        }
    }

    private async void BtnCompress_Click(object sender, RoutedEventArgs e)
    {
        if (!_install.IsValid) return;
        var dlg = new ContentDialog
        {
            Title = "Confirm NTFS LZX Compression",
            Content = $"Run compact.exe /EXE:LZX recursively on:\n{_install.GamePath}\n\nThis runs in an external console window and can take 10-30 minutes.",
            PrimaryButtonText = "Start Compression",
            CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            SlimmerEngine.LaunchLzxCompressionWindow(_install.GamePath);
            App.Logger.Info("Started NTFS LZX compression window (compact.exe).");
        }
    }
}