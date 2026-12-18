using CarboLifeAPI;
using System.Collections.Generic;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>
    /// Layered correction formulas: "[1]*0.30" corrects only the second layer of a wall or floor.
    /// The Revit side - reading the layers off the type's compound structure - is checked on the
    /// test model, samples\2024-\Unit Test CLC R2023.rvt.
    /// </summary>
    public class LayerCorrectionTests
    {
        //Plasterboard, timber studs, plasterboard: the example the feature was asked for.
        private static readonly List<string> StudWall = new List<string> { "PB", "Timber", "PB" };
        private static readonly List<double> StudWidths = new List<double> { 12.5, 100, 12.5 };

        [Theory]
        [InlineData("*0.30")]
        [InlineData("")]
        [InlineData("*(172/7850)")]
        public void An_ordinary_formula_is_passed_on_unchanged(string correction)
        {
            Assert.False(CarboLayerCorrection.IsLayered(correction));
            Assert.Equal(correction, CarboLayerCorrection.ForMaterial(correction, StudWall, StudWidths, "PB"));
            Assert.Equal(correction, CarboLayerCorrection.ForMaterial(correction, null, null, "PB"));
        }

        [Fact]
        public void Only_the_named_layer_gets_the_correction()
        {
            Assert.Equal("*0.30", CarboLayerCorrection.ForMaterial("[1]*0.30", StudWall, StudWidths, "Timber"));
            Assert.Equal("", CarboLayerCorrection.ForMaterial("[1]*0.30", StudWall, StudWidths, "PB"));
        }

        [Fact]
        public void Several_layers_are_separated_by_semicolons()
        {
            Dictionary<int, string> parsed = CarboLayerCorrection.Parse("[1]*0.30;[2]*.20");

            Assert.Equal(2, parsed.Count);
            Assert.Equal("*0.30", parsed[1]);
            Assert.Equal("*.20", parsed[2]);

            List<string> layers = new List<string> { "Brick", "Insulation", "Block" };
            Assert.Equal("", CarboLayerCorrection.ForMaterial("[1]*0.30;[2]*.20", layers, null, "Brick"));
            Assert.Equal("*0.30", CarboLayerCorrection.ForMaterial("[1]*0.30;[2]*.20", layers, null, "Insulation"));
            Assert.Equal("*.20", CarboLayerCorrection.ForMaterial("[1]*0.30;[2]*.20", layers, null, "Block"));
        }

        [Fact]
        public void A_material_in_two_layers_corrected_alike_keeps_the_formula()
        {
            Assert.Equal("*0.5", CarboLayerCorrection.ForMaterial("[0]*0.5;[2]*0.5", StudWall, StudWidths, "PB"));
        }

        [Fact]
        public void A_material_in_two_layers_corrected_differently_gets_the_thickness_weighted_factor()
        {
            List<string> layers = new List<string> { "PB", "Timber", "PB" };
            List<double> widths = new List<double> { 10, 100, 30 };

            //Only the 10 thick layer at 0.5, the 30 thick one uncorrected: (10*0.5 + 30*1) / 40.
            Assert.Equal("*0.875", CarboLayerCorrection.ForMaterial("[0]*0.5", layers, widths, "PB"));
        }

        [Fact]
        public void Spaces_and_a_bare_factor_are_accepted()
        {
            Assert.Equal("*0.3", CarboLayerCorrection.ForMaterial(" [ 1 ] 0.3 ; ", StudWall, StudWidths, "Timber"));
        }

        [Theory]
        [InlineData("[x]*0.3")]
        [InlineData("[1]")]
        [InlineData("[1]abc")]
        [InlineData("[-1]*0.3")]
        public void Entries_that_cannot_be_read_correct_nothing(string correction)
        {
            Assert.Equal("", CarboLayerCorrection.ForMaterial(correction, StudWall, StudWidths, "Timber"));
        }

        [Fact]
        public void An_element_without_layers_gets_no_correction()
        {
            Assert.Equal("", CarboLayerCorrection.ForMaterial("[0]*0.3", null, null, "Steel"));
        }

        [Fact]
        public void An_index_past_the_last_layer_corrects_nothing()
        {
            Assert.Equal("", CarboLayerCorrection.ForMaterial("[5]*0.3", StudWall, StudWidths, "Timber"));
        }
    }
}
