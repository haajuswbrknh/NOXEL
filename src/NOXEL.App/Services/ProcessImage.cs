// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Noxel.App.Services;

/// <summary>
/// Where a running program's .exe is, and its icon, for Game profiles. The path is read with
/// PROCESS_QUERY_LIMITED_INFORMATION (what Task Manager uses): no memory access, nothing injected, and only once, when
/// the game is added. The icon comes from Windows' own file thumbnail of the .exe on this PC; no game logos ship with NOXEL.
/// </summary>
internal static class ProcessImage
{
    private const uint QueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, char[] name, ref uint size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>The full .exe path of the first running process with this name, or null.</summary>
    public static string? FindExe(string process)
    {
        System.Diagnostics.Process[] list;
        try { list = System.Diagnostics.Process.GetProcessesByName(process); } catch { return null; }
        try
        {
            foreach (var p in list)
            {
                var h = OpenProcess(QueryLimitedInformation, false, p.Id);
                if (h == IntPtr.Zero) continue;
                try
                {
                    var buf = new char[1024];
                    uint size = (uint)buf.Length;
                    if (QueryFullProcessImageNameW(h, 0, buf, ref size) && size > 0) return new string(buf, 0, (int)size);
                }
                finally { CloseHandle(h); }
            }
        }
        finally { foreach (var p in list) p.Dispose(); }
        return null;
    }

    /// <summary>The .exe's own icon as Windows shows it, or null if the file is gone or has none.</summary>
    public static async Task<BitmapImage?> IconAsync(string? exePath, uint size = 32)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
        try
        {
            var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(exePath);
            using var thumb = await file.GetThumbnailAsync(global::Windows.Storage.FileProperties.ThumbnailMode.SingleItem, size,
                global::Windows.Storage.FileProperties.ThumbnailOptions.UseCurrentScale);
            if (thumb is null || thumb.Size == 0) return null;
            var bmp = new BitmapImage();
            await bmp.SetSourceAsync(thumb);
            return bmp;
        }
        catch { return null; }
    }
}
