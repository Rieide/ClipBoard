using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ClipBoard.Services;

public static class NativeClipboard
{
    public static void SetImage(byte[] pngBytes)
    {
        if (pngBytes == null || pngBytes.Length == 0) return;

        var dibv5 = BuildDibV5FromPng(pngBytes);

        if (!NativeMethods.OpenClipboard(IntPtr.Zero))
            throw new InvalidOperationException(LocalizationService.Instance["error.clipboard_open"]);
        try
        {
            NativeMethods.EmptyClipboard();

            // CF_DIBV5: covers Word / Paint / PowerPoint / QQ / most legacy apps.
            // Windows synthesizes CF_DIB and CF_BITMAP from CF_DIBV5 automatically.
            if (dibv5 != null)
                WriteFormat(CF_DIBV5, dibv5);

            // Registered "PNG": apps that prefer PNG (Chrome, Edge, image editors)
            // get a lossless copy with alpha intact.
            uint cfPng = NativeMethods.RegisterClipboardFormatW("PNG");
            if (cfPng != 0)
                WriteFormat((int)cfPng, pngBytes);
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    private static byte[]? BuildDibV5FromPng(byte[] pngBytes)
    {
        try
        {
            using var ms = new MemoryStream(pngBytes);
            using var src = new Bitmap(ms);

            int w = src.PixelSize.Width;
            int h = src.PixelSize.Height;
            if (w <= 0 || h <= 0) return null;

            int stride = w * 4;
            int pixelByteCount = stride * h;

            // Render source bitmap into a known-format Bgra8888 framebuffer.
            // This handles palette / Rgb24 / Rgba8888 sources uniformly.
            var wb = new WriteableBitmap(
                new PixelSize(w, h),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Unpremul);

            byte[] bgra;
            using (var fb = wb.Lock())
            {
                src.CopyPixels(new PixelRect(0, 0, w, h), fb.Address, fb.RowBytes * h, fb.RowBytes);
                bgra = new byte[fb.RowBytes * h];
                Marshal.Copy(fb.Address, bgra, 0, bgra.Length);
            }

            const int headerSize = 124; // BITMAPV5HEADER
            var dib = new byte[headerSize + pixelByteCount];

            void WI32(int off, int v) => BitConverter.GetBytes(v).CopyTo(dib, off);
            void WU32(int off, uint v) => BitConverter.GetBytes(v).CopyTo(dib, off);
            void WI16(int off, short v) => BitConverter.GetBytes(v).CopyTo(dib, off);

            WI32(0, headerSize);          // bV5Size
            WI32(4, w);                   // bV5Width
            WI32(8, h);                   // bV5Height — positive = bottom-up rows
            WI16(12, 1);                  // bV5Planes
            WI16(14, 32);                 // bV5BitCount
            WI32(16, 3);                  // bV5Compression = BI_BITFIELDS
            WI32(20, pixelByteCount);     // bV5SizeImage
            WU32(40, 0x00FF0000);         // bV5RedMask
            WU32(44, 0x0000FF00);         // bV5GreenMask
            WU32(48, 0x000000FF);         // bV5BlueMask
            WU32(52, 0xFF000000);         // bV5AlphaMask
            WU32(56, 0x73524742);         // bV5CSType = LCS_sRGB ('sRGB' little-endian fourcc)
            WI32(108, 4);                 // bV5Intent = LCS_GM_IMAGES

            // Pixel data: flip top-down framebuffer to bottom-up DIB rows.
            for (int y = 0; y < h; y++)
            {
                int srcOff = (h - 1 - y) * stride;
                int dstOff = headerSize + y * stride;
                Buffer.BlockCopy(bgra, srcOff, dib, dstOff, stride);
            }

            return dib;
        }
        catch
        {
            return null;
        }
    }

    private static void WriteFormat(int format, byte[] data)
    {
        var hMem = NativeMethods.GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)data.Length);
        if (hMem == IntPtr.Zero) return;

        var ptr = NativeMethods.GlobalLock(hMem);
        if (ptr == IntPtr.Zero)
        {
            NativeMethods.GlobalFree(hMem);
            return;
        }
        try
        {
            Marshal.Copy(data, 0, ptr, data.Length);
        }
        finally
        {
            NativeMethods.GlobalUnlock(hMem);
        }

        // SetClipboardData takes ownership on success; on failure we free.
        if (NativeMethods.SetClipboardData(format, hMem) == IntPtr.Zero)
            NativeMethods.GlobalFree(hMem);
    }

    private const int CF_DIBV5 = 17;
    private const uint GMEM_MOVEABLE = 0x0002;

    private static class NativeMethods
    {
        [DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] public static extern bool CloseClipboard();
        [DllImport("user32.dll")] public static extern bool EmptyClipboard();
        [DllImport("user32.dll")] public static extern IntPtr SetClipboardData(int uFormat, IntPtr hMem);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormatW(string lpszFormat);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalFree(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr hMem);
    }
}
