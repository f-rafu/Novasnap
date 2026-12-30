using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AnyTranslate.UI
{
    /// <summary>文字の大きさ × 係数（行の高さを文字に合わせて 2 行分にそろえる）。Extra.xaml の HistoryRow で使う</summary>
    public sealed class HistoryLineMul : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is double d && double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var k)
                ? d * k : DependencyProperty.UnsetValue;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
