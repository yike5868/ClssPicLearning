using ClssPicLearning.Models;
using ClssPicLearning.Pages;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace ClssPicLearning
{
    /// <summary>
    /// MainWindow.xaml 的交互逻辑
    /// </summary>
    public partial class MainWindow : Window
    {
        public static SharedViewModel ViewModel { get; private set; }

        private Rect? _normalWindowBounds;
        // 标记当前是否为最大化状态
        private bool _isMaximized = false;

        public MainWindow()
        {
            InitializeComponent();
            ViewModel = new SharedViewModel();
            Loaded += MainWindow_Loaded;
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Help, (s, e) => BtnAbout_Click(s, e)));
        }
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // 1. 通知所有页面停止工作
            if (pageFrame.Content is IDisposable disposablePage)
            {
                disposablePage.Dispose();
            }

            // 2. 给一点缓冲时间让后台线程退出 (可选)
            System.Threading.Thread.Sleep(200);

            // 3. 正常退出
            Application.Current.Shutdown();
            System.Environment.Exit(0);
        }
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            // 获取系统工作区（自动排除任务栏）
            var workingArea = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;

            // 强制设置窗口为工作区大小（全屏效果）
            this.Left = workingArea.Left;
            this.Top = workingArea.Top;
            this.Width = workingArea.Width;
            this.Height = workingArea.Height;

            // 初始化正常状态的基准值（用窗口默认大小，方便还原）
            _normalWindowBounds = new Rect(
                (workingArea.Width - 1100) / 2,  // 默认宽度1100，居中显示
                (workingArea.Height - 700) / 2, // 默认高度700，居中显示
                1100, 700
            );

            // 更新最大化按钮图标（确保默认显示"还原"样式，这里用□统一，也可改为─□─）
            //MaxIconText.Text = "□";
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            pageFrame.Navigate(new PageTrain());
        }

        private void BtnTrain_Click(object sender, RoutedEventArgs e)
        {
            pageFrame.Navigate(new PageTrain());
        }

        private void BtnRecognize_Click(object sender, RoutedEventArgs e)
        {
            pageFrame.Navigate(new PageRecognize());
        }

        private void BtnCluster_Click(object sender, RoutedEventArgs e)
        {
            pageFrame.Navigate(new PageCluster());
        }
        private void BtnGame_Click(object sender, RoutedEventArgs e)
        {
            pageFrame.Navigate(new PageGame());
        }
        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            pageFrame.Navigate(new PageSettings());
        }
        private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // 如果是最大化状态，点击拖动时先还原
            if (_isMaximized)
            {
                // 计算鼠标点击位置相对于窗口的偏移
                var mousePos = System.Windows.Forms.Control.MousePosition;
                var newLeft = mousePos.X - this.Width / 2;
                var newTop = mousePos.Y - 30; // 30是标题栏高度的一半

                // 还原到正常大小
                this.Left = newLeft;
                this.Top = newTop;
                this.Width = _normalWindowBounds.Value.Width;
                this.Height = _normalWindowBounds.Value.Height;

                _isMaximized = false;
              //  MaxIconText.Text = "□";
            }

            // 开始拖动窗口
            this.DragMove();
        }

        // 最小化
        private void MinimizeWindow_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState.Minimized;

        // 最大化/还原 + 图标切换
        private void MaximizeRestoreWindow_Click(object sender, RoutedEventArgs e)
        {
            if (_isMaximized)
            {
                // 还原到正常大小
                if (_normalWindowBounds.HasValue)
                {
                    this.Left = _normalWindowBounds.Value.Left;
                    this.Top = _normalWindowBounds.Value.Top;
                    this.Width = _normalWindowBounds.Value.Width;
                    this.Height = _normalWindowBounds.Value.Height;
                }
               // MaxIconText.Text = "□";
            }
            else
            {
                // 最大化到工作区（不遮挡任务栏）
                var workingArea = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
                this.Left = workingArea.Left;
                this.Top = workingArea.Top;
                this.Width = workingArea.Width;
                this.Height = workingArea.Height;

                // 记录当前正常状态的位置和大小
                if (!_normalWindowBounds.HasValue)
                {
                    _normalWindowBounds = new Rect(this.Left, this.Top, this.Width, this.Height);
                }
               // MaxIconText.Text = "□";
            }

            _isMaximized = !_isMaximized;
        }

        // 关闭
        private void CloseWindow_Click(object sender, RoutedEventArgs e)
            
        {
            Close();
        }

        private void BtnAbout_Click(object sender, RoutedEventArgs e)
        {
            var about = new Window
            {
                Title = "关于 图像学习系统",
                Width = 420,
                Height = 520,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(30, 30, 40)),
                Foreground = Brushes.White,
                WindowStyle = WindowStyle.SingleBorderWindow
            };

            var mainStack = new StackPanel
            {
                Margin = new Thickness(20)
            };

            // 大标题 + 图标
            mainStack.Children.Add(new TextBlock
            {
                Text = "图像学习系统",
                FontSize = 28,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 10)
            });

            // 版本信息
            mainStack.Children.Add(new TextBlock
            {
                Text = "版本 1.0.0 (2025)\n本地离线图像分类训练工具",
                FontSize = 14,
                Foreground = Brushes.LightGray,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 20)
            });

            // 分割线
            mainStack.Children.Add(new Separator
            {
                Margin = new Thickness(0, 10, 0, 20),
                Background = Brushes.Gray
            });

            // 详细内容
            mainStack.Children.Add(new TextBlock
            {
                Text = "功能特点：\n" +
                       "• 摄像头实时采集训练数据\n" +
                       "• 批量上传图片自动分类\n" +
                       "• 支持 ResNet50/101、MobileNetV2 架构\n" +
                       "• 一键训练 + 实时预测\n" +
                       "• 完全离线运行，保护隐私\n\n" +
                       "作者：yike\n" +
                       "邮箱：sdycyzzzl@163.com",
                FontSize = 14,
                Foreground = Brushes.LightGray,
                TextAlignment = TextAlignment.Center,
                LineHeight = 26,
                TextWrapping = TextWrapping.Wrap
            });

            // 关闭按钮
            var btnClose = new Button
            {
                Content = "关闭",
                Width = 120,
                Height = 40,
                Margin = new Thickness(0, 30, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(66, 165, 245)),
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold
            };
            btnClose.Click += (s, args) => about.Close();
            mainStack.Children.Add(btnClose);

            about.Content = mainStack;
            about.ShowDialog();
        }

    }
}
