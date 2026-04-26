using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using ClipBoard.Models;

namespace ClipBoard.Services;

public sealed class ClipboardWatcher : IDisposable
{
    private readonly DatabaseService _db;
    private readonly AppConfig _config;
    private CancellationTokenSource? _cts;
    private string? _lastTextHash;
    private string? _lastImageHash;

    public event Action<string>? OnClipCaptured;

    public ClipboardWatcher(DatabaseService db, AppConfig? config = null)
    {
        _db = db;
        _config = config ?? new AppConfig();
    }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _ = PollLoop(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    private async Task PollLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                CheckText();
                CheckImage();
            }
            catch (Exception)
            {
            }
            await Task.Delay(_config.PollIntervalMs, ct);
        }
    }

    private void CheckText()
    {
        if (!NativeMethods.OpenClipboard(IntPtr.Zero)) return;
        try
        {
            if (!NativeMethods.IsClipboardFormatAvailable(CF_UNICODETEXT)) return;
            var handle = NativeMethods.GetClipboardData(CF_UNICODETEXT);
            if (handle == IntPtr.Zero) return;
            var ptr = NativeMethods.GlobalLock(handle);
            if (ptr == IntPtr.Zero) return;
            try
            {
                var text = Marshal.PtrToStringUni(ptr);
                if (string.IsNullOrEmpty(text)) return;

                var hash = Sha256(text);
                if (hash == _lastTextHash) return;

                var active = _db.GetActiveWorkspace();
                if (active == null) return;

                if (_db.IsDuplicate(active.Id, hash))
                {
                    _lastTextHash = hash;
                    return;
                }

                var bytes = Encoding.UTF8.GetBytes(text);
                _db.InsertClip(active.Id, "text", text, null, hash, bytes.Length);
                _lastTextHash = hash;
                OnClipCaptured?.Invoke("text");
            }
            finally
            {
                NativeMethods.GlobalUnlock(handle);
            }
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    private void CheckImage()
    {
        var pngBytes = ReadClipboardImageAsPng();
        if (pngBytes == null) return;
        if (pngBytes.Length > _config.MaxImageBytes) return;

        var hash = Sha256(pngBytes);
        if (hash == _lastImageHash) return;

        var active = _db.GetActiveWorkspace();
        if (active == null) return;

        if (_db.IsDuplicate(active.Id, hash))
        {
            _lastImageHash = hash;
            return;
        }

        var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var filename = $"{ts}_{hash[..4]}.png";
        var imagesDir = AppPaths.GetImagesDir(active.Name);
        Directory.CreateDirectory(imagesDir);
        File.WriteAllBytes(Path.Combine(imagesDir, filename), pngBytes);

        var relPath = $"images/{filename}";
        _db.InsertClip(active.Id, "image", null, relPath, hash, pngBytes.Length);
        _lastImageHash = hash;
        OnClipCaptured?.Invoke("image");
    }

    private static byte[]? ReadClipboardImageAsPng()
    {
        if (!NativeMethods.OpenClipboard(IntPtr.Zero)) return null;
        try
        {
            uint cfPng = NativeMethods.RegisterClipboardFormatW("PNG");
            if (cfPng != 0 && NativeMethods.IsClipboardFormatAvailable((int)cfPng))
            {
                var data = ReadGlobalHandle(NativeMethods.GetClipboardData((int)cfPng));
                if (data != null && IsPngSignature(data)) return data;
            }

            int dibFormat = NativeMethods.IsClipboardFormatAvailable(CF_DIBV5) ? CF_DIBV5
                          : NativeMethods.IsClipboardFormatAvailable(CF_DIB) ? CF_DIB
                          : 0;
            if (dibFormat == 0) return null;

            var dib = ReadGlobalHandle(NativeMethods.GetClipboardData(dibFormat));
            if (dib == null) return null;

            var bmp = WrapDibAsBmpFile(dib);
            if (bmp == null) return null;

            using var bmpStream = new MemoryStream(bmp);
            using var bitmap = new Bitmap(bmpStream);
            using var pngStream = new MemoryStream();
            bitmap.Save(pngStream);
            return pngStream.ToArray();
        }
        catch
        {
            return null;
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    private static byte[]? ReadGlobalHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return null;
        var ptr = NativeMethods.GlobalLock(handle);
        if (ptr == IntPtr.Zero) return null;
        try
        {
            var size = (int)NativeMethods.GlobalSize(handle).ToInt64();
            if (size <= 0) return null;
            var data = new byte[size];
            Marshal.Copy(ptr, data, 0, size);
            return data;
        }
        finally
        {
            NativeMethods.GlobalUnlock(handle);
        }
    }

    private static bool IsPngSignature(byte[] data) =>
        data.Length >= 8 &&
        data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
        data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;

    private static byte[]? WrapDibAsBmpFile(byte[] dib)
    {
        if (dib.Length < 40) return null;

        int headerSize = BitConverter.ToInt32(dib, 0);
        if (headerSize < 40 || headerSize > dib.Length) return null;

        short bpp = BitConverter.ToInt16(dib, 14);
        int compression = BitConverter.ToInt32(dib, 16);
        int colorsUsed = BitConverter.ToInt32(dib, 32);

        int extra;
        if (bpp <= 8)
        {
            if (colorsUsed == 0) colorsUsed = 1 << bpp;
            extra = colorsUsed * 4;
        }
        else if (headerSize == 40 && compression == 3)
        {
            extra = 12;
        }
        else if (headerSize == 40 && compression == 6)
        {
            extra = 16;
        }
        else
        {
            extra = 0;
        }

        int pixelOffset = 14 + headerSize + extra;
        int fileSize = 14 + dib.Length;

        var bmp = new byte[fileSize];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.GetBytes(fileSize).CopyTo(bmp, 2);
        BitConverter.GetBytes(pixelOffset).CopyTo(bmp, 10);
        Buffer.BlockCopy(dib, 0, bmp, 14, dib.Length);
        return bmp;
    }

    private static string Sha256(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static string Sha256(byte[] data)
    {
        var bytes = SHA256.HashData(data);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public void Dispose()
    {
        Stop();
    }

    private const int CF_UNICODETEXT = 13;
    private const int CF_DIB = 8;
    private const int CF_DIBV5 = 17;

    private static class NativeMethods
    {
        [DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] public static extern bool CloseClipboard();
        [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(int format);
        [DllImport("user32.dll")] public static extern IntPtr GetClipboardData(int uFormat);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormatW(string lpszFormat);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalSize(IntPtr hMem);
    }
}
