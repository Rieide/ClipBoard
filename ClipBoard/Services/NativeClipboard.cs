using System;
using System.Runtime.InteropServices;

namespace ClipBoard.Services;

public static class NativeClipboard
{
    public static void SetImage(byte[] pngData)
    {
        if (!NativeMethods.OpenClipboard(IntPtr.Zero))
            throw new InvalidOperationException("无法打开剪贴板");
        try
        {
            NativeMethods.EmptyClipboard();

            var cfPng = (int)NativeMethods.RegisterClipboardFormatW("PNG");
            WriteClipboard(cfPng, pngData);
        }
        finally
        {
            NativeMethods.CloseClipboard();
        }
    }

    private static void WriteClipboard(int format, byte[] data)
    {
        var hMem = NativeMethods.GlobalAlloc(0x0002, (UIntPtr)data.Length);
        var ptr = NativeMethods.GlobalLock(hMem);
        try
        {
            Marshal.Copy(data, 0, ptr, data.Length);
        }
        finally
        {
            NativeMethods.GlobalUnlock(hMem);
        }
        NativeMethods.SetClipboardData(format, hMem);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")] public static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] public static extern bool CloseClipboard();
        [DllImport("user32.dll")] public static extern bool EmptyClipboard();
        [DllImport("user32.dll")] public static extern IntPtr SetClipboardData(int uFormat, IntPtr hMem);
        [DllImport("user32.dll")] public static extern uint RegisterClipboardFormatW(string lpszFormat);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
        [DllImport("kernel32.dll")] public static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(IntPtr hMem);
    }
}
