using Newtonsoft.Json;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ClssPicLearning.Models
{
    /// <summary>
    /// 训练参数实体类（支持 JSON 序列化 + INotifyPropertyChanged）
    /// 用于 PageSettings 页面所有配置的永久保存
    /// </summary>
    public class TrainingSettings : INotifyPropertyChanged
    {
        private string _modelArch = "ResnetV2101";           // 默认 ResNetV2-101
        private int _imageSize = 299;                        // 默认 299
        private int _epochs = 400;
        private int _batchSize = 32;
        private bool _enableStrongAugmentation = true;
        private bool _enableLabelSmoothing = true;
        private bool _enableTTA = true;

        // 模型架构（与 PageSettings 下拉框对应）
        [JsonProperty("ModelArch")]
        public string ModelArch
        {
            get => _modelArch;
            set { _modelArch = value; OnPropertyChanged(); }
        }

        // 图片尺寸
        [JsonProperty("ImageSize")]
        public int ImageSize
        {
            get => _imageSize;
            set { _imageSize = value; OnPropertyChanged(); }
        }

        // 训练轮数
        [JsonProperty("Epochs")]
        public int Epochs
        {
            get => _epochs;
            set { _epochs = value; OnPropertyChanged(); }
        }

        // 批大小
        [JsonProperty("BatchSize")]
        public int BatchSize
        {
            get => _batchSize;
            set { _batchSize = value; OnPropertyChanged(); }
        }

        // 强数据增强
        [JsonProperty("EnableStrongAugmentation")]
        public bool EnableStrongAugmentation
        {
            get => _enableStrongAugmentation;
            set { _enableStrongAugmentation = value; OnPropertyChanged(); }
        }

        // 标签平滑
        [JsonProperty("EnableLabelSmoothing")]
        public bool EnableLabelSmoothing
        {
            get => _enableLabelSmoothing;
            set { _enableLabelSmoothing = value; OnPropertyChanged(); }
        }

        // 测试时增强 TTA
        [JsonProperty("EnableTTA")]
        public bool EnableTTA
        {
            get => _enableTTA;
            set { _enableTTA = value; OnPropertyChanged(); }
        }

        // INotifyPropertyChanged 实现（绑定需要）
        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}