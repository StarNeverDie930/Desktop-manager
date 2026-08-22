using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinDesktopManager.Platform.Windows;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008
}

public sealed record HotkeyGesture(HotkeyModifiers Modifiers, uint VirtualKey)
{
    public bool IsValid => Modifiers != HotkeyModifiers.None && VirtualKey is > 0 and < 0x100;
}

public sealed record HotkeyRegistrationResult(bool Succeeded, string? Error = null);

public interface IHotkeyService : IDisposable
{
    event EventHandler? Activated;
    HotkeyGesture? Current { get; }
    void Attach(nint windowHandle);
    HotkeyRegistrationResult Register(HotkeyGesture gesture);
    void Clear();
}

public sealed class HotkeyService : IHotkeyService
{
    private const uint WmHotkey = 0x0312;
    private const int HotkeyId = 0x5744;
    private HotkeyMessageWindow? _window;

    public event EventHandler? Activated;
    public HotkeyGesture? Current { get; private set; }

    public void Attach(nint windowHandle)
    {
        _ = windowHandle;
        _window ??= new HotkeyMessageWindow(() => Activated?.Invoke(this, EventArgs.Empty));
    }

    public HotkeyRegistrationResult Register(HotkeyGesture gesture)
    {
        if (_window is null) return new(false, "Hotkey service is not attached to a message host.");
        if (!gesture.IsValid) return new(false, "A modifier and a non-modifier key are required.");
        Clear();
        if (!NativeMethods.RegisterHotKey(_window.Handle, HotkeyId, (uint)gesture.Modifiers, gesture.VirtualKey))
            return new(false, $"The shortcut is unavailable (Win32 error {Marshal.GetLastWin32Error()}).");
        Current = gesture;
        return new(true);
    }

    public void Clear()
    {
        if (_window is not null && Current is not null) NativeMethods.UnregisterHotKey(_window.Handle, HotkeyId);
        Current = null;
    }

    public void Dispose()
    {
        Clear();
        _window?.Dispose();
        _window = null;
    }

    private sealed class HotkeyMessageWindow : NativeWindow, IDisposable
    {
        private readonly Action _activated;

        public HotkeyMessageWindow(Action activated)
        {
            _activated = activated;
            CreateHandle(new CreateParams
            {
                Caption = "WinDesktopManager.HotkeyHost",
                Parent = nint.Zero,
                X = -32000,
                Y = -32000,
                Width = 1,
                Height = 1,
                ExStyle = 0x00000080
            });
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmHotkey && message.WParam.ToInt32() == HotkeyId)
                _activated();
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            DestroyHandle();
            GC.SuppressFinalize(this);
        }
    }
}
