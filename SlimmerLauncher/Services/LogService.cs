using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using Microsoft.UI.Dispatching;

namespace SlimmerLauncher.Services;

public sealed class LogService
{
    private readonly object _fileLock = new();
    private readonly string _logFilePath;
    private DispatcherQueue? _uiQueue;

    public ObservableCollection<string> Entries { get; } = [];
    public event Action<string>? EntryAdded;

    public LogService()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher");
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, "slimmer.log");
    }

    public void AttachDispatcher(DispatcherQueue queue) => _uiQueue = queue;

    public void Info(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_fileLock)
        {
            try { File.AppendAllText(_logFilePath, line + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        if (_uiQueue != null)
        {
            _uiQueue.TryEnqueue(() => AddToUi(line));
        }
        else
        {
            AddToUi(line);
        }
    }

    public void Clear()
    {
        if (_uiQueue != null) _uiQueue.TryEnqueue(() => Entries.Clear());
        else Entries.Clear();
    }

    private void AddToUi(string line)
    {
        if (Entries.Count > 1200) Entries.RemoveAt(0);
        Entries.Add(line);
        EntryAdded?.Invoke(line);
    }
}