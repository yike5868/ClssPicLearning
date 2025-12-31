using System;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ClssPicLearning.Helper
{
    /// <summary>
    /// 辅助类：将 System.Drawing.Bitmap 转换为 System.Windows.Media.Imaging.BitmapImage
    /// 专用于在 WPF 控件中显示 AForge 捕获的图像。
    /// </summary>
    public static class BitmapToBitmapImageHelper
    {
        public static BitmapImage Convert(Bitmap bitmap)
        {
            if (bitmap == null) return null;

            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    // 1. 将 System.Drawing.Bitmap 保存到 MemoryStream 中
                    // 使用 Bmp 格式可以避免一些 GDI+ 锁定问题
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp);
                    ms.Position = 0;

                    // 2. 创建 System.Windows.Media.Imaging.BitmapImage
                    BitmapImage bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    // 设置流源
                    bitmapImage.StreamSource = ms;
                    // 关键：将流数据缓存到内存中，以便 MemoryStream 释放后 Image 控件仍能显示
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.EndInit();

                    // 3. 冻结（可选，提高多线程访问时的性能）
                    bitmapImage.Freeze();

                    return bitmapImage;
                }
            }
            catch (Exception ex)
            {
                // 转换失败时返回 null 或抛出异常
                MessageBox.Show($"图像转换失败: {ex.Message}");
                return null;
            }
        }
    }
}