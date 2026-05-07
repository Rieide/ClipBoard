using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Win32;

namespace ClipBoard.Services;

/// <summary>
/// System-wide hotkey registration via Win32 RegisterHotKey, scoped to an Avalonia window.
/// Only one binding is supported at a time; <see cref="Triggered"/> fires on the UI thread.
///
/// Future extension (behavior B / paste-back picker): the trigger handler can dispatch to
/// a different action (e.g. show a compact popup near caret, capture focused window first
/// via GetForegroundWindow) without touching this service.
/// </summary>
public sealed class HotKeyService : IDisposable
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint WM_HOTKEY = 0x0312;
    private const int HotKeyId = 0xC1B0;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly Window _window;
    private IntPtr _hWnd;
    private bool _registered;
    private bool _hookInstalled;

    public event Action? Triggered;

    public HotKeyService(Window window)
    {
        _window = window;
    }

    public bool TryRegister(uint vk, uint mods)
    {
        Unregister();
        if (vk == 0) return false;

        EnsureHandleAndHook();
        if (_hWnd == IntPtr.Zero) return false;

        _registered = RegisterHotKey(_hWnd, HotKeyId, mods | MOD_NOREPEAT, vk);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered && _hWnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hWnd, HotKeyId);
            _registered = false;
        }
    }

    private void EnsureHandleAndHook()
    {
        if (_hWnd == IntPtr.Zero)
            _hWnd = _window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

        if (_hookInstalled || _hWnd == IntPtr.Zero) return;
        Win32Properties.AddWndProcHookCallback(_window, OnWndProc);
        _hookInstalled = true;
    }

    private IntPtr OnWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotKeyId)
        {
            Triggered?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose() => Unregister();
}
