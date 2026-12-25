using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.None)]

namespace CountdownTop
{
    public static class Program
    {
#if COUNTDOWN_TEST
        private const string MutexName = @"Local\CountdownTop.SelfTest";
#else
        private const string MutexName = @"Local\CountdownTop.SingleInstance";
#endif
        private const string WindowTitle = "倒计时";

        private static Mutex _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew = true;
            try
            {
                _mutex = new Mutex(true, MutexName, out createdNew);
            }
            catch (Exception)
            {
                createdNew = true; // 互斥量不可用时照常启动
            }

            if (!createdNew)
            {
                // 已经有一个实例在运行：把它唤到前面，而不是再开一个
                NativeMethods.ActivateExistingInstance(WindowTitle);
                return;
            }

            try
            {
                var app = new App();
#if COUNTDOWN_TEST
                if (args != null && args.Length >= 2
                    && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
                {
                    app.SelfTestDirectory = args[1];
                }
#endif
                app.Run();
            }
            catch (Exception ex)
            {
                MessageBox.Show("程序启动失败：\r\n\r\n" + ex, WindowTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (_mutex != null)
                {
                    try { _mutex.ReleaseMutex(); } catch (Exception) { }
                    _mutex.Close();
                }
            }
        }
    }

    internal sealed class App : Application
    {
#if COUNTDOWN_TEST
        internal string SelfTestDirectory;
#endif

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnDispatcherUnhandledException;

#if COUNTDOWN_TEST
            // 自检从默认配置开始，不受上次运行留下的配置影响
            if (SelfTestDirectory != null)
            {
                try { File.Delete(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, AppSettings.FileName)); }
                catch (Exception) { }
            }
#endif
            var window = new CountdownTop.MainWindow();
            MainWindow = window;
#if COUNTDOWN_TEST
            if (SelfTestDirectory != null) window.PrepareSelfTest();
#endif
            window.Show();
#if COUNTDOWN_TEST
            if (SelfTestDirectory != null) window.RunSelfTest(SelfTestDirectory, e.Args);
#endif
        }

        private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("程序运行出错：\r\n\r\n" + e.Exception, "倒计时", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
            Application.Current.Shutdown(1);
        }
    }
}
