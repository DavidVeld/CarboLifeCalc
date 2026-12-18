using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CarboLifeAPI
{
    /// <summary>
    /// A correction formula that applies to single layers of a layered element.
    ///
    /// The correction parameter normally holds one expression, such as "*0.30", and it is applied
    /// to every material of the element. A wall built up from plasterboard, timber studs and
    /// plasterboard then has no way to correct the studs alone: they are modelled as a solid
    /// layer, while only about a third of that layer is timber.
    ///
    /// A layered formula names the layer it applies to:
    ///
    ///     [1]*0.30            the second layer gets *0.30, the others none
    ///     [1]*0.30;[2]*0.20   the second layer *0.30, the third *0.20
    ///
    /// Layers are counted from 0, in the order Revit lists them in the element type's structure
    /// (exterior first for walls, top first for floors and roofs). The core boundaries are not
    /// layers and are not counted.
    ///
    /// The import works per material, not per layer: Revit reports one volume per material. So
    /// a layered formula is turned into an ordinary formula for each material when the element
    /// comes in, and nothing past the import ever sees the brackets. A formula without brackets
    /// is passed on unchanged, which is what keeps existing models and projects as they were.
    ///
    /// Kept free of Revit types so the rule can be tested without Revit: the add-in collects the
    /// layers, this decides what each material gets.
    /// </summary>
    public static class CarboLayerCorrection
    {
        /// <summary>
        /// True when the formula addresses layers ("[1]*0.30") rather than the whole element.
        /// </summary>
        public static bool IsLayered(string correction)
        {
            if (string.IsNullOrWhiteSpace(correction))
                return false;

            return correction.Trim().StartsWith("[");
        }

        /// <summary>
        /// Reads a layered formula into layer index -> expression. Entries that cannot be read,
        /// or whose expression is not a valid correction, are left out. When an index is given
        /// twice the last one wins.
        /// </summary>
        public static Dictionary<int, string> Parse(string correction)
        {
            Dictionary<int, string> result = new Dictionary<int, string>();

            if (IsLayered(correction) == false)
                return result;

            foreach (string rawEntry in correction.Split(';'))
            {
                string entry = rawEntry.Trim();

                if (entry.StartsWith("[") == false)
                    continue;

                int close = entry.IndexOf(']');
                if (close < 2)
                    continue;

                string indexText = entry.Substring(1, close - 1).Trim();
                int index;
                if (int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out index) == false || index < 0)
                    continue;

                string expression = NormaliseExpression(entry.Substring(close + 1).Trim());

                if (Utils.isValidExpression(expression) == false)
                    continue;

                result[index] = expression;
            }

            return result;
        }

        /// <summary>
        /// The ordinary correction formula one material of a layered element gets.
        /// </summary>
        /// <param name="correction">The correction parameter as read from the element.</param>
        /// <param name="layerMaterials">
        /// The material of each layer, in layer order, as any key that identifies a material
        /// (the add-in uses the material's element id). Null when the element has no layers.
        /// </param>
        /// <param name="layerWidths">The thickness of each layer, same order, any unit.</param>
        /// <param name="material">The material being imported, as the same kind of key.</param>
        /// <returns>
        /// The correction unchanged when it is not a layered formula. Otherwise the expression of
        /// the layer this material sits in, or "" when its layer has none, the element has no
        /// layers, or the material is not in any of them.
        ///
        /// A material in several layers (the plasterboard on both faces) has one volume for all
        /// of them, so when those layers are corrected differently it gets the average factor,
        /// weighted by layer thickness, written as "*factor".
        /// </returns>
        public static string ForMaterial(string correction, IList<string> layerMaterials, IList<double> layerWidths, string material)
        {
            if (IsLayered(correction) == false)
                return correction;

            if (layerMaterials == null || layerMaterials.Count == 0 || material == null)
                return "";

            Dictionary<int, string> perLayer = Parse(correction);
            if (perLayer.Count == 0)
                return "";

            List<int> layers = new List<int>();
            for (int i = 0; i < layerMaterials.Count; i++)
            {
                if (layerMaterials[i] == material)
                    layers.Add(i);
            }

            if (layers.Count == 0)
                return "";

            List<string> expressions = layers
                .Select(i => perLayer.ContainsKey(i) ? perLayer[i] : "")
                .ToList();

            //Nothing corrected for this material.
            if (expressions.All(e => e == ""))
                return "";

            //One layer, or every layer of this material corrected the same way: the expression
            //is passed on as written, so the group shows what the user typed.
            if (expressions.Distinct().Count() == 1)
                return expressions[0];

            //Several layers with different corrections share one volume: blend the factors,
            //weighted by thickness. Layers of no thickness (membranes) count equally.
            double totalWidth = 0;
            foreach (int i in layers)
                totalWidth += WidthOf(layerWidths, i);

            bool equalWeights = totalWidth <= 0;

            double factor = 0;
            double weightSum = 0;
            StringToFormula stf = new StringToFormula();

            for (int n = 0; n < layers.Count; n++)
            {
                double weight = equalWeights ? 1 : WidthOf(layerWidths, layers[n]);
                double layerFactor = 1;

                if (expressions[n] != "")
                {
                    layerFactor = stf.Eval("1" + expressions[n]);
                    if (double.IsNaN(layerFactor) || double.IsInfinity(layerFactor))
                        layerFactor = 1;
                }

                factor += weight * layerFactor;
                weightSum += weight;
            }

            if (weightSum <= 0)
                return "";

            factor = Math.Round(factor / weightSum, 4);

            if (factor == 1)
                return "";

            return "*" + factor.ToString(CultureInfo.InvariantCulture);
        }

        private static double WidthOf(IList<double> layerWidths, int index)
        {
            if (layerWidths == null || index >= layerWidths.Count)
                return 0;

            double width = layerWidths[index];
            return width > 0 ? width : 0;
        }

        /// <summary>
        /// "[1]0.3" reads as "times 0.3": a bare number after the index is taken as a factor.
        /// </summary>
        private static string NormaliseExpression(string expression)
        {
            if (expression.Length > 0 && (char.IsDigit(expression[0]) || expression[0] == '.'))
                return "*" + expression;

            return expression;
        }
    }
}
