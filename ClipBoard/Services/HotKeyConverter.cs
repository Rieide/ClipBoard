using System.Text;
using Avalonia.Input;

namespace ClipBoard.Services;

public static class HotKeyConverter
{
    /// <summary>
    /// Convert an Avalonia.Input.Key to a Win32 virtual-key code.
    /// Returns 0 for unsupported / pure-modifier keys.
    /// </summary>
    public static uint ToVk(Key key)
    {
        // Letters: Avalonia Key.A..Key.Z map directly to ASCII 'A'..'Z' in Win32.
        if (key >= Key.A && key <= Key.Z)
            return (uint)('A' + (key - Key.A));

        // Top-row digits.
        if (key >= Key.D0 && key <= Key.D9)
            return (uint)('0' + (key - Key.D0));

        // Numpad digits.
        if (key >= Key.NumPad0 && key <= Key.NumPad9)
            return 0x60u + (uint)(key - Key.NumPad0);

        // Function keys.
        if (key >= Key.F1 && key <= Key.F24)
            return 0x70u + (uint)(key - Key.F1);

        return key switch
        {
            Key.Space      => 0x20,
            Key.Escape     => 0x1B,
            Key.Tab        => 0x09,
            Key.Back       => 0x08,
            Key.Enter      => 0x0D,
            Key.Insert     => 0x2D,
            Key.Delete     => 0x2E,
            Key.Home       => 0x24,
            Key.End        => 0x23,
            Key.PageUp     => 0x21,
            Key.PageDown   => 0x22,
            Key.Left       => 0x25,
            Key.Up         => 0x26,
            Key.Right      => 0x27,
            Key.Down       => 0x28,
            Key.OemTilde     => 0xC0,
            Key.OemMinus     => 0xBD,
            Key.OemPlus      => 0xBB,
            Key.OemOpenBrackets  => 0xDB,
            Key.OemCloseBrackets => 0xDD,
            Key.OemPipe          => 0xDC,
            Key.OemSemicolon     => 0xBA,
            Key.OemQuotes        => 0xDE,
            Key.OemComma         => 0xBC,
            Key.OemPeriod        => 0xBE,
            Key.OemQuestion      => 0xBF,
            _ => 0
        };
    }

    /// <summary>True if the key is *only* a modifier (Ctrl/Shift/Alt/Win).</summary>
    public static bool IsPureModifier(Key key) =>
        key is Key.LeftCtrl  or Key.RightCtrl
            or Key.LeftShift or Key.RightShift
            or Key.LeftAlt   or Key.RightAlt
            or Key.LWin      or Key.RWin;

    public static uint ToMods(KeyModifiers mods)
    {
        uint v = 0;
        if (mods.HasFlag(KeyModifiers.Alt))     v |= HotKeyService.MOD_ALT;
        if (mods.HasFlag(KeyModifiers.Control)) v |= HotKeyService.MOD_CONTROL;
        if (mods.HasFlag(KeyModifiers.Shift))   v |= HotKeyService.MOD_SHIFT;
        if (mods.HasFlag(KeyModifiers.Meta))    v |= HotKeyService.MOD_WIN;
        return v;
    }

    public static string Format(KeyModifiers mods, Key key)
    {
        var sb = new StringBuilder();
        if (mods.HasFlag(KeyModifiers.Control)) sb.Append("Ctrl+");
        if (mods.HasFlag(KeyModifiers.Alt))     sb.Append("Alt+");
        if (mods.HasFlag(KeyModifiers.Shift))   sb.Append("Shift+");
        if (mods.HasFlag(KeyModifiers.Meta))    sb.Append("Win+");
        sb.Append(KeyName(key));
        return sb.ToString();
    }

    private static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num" + (key - Key.NumPad0),
        Key.OemTilde         => "`",
        Key.OemMinus         => "-",
        Key.OemPlus          => "=",
        Key.OemOpenBrackets  => "[",
        Key.OemCloseBrackets => "]",
        Key.OemPipe          => "\\",
        Key.OemSemicolon     => ";",
        Key.OemQuotes        => "'",
        Key.OemComma         => ",",
        Key.OemPeriod        => ".",
        Key.OemQuestion      => "/",
        _ => key.ToString()
    };
}
