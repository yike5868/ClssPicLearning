// 文件完整路径：App.xaml.cs
using ClssPicLearning.Services;
using System;
using System.Threading;
using System.Windows;

namespace ClssPicLearning
{
    /// <summary>
    /// App.xaml 的交互逻辑 - 彻底解决 VS 调试卡住 + 摄像头彻底关闭
    /// </summary>
    public partial class App : Application
    {
        private static bool _isShuttingDown = false;
        private static readonly object LockObj = new object();

        protected override void OnStartup(StartupEventArgs e)
        {
            // 必须设置这个，否则右上角 × 不会触发关闭
            ShutdownMode = ShutdownMode.OnMainWindowClose;

            base.OnStartup(e);

            var mainWindow = new MainWindow();
            mainWindow.Show();
            Current.MainWindow = mainWindow;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_isShuttingDown) return;
            lock (LockObj)
            {
                if (_isShuttingDown) return;
                _isShuttingDown = true;
            }

            try
            {
                // 彻底杀掉所有摄像头（关键！）
                CameraService.StopAllAndCleanup();

                // 强制回收 COM 资源
                Thread.Sleep(50);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            catch { /* 绝不让异常阻止退出 */ }

            // 重点：什么都不要调用！不要 Shutdown()！不要 Environment.Exit(0)！
            // WPF 会自动退出，VS 调试器会立即感知结束
            base.OnExit(e);
        }
    }
}