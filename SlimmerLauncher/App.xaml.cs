using Microsoft.UI.Xaml;
using SlimmerLauncher.Services;

namespace SlimmerLauncher;

public partial class App : Application
{
    public static MainWindow? MainWin { get; private set; }
    public static LogService Logger { get; } = new();

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        MainWin = new MainWindow();
        MainWin.Activate();
    }
}