using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace SlimmerLauncher.Views;

public sealed partial class LogAboutView : UserControl
{
    public ObservableCollection<string> Entries => App.Logger.Entries;

    public LogAboutView()
    {
        InitializeComponent();
        App.Logger.EntryAdded += _ =>
        {
            if (Entries.Count > 0) LogListView.ScrollIntoView(Entries[^1]);
        };
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e) => App.Logger.Clear();

    private void BtnOpenLogs_Click(object sender, RoutedEventArgs e)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    private void BtnGitHub_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://github.com/dnullptr/GenshinSlimmer") { UseShellExecute = true });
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