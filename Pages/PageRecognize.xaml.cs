using AForge.Video;
using AForge.Video.DirectShow;
using ClssPicLearning.Data;
using ClssPicLearning.Helper;
using ClssPicLearning.Models;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace ClssPicLearning.Pages
{
    /// <summary>
    /// PageRecognize.xaml 的交互逻辑
    /// </summary>
    public partial class PageRecognize : Page, IDisposable
    {
        private VideoCaptureDevice videoSource;
        private Bitmap currentBitmap;
        private readonly SharedViewModel vm = MainWindow.ViewModel;
        private bool _isDisposed = false;
        private CancellationTokenSource _engineCts;

        private Task _initializationTask;

        private const string TrainModelName = "分类模型 (训练页)";
        private const string ClusterModelName = "聚类模型 (聚类页)";

        private readonly string ClusterModelPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ClusterModel.zip");

        private enum ModelType { None, Classification, Clustering }
        private ModelType currentModelType = ModelType.None;

        private bool _isInitializing = true;

        private readonly object _predictionLock = new object();
        public PageRecognize()
        {
            InitializeComponent();
            DataContext = this;

            PopulateModelSelection();

            _initializationTask = Task.Run(() =>
            {
                TryLoadExistingModel();

                Dispatcher.Invoke(() =>
                {
                    _isInitializing = false;
                    LoadCameraList(); // 新增：加载摄像头列表
                });
            });

            this.Unloaded += PageRecognize_Unloaded;
        }

        private void PageRecognize_Unloaded(object sender, RoutedEventArgs e)
        {
            // 异步停止摄像头，不阻塞 UI 导航
            Task.Run(() => StopCamera());
            _engineCts?.Cancel();
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (_isDisposed) return;

            if (disposing)
            {
               

                StopCamera();

                lock (_predictionLock)
                {
                    _engineCts?.Cancel();

                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            // 此时销毁引擎是安全的
                            vm.DisposeCurrentPredictionEngine();
                            vm.TrainedModel = null;
                            vm.PredictionEngineObject = null;
                        }
                        catch { }
                    });
                }

                _engineCts?.Cancel();
                _engineCts?.Dispose();
            }

            lock (this)
            {
                currentBitmap?.Dispose();
                currentBitmap = null;
            }

            _isDisposed = true;
        }

        ~PageRecognize()
        {
            Dispose(false);
        }

        // 新增：加载摄像头列表
        private void LoadCameraList()
        {
            Dispatcher.Invoke(() =>
            {
                cmbCameras.Items.Clear();

                var videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (videoDevices.Count == 0)
                {
                    cmbCameras.Items.Add("未检测到摄像头");
                    cmbCameras.IsEnabled = false;
                    return;
                }

                foreach (FilterInfo device in videoDevices)
                {
                    cmbCameras.Items.Add(device.Name);
                }

                cmbCameras.SelectedIndex = 0;
                cmbCameras.IsEnabled = true;
            });
        }

        private void TryLoadExistingModel()
        {
            var available = new List<string>();

            if (File.Exists(vm.ModelPath))
                available.Add(TrainModelName);

            if (File.Exists(ClusterModelPath))
                available.Add(ClusterModelName);

            if (available.Any())
            {
                string selected = available[0];
                string path = selected == TrainModelName ? vm.ModelPath : ClusterModelPath;
                ModelType type = selected == TrainModelName ? ModelType.Classification : ModelType.Clustering;
                LoadModelFileOnly(path, type);
            }

            Dispatcher.Invoke(() =>
            {
                if (!available.Any())
                {
                    cmbModelSelect.ItemsSource = new[] { "无可用模型" };
                    lblResult.Text = "无可用模型，请先训练";
                    cmbModelSelect.SelectedIndex = 0;
                    cmbModelSelect.IsEnabled = false; // [新增] 没有模型时禁用下拉框
                    btnStartCamera.IsEnabled = false;
                    btnRecognize.IsEnabled = false;
                    btnLoadImage.IsEnabled = false;
                    lblResult.Foreground = System.Windows.Media.Brushes.Orange;
                    return;
                }

                cmbModelSelect.IsEnabled = true;
                btnStartCamera.IsEnabled = true;
                btnRecognize.IsEnabled = true;
                btnLoadImage.IsEnabled = true;

                cmbModelSelect.ItemsSource = available;
                cmbModelSelect.SelectedIndex = 0;
                _isInitializing = false;

                lblResult.Text = "模型已准备好，点击识别即可使用";
                lblResult.Foreground = System.Windows.Media.Brushes.Cyan;
            });
        }

        private void LoadModelFileOnly(string modelPath, ModelType type)
        {
            try
            {
                var model = vm.MlContext.Model.Load(modelPath, out var schema);
                vm.TrainedModel = model;
                currentModelType = type;
                vm.PredictionEngineObject = null;
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    MessageBox.Show($"模型文件损坏：{ex.Message}\n请重新训练", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                });
            }
        }

        private async Task EnsurePredictionEngineAsync()
        {
            if (_isDisposed) return;

            if (vm.PredictionEngineObject != null) return;

            if (vm.TrainedModel == null || currentModelType == ModelType.None)
            {
                Dispatcher.Invoke(() => lblResult.Text = "模型未加载");
                return;
            }

            _engineCts?.Cancel();
            _engineCts = new CancellationTokenSource();
            var token = _engineCts.Token;

            try
            {
                await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();

                    vm.DisposeCurrentPredictionEngine();
                    token.ThrowIfCancellationRequested();

                    if (currentModelType == ModelType.Classification)
                    {
                        var engine = vm.MlContext.Model.CreatePredictionEngine<ImageData, ImagePrediction>(vm.TrainedModel);
                        vm._currentPredictionEngine = engine;
                        vm.PredictionEngineObject = engine;
                    }
                    else
                    {
                        var engine = vm.MlContext.Model.CreatePredictionEngine<ImageFeatureData, ImageClusterPrediction>(vm.TrainedModel);
                        vm._currentPredictionEngine = engine;
                        vm.PredictionEngineObject = engine;
                    }
                }, token);
            }
            catch (OperationCanceledException)
            {
                Dispatcher.Invoke(() => lblResult.Text = "引擎加载已取消");
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() => lblResult.Text = $"引擎初始化失败：{ex.Message}");
            }
        }

        private void PopulateModelSelection()
        {
            var availableModels = new List<string>();

            if (File.Exists(vm.ModelPath))
            {
                availableModels.Add(TrainModelName);
            }

            if (File.Exists(ClusterModelPath))
            {
                availableModels.Add(ClusterModelName);
            }

            if (availableModels.Any())
            {
                cmbModelSelect.ItemsSource = availableModels;
            }
            else
            {
                cmbModelSelect.ItemsSource = new[] { "无可用模型" };
                lblResult.Text = "无可用模型，请先训练。";
            }
        }

        private void CmbModelSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || _isDisposed) return;

            if (cmbModelSelect.SelectedItem is string selectedModel)
            {
                if (selectedModel == TrainModelName)
                {
                    LoadModelFileOnly(vm.ModelPath, ModelType.Classification);
                }
                else if (selectedModel == ClusterModelName)
                {
                    LoadModelFileOnly(ClusterModelPath, ModelType.Clustering);
                }
                lblResult.Text = "模型已切换 (引擎待加载)";
            }
        }

        #region 摄像头控制

        private void BtnStartCamera_Click(object sender, RoutedEventArgs e)
        {
            if (_isDisposed) return;

            if (videoSource == null)
            {
                var devices = new FilterInfoCollection(FilterCategory.VideoInputDevice);
                if (devices.Count == 0)
                {
                    MessageBox.Show("未找到摄像头设备");
                    return;
                }

                if (cmbCameras.SelectedIndex < 0)
                {
                    MessageBox.Show("请先选择一个摄像头！");
                    return;
                }

                try
                {
                    string selectedMoniker = devices[cmbCameras.SelectedIndex].MonikerString;
                    videoSource = new VideoCaptureDevice(selectedMoniker);
                    videoSource.NewFrame += VideoSource_NewFrame;
                    videoSource.Start();

                    btnStartCamera.Content = "停止摄像头";
                    cmbCameras.IsEnabled = false; // 启动后禁止切换摄像头
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"摄像头启动失败：{ex.Message}\n\n可能是被其他程序占用。", "设备错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            else
            {
                StopCamera();
            }
        }

        private void VideoSource_NewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            // 如果已释放或视频源为空，直接返回
            if (_isDisposed || videoSource == null || Application.Current == null || Application.Current.Dispatcher.HasShutdownStarted)
                return;
            try
            {
                // 1. 在背景线程克隆帧
                using (var bitmap = (Bitmap)eventArgs.Frame.Clone())
                {
                    // 更新当前帧用于识别（加锁保护）
                    lock (this)
                    {
                        currentBitmap?.Dispose();
                        currentBitmap = (Bitmap)bitmap.Clone();
                    }

                    // 2. 关键点：立即在背景线程转换为 WPF 能用的 BitmapSource
                    // 这样就不怕 using 块结束导致 bitmap 被销毁了
                    var bmpSource = BitmapHelper.ToBitmapSource(bitmap);

                    // 3. 必须调用 Freeze()，使其变为跨线程安全，且 UI 线程可以直接渲染
                    bmpSource.Freeze();

                    if (Application.Current == null) return;

                    // 4. 将已经转换好的 bmpSource 传给 UI 线程显示
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isDisposed || !this.IsLoaded || imgDisplay == null) return;
                        imgDisplay.Source = bmpSource;
                    }));
                }
            }
            catch (Exception)
            {
                // 捕获可能的设备断开等异常
            }
        }

        public void StopCamera()
        {
            // 1. 使用本地变量持有引用 (Local Capture)
            // 这样即使全局 videoSource 在一秒后变 null，localSource 依然指向设备
            var localSource = videoSource;

            // 2. 立即将全局变量置空，防止重入
            videoSource = null;

            if (localSource != null)
            {
                // 3. 断开事件订阅
                localSource.NewFrame -= VideoSource_NewFrame;

                if (localSource.IsRunning)
                {
                    // 4. 发出停止信号
                    localSource.SignalToStop();

                    // 5. 开启后台任务执行 Stop，彻底解决 UI 卡死和空引用问题
                    Task.Run(() =>
                    {
                        try
                        {
                            // 使用本地变量进行操作，它是线程安全的
                            if (localSource.IsRunning)
                            {
                                localSource.Stop();
                            }
                        }
                        catch (Exception)
                        {
                            // 忽略硬件层关闭时的异常
                        }
                    });
                }
            }

            // 6. 清理内存中的图片帧
            lock (this)
            {
                currentBitmap?.Dispose();
                currentBitmap = null;
            }

            // 7. 更新 UI 状态（使用 BeginInvoke 确保不阻塞）
            if (Application.Current?.Dispatcher != null && !Application.Current.Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (btnStartCamera != null) btnStartCamera.Content = "启动摄像头";
                    if (cmbCameras != null) cmbCameras.IsEnabled = true;
                }));
            }
        }

        #endregion

        #region 识别当前帧/上传图片识别

        private async void BtnRecognize_Click(object sender, RoutedEventArgs e)
        {
            if (_isDisposed) return;

            if (vm.TrainedModel == null)
            {
                MessageBox.Show("没有加载模型文件，请先选择模型。");
                return;
            }

            await EnsurePredictionEngineAsync();

            if (vm.PredictionEngineObject == null || _isDisposed)
            {
                MessageBox.Show("引擎创建失败，无法识别。");
                return;
            }

            Bitmap imageToPredict;
            lock (this)
            {
                if (currentBitmap == null)
                {
                    MessageBox.Show("没有可用的摄像头图像。");
                    return;
                }
                imageToPredict = (Bitmap)currentBitmap.Clone();
            }

            string tempImagePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "temp_predict.jpg");

            try
            {
                imageToPredict.Save(tempImagePath, ImageFormat.Jpeg);
                PredictFromFile(tempImagePath);
            }
            catch (Exception ex)
            {
                lblResult.Text = $"识别失败: {ex.Message}";
            }
            finally
            {
                imageToPredict?.Dispose();
                if (File.Exists(tempImagePath))
                {
                    try { File.Delete(tempImagePath); } catch { }
                }
            }
        }

        private async void BtnLoadImage_Click(object sender, RoutedEventArgs e)
        {
            if (_isDisposed) return;

            if (vm.TrainedModel == null)
            {
                MessageBox.Show("没有加载模型文件，请先选择模型。");
                return;
            }

            await EnsurePredictionEngineAsync();

            if (vm.PredictionEngineObject == null || _isDisposed)
            {
                MessageBox.Show("引擎创建失败，无法识别。");
                return;
            }

            OpenFileDialog openFileDialog = new OpenFileDialog
            {
                Filter = "图像文件 (*.jpg;*.png)|*.jpg;*.png|所有文件 (*.*)|*.*"
            };

            if (openFileDialog.ShowDialog() == true)
            {
                try
                {
                    var bitmapImage = new BitmapImage();
                    bitmapImage.BeginInit();
                    bitmapImage.UriSource = new Uri(openFileDialog.FileName);
                    bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                    bitmapImage.EndInit();
                    imgDisplay.Source = bitmapImage;

                    lblResult.Text = "正在识别，请稍候...";
                    lblResult.Foreground = System.Windows.Media.Brushes.Yellow;
                    btnLoadImage.IsEnabled = false;

                    string imagePath = openFileDialog.FileName;

                    await Task.Run(() =>
                    {
                        PredictFromFile(imagePath);
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"加载或识别图像失败: {ex.Message}");
                    lblResult.Text = $"加载失败: {ex.Message}";
                    lblResult.Foreground = System.Windows.Media.Brushes.Red;
                }
                finally
                {
                    Dispatcher.Invoke(() =>
                    {
                        btnLoadImage.IsEnabled = true;
                    });
                }
            }
        }

        #endregion

        #region 核心预测方法

        private void PredictFromFile(string imagePath)
        {
            // 1. 基础检查：如果页面已销毁或引擎未初始化，直接退出
            if (_isDisposed || vm.PredictionEngineObject == null)
            {
                Dispatcher.Invoke(() =>
                {
                    lblResult.Text = "请先加载模型或页面已关闭。";
                    lblResult.Foreground = System.Windows.Media.Brushes.Red;
                });
                return;
            }

            // 2. 【核心修复】使用同步锁，确保执行 Predict 时引擎不会在主线程被 Dispose
            lock (_predictionLock)
            {
                // 再次检查状态，防止在等待锁的过程中资源被释放
                if (_isDisposed || vm.PredictionEngineObject == null) return;

                try
                {
                    // 分类模型预测逻辑
                    if (currentModelType == ModelType.Classification)
                    {
                        var engine = vm.PredictionEngineObject as PredictionEngine<ImageData, ImagePrediction>;
                        if (engine == null) return;

                        var input = new ImageData { ImagePath = imagePath };
                        // 此处是 ML.NET 核心调用，lock 保证了它的安全执行
                        var pred = engine.Predict(input);

                        Dispatcher.Invoke(() =>
                        {
                            if (vm.IsBinaryMode)
                            {
                                float score = pred.Score.First();
                                string result = score > 0.7 ? "是" : "不是";
                                lblResult.Text = $"识别结果: {result} {vm.BinaryLabelName} (相似度: {score:P2})";
                                lblResult.Foreground = score > 0.7 ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Red;
                            }
                            else
                            {
                                var scores = pred.Score;
                                float maxScore = scores.Max();
                                int maxIndex = Array.IndexOf(scores, maxScore);

                                var scoreColumn = engine.OutputSchema["Score"];
                                var slotNames = new VBuffer<ReadOnlyMemory<char>>();
                                scoreColumn.GetSlotNames(ref slotNames);

                                var labels = slotNames.DenseValues().Select(x => x.ToString()).ToArray();
                                string label = (labels.Length > maxIndex) ? labels[maxIndex] : "未知";

                                if (maxScore < 0.99)
                                {
                                    lblResult.Text = $"{label} [置信度: {maxScore:P2} 低于99%，可以增加训练图片，调整参数提高置信率]";
                                    lblResult.Foreground = System.Windows.Media.Brushes.Orange;
                                }
                                else
                                {
                                    lblResult.Text = $"识别结果: {label} (置信度: {maxScore:P2})";
                                    lblResult.Foreground = System.Windows.Media.Brushes.White;
                                }
                            }
                        });
                    }
                    // 聚类模型预测逻辑
                    else if (currentModelType == ModelType.Clustering)
                    {
                        var engine = vm.PredictionEngineObject as PredictionEngine<ImageFeatureData, ImageClusterPrediction>;
                        if (engine == null) return;

                        var input = new ImageFeatureData { ImagePath = imagePath };
                        var pred = engine.Predict(input);

                        Dispatcher.Invoke(() =>
                        {
                            uint clusterId = pred.PredictedClusterId;
                            float distance = (clusterId > 0 && clusterId <= pred.Distances.Length)
                                             ? pred.Distances[(int)clusterId - 1] : 0f;

                            lblResult.Text = $"聚类结果: 属于簇 {clusterId} (距离中心: {distance:F4})";
                            lblResult.Foreground = System.Windows.Media.Brushes.White;
                        });
                    }
                }
                catch (ObjectDisposedException)
                {
                    // 捕获关闭瞬间可能触发的释放异常，防止程序崩溃
                    System.Diagnostics.Debug.WriteLine("预测时对象已被释放，忽略此异常。");
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() =>
                    {
                        lblResult.Text = $"预测失败: {ex.Message}";
                        lblResult.Foreground = System.Windows.Media.Brushes.Red;
                    });
                }
            }
        }

        #endregion
    }
}