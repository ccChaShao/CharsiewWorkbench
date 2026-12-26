using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Workbench.Core.Services;

namespace Workbench.App;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\CharsiewWorkbench_SingleInstance_v1";
    private const string WakeUpEventName = @"Local\CharsiewWorkbench_WakeUp_v1";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _wakeUpEvent;
    private ManualResetEventSlim? _exitSignal;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        SessionEnding += OnSessionEnding;

        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            SignalExistingInstance();
            Shutdown(0);
            return;
        }

        _wakeUpEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeUpEventName);
        _exitSignal = new ManualResetEventSlim(false);

        try
        {
            var launchedFromAutoStart = AutoStartHelper.HasAutoStartArgument(e.Args);
            _mainWindow = new MainWindow(launchedFromAutoStart);
            MainWindow = _mainWindow;
            StartWakeUpListener();
            if (_mainWindow.ShouldStartHidden)
            {
                _mainWindow.InitializeHidden();
            }
            else
            {
                _mainWindow.Show();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"叉烧台启动失败：{ex.Message}", "叉烧工作台", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exitSignal?.Set();
        _wakeUpEvent?.Dispose();
        _exitSignal?.Dispose();
        if (_instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
            }

            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        _mainWindow?.ExitApplication();
    }

    private void StartWakeUpListener()
    {
        if (_wakeUpEvent is null || _exitSignal is null)
        {
            return;
        }

        var handles = new[] { _wakeUpEvent, _exitSignal.WaitHandle };
        var listener = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    var index = WaitHandle.WaitAny(handles);
                    if (index != 0)
                    {
                        return;
                    }

                    Dispatcher.BeginInvoke(() => _mainWindow?.ShowFromTray());
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        })
        {
            IsBackground = true,
            Name = "CharsiewWorkbenchWakeUpListener",
        };
        listener.Start();
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using var wakeEvent = EventWaitHandle.OpenExisting(WakeUpEventName);
            wakeEvent.Set();
        }
        catch
        {
        }
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"发生了一个未处理的错误：{e.Exception.Message}", "叉烧工作台", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}
