using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
        if (!NativeMethods.OpenClipboard(IntPtr.Zero)) return;
        try
        {
            if (!NativeMethods.IsClipboardFormatAvailable(CF_DIB)) return;
            var handle = NativeMethods.GetClipboardData(CF_DIB);
            if (handle == IntPtr.Zero) return;
            var ptr = NativeMethods.GlobalLock(handle);
            if (ptr == IntPtr.Zero) return;
            try
            {
                var size = NativeMethods.GlobalSize(handle);
                if (size == IntPtr.Zero) return;

                var data = new byte[size.ToInt64()];
                Marshal.Copy(ptr, data, 0, data.Length);

                if (data.Length > _config.MaxImageBytes) return;

                var hash = Sha256(data);
                if (hash == _lastImageHash) return;

                var active = _db.GetActiveWorkspace();
                if (active == null) return;

                if (_db.IsDuplicate(active.Id, hash))
                {
                    _lastImageHash = hash;
                    return;
                }

                var png = ConvertDibToPng(data);
                if (png == null) return;

                var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var filename = $"{ts}_{hash[..4]}.png";
                var imagesDir = AppPaths.GetImagesDir(active.Name);
                Directory.CreateDirectory(imagesDir);
                File.WriteAllBytes(Path.Combine(imagesDir, filename), png);

                var relPath = $"images/{filename}";
                _db.InsertClip(active.Id, "image", null, relPath, hash, png.Length);
                _lastImageHash = hash;
                OnClipCaptured?.Invoke("image");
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

    private static byte[]? ConvertDibToPng(byte[] dibData)
    {
        if (dibData.Length < 40) return null;

        int headerSize = BitConverter.ToInt32(dibData, 0);
        int width = BitConverter.ToInt32(dibData, 4);
        int height = BitConverter.ToInt32(dibData, 8);
        short bpp = BitConverter.ToInt16(dibData, 14);

        if (bpp < 16) return null;

        int absHeight = Math.Abs(height);
        bool topDown = height < 0;

        int stride = ((width * bpp + 31) / 32) * 4;
        int compression = BitConverter.ToInt32(dibData, 16);
        int imageSize = BitConverter.ToInt32(dibData, 20);
        if (imageSize == 0) imageSize = stride * absHeight;

        int pixelDataOffset = headerSize;
        if (headerSize >= 52 && compression == 3)
            pixelDataOffset = headerSize + 12;

        if (pixelDataOffset + imageSize > dibData.Length) return null;

        byte colorType = (byte)(bpp == 32 ? 6 : 2);

        var rawFiltered = new byte[absHeight * (1 + stride)];
        for (int y = 0; y < absHeight; y++)
        {
            int srcRow = topDown ? y : absHeight - 1 - y;
            int dstOff = y * (1 + stride);
            rawFiltered[dstOff] = 0;

            for (int x = 0; x < width; x++)
            {
                if (bpp == 32)
                {
                    int si = pixelDataOffset + srcRow * stride + x * 4;
                    rawFiltered[dstOff + 1 + x * 4 + 0] = dibData[si + 2];
                    rawFiltered[dstOff + 1 + x * 4 + 1] = dibData[si + 1];
                    rawFiltered[dstOff + 1 + x * 4 + 2] = dibData[si + 0];
                    rawFiltered[dstOff + 1 + x * 4 + 3] = dibData[si + 3];
                }
                else
                {
                    int si = pixelDataOffset + srcRow * stride + x * 3;
                    rawFiltered[dstOff + 1 + x * 3 + 0] = dibData[si + 2];
                    rawFiltered[dstOff + 1 + x * 3 + 1] = dibData[si + 1];
                    rawFiltered[dstOff + 1 + x * 3 + 2] = dibData[si + 0];
                }
            }
        }

        byte[] compressed;
        using (var cms = new MemoryStream())
        {
            using (var ds = new DeflateStream(cms, CompressionLevel.Optimal, leaveOpen: true))
            {
                ds.Write(rawFiltered, 0, rawFiltered.Length);
            }
            compressed = cms.ToArray();
        }

        var zlibData = new byte[2 + compressed.Length + 4];
        zlibData[0] = 0x78;
        zlibData[1] = 0x01;
        Buffer.BlockCopy(compressed, 0, zlibData, 2, compressed.Length);
        var adler = Adler32(rawFiltered);
        zlibData[^4] = (byte)(adler >> 24);
        zlibData[^3] = (byte)(adler >> 16);
        zlibData[^2] = (byte)(adler >> 8);
        zlibData[^1] = (byte)adler;

        var ms = new MemoryStream();
        using (var writer = new BinaryWriter(ms, Encoding.Default, leaveOpen: true))
        {
            writer.Write(0x89504E47);
            writer.Write(0x0D0A1A0A);

            var ihdr = new byte[13];
            ihdr[0] = (byte)(width >> 24); ihdr[1] = (byte)(width >> 16);
            ihdr[2] = (byte)(width >> 8); ihdr[3] = (byte)width;
            ihdr[4] = (byte)(absHeight >> 24); ihdr[5] = (byte)(absHeight >> 16);
            ihdr[6] = (byte)(absHeight >> 8); ihdr[7] = (byte)absHeight;
            ihdr[8] = 8;
            ihdr[9] = colorType;
            WriteChunk(writer, 0x49484452, ihdr);
            WriteChunk(writer, 0x49444154, zlibData);
            WriteChunk(writer, 0x49454E44, []);
        }

        return ms.ToArray();
    }

    private static uint Adler32(byte[] data)
    {
        uint a = 1, b = 0;
        foreach (byte d in data)
        {
            a = (a + d) % 65521;
            b = (b + a) % 65521;
        }
        return (b << 16) | a;
    }

    private static void WriteChunk(BinaryWriter w, uint type, byte[] data)
    {
        w.Write(new byte[] { (byte)(data.Length >> 24), (byte)(data.Length >> 16),
                              (byte)(data.Length >> 8), (byte)data.Length });

        var typeBytes = new byte[] { (byte)(type >> 24), (byte)(type >> 16),
                                      (byte)(type >> 8), (byte)type };
        w.Write(typeBytes);
        if (data.Length > 0) w.Write(data);

        var crcInput = new byte[data.Length + 4];
        Buffer.BlockCopy(typeBytes, 0, crcInput, 0, 4);
        if (data.Length > 0) Buffer.BlockCopy(data, 0, crcInput, 4, data.Length);

        uint crcVal = Crc32(crcInput);
        w.Write(new byte[] { (byte)(crcVal >> 24), (byte)(crcVal >> 16),
                              (byte)(crcVal >> 8), (byte)crcVal });
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc >> 1) ^ (crc & 1) * 0xEDB88320;
        }
        return ~crc;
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

    private static class NativeMethods
    {
        [DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] public static extern bool CloseClipboard();
        [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(int format);
        [DllImport("user32.dll")] public static extern IntPtr GetClipboardData(int uFormat);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalSize(IntPtr hMem);
    }
}
