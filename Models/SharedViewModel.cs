using ClssPicLearning.Data;
using ClssPicLearning.Models;
using Microsoft.ML;
using Microsoft.ML.Data;
using System;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media.Imaging;

namespace ClssPicLearning.Models
{
    public class SharedViewModel
    {
        public MLContext MlContext { get; } = new MLContext();
        public string TrainingDataPath { get; }
        public string ModelPath { get; }

        public ObservableCollection<LabelModel> AllLabels { get; } = new ObservableCollection<LabelModel>();

        public ITransformer TrainedModel { get; set; }
        public PredictionEngine<ImageData, ImagePrediction> PredictionEngine { get; set; }

        public object PredictionEngineObject { get; set; }

        public bool IsBinaryMode { get; set; } = false;
        public string BinaryLabelName { get; set; } = "";

        public CancellationTokenSource _modelLoadCts;
        public IDisposable _currentPredictionEngine;



        public SharedViewModel()
        {
            var basePath = AppDomain.CurrentDomain.BaseDirectory;
            TrainingDataPath = Path.Combine(basePath, "TrainingData");
            ModelPath = Path.Combine(basePath, "model.zip");
            Directory.CreateDirectory(TrainingDataPath);

            // 关键：只在这里加载一次！
            LoadTrainingData();
        }
        public void DisposeCurrentPredictionEngine()
        {
            _currentPredictionEngine?.Dispose();
            _currentPredictionEngine = null;
            PredictionEngineObject = null;
        }
        public class TrainingSettingsData
        {
            public string ModelArch { get; set; } = "ResnetV2101";
            public int ImageSize { get; set; } = 384;
            public int Epochs { get; set; } = 600;
            public int BatchSize { get; set; } = 32;
            public bool EnableStrongAugmentation { get; set; } = true;
            public bool EnableLabelSmoothing { get; set; } = true;
            public bool EnableTTA { get; set; } = true;
        }

        public TrainingSettingsData TrainingSettings { get; set; } = new TrainingSettingsData();
        private void LoadTrainingData()
        {
            if (!Directory.Exists(TrainingDataPath)) return;

            foreach (var dir in Directory.GetDirectories(TrainingDataPath))
            {
                string labelName = Path.GetFileName(dir);
                if (string.IsNullOrWhiteSpace(labelName)) continue;

                var label = new LabelModel(labelName);

                foreach (var file in Directory.GetFiles(dir, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
                {
                    label.ImagePaths.Add(file);
                }

                if (label.ImagePaths.Count > 0)
                {
                    AllLabels.Add(label);
                }
            }
        }
    }
}