using System.Runtime.InteropServices;
using Workbench.Core.Services;

namespace Workbench.App.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    public const int WmHotKey = 0x0312;
    public const int ToggleHotKeyId = 0x5742;
    private const int ErrorHotKeyAlreadyRegistered = 1409;

    private IntPtr _hwnd;
    private bool _registered;
    private bool _disposed;

    public string RegisteredHotkey { get; private set; } = string.Empty;
    public bool IsRegistered => _registered;
    public string LastError { get; private set; } = string.Empty;

    public void AttachWindow(IntPtr hwnd)
    {
        _hwnd = hwnd;
    }

    public bool TryRegister(string? hotkeyText, out string error)
    {
        error = string.Empty;
        LastError = string.Empty;

        if (_disposed)
        {
            error = "快捷键服务已释放。";
            LastError = error;
            return false;
        }

        Unregister();

        if (string.IsNullOrWhiteSpace(hotkeyText))
        {
            return true;
        }

        if (!GlobalHotkeyCore.TryParse(hotkeyText, out var gesture) || gesture is null)
        {
            error = "快捷键格式无效。";
            LastError = error;
            return false;
        }

        if (_hwnd == IntPtr.Zero)
        {
            error = "窗口尚未初始化，暂时无法注册快捷键。";
            LastError = error;
            return false;
        }

        if (!RegisterHotKey(_hwnd, ToggleHotKeyId, gesture.Win32Modifiers, (uint)gesture.VirtualKey))
        {
            var code = Marshal.GetLastWin32Error();
            error = code == ErrorHotKeyAlreadyRegistered
                ? $"「{gesture.DisplayText}」已被其他程序占用，请换一个组合。"
                : $"无法注册「{gesture.DisplayText}」（错误码 {code}）。";
            LastError = error;
            return false;
        }

        _registered = true;
        RegisteredHotkey = gesture.DisplayText;
        return true;
    }

    public void Unregister()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, ToggleHotKeyId);
        }

        _registered = false;
        RegisteredHotkey = string.Empty;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unregister();
        _hwnd = IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
