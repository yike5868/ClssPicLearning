﻿using AForge.Video;
using AForge.Video.DirectShow;
using ClssPicLearning.Controls;
using ClssPicLearning.Data;
using ClssPicLearning.Helper;
using ClssPicLearning.Models;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms;
using Microsoft.ML.Vision;
using Microsoft.Win32;
using System;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics.Tracing;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace ClssPicLearning.Pages
{
    /// <summary>
    /// PageTrain.xaml 的交互逻辑
    /// </summary>
    public partial class PageTrain : Page
    {
        private readonly SharedViewModel vm = MainWindow.ViewModel;
        private VideoCaptureDevice videoSource;
        private Bitmap currentBitmap;

        // 全局缓存：避免重复加载
        private static readonly ConcurrentDictionary<string, Task<BitmapImage>> ImageCache =
             new ConcurrentDictionary<string, Task<BitmapImage>>();

        // 训练状态
        private CancellationTokenSource _cts;
        private MLContext _mlContext;
        private ImageClassificationTrainer _trainer;

        // 新增：摄像头选择相关
        private FilterInfoCollection videoDevices;
        private string selectedMonikerString; // 当前选中的摄像头 Moniker

        public PageTrain()
        {
            InitializeComponent();
            listLabels.ItemsSource = vm.AllLabels;
            LoadExistingTrainingData(); // 加载现有数据
            this.Loaded += PageTrain_Loaded;
            this.Unloaded += PageTrain_Unloaded;
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            BitmapImageConverter.ClearCache();
        }

        private void PageTrain_Loaded(object sender, RoutedEventArgs e)
        {
            LoadCameraList();
        }

        private void PageTrain_Unloaded(object sender, RoutedEventArgs e)
        {
            StopCamera();
            imgPopup.Source = null;
            if (popupBorder != null)
                popupBorder.Visibility = Visibility.Collapsed;

            // 安全清理缓存
            BitmapImageConverter.ClearCache();
        }

        #region 摄像头列表加载与选择

        private void LoadCameraList()
        {
            Dispatcher.Invoke(() => // 确保在UI线程
            {
                cmbCameras.Items.Clear();

                videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);

                if (videoDevices.Count == 0)
                {
                    cmbCameras.Items.Add("未检测到摄像头");
                    cmbCameras.SelectedIndex = 0;
                    cmbCameras.IsEnabled = false;
                    return;
                }

                foreach (FilterInfo device in videoDevices)
                {
                    cmbCameras.Items.Add(device.Name);
                }

                cmbCameras.SelectedIndex = 0;
                cmbCameras.IsEnabled = true;

                // 默认选中第一个摄像头的 Moniker
                selectedMonikerString = videoDevices[0].MonikerString;
            });
        }

        private void CmbCameras_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cmbCameras.SelectedIndex < 0 || videoDevices == null || videoDevices.Count == 0)
            {
                selectedMonikerString = null;
                return;
            }

            selectedMonikerString = videoDevices[cmbCameras.SelectedIndex].MonikerString;
        }

        #endregion

        #region 摄像头控制

        private void BtnStartCamera_Click(object sender, RoutedEventArgs e)
        {
            if (videoSource == null)
            {
                // 检查是否有可用摄像头
                if (videoDevices == null || videoDevices.Count == 0)
                {
                    MessageBox.Show("未检测到任何摄像头设备！", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                if (cmbCameras.SelectedIndex < 0)
                {
                    MessageBox.Show("请先选择一个摄像头！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                try
                {
                    videoSource = new VideoCaptureDevice(selectedMonikerString);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    videoSource.Start();

                    ClssPicLearning.Services.CameraService.Register(videoSource);

                    // 更新按钮文字和图标
                    btnStartCamera.Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Children =
                        {
                            new TextBlock { Text = "停止摄像头" }
                        }
                    };

                    // 启动后禁止切换摄像头
                    cmbCameras.IsEnabled = false;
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

        private void VideoSource_NewFrame(object sender, AForge.Video.NewFrameEventArgs eventArgs)
        {
            // ==========================================================
            // 【安全检查 1】如果应用程序正在关闭，立即退出。
            // ==========================================================
            if (Application.Current == null || Application.Current.Dispatcher.HasShutdownStarted)
            {
                return;
            }

            try
            {
                // 1. 克隆当前帧
                Bitmap newBitmap = (Bitmap)eventArgs.Frame.Clone();

                // 2. 将旧的 currentBitmap 释放，更新为新的克隆
                currentBitmap?.Dispose();
                currentBitmap = newBitmap;

                // 3. 使用 Dispatcher 更新 UI
                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    // ==========================================================
                    // 【安全检查 2】如果任务排队后，UI线程才开始关闭，则退出。
                    // ==========================================================
                    if (Application.Current == null || Application.Current.Dispatcher.HasShutdownStarted)
                        return;

                    if (currentBitmap != null)
                    {
                        imgDisplay.Source = BitmapHelper.ToBitmapSource(currentBitmap);
                    }
                }));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PageTrain 帧处理错误: {ex.Message}");
            }
        }

        public void StopCamera()
        {
            if (videoSource != null)
            {
                ClssPicLearning.Services.CameraService.StopAndDispose(videoSource);
                videoSource = null;
            }

            // 恢复按钮原始状态
            btnStartCamera.Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new TextBlock { Text = "启动摄像头" }
                }
            };

            // 停止后恢复摄像头选择功能
            cmbCameras.IsEnabled = true;

            lock (this)
            {
                currentBitmap?.Dispose();
                currentBitmap = null;
            }

            // 清空预览
            imgDisplay.Source = null;
        }

        #endregion

        #region 捕获并添加

        private void BtnCaptureAndAdd_Click(object sender, RoutedEventArgs e)
        {
            string label = txtLabel.Text.Trim();
            if (string.IsNullOrEmpty(label))
            {
                MessageBox.Show("请输入标签名称。", "输入错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (currentBitmap == null)
            {
                MessageBox.Show("没有可用的摄像头图像。", "无图像", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Bitmap imageToSave = null;
            try
            {
                lock (this) { imageToSave = (Bitmap)currentBitmap.Clone(); }

                var labelDir = Path.Combine(vm.TrainingDataPath, label);
                Directory.CreateDirectory(labelDir);

                string fileName = "capture_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".jpg";
                string filePath = Path.Combine(labelDir, fileName);
                imageToSave.Save(filePath, ImageFormat.Jpeg);

                AddOrUpdateLabel(label, filePath);
                MessageBox.Show($"已捕获并添加到标签：【{label}】", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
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

        #region 上传并添加

        private void BtnUploadAndAdd_Click(object sender, RoutedEventArgs e)
        {
            string label = txtLabel.Text.Trim();
            if (string.IsNullOrEmpty(label))
            {
                MessageBox.Show("请输入标签名称。", "输入错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            OpenFileDialog dlg = new OpenFileDialog
            {
                Filter = "图像文件 (*.jpg;*.png)|*.jpg;*.png",
                Multiselect = true
            };

            if (dlg.ShowDialog() == true)
            {
                var labelDir = Path.Combine(vm.TrainingDataPath, label);
                Directory.CreateDirectory(labelDir);

                int successCount = 0;
                foreach (string file in dlg.FileNames)
                {
                    try
                    {
                        string destFile = Path.Combine(labelDir, Path.GetFileName(file));
                        File.Copy(file, destFile, true);

                        AddOrUpdateLabel(label, destFile);
                        successCount++;
                    }
                    catch (Exception ex)
                    {
                    System.Diagnostics.Debug.WriteLine($"复制失败 {file}: {ex.Message}");
                    }
                }

                MessageBox.Show($"成功添加 {successCount} 张图片到标签【{label}】", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void AddOrUpdateLabel(string labelName, string imagePath)
        {
            if (string.IsNullOrWhiteSpace(labelName) || string.IsNullOrWhiteSpace(imagePath))
                return;

            var existingLabel = vm.AllLabels.FirstOrDefault(l => l.LabelName.Equals(labelName, StringComparison.OrdinalIgnoreCase));

            if (existingLabel == null)
            {
                existingLabel = new LabelModel(labelName);
                vm.AllLabels.Add(existingLabel);
            }

            if (!existingLabel.ImagePaths.Contains(imagePath))
            {
                existingLabel.ImagePaths.Add(imagePath);
            }

            RefreshImagePreview();
        }

        #endregion

        #region 标签和图片管理

        private BitmapImage LoadBitmapImage(string path)
        {
            if (!File.Exists(path)) return null;

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }

        private void ListLabels_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (listLabels.SelectedItem is LabelModel label)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    itemControlImages.ItemsSource = label.ImagePaths;
                    txtLabel.Text = label.LabelName;
                }));
            }
            else
            {
                itemControlImages.ItemsSource = null;
            }
        }

        private void RefreshImagePreview()
        {
            if (listLabels.SelectedItem is LabelModel selected)
            {
                itemControlImages.ItemsSource = null;
                itemControlImages.ItemsSource = selected.ImagePaths;
            }
            else
            {
                itemControlImages.ItemsSource = null;
            }
        }

        private void LoadExistingTrainingData()
        {
            if (!Directory.Exists(vm.TrainingDataPath)) return;

            foreach (var dir in Directory.GetDirectories(vm.TrainingDataPath))
            {
                string labelName = Path.GetFileName(dir);
                var files = Directory.GetFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)).ToList();

                if (files.Count == 0) continue;

                var label = vm.AllLabels.FirstOrDefault(l => l.LabelName.Equals(labelName, StringComparison.OrdinalIgnoreCase))
                            ?? new LabelModel(labelName);

                foreach (var file in files)
                {
                    if (!label.ImagePaths.Contains(file))
                        label.ImagePaths.Add(file);
                }

                if (!vm.AllLabels.Contains(label))
                    vm.AllLabels.Add(label);
            }
        }

        #endregion

        #region 【训练代码保持不变】

        public async void BtnTrainMulticlass_Click(object sender, RoutedEventArgs e)
        {
            if (btnStartTraining.IsEnabled == false)
                return;

            btnStartTraining.IsEnabled = false;
            var originalContent = btnStartTraining.Content;
            btnStartTraining.Content = "训练中，请稍候...";

            lblResult.Text = "正在准备数据...";
            lblResult.Foreground = System.Windows.Media.Brushes.Orange;

            try
            {
                if (vm.AllLabels.Count < 2)
                {
                    MessageBox.Show("至少需要2个不同标签才能训练分类模型！", "标签不足", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                foreach (var l in vm.AllLabels)
                {
                    if (l.ImagePaths.Count < 5)
                    {
                        MessageBox.Show($"标签【{l.LabelName}】图片少于5张，至少需要5张！", "数据不足", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }

                var settings = vm.TrainingSettings;

                string metaFileName;
                if (settings.ModelArch == "ResnetV250")
                    metaFileName = "resnet_v2_50_299.meta";
                else if (settings.ModelArch == "ResnetV2101")
                    metaFileName = "resnet_v2_101_299.meta";
                else if (settings.ModelArch == "MobileNetV2")
                    metaFileName = "mobilenet_v2.meta";
                else
                    metaFileName = "resnet_v2_101_299.meta";

                string sourceMeta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Meta", metaFileName);
                string tempDir = Path.Combine(Environment.GetEnvironmentVariable("TEMP"), "MLNET");
                Directory.CreateDirectory(tempDir);
                string destMeta = Path.Combine(tempDir, metaFileName);

                if (File.Exists(sourceMeta) && !File.Exists(destMeta))
                {
                    try { File.Copy(sourceMeta, destMeta, true); }
                    catch { }
                }
                if (!File.Exists(destMeta))
                {
                    MessageBox.Show($"缺少模型文件：\n{sourceMeta}", "文件错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var imageData = vm.AllLabels
                    .SelectMany(l => l.ImagePaths.Select(p => new ImageData { ImagePath = p, Label = l.LabelName }))
                    .ToList();

                var mlContext = vm.MlContext;
                var dataView = mlContext.Data.LoadFromEnumerable(imageData);
                var split = mlContext.Data.TrainTestSplit(dataView, testFraction: 0.2);

                var pipeline = mlContext.Transforms.Conversion.MapValueToKey("LabelKey", "Label")
                    .Append(mlContext.Transforms.LoadRawImageBytes("Image", "", "ImagePath"))
                .Append(mlContext.MulticlassClassification.Trainers.ImageClassification(
                    new ImageClassificationTrainer.Options()
                    {
                        FeatureColumnName = "Image",
                        LabelColumnName = "LabelKey",
                        Arch = settings.ModelArch == "ResnetV250" ? ImageClassificationTrainer.Architecture.ResnetV250 :
                               settings.ModelArch == "ResnetV2101" ? ImageClassificationTrainer.Architecture.ResnetV2101 :
                               settings.ModelArch == "MobileNetV2" ? ImageClassificationTrainer.Architecture.MobilenetV2 :
                               ImageClassificationTrainer.Architecture.ResnetV2101,
                        Epoch = settings.Epochs,
                        BatchSize = settings.BatchSize,
                        LearningRate = 0.0005f,
                        ValidationSet = split.TestSet,
                        TestOnTrainSet = false,
                        ReuseTrainSetBottleneckCachedValues = false,
                        ReuseValidationSetBottleneckCachedValues = false
                    }))
                .Append(mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

                lblResult.Text = $"开始训练（{settings.Epochs} 轮，{settings.ModelArch}）...";

                var model = await Task.Run(() => pipeline.Fit(split.TrainSet));

                var predictions = model.Transform(split.TestSet);
                var metrics = mlContext.MulticlassClassification.Evaluate(predictions, labelColumnName: "LabelKey", predictedLabelColumnName: "PredictedLabel");
                var accuracy = metrics.MacroAccuracy;

                System.Diagnostics.Debug.WriteLine($"精度: {accuracy:P2}, LogLoss: {metrics.LogLoss}");

                if (accuracy < 0.8)
                {
                    lblResult.Text = $"训练完成，但精度低 ({accuracy:P2})！建议增加数据或轮数。";
                    lblResult.Foreground = System.Windows.Media.Brushes.Orange;
                    MessageBox.Show($"模型精度低 ({accuracy:P2})，可能总是预测同一类。检查数据均衡！", "警告", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    lblResult.Text = $"训练完成！ ";
                    lblResult.Foreground = System.Windows.Media.Brushes.Green;
                }

                vm.TrainedModel = model;
                mlContext.Model.Save(model, split.TrainSet.Schema, vm.ModelPath);
                vm.PredictionEngineObject = mlContext.Model.CreatePredictionEngine<ImageData, ImagePrediction>(model);

                lblResult.Foreground = System.Windows.Media.Brushes.Green;

                MessageBox.Show($"恭喜！模型训练成功\n保存路径：{vm.ModelPath}\n现在可以去预测页面测试了！", "训练完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                lblResult.Text = "训练失败";
                lblResult.Foreground = System.Windows.Media.Brushes.Red;
                MessageBox.Show($"训练异常：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                btnStartTraining.Content = originalContent;
                btnStartTraining.IsEnabled = true;
            }
        }

        #endregion

        #region 删除功能、放大图片、重命名等（保持原样）

        // ...（以下是你原来的所有删除、右键菜单、放大图片、重命名标签等代码，完全不变）

        private void Label_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is Border border && border.Tag is LabelModel label)
            {
                if (border.ContextMenu?.Items[0] is MenuItem menuItem)
                {
                    menuItem.Tag = label;
                }
            }
        }

        private void MenuItem_DeleteLabel_Click(object sender, RoutedEventArgs e)
        {
            if (listLabels.SelectedItem is LabelModel label)
            {
                var result = MessageBox.Show(
                    $"确定要删除标签【{label.LabelName}】吗？\n该标签下的所有图片将被永久删除。",
                    "删除确认",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (result != MessageBoxResult.Yes) return;

                try
                {
                    string labelDir = Path.Combine(vm.TrainingDataPath, label.LabelName);
                    if (Directory.Exists(labelDir))
                        Directory.Delete(labelDir, true);

                    vm.AllLabels.Remove(label);
                    RefreshImagePreview();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"删除失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void MenuItem_ShowInExplorer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && mi.Tag is string filePath && File.Exists(filePath))
            {
                string argument = "/select, \"" + filePath + "\"";
                System.Diagnostics.Process.Start("explorer.exe", argument);
            }
        }

        private void Image_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is System.Windows.Controls.Image image && image.Source is BitmapImage bitmapImage && bitmapImage.UriSource != null)
            {
                if (image.ContextMenu != null && image.ContextMenu.Items.Count > 0)
                {
                    if (image.ContextMenu.Items[0] is MenuItem menuItem)
                    {
                        menuItem.Tag = bitmapImage.UriSource.LocalPath;
                    }
                }
            }
        }

        private void Border_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var border = sender as Border;
            if (border == null)
            {
                e.Handled = true;
                return;
            }

            var path = border.Tag as string;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                e.Handled = true;
                return;
            }

            var contextMenu = border.ContextMenu;
            if (contextMenu == null) return;

            if (contextMenu.Items.Count > 0 && contextMenu.Items[0] is MenuItem deleteItem)
            {
                deleteItem.Tag = path;
            }

            if (contextMenu.Items.Count > 1 && contextMenu.Items[1] is MenuItem showItem)
            {
                showItem.Tag = path;
            }
        }

        private void MenuItem_DeleteImage_Click(object sender, RoutedEventArgs e)
        {
            var mi = sender as MenuItem;
            if (mi == null) return;

            var filePath = mi.Tag as string;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

            var result = MessageBox.Show(
                $"确定要删除图片\n{Path.GetFileName(filePath)} 吗？",
                "删除确认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

            try
            {
                File.Delete(filePath);
                if (listLabels.SelectedItem is LabelModel selected)
                {
                    selected.ImagePaths.Remove(filePath);
                    RefreshImagePreview();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"删除失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void ImagePreview_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is Border border)) return;
            var path = border.Tag?.ToString();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            try
            {
                popupBorder.Visibility = Visibility.Visible;
                imgPopup.Source = null;

                var bitmapTask = ImageCache.GetOrAdd(path, p => Task.Run(() =>
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.UriSource = new Uri(p, UriKind.Absolute);
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelWidth = 800;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }));

                imgPopup.Source = await bitmapTask;
            }
            catch
            {
                popupBorder.Visibility = Visibility.Collapsed;
            }
        }

        private void popupBorder_MouseUp(object sender, MouseButtonEventArgs e)
        {
            popupBorder.Visibility = Visibility.Collapsed;
            imgPopup.Source = null;
        }

        private void MenuItem_RenameLabel_Click(object sender, RoutedEventArgs e)
        {
            if (listLabels.SelectedItem is LabelModel label)
            {
                string newName = Microsoft.VisualBasic.Interaction.InputBox(
                    $"重命名标签【{label.LabelName}】,重命名标签后训练后才能生效",
                    "重命名标签",
                    label.LabelName);

                if (string.IsNullOrWhiteSpace(newName) || newName.Trim() == label.LabelName)
                    return;

                newName = newName.Trim();

                if (vm.AllLabels.Any(l => l.LabelName.Equals(newName, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show("该标签名已存在！", "重命名错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                try
                {
                    string oldDir = Path.Combine(vm.TrainingDataPath, label.LabelName);
                    string newDir = Path.Combine(vm.TrainingDataPath, newName);

                    if (Directory.Exists(oldDir))
                    {
                        Directory.Move(oldDir, newDir);

                        for (int i = 0; i < label.ImagePaths.Count; i++)
                        {
                            string oldPath = label.ImagePaths[i];
                            string fileName = Path.GetFileName(oldPath);
                            string newPath = Path.Combine(newDir, fileName);
                            label.ImagePaths[i] = newPath;
                        }
                    }

                    label.LabelName = newName;

                    int selectedIndex = listLabels.SelectedIndex;
                    vm.AllLabels.Remove(label);
                    vm.AllLabels.Insert(selectedIndex, label);
                    listLabels.SelectedIndex = selectedIndex;

                    RefreshImagePreview();

                    MessageBox.Show($"标签已成功重命名为【{newName}】", "成功", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"重命名失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion

        private void BtnExportModel_Click(object sender, RoutedEventArgs e)
        {
            // 1. 优先判断物理文件是否存在
            // vm.ModelPath 通常在 ViewModel 中定义，指向默认的模型保存位置
            if (!File.Exists(vm.ModelPath))
            {
                MessageBox.Show("未发现已训练的模型文件。请先完成模型训练。", "导出失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 2. 配置保存对话框
            SaveFileDialog saveFileDialog = new SaveFileDialog
            {
                Filter = "ML.NET 模型文件 (*.zip)|*.zip",
                FileName = $"ExportedModel_{DateTime.Now:yyyyMMdd_HHmm}.zip",
                Title = "导出训练模型"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                try
                {
                    // 3. 执行文件另存为（物理复制）
                    // 这种方式最稳定，不依赖内存中的 TrainedModel 对象状态
                    File.Copy(vm.ModelPath, saveFileDialog.FileName, true);

                    // 4. 同时导出标签列表（可选但强烈建议）
                    // 这样用户知道这个模型对应哪些类别
                    string labelsFilePath = saveFileDialog.FileName.Replace(".zip", "_labels.txt");
                    var labels = vm.AllLabels.Select(l => l.LabelName).ToList();
                    File.WriteAllLines(labelsFilePath, labels);

                    MessageBox.Show($"导出成功！\n模型文件：{Path.GetFileName(saveFileDialog.FileName)}\n标签列表：{Path.GetFileName(labelsFilePath)}",
                                    "完成", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"文件导出过程中发生错误：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}