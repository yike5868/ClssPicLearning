using AForge.Video;
using AForge.Video.DirectShow;
using ClssPicLearning.Helper;
using ClssPicLearning.Models;
using ClssPicLearning.Services;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms.Image;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;

namespace ClssPicLearning.Pages
{

    // 【新增】图片路径到 BitmapImage 的转换器


    /// <summary>
    /// PageCluster.xaml 的交互逻辑 - 无监督图像聚类
    /// </summary>
    public partial class PageCluster : Page
    {
        private readonly SharedViewModel vm = MainWindow.ViewModel;

        private const string ClusterDataPath = "ClusterData";
        public const string ClusterModelFileName = "ClusterModel.zip";
        public static readonly string ClusterModelPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterModelFileName);

        private VideoCaptureDevice videoSource;
        private Bitmap currentBitmap;
        // 【新增】聚类结果持久化的文件路径

        private const string ClusterResultFileName = "ClusterResult.csv";
        private static readonly string ClusterResultPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterResultFileName);

        // 【新增】簇 ID 到自定义名称的映射
        private Dictionary<uint, string> clusterNameMapping = new Dictionary<uint, string>();
        private const string ClusterNameMappingFileName = "ClusterNames.csv";
        private static readonly string ClusterNameMappingPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterNameMappingFileName);

        // 【修改】改为 ObservableCollection 以自动更新列表
        public ObservableCollection<string> clusterImagePaths { get; set; } = new ObservableCollection<string>();
        public PageCluster()
        {
            InitializeComponent();
            DataContext = this;
            this.Unloaded += PageCluster_Unloaded;

            // 关键：将 listImagePreview 的 ItemsSource 绑定到这个集合
            // 因为 DataContext 已经是 this，只需在 XAML 中设置 Binding 即可。

            LoadExistingClusterData();
            LoadClusterNameMapping(); // 【新增】加载簇名称映射
            LoadClusterResults(); // 【新增】程序启动时加载上次的聚类结果
        }

        // 【新增】加载保存的聚类结果
        private void LoadClusterResults()
        {
            if (File.Exists(ClusterResultPath))
            {
                try
                {
                    var lines = File.ReadAllLines(ClusterResultPath);
                    var loadedResults = lines.Select(line =>
                    {
                        var parts = line.Split(',');
                        return new LoadedClusterResult
                        {
                            ImagePath = parts[0],
                            PredictedClusterId = uint.Parse(parts[1])
                        };
                    }).ToList();

                    // 重新显示聚类结果
                    DisplayClusterResults(loadedResults);
                    lblResult.Text = $"已加载 {loadedResults.Count} 张图片的聚类结果。";
                    lblResult.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 122, 204));
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"加载聚类结果失败: {ex.Message}");
                }
            }
        }
        // 【新增】重构显示逻辑 (原 BtnCluster_Click 内的代码)
        // 修改 DisplayClusterResults 方法：使用自定义名称
            private void DisplayClusterResults(IEnumerable<LoadedClusterResult> predictions)
            {
                // 确保在UI线程上更新
                clusterResultPanel.Children.Clear();

                // 初始化/清空选中簇的显示区域
                if (gbSelectedCluster != null)
                {
                    gbSelectedCluster.Visibility = Visibility.Visible;
                    listSelectedClusterImages.ItemsSource = null;
                }

                // 根据簇ID分组
                var groupedResults = predictions.GroupBy(p => p.PredictedClusterId).OrderBy(g => g.Key);

                foreach (var group in groupedResults)
                {
                    uint clusterId = group.Key;
                    int count = group.Count();

                    // 【修改部分开始】使用 TryGetValue 替换 GetValueOrDefault
                    string clusterName;
                    if (clusterNameMapping.TryGetValue(clusterId, out string customName))
                    {
                        clusterName = customName;
                    }
                    else
                    {
                        clusterName = $"簇 {clusterId}";
                    }
                    // 【修改部分结束】

                    var textBlock = new TextBlock
                    {
                        // 使用 clusterName
                        Text = $"{clusterName}: {count} 张图片",
                        Margin = new Thickness(0, 8, 0, 0),
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0, 122, 204)),
                        Cursor = Cursors.Hand,
                        Tag = group.Select(g => g.ImagePath).ToList(),
                        Uid = clusterId.ToString()
                    };

                // 【新增】定义右键菜单 (确保这段代码仍然存在)
                var contextMenu = new ContextMenu(); // ← 它会自动应用上面的全局样式！

                var renameMenuItem = new MenuItem
                {
                    Header = "重命名",
                    Tag = textBlock,
                    Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 165, 0)) // 可选：只给“重命名”加个橙色高亮
                };


                renameMenuItem.Click += RenameCluster_Click;
                    renameMenuItem.BorderThickness = new Thickness(1);
                    contextMenu.Items.Add(renameMenuItem);
                
                    textBlock.ContextMenu = contextMenu;
                

                    // 悬停效果
                    textBlock.MouseEnter += (s, ev) => textBlock.TextDecorations = TextDecorations.Underline;
                    textBlock.MouseLeave += (s, ev) => textBlock.TextDecorations = null;

                    // 添加点击事件
                    textBlock.MouseLeftButtonUp += TextBlock_ShowClusterImages;

                    clusterResultPanel.Children.Add(textBlock);
                }
            }
        // 【新增】处理右键菜单点击的事件
        private void RenameCluster_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem && menuItem.Tag is TextBlock textBlock)
            {
                if (uint.TryParse(textBlock.Uid, out uint clusterId))
                {
                    // 获取当前名称
                    string currentName = textBlock.Text.Split(':')[0].Trim();

                    // 使用 MessageBox 来模拟输入对话框
                    string newName = Microsoft.VisualBasic.Interaction.InputBox(
                        $"请输入簇 {clusterId} 的新名称:",
                        "重命名聚类簇",
                        currentName);

                    // 检查用户是否输入了有效名称
                    if (!string.IsNullOrWhiteSpace(newName) && newName != currentName)
                    {
                        // 1. 更新映射字典
                        clusterNameMapping[clusterId] = newName;

                        // 2. 持久化映射
                        SaveClusterNameMapping();

                        // 3. 更新 UI (重新调用显示逻辑)
                        // 找到所有图片，重新显示，确保所有 TextBlock 都更新
                        if (File.Exists(ClusterResultPath))
                        {
                            LoadClusterResults();
                            lblResult.Text = $"簇 {clusterId} 已重命名为 '{newName}'。";
                            lblResult.Foreground = new SolidColorBrush(Colors.OrangeRed);
                        }
                        else
                        {
                            // 如果聚类结果文件不存在，仅更新当前 TextBlock (但不推荐，最好有持久化结果)
                            textBlock.Text = $"{newName}: {textBlock.Text.Split(':')[1].Trim()}";
                            lblResult.Text = $"簇 {clusterId} 已重命名为 '{newName}' (注意：聚类结果未持久化)。";
                            lblResult.Foreground = new SolidColorBrush(Colors.OrangeRed);
                        }
                    }
                }
            }
        }
        // 【新增】点击聚类结果Textblock的事件处理程序
        private void TextBlock_ShowClusterImages(object sender, MouseButtonEventArgs e)
        {
            if (sender is TextBlock textBlock)
            {
                // 1. 获取图片路径列表
                // 注意：Tag 存储的是 List<string>
                var imagePaths = textBlock.Tag as List<string>;

                if (imagePaths != null && imagePaths.Any())
                {
                    // 2. 更新选中图片区域的标题
                    //gbSelectedCluster.Header = $"选中的聚类图片：{textBlock.Text}";

                    // 3. 绑定图片路径列表到 ItemsControl
                    listSelectedClusterImages.ItemsSource = imagePaths;

                    // 4. 显示区域
                    gbSelectedCluster.Visibility = Visibility.Visible;
                }
                else
                {
                    // 隐藏区域
                    gbSelectedCluster.Visibility = Visibility.Visible;
                    listSelectedClusterImages.ItemsSource = null;
                }
            }
        }

        // 【新增】一个用于加载聚类结果的类
        public class LoadedClusterResult
        {
            public string ImagePath { get; set; }
            public uint PredictedClusterId { get; set; }
        }
        private void PageCluster_Unloaded(object sender, RoutedEventArgs e)
        {
            StopCamera();
            this.Unloaded -= PageCluster_Unloaded;
            currentBitmap?.Dispose();
            currentBitmap = null;
        }

        // 【新增】加载独立聚类数据
        private void LoadExistingClusterData()
        {
            string fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterDataPath);
            if (!Directory.Exists(fullPath)) return;

            var validPaths = Directory.GetFiles(fullPath, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => (f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                             f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) &&
                            File.Exists(f))  // 再次保险判断
                .ToList();

            clusterImagePaths.Clear();
            foreach (var path in validPaths)
            {
                clusterImagePaths.Add(path);
            }

            lblImageCount.Text = $"图片数量: {clusterImagePaths.Count}";
        }

        #region 摄像头控制 (与 PageTrain 相同)

        private void BtnStartCamera_Click(object sender, RoutedEventArgs e)
        {
            if (videoSource == null)
            {
                var devices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (devices.Count == 0)
                {
                    MessageBox.Show("未找到摄像头设备", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                try
                {
                    videoSource = new VideoCaptureDevice(devices[0].MonikerString);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    videoSource.Start();
                    CameraService.Register(videoSource);
                    btnStartCamera.Content = "停止摄像头";
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"摄像头启动失败：{ex.Message}\n\n可能被其他程序占用。", "设备错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                StopCamera();
            }
        }

        private void VideoSource_NewFrame(object sender, NewFrameEventArgs e)
        {
            try
            {
                using (Bitmap bmp = (Bitmap)e.Frame.Clone())
                {
                    lock (this)
                    {
                        currentBitmap?.Dispose();
                        currentBitmap = (Bitmap)bmp.Clone();
                    }

                    var source = BitmapHelper.ToBitmapSource(bmp);
                    source.Freeze();

                    Dispatcher.Invoke(new Action(() =>
                    {
                        imgDisplay.Source = source;
                    }));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"帧处理错误: {ex.Message}");
            }
        }

        public void StopCamera()
        {
            if (videoSource != null)
            {
                // 关键修改：使用全局服务
                ClssPicLearning.Services.CameraService.StopAndDispose(videoSource);
                videoSource = null;
            }

            btnStartCamera.Content = "启动摄像头";

            lock (this)
            {
                currentBitmap?.Dispose();
                currentBitmap = null;
            }
        }

        #endregion

        #region 捕获并添加 (新增)

        private void BtnCaptureAndAdd_Click(object sender, RoutedEventArgs e)
        {
            if (currentBitmap == null)
            {
                MessageBox.Show("没有可用的摄像头图像。", "无图像", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Bitmap imageToSave = null;
            try
            {
                lock (this)
                {
                    imageToSave = (Bitmap)currentBitmap.Clone();
                }

                var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterDataPath);
                Directory.CreateDirectory(dataDir);

                string fileName = $"cluster_capture_{DateTime.Now:yyyyMMdd_HHmmss}.jpg";
                string filePath = Path.Combine(dataDir, fileName);
                imageToSave.Save(filePath, ImageFormat.Jpeg);

                // 关键：直接添加到 ObservableCollection
                clusterImagePaths.Add(filePath);
                lblImageCount.Text = $"图片数量: {clusterImagePaths.Count}";
                MessageBox.Show($"已捕获并保存到聚类数据。", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                imageToSave?.Dispose();
            }
        }

        #endregion

        #region 上传并添加 (新增)

        private void BtnUploadAndAdd_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "图像文件 (*.jpg;*.png)|*.jpg;*.png",
                Multiselect = true
            };

            if (dlg.ShowDialog() == true)
            {
                var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterDataPath);
                Directory.CreateDirectory(dataDir);

                int successCount = 0;
                foreach (string file in dlg.FileNames)
                {
                    try
                    {
                        string fileName = $"cluster_upload_{Path.GetFileName(file)}";
                        string destFile = Path.Combine(dataDir, fileName);

                        // 检查是否已存在于列表中（防止重复复制）
                        if (!clusterImagePaths.Any(p => p.Equals(destFile, StringComparison.OrdinalIgnoreCase)))
                        {
                            File.Copy(file, destFile, true);
                            // 关键：直接添加到 ObservableCollection
                            clusterImagePaths.Add(destFile);
                            successCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"复制失败 {file}: {ex.Message}");
                    }
                }
                lblImageCount.Text = $"图片数量: {clusterImagePaths.Count}";
                MessageBox.Show($"成功添加 {successCount} 张图片到聚类数据。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        #endregion


        private async void BtnCluster_Click(object sender, RoutedEventArgs e)
        {
            // 1. 验证输入
            if (!int.TryParse(txtClusterCount.Text, out int k) || k < 2 || k > 50)
            {
                MessageBox.Show("请输入有效的簇数 K（2 到 50 之间）。", "输入错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!clusterImagePaths.Any())
            {
                MessageBox.Show("请先添加图片数据进行聚类。", "无数据", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            lblResult.Text = "正在准备聚类数据...";
            clusterResultPanel.Children.Clear();

            try
            {
                // 2. 收集所有图片路径 (使用新的独立列表)
                var allImagePaths = clusterImagePaths
                    .Select(path => new ImageFeatureData { ImagePath = path })
                    .ToList();

                var dataView = vm.MlContext.Data.LoadFromEnumerable(allImagePaths);

                lblResult.Text = $"开始 K={k} 聚类分析（共 {allImagePaths.Count} 张图片）...";

                // 3. 构建特征提取 + K-Means 管道
                const string InputImageColumn = "InputImage";
                const string ResizedImageColumn = "ResizedImage";
                const string FeatureColumnName = "Features";

                var pipeline = vm.MlContext.Transforms.LoadImages(
                        outputColumnName: InputImageColumn,
                        imageFolder: Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterDataPath), // 使用 ClusterDataPath 的父目录
                        inputColumnName: nameof(ImageFeatureData.ImagePath))

                    .Append(vm.MlContext.Transforms.ResizeImages(
                        outputColumnName: ResizedImageColumn,
                        imageWidth: 224,
                        imageHeight: 224,
                        inputColumnName: InputImageColumn))

                    .Append(vm.MlContext.Transforms.ExtractPixels(
                        outputColumnName: FeatureColumnName,
                        inputColumnName: ResizedImageColumn,
                        interleavePixelColors: true))

                    .Append(vm.MlContext.Clustering.Trainers.KMeans(
                        featureColumnName: FeatureColumnName,
                        numberOfClusters: k));

                // 4. 训练模型
                var clusteringModel = await Task.Run(() => pipeline.Fit(dataView));

                // 【修改/新增】保存聚类模型到独立路径
                vm.MlContext.Model.Save(clusteringModel, dataView.Schema, ClusterModelPath);

                lblResult.Text = "聚类完成！正在分组图片...";

                // 5. 创建预测引擎并提取所有结果
                var predictionEngine = vm.MlContext.Model.CreatePredictionEngine<ImageFeatureData, ImageClusterPrediction>(clusteringModel);

                // 【关键修改】提取所有结果到 LoadedClusterResult 列表（用于保存和显示）
                var allPredictions = allImagePaths
                    .Select(img => new LoadedClusterResult
                    {
                        ImagePath = img.ImagePath,
                        PredictedClusterId = predictionEngine.Predict(img).PredictedClusterId
                    })
                    .ToList();

                // 【新增】持久化聚类结果 (解决问题 1)
                var linesToSave = allPredictions.Select(p => $"{p.ImagePath},{p.PredictedClusterId}").ToList();
                await Task.Run(() => File.WriteAllLines(ClusterResultPath, linesToSave));


                // 6. 显示结果（UI 线程）
                await Dispatcher.InvokeAsync(() =>
                {
                    // 调用可重用的显示方法
                    DisplayClusterResults(allPredictions);

                    lblResult.Text = $"聚类完成！共发现 {allPredictions.GroupBy(p => p.PredictedClusterId).Count()} 个簇。聚类模型已保存！";
                    lblResult.Foreground = new SolidColorBrush(Colors.Green);
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"聚类失败: {ex.Message}\n\n详细错误: {ex.InnerException?.Message}",
                    "聚类错误", MessageBoxButton.OK, MessageBoxImage.Error);
                lblResult.Text = "聚类失败。";
                lblResult.Foreground = new SolidColorBrush(Colors.Red);
            }
        }
        #region 图片放大功能 (新增)

        // 当点击小图片时触发
        private void ImagePreview_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is Border border && border.Tag is string path)
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                imgPopup.Source = bitmap;
                popupBorder.Visibility = Visibility.Visible;
            }
        }

        // 当点击遮罩层时触发
        private void popupBorder_MouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // 隐藏遮罩层
            popupBorder.Visibility = Visibility.Collapsed;

            // 清空大图，释放资源
            imgPopup.Source = null;
        }

        #endregion

        // 【新增】加载簇名称映射
        private void LoadClusterNameMapping()
        {
            clusterNameMapping.Clear();
            if (File.Exists(ClusterNameMappingPath))
            {
                try
                {
                    var lines = File.ReadAllLines(ClusterNameMappingPath);
                    foreach (var line in lines)
                    {
                        var parts = line.Split(',');
                        if (parts.Length == 2 && uint.TryParse(parts[0], out uint clusterId))
                        {
                            clusterNameMapping[clusterId] = parts[1];
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"加载簇名称映射失败: {ex.Message}");
                }
            }
        }

        // 右键菜单或长按都可以触发这个方法
        private void DeleteImage_Click(object sender, RoutedEventArgs e)
        {
            string path = null;

            if (sender is MenuItem menuItem)
            {
                // 方案1：从 ContextMenu.PlacementTarget 获取（适用于选中簇区域）
                if (menuItem.Parent is ContextMenu ctx &&
                    ctx.PlacementTarget is FrameworkElement fe &&
                    fe.Tag is string p && File.Exists(p))
                {
                    path = p;
                }
                // 方案2：旧方式兼容（所有图片区域）
                else if (menuItem.Tag is string p2 && File.Exists(p2))
                {
                    path = p2;
                }
            }

            if (string.IsNullOrEmpty(path)) return;

            if (MessageBox.Show($"确定删除？\n{Path.GetFileName(path)}", "删除图片",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                try
                {
                    File.Delete(path);
                    clusterImagePaths.Remove(path);

                    // 刷新选中簇区域
                    if (listSelectedClusterImages.ItemsSource is IEnumerable<string> list)
                    {
                        var newList = list.Where(x => !x.Equals(path, StringComparison.OrdinalIgnoreCase)).ToList();
                        listSelectedClusterImages.ItemsSource = newList;
                    }

                    lblImageCount.Text = $"图片数量: {clusterImagePaths.Count}";
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"删除失败：{ex.Message}");
                }
            }
        }
        private void UpdateImageCountLabel()
        {
            int count = clusterImagePaths.Count;
            lblImageCount.Text = $"图片数量: {count}";
            btnClearAll.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        #region 清空所有数据 (新增)

        private void BtnClearAll_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("确定要删除所有聚类图片、模型和结果吗？此操作不可逆！", "清空所有数据",
                MessageBoxButton.YesNo, MessageBoxImage.Exclamation) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                // 1. 停止摄像头 (以防万一)
                StopCamera();

                // 2. 删除所有图片文件
                string dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ClusterDataPath);
                if (Directory.Exists(dataDir))
                {
                    // 批量删除文件夹内的所有文件
                    foreach (var file in Directory.GetFiles(dataDir))
                    {
                        File.Delete(file);
                    }
                    // 也可以选择直接删除文件夹再创建，但删除文件更安全
                }

                // 3. 清空 ObservableCollection (UI 会自动更新)
                clusterImagePaths.Clear();

                // 4. 删除聚类模型文件
                if (File.Exists(ClusterModelPath))
                {
                    File.Delete(ClusterModelPath);
                }

                // 5. 删除聚类结果文件
                if (File.Exists(ClusterResultPath))
                {
                    File.Delete(ClusterResultPath);
                }

                // 6. 清空簇名称映射并删除文件
                clusterNameMapping.Clear();
                if (File.Exists(ClusterNameMappingPath))
                {
                    File.Delete(ClusterNameMappingPath);
                }

                // 7. 更新 UI 状态
                UpdateImageCountLabel();
                clusterResultPanel.Children.Clear(); // 清空结果显示
                listSelectedClusterImages.ItemsSource = null; // 清空选中簇图片显示
                lblResult.Text = "所有聚类数据、模型和结果已清空。";
                lblResult.Foreground = new SolidColorBrush(Colors.OrangeRed);

                MessageBox.Show("所有数据已成功清空。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);

            }
            catch (Exception ex)
            {
                MessageBox.Show($"清空失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion



        // 【新增】保存簇名称映射
        private void SaveClusterNameMapping()
        {
            try
            {
                var linesToSave = clusterNameMapping
                    .Select(kv => $"{kv.Key},{kv.Value}")
                    .ToList();

                File.WriteAllLines(ClusterNameMappingPath, linesToSave);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"保存簇名称映射失败: {ex.Message}");
            }
        }
    }


    // 无监督聚类输入模型
    public class ImageFeatureData
    {
        [LoadColumn(0)]
        public string ImagePath { get; set; }
    }

    // K-Means 聚类输出模型
    public class ImageClusterPrediction
    {
        [ColumnName("PredictedLabel")]
        public uint PredictedClusterId { get; set; }

        [ColumnName("Score")]
        public float[] Distances { get; set; }
    }
}
