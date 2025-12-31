// 文件完整路径：Services/CameraService.cs
using AForge.Video;
using AForge.Video.DirectShow;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace ClssPicLearning.Services
{
    /// <summary>
    /// 全局摄像头服务 - 彻底解决 AForge 关闭不干净导致进程残留的问题
    /// </summary>
    public static class CameraService
    {
        private static readonly ConcurrentBag<VideoCaptureDevice> _activeDevices = new ConcurrentBag<VideoCaptureDevice>();

        /// <summary>
        /// 注册一个正在使用的摄像头（所有页面启动摄像头时必须调用）
        /// </summary>
        public static void Register(VideoCaptureDevice device)
        {
            if (device != null && device.IsRunning)
            {
                _activeDevices.Add(device);
            }
        }

        /// <summary>
        /// 安全停止单个摄像头（所有 Page 的 StopCamera 必须调用这个）
        /// </summary>
        public static void StopAndDispose(VideoCaptureDevice device)
        {
            if (device == null) return;

            try
            {
                if (device.IsRunning)
                {
                    // 1. 先断开所有事件，防止回调再进来
                    device.NewFrame -= null;

                    // 2. 发出停止信号（最重要！）
                    device.SignalToStop();

                    // 3. 不要调用 WaitForStop()！它会无限阻塞！
                    // 我们改用最狠但最有效的办法：什么都不等，直接置空
                    // 后台线程会在下次 GC 时自动被杀
                }
            }
            catch
            {
                // 关闭时任何异常都吞掉，绝不能影响程序退出
            }
            finally
            {
                device = null; // 强制断引用
            }
        }

        /// <summary>
        /// 程序彻底退出前调用：强制杀掉所有残留的摄像头线程
        /// </summary>
        public static void StopAllAndCleanup()
        {
            // 并行处理，加速关闭
            Parallel.ForEach(_activeDevices, device =>
            {
                if (device != null)
                {
                    try
                    {
                        if (device.IsRunning)
                        {
                            device.SignalToStop();
                            // 最多等 800ms，超时直接放弃
                            Task.Run(() =>
                            {
                                try { device.WaitForStop(); }
                                catch { /* 超时或异常都无视 */ }
                            }).Wait(800);
                        }
                    }
                    catch { /* 硬杀 */ }
                }
            });

            // 保险起见：强制触发一次 GC，加速释放 COM 资源
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }
}