// 文件完整替换版本（只改动了 ImageData 类，其他全部保持原样）

using Microsoft.ML.Data;

namespace ClssPicLearning.Models
{
    /// <summary>
    /// 有监督图像分类 - 输入数据模型
    /// </summary>
    public class ImageData
    {
        [LoadColumn(0)]
        public string ImagePath { get; set; }

        [LoadColumn(1)]
        public string Label { get; set; }

        [ColumnName("Image")]
        public byte[] Image { get; set; }

        [ColumnName("LabelKey")]
        [KeyType(count: 1000)]          // 1000 足够覆盖你所有标签数量
        public uint LabelKey { get; set; } = 0;   // 默认值 0，预测时填 0 就行
        // ================================================
    }

    /// <summary>
    /// 有监督图像分类 - 预测输出模型
    /// </summary>
    public class ImagePrediction
    {
        [ColumnName("PredictedLabel")]
        public string PredictedLabel { get; set; }

        [ColumnName("Score")]
        public float[] Score { get; set; }
    }

    /// <summary>
    /// 无监督聚类 - 输入数据模型（仅路径）
    /// </summary>
    public class ImageFeatureData
    {
        [LoadColumn(0)]
        public string ImagePath { get; set; }
    }

    /// <summary>
    /// 无监督聚类 - 预测输出模型
    /// </summary>
    public class ImageClusterPrediction
    {
        [ColumnName("PredictedLabel")]
        public uint PredictedClusterId { get; set; }

        [ColumnName("Score")]
        public float[] Distances { get; set; }
    }
}