// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Diagnostics;
using System.Runtime.InteropServices;
using Noxel.Core.Infrastructure;

namespace Noxel.Windows.SystemIntegration;

/// <summary>
/// Tells which program is in front, for game profiles. Windows sends an event when the foreground window changes
/// (SetWinEventHook, out of context): nothing is injected into any program, nothing polls, and no program's memory is
/// read. The process name comes from the system's process list. To notice a game closing, NOXEL waits on the
/// process with the same limited "is it still running" access Task Manager uses.
/// The hook lives on the native host thread, which already runs a message loop.
/// </summary>
public sealed unsafe class ForegroundWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
        delegate* unmanaged<IntPtr, uint, IntPtr, int, int, uint, uint, void> callback, uint idProcess, uint idThread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    private static ForegroundWatcher? _instance;
    private readonly NativeHost _host;
    private IntPtr _hook;
    private readonly Dictionary<int, Process> _exitWatches = new();
    private readonly object _lock = new();

    /// <summary>Raised on the native host thread with the process name (no ".exe") and id.</summary>
    public event Action<string, int>? ForegroundChanged;
    /// <summary>Raised on a thread-pool thread when a watched process exits.</summary>
    public event Action<int>? ProcessExited;

    public bool IsRunning => _hook != IntPtr.Zero;

    public ForegroundWatcher(NativeHost host) { _host = host; }

    public void Start()
    {
        _host.Invoke(() =>
        {
            if (_hook != IntPtr.Zero) return;
            _instance = this;
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, &OnWinEvent, 0, 0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            if (_hook == IntPtr.Zero) Log.Info("Game profiles: the foreground hook could not be set.");
            else Report(GetForegroundWindow());   // a game that is already in front counts too
        });
    }

    public void Stop()
    {
        _host.Invoke(() =>
        {
            if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        });
        StopExitWatches();
    }

    [UnmanagedCallersOnly]
    private static void OnWinEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try { _instance?.Report(hwnd); }
        catch (Exception ex) { Log.Error("Foreground event", ex); }
    }

    private void Report(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return;
        var name = ProcessNameOf((int)pid);
        if (name is not null) ForegroundChanged?.Invoke(name, (int)pid);
    }

    /// <summary>The process name (without ".exe") from the system's process list, or null when it has already exited.</summary>
    public static string? ProcessNameOf(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch { return null; }
    }

    /// <summary>Raises <see cref="ProcessExited"/> when the process ends. False when Windows doesn't allow waiting on it.</summary>
    public bool WatchExit(int pid)
    {
        lock (_lock)
        {
            if (_exitWatches.ContainsKey(pid)) return true;
            try
            {
                var p = Process.GetProcessById(pid);
                p.EnableRaisingEvents = true;
                p.Exited += (_, _) => OnExited(pid);
                _exitWatches[pid] = p;
                if (p.HasExited) { OnExited(pid); }
                return true;
            }
            catch (Exception ex)
            {
                Log.Info($"Game profiles: can't wait for process {pid} to close ({ex.Message}).");
                return false;
            }
        }
    }

    /// <summary>True while the process is still running (from the system's process list).</summary>
    public static bool IsAlive(int pid) => ProcessNameOf(pid) is not null;

    private void OnExited(int pid)
    {
        lock (_lock)
        {
            if (!_exitWatches.Remove(pid, out var p)) return;
            p.Dispose();
        }
        ProcessExited?.Invoke(pid);
    }

    private void StopExitWatches()
    {
        lock (_lock)
        {
            foreach (var p in _exitWatches.Values) { try { p.Dispose(); } catch { } }
            _exitWatches.Clear();
        }
    }

    public void Dispose()
    {
        try { Stop(); } catch (Exception ex) { Log.Error("Foreground watcher", ex); }
        if (_instance == this) _instance = null;
    }
}
