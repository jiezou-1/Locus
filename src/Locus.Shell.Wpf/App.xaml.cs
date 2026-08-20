using System.IO;
using System.Threading;
using System.Windows;
using Locus.Application.FileSystem;
using Locus.Application.Persistence;
using Locus.Application.Workspaces;
using Locus.Infrastructure.FileSystem;
using Locus.Infrastructure.Persistence;

namespace Locus.Shell.Wpf;

public partial class App : System.Windows.Application
{
    private const string MutexName = "Locus_SingleInstance_Mutex_98AD8DB";
    private const string WakeupEventName = "Locus_Wakeup_Event_98AD8DB";

    private static Mutex? _singleInstanceMutex;
    private static EventWaitHandle? _wakeupEvent;
    private static RegisteredWaitHandle? _registeredWaitHandle;

    public static AppSettings Settings { get; private set; } = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 1. 单实例互斥量检测，防止多进程冲撞与热键/数据库锁冲突
        _singleInstanceMutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            // 已有实例在运行：向既有实例发送唤醒信号，然后自身退出
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(WakeupEventName);
                existingEvent.Set();
            }
            catch
            {
            }

            Shutdown(0);
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // 2. 主实例创建跨进程唤醒监听
        try
        {
            _wakeupEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeupEventName);
            _registeredWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                _wakeupEvent,
                (_, _) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (MainWindow is MainWindow win)
                        {
                            win.ShowAndActivate();
                        }
                    });
                },
                null,
                -1,
                false);
        }
        catch
        {
        }

        // 3. 正常初始化应用
        try
        {
            Settings = AppSettings.Load();

            var databaseDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Locus");
            var databasePath = Path.Combine(databaseDirectory, "Locus.db");

            IVirtualWorkspaceStore store = new SqliteVirtualWorkspaceStore(databasePath);
            var session = await WorkspaceSession.CreateAsync(
                store,
                new WindowsPathNormalizer(),
                new WindowsTargetInspector(),
                new WindowsFileLauncher(),
                new WindowsDirectoryReader());

            var window = new MainWindow(session);
            MainWindow = window;
            window.SetBackgroundImage(Settings.BackgroundImage);
            window.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Locus 启动失败: {ex.Message}", "Locus Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _registeredWaitHandle?.Unregister(null);
            _wakeupEvent?.Dispose();
            if (_singleInstanceMutex is not null)
            {
                _singleInstanceMutex.ReleaseMutex();
                _singleInstanceMutex.Dispose();
            }
        }
        catch
        {
        }

        base.OnExit(e);
    }
}
