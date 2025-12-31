using AForge.Video;
using AForge.Video.DirectShow;
// 确保 ImageFeatureData 在 ClssPicLearning.Data 中定义
using ClssPicLearning.Data;
using ClssPicLearning.Helper;
using ClssPicLearning.Models;
using Microsoft.ML;
using Microsoft.ML.Data;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace ClssPicLearning.Pages
{
    // 请确保 ImageFeatureData 是公共的，以便 PredictionEngine 可以访问
    // 如果 PageRecognize 正常工作，那么 ImageFeatureData 应该是可用的。

    public partial class PageGame : Page, IDisposable
    {
        #region 字段和常量

        private VideoCaptureDevice videoSource;
        private Bitmap currentBitmap;
        private readonly SharedViewModel vm = MainWindow.ViewModel;
        private bool _isDisposed = false;

        // 游戏相关
        private Random _random = new Random();
        private double _computerWinRate = 0.5;

        // 模型路径
        private readonly string MODEL_PATH = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Models", "ClassifierModel.zip");

        private PredictionEngine<ImageData, ImagePrediction> _predictionEngine;

        // 得分变量
        private int _userScore = 0;
        private int _computerScore = 0;

        private DateTime _lastPredictTime = DateTime.MinValue;
        private const int PREDICT_INTERVAL_MS = 3000;
        private readonly object _predictLock = new object();
         
        private string _pendingUserMove = null;
        private string _pendingComputerMove = null;
        private string _pendingResultText = null;

        // 关键：识别任务锁 + 是否正在识别中
        private readonly object _predictTaskLock = new object();
        private bool _isPredicting = false;                    // 正在识别任务中
        private bool _isWaitingForUserConfirm = false;         // 弹窗等待用户点确定

        private bool _allowPredict = true;  // 新标志：是否允许预测，默认true
        private string _lastUserMove = null;  // 新：记录上一次有效手势，防止重复

        private readonly object _predictionLock = new object();


        // 新增：音效路径（相对于可执行文件）
        private readonly string SOUND_PATH = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Sounds");

        private readonly string READY_GO_SOUND = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Sounds", "ready_go.wav");
        private readonly string WIN_SOUND = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Sounds", "win.wav");
        private readonly string LOSE_SOUND = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Sounds", "lose.wav");
        private readonly string TIE_SOUND = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Sounds", "tie.wav");

        // 新增：音效播放器（可复用一个，避免多次创建）
        private SoundPlayer _soundPlayer = new SoundPlayer();




        // 映射预测结果到中文手势 (模型输出应为英文标签)
        private readonly Dictionary<string, string> MoveMap = new Dictionary<string, string>
        {
            {"rock", "石头"},
            {"paper", "布"},
            {"scissors", "剪刀"}
        };

        // 图片路径映射
        private readonly Dictionary<string, string> ImagePathMap = new Dictionary<string, string>
        {
            {"石头", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "images", "rock.png")},
            {"布", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "images", "paper.png")},
            {"剪刀", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "images", "scissors.png")}
        };

        // 游戏规则：Key 赢 Value
        private readonly Dictionary<string, string> WinRules = new Dictionary<string, string>
        {
            {"石头", "剪刀"},
            {"剪刀", "布"},
            {"布", "石头"}
        };

        #endregion

        #region 初始化和模型加载

        public PageGame()
        {
            InitializeComponent();
            this.Loaded += PageGame_Loaded;
            // 默认显示胜率和分数
            lblWinRate.Text = $"{_computerWinRate * 100:F0}%";
            lblUserScore.Text = "0";
            lblComputerScore.Text = "0";
            btnStart.IsEnabled = false; // 保持禁用，等待模型加载
        }

        private void PageGame_Loaded(object sender, RoutedEventArgs e)
        {
            LoadModel();
            LoadCameraList();
        }
        private void LoadCameraList()
        {
            Dispatcher.Invoke(() => // 确保在UI线程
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
                    cmbCameras.Items.Add(device.Name); // 显示友好名称
                }

                cmbCameras.SelectedIndex = 0; // 默认选第一个
                cmbCameras.IsEnabled = true;
            });
        }

        private void LoadModel()
        {
            lblGameResult.Text = "状态：正在加载模型...";

            // 异步加载模型以防 UI 阻塞
            Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(MODEL_PATH))
                    {
                        Dispatcher.Invoke(() => lblGameResult.Text = $"状态：错误！模型文件未找到: {MODEL_PATH}");
                        return;
                    }

                    var mlContext = new MLContext();
                    var loadedModel = mlContext.Model.Load(MODEL_PATH, out var modelInputSchema);

                    // **【修正：使用 ImageFeatureData 创建 PredictionEngine，与 PageRecognize.xaml.cs 保持一致】**
                    _predictionEngine = mlContext.Model
                        .CreatePredictionEngine<ImageData, ImagePrediction>(loadedModel);

                    Dispatcher.Invoke(() =>
                    {
                        lblGameResult.Text = "状态：模型加载成功，请启动摄像头。";
                        btnStart.IsEnabled = true; // 模型加载成功后启用启动按钮
                    });
                }
                catch (Exception ex)
                {
                    // 显示完整的错误信息
                    Dispatcher.Invoke(() => lblGameResult.Text = $"状态：模型加载失败！{ex.Message}");
                }
            });
        }

        #endregion

        #region 摄像头控制

        private void BtnStart_Click(object sender, RoutedEventArgs e)
        {
            if (_predictionEngine == null)
            {
                MessageBox.Show("模型尚未加载完成，请稍候。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (cmbCameras.SelectedIndex < 0)
            {
                MessageBox.Show("请先选择一个摄像头！", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                var videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);

                // 用用户选的那个摄像头
                string selectedMoniker = videoDevices[cmbCameras.SelectedIndex].MonikerString;
                videoSource = new VideoCaptureDevice(selectedMoniker);

                videoSource.NewFrame += VideoSource_NewFrame;
                videoSource.Start();

                lblGameResult.Text = $"状态：摄像头已启动（{cmbCameras.SelectedItem}）";

                PlaySound(READY_GO_SOUND);

                btnStart.IsEnabled = false;
                btnStop.IsEnabled = true;
                cmbCameras.IsEnabled = false; // 启动后禁止切换
            }
            catch (Exception ex)
            {
                MessageBox.Show($"启动摄像头失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            StopVideoSource();
        }

        private void StopVideoSource()
        {

            var source = videoSource;
            videoSource = null; // 立即将全局引用置空，让 NewFrame 里的判断生效

            if (source != null)
            {
                // 2. 关键：必须先移除事件订阅，切断后台线程与此页面的联系
                source.NewFrame -= VideoSource_NewFrame;

                if (source.IsRunning)
                {
                    source.SignalToStop();
                        try { source.Stop(); } catch { }
                }
            }


            // 清空图像和 UI
            try
            {
                if (Application.Current != null && !Application.Current.Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.Invoke(() =>
                    {
                        imgVideo.Source = null;
                        imgComputerMove.Source = null;

                        _userScore = 0;
                        _computerScore = 0;
                        lblUserScore.Text = "0";
                        lblComputerScore.Text = "0";

                        lblUserMove.Text = "等待识别...";
                        lblComputerMove.Text = "等待用户出招...";
                        lblGameResult.Text = "等待开始...";
                        lblGameResult.Foreground = System.Windows.Media.Brushes.Yellow;

                        btnStart.IsEnabled = true;
                        btnStop.IsEnabled = false;
                        cmbCameras.IsEnabled = true;
                    });
                }
            }
            catch
            {
                // 忽略，程序正在关闭
            }

        }

        #endregion

        #region 实时预测和游戏逻辑

        // ==================== 最终优化版：置信度 ≥90% 才出招 ====================
        private void VideoSource_NewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            if (_isDisposed || videoSource == null || Application.Current == null) return;

            Bitmap frame = null;
            try
            {
                frame = (Bitmap)eventArgs.Frame.Clone();

                // 1. 显示实时画面 + 处理待弹窗
                var bitmapSource = BitmapHelper.ToBitmapSource(frame);
                bitmapSource.Freeze();

                if (Application.Current.Dispatcher.HasShutdownStarted) return;

                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        // UI 线程再次确认状态
                        if (_isDisposed || imgVideo == null) return;

                        imgVideo.Source = bitmapSource;

                        if (_pendingUserMove != null && _isWaitingForUserConfirm)
                        {
                            string userMove = _pendingUserMove;
                            string computerMove = _pendingComputerMove;
                            string resultText = _pendingResultText;

                            _pendingUserMove = null;
                            _pendingComputerMove = null;
                            _pendingResultText = null;

                            ShowGameResultDialog(userMove, computerMove, resultText);
                        }
                    }
                    catch (Exception) { /* 忽略 UI 销毁时的异常 */ }
                }));

                // 2. 各种暂停状态检查
                if (_isWaitingForUserConfirm || _isPredicting || !_allowPredict)
                    return;

                // 3. 降频控制（每3秒最多预测一次）
                if ((DateTime.Now - _lastPredictTime).TotalMilliseconds < PREDICT_INTERVAL_MS)
                    return;

                lock (_predictTaskLock)
                {
                    if (_isWaitingForUserConfirm || _isPredicting || !_allowPredict) return;
                    if ((DateTime.Now - _lastPredictTime).TotalMilliseconds < PREDICT_INTERVAL_MS) return;

                    _lastPredictTime = DateTime.Now;
                    _isPredicting = true;
                }

                // 复制一帧用于后台预测
                Bitmap predictBitmap = (Bitmap)frame.Clone();

                Task.Run(() =>
                {
                    string tempPath = Path.GetTempFileName() + ".jpg";

                    try
                    {

                        if (_isDisposed || _predictionEngine == null) return;
                        // 保存为 JPEG，触发正确的图像预处理
                        predictBitmap.Save(tempPath, ImageFormat.Jpeg);

                        var input = new ImageData { ImagePath = tempPath };

                        // 2. 使用本地副本防止执行过程中被外部置空
                        var engine = _predictionEngine;
                        if (engine == null || _isDisposed) return;

                        // 3. 捕获释放异常
                        ImagePrediction pred;
                        try
                        {
                            pred = engine.Predict(input);
                        }
                        catch (ObjectDisposedException)
                        {
                            return; // 正在关闭，直接退出
                        }

                        string predictedLabel = pred.PredictedLabel;

                        
                        float maxScore = pred.Score.Max();  

                        Dispatcher.Invoke(() =>
                        {
                            if (predictedLabel == "blank")
                            {
                                lblUserMove.Text = "等待出拳...";
                                lblUserMove.Foreground = System.Windows.Media.Brushes.Gray;
                            }
                            else
                            {

                                lblUserMove.Text = $"预测: {predictedLabel} (置信度: {maxScore:P1})";
                                lblUserMove.Foreground = maxScore >= 0.8
                                    ? System.Windows.Media.Brushes.LightGreen
                                    : System.Windows.Media.Brushes.Orange;
                            }

                        });

                        if (predictedLabel == "blank" || maxScore < 0.8 || !MoveMap.TryGetValue(predictedLabel, out string userMove))
                        {
                            return;
                        }

                        if (userMove == _lastUserMove)
                        {
                            return;
                        }

                        // ==================== 满足条件：正式出招 ====================
                        _lastUserMove = userMove;
                        _allowPredict = false;

                        string computerMove = GetComputerMove(userMove);
                        string result = DetermineWinner(userMove, computerMove);

                        Dispatcher.Invoke(() =>
                        {
                            lblUserMove.Text = userMove;
                            lblComputerMove.Text = computerMove;
                            lblGameResult.Text = result;

                            if (result.Contains("胜利"))
                                lblGameResult.Foreground = System.Windows.Media.Brushes.LightGreen;
                            else if (result.Contains("失败"))
                                lblGameResult.Foreground = System.Windows.Media.Brushes.Red;
                            else
                                lblGameResult.Foreground = System.Windows.Media.Brushes.Yellow;

                            // 准备弹窗
                            _pendingUserMove = userMove;
                            _pendingComputerMove = computerMove;
                            _pendingResultText = result;
                            _isWaitingForUserConfirm = true;
                        });
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"预测异常: {ex.Message}");
                    }
                    finally
                    {
                        if (File.Exists(tempPath))
                        {
                            try { File.Delete(tempPath); } catch { }
                        }

                        predictBitmap.Dispose();
                        _isPredicting = false;
                    }
                });
            }
            finally
            {
                frame?.Dispose();
            }
        }

        private void ShowGameResultDialog(string userMove, string computerMove, string result)
        {
            string title = "对战结果";
            string message;
            MessageBoxImage icon;

            if (result.Contains("平局"))
            {
                message = $"平局！\n\n你出：{userMove}\n电脑出：{computerMove}\n\n再来一局？";
                icon = MessageBoxImage.Information;
            }
            else if (result.Contains("用户"))
            {
                message = $"🎉 你赢了！🎉\n\n你出：{userMove}\n电脑出：{computerMove}\n\n太棒了！";
                icon = MessageBoxImage.None;
            }
            else
            {
                message = $"🤖 电脑赢了！\n\n你出：{userMove}\n电脑出：{computerMove}\n\n下次加油！";
                icon = MessageBoxImage.None;
            }

            // 关键：在 UI 线程弹窗
            Application.Current.Dispatcher.Invoke(() =>
            {
                

                // 新增：根据结果播放对应音效
                if (result.Contains("用户胜利"))
                {
                    PlaySound(WIN_SOUND);
                }
                else if (result.Contains("电脑胜利"))
                {
                    PlaySound(LOSE_SOUND);
                }
                else if (result.Contains("平局"))
                {
                    PlaySound(TIE_SOUND);
                }
                var dialogResult = MessageBox.Show(
                    message,
                    title,
                    MessageBoxButton.OK,
                    icon,
                    MessageBoxResult.OK);

                // 用户点击“确定”后，恢复识别
                _isWaitingForUserConfirm = false;
                _allowPredict = true;  // 新：恢复允许预测
                _lastPredictTime = DateTime.Now;  // 立即允许下次预测（移除AddSeconds，如果需要延迟可加）
                _lastUserMove = null;  // 可选：重置手势，允许立即重玩相同手势
            });
        }

        /// <summary>
        /// 根据用户出招和设定的胜率计算电脑的出招，并更新电脑出招图片。
        /// </summary>
        private string GetComputerMove(string userMove)
        {
            double rand = _random.NextDouble();
            string computerMove = null;

            if (rand < _computerWinRate)
            {
                computerMove = WinRules.FirstOrDefault(x => x.Value == userMove).Key;
            }
            else if (rand < _computerWinRate + (1.0 - _computerWinRate) / 2.0)
            {
                computerMove = userMove;
            }
            else
            {
                computerMove = WinRules[userMove];
            }

            // 更新电脑出招图片
            Dispatcher.Invoke(() =>
            {
                if (ImagePathMap.ContainsKey(computerMove))
                {
                    Uri fileUri = new Uri(ImagePathMap[computerMove], UriKind.Absolute);
                    imgComputerMove.Source = new BitmapImage(fileUri);
                }
            });

            return computerMove;
        }

        /// <summary>
        /// 判断胜负结果并更新分数。
        /// </summary>
        private string DetermineWinner(string userMove, string computerMove)
        {
            string result;

            if (userMove == computerMove)
            {
                result = "平局！";
            }
            else if (WinRules.ContainsKey(userMove) && WinRules[userMove] == computerMove)
            {
                result = "用户胜利！🎉";
                _userScore++;
            }
            else if (WinRules.ContainsKey(computerMove) && WinRules[computerMove] == userMove)
            {
                result = "电脑胜利！🤖";
                _computerScore++;
            }
            else
            {
                result = "未知结果";
            }

            // 更新分数 UI
            Dispatcher.Invoke(() =>
            {
                lblUserScore.Text = _userScore.ToString();
                lblComputerScore.Text = _computerScore.ToString();
            });

            return result;
        }

        #endregion

        #region 新增：音效播放方法

        /// <summary>
        /// 播放指定路径的 WAV 音效（支持异步不阻塞 UI）
        /// </summary>
        private void PlaySound(string soundPath)
        {
            if (!File.Exists(soundPath))
            {
                System.Diagnostics.Debug.WriteLine($"音效文件未找到: {soundPath}");
                return;
            }

            try
            {
                _soundPlayer.SoundLocation = soundPath;
                _soundPlayer.LoadAsync();  // 异步加载
                _soundPlayer.Play();       // 播放（非循环）
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"播放音效失败: {ex.Message}");
            }
        }

        #endregion

        #region UI 事件和资源释放

        private void WinRateSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _computerWinRate = e.NewValue / 100.0;

            if (lblWinRate != null)
            {
                lblWinRate.Text = $"{e.NewValue:F0}%";
            }
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            Dispose();
        }

        public void Dispose()
        {
            if (_isDisposed) return;

            // 1. 停止视频捕获
            StopVideoSource();

            // 2. 【核心修改】加锁销毁引擎，防止销毁时后台还在做预测
            lock (_predictionLock)
            {
                if (_predictionEngine != null)
                {
                    try
                    {
                        _predictionEngine.Dispose();
                    }
                    catch { /* 忽略释放异常 */ }
                    _predictionEngine = null;
                }
            }

            if (currentBitmap != null)
            {
                currentBitmap.Dispose();
                currentBitmap = null;
            }

            _isDisposed = true;
            GC.SuppressFinalize(this);
        }

        ~PageGame()
        {
            Dispose();
        }

        #endregion
    }
}