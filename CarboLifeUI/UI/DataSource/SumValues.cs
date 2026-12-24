using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Data;

namespace CarboLifeUI.UI
{
    public class SumValues : IValueConverter
    {
        [Obsolete]
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string result = "";
            double totalEC = 0;
            double totalPC = 0;

            try
            {
                var cvg = value as CollectionViewGroup;
                var field = parameter as string;
                if (cvg == null || field == null)
                    return null;

                foreach (CarboGroup gr in RowsOf(cvg))
                {
                    totalEC += gr.EC;
                    totalPC += gr.PerCent;
                }
                //Total: {0} tCO₂e

                string totECstr = Math.Round(totalEC, 4).ToString();
                string totPerCstr = Math.Round(totalPC, 2).ToString();

                result = totECstr + " tCO₂e / " + totPerCstr + " % ";

            }
            catch (Exception ex)
            {
                result = "error: " + ex.Message;
            }

            return result;
            
        }
        
        /// <summary>The rows under a heading, the ones under its inner headings included.</summary>
        private static IEnumerable<CarboGroup> RowsOf(CollectionViewGroup heading)
        {
            return heading.Items.OfType<CarboGroup>()
                .Concat(heading.Items.OfType<CollectionViewGroup>().SelectMany(RowsOf));
        }

        [Obsolete]
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }

    }
}
