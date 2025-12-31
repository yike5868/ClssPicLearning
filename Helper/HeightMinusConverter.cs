// 文件路径：Helper/HeightMinusConverter.cs
using System;
using System.Globalization;
using System.Windows.Data;

namespace ClssPicLearning.Helper   // ← 必须是这个命名空间！
{
    public class HeightMinusConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is double height && double.TryParse(parameter?.ToString(), out double subtract))
            {
                return Math.Max(0, height - subtract);
            }
            return 0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}