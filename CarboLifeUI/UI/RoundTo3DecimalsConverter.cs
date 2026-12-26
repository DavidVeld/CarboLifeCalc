using CarboLifeAPI;
using System;
using System.Globalization;
using System.Windows.Data;

namespace CarboLifeUI.UI
{
    /// <summary>
    /// A number in a grid or box that can be typed over, with a decimal point or a decimal comma.
    ///
    /// Without a converter WPF reads the text by itself, and takes the comma in "7,5" for a
    /// thousands separator: 75.
    ///
    /// Safe on a two-way binding: an unparseable edit is refused rather than being turned
    /// into zero.
    /// </summary>
    public class NumberConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null)
                return string.Empty;

            double d;

            if (value is double)
                d = (double)value;
            else if (value is float)
                d = (float)value;
            else if (value is decimal)
                d = (double)(decimal)value;
            else if (value is int)
                d = (int)value;
            else
                return value;

            if (double.IsNaN(d) || double.IsInfinity(d))
                return value;

            return Shown(d).ToString(CultureInfo.InvariantCulture);
        }

        protected virtual double Shown(double value)
        {
            return value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            //Invariant first, because Convert above shows the value invariant: on a de-DE or it-IT
            //machine Utils.ConvertMeToDouble read the untouched "12.345" back as 12345. A typed
            //comma still works through TryReadCsvDouble's fallback.
            double parsed;

            return DataExportUtils.TryReadCsvDouble(value as string, out parsed) ? parsed : Binding.DoNothing;
        }
    }

    /// <summary>
    /// Displays a number rounded to three decimals, so accumulated floating point noise
    /// does not surface in the grid - a volume summed from model elements arrives as
    /// 1.9999999 rather than 2.
    ///
    /// Trailing zeros are dropped, which matches the DataViewer's RoundValue handler used
    /// by the Total Volume, Density, Mass and CO2e columns, so a bound column looks the
    /// same as its neighbours.
    /// </summary>
    public class RoundTo3DecimalsConverter : NumberConverter
    {
        protected override double Shown(double value)
        {
            return Math.Round(value, 3);
        }
    }
}
