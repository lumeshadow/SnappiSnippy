using System.Windows.Input;
using System.Windows.Interop;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.Services;

/// <summary>Registers one system-wide hotkey and raises <see cref="Pressed"/> when it is used.</summary>
public sealed class HotkeyService : IDisposable
{
    public const uint ModAlt = 0x0001, ModControl = 0x0002, ModShift = 0x0004, ModWin = 0x0008;

    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HotkeyId = 0x5A51;
    private static readonly IntPtr MessageOnlyParent = new(-3); // HWND_MESSAGE

    private readonly HwndSource _source;
    private bool _registered;

    public event Action? Pressed;

    public HotkeyService()
    {
        // Hidden message-only window that receives WM_HOTKEY.
        _source = new HwndSource(new HwndSourceParameters("SnappiSnippyHotkey")
        {
            ParentWindow = MessageOnlyParent,
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        });
        _source.AddHook(WndProc);
    }

    /// <summary>Returns false if the combination is already taken by another app.</summary>
    public bool Register(uint modifiers, uint virtualKey)
    {
        Unregister();
        _registered = RegisterHotKey(_source.Handle, HotkeyId, modifiers | MOD_NOREPEAT, virtualKey);
        return _registered;
    }

    public void Unregister()
    {
        if (!_registered) return;
        UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }

    /// <summary>A hotkey must include a modifier, unless it is a function key or Print Screen.</summary>
    public static bool IsValid(uint modifiers, uint virtualKey)
    {
        bool functionKey = virtualKey is >= 0x70 and <= 0x87;
        bool printScreen = virtualKey == 0x2C;
        return virtualKey != 0 && (modifiers != 0 || functionKey || printScreen);
    }

    public static string Format(uint modifiers, uint virtualKey)
    {
        var parts = new List<string>();
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");

        string key = KeyInterop.KeyFromVirtualKey((int)virtualKey).ToString();
        if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])) key = key[1].ToString(); // D5 -> 5
        parts.Add(key);
        return string.Join(" + ", parts);
    }
}
