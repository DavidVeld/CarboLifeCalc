using CarboLifeAPI;
using System.Globalization;
using System.Threading;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>Numbers typed with a decimal comma, on machines that use a comma and that do not.</summary>
    public class NumberInputTests
    {
        [Theory]
        [InlineData("en-GB", "7,5", 7.5)]
        [InlineData("de-DE", "7,5", 7.5)]
        [InlineData("en-GB", "7.5", 7.5)]
        [InlineData("de-DE", "7.5", 7.5)]
        [InlineData("en-GB", "0,05", 0.05)]
        [InlineData("en-GB", "0,225", 0.225)]
        [InlineData("en-GB", "-0,225", -0.225)]
        [InlineData("de-DE", "0.225", 0.225)]
        [InlineData("en-GB", "1,250", 1250)]
        [InlineData("de-DE", "1,250", 1.25)]
        [InlineData("en-GB", "0", 0)]
        public void A_typed_number_is_read_as_it_was_meant(string culture, string text, double expected)
        {
            CultureInfo original = Thread.CurrentThread.CurrentCulture;

            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);

                double result;
                Assert.True(DataExportUtils.TryReadCsvDouble(text, out result));
                Assert.Equal(expected, result, 9);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }
    }
}
