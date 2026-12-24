using System;
using System.Collections.Generic;
using System.Globalization;

namespace CarboLifeAPI.Data
{
    /// <summary>
    /// Which life cycle modules a calculation counts, and the uncertainty on top.
    /// </summary>
    internal class CarboCalculationOptions
    {
        public bool A13 = true;
        public bool A4 = true;
        public bool A5 = true;
        public bool B = true;
        public bool C = true;
        public bool D = true;
        public bool Sequestration = true;
        public bool Additional = true;
        public bool Substructure = true;

        /// <summary>As a fraction, 0.1 for 10%.</summary>
        public double Uncertainty = 0;
    }

    /// <summary>
    /// The calculation. It works on elements only and there is no other one: a group, a category, a
    /// level or the whole project is always the sum of the elements in it, so no two of them can
    /// disagree.
    /// </summary>
    internal static class CarboCalculation
    {
        /// <param name="elements">The elements to work out</param>
        /// <param name="options">What to count</param>
        /// <param name="findLine">Finds an element of the project by LineId, for the allowances</param>
        public static void Calculate(IList<CarboElement> elements, CarboCalculationOptions options,
            Func<int, CarboElement> findLine)
        {
            Dictionary<CarboMaterial, double> materialECI = new Dictionary<CarboMaterial, double>();

            foreach (CarboElement element in elements)
            {
                FollowParent(element, options, findLine);

                element.IsCounted = element.countsInCalculation(options.Substructure);

                if (element.Material != null && materialECI.ContainsKey(element.Material) == false)
                    materialECI.Add(element.Material, GetMaterialECI(element.Material, options));
            }

            Dictionary<KeyValuePair<int, string>, Corrected> corrections = GetCorrections(elements);

            double uncertaintyFactor = Math.Max(1, 1 + options.Uncertainty);

            foreach (CarboElement element in elements)
            {
                CarboMaterial material = element.Material;

                if (material == null)
                {
                    element.ClearTotals();
                    continue;
                }

                //The element's own Additional sits under the same switch as the material Mix: both
                //go into the "Additional" phase (CarboGroup.getTotalMix), so counting it with the
                //switch off put carbon in the total that no phase showed.
                element.ECI = materialECI[material] + (options.Additional ? element.Additional : 0);
                element.Density = material.Density;
                element.Grade = material.Grade;
                element.CarboMaterialName = material.Name;

                double inUseECI = 0;
                double replacements = 1;

                if (element.inUseProperties != null)
                {
                    inUseECI = options.B ? element.inUseProperties.totalECI : 0;
                    replacements = element.inUseProperties.B4;
                    element.inUseProperties.totalValue = 0;
                }

                //An element the calculation leaves out gets zero, not whatever it held from the
                //last pass it was counted in. See CarboElement.ClearTotals.
                if (element.IsCounted == false)
                {
                    element.ClearTotals();
                    continue;
                }

                Corrected corrected = corrections[Key(element)];

                element.Volume_Total = corrected.Of(element.Volume) * (1 + element.Waste / 100) * uncertaintyFactor;
                element.Mass = element.Volume_Total * material.Density;

                //B4, the replacement count, is NOT applied to the volume or the mass: those
                //describe the material standing in the building, which is what every report and
                //export means by them. It belongs to the carbon, here and in CarboGroup.getTotalXX.
                element.EC = element.Mass * (element.ECI + inUseECI) * replacements;

                if (element.inUseProperties != null)
                    element.inUseProperties.totalValue = element.Mass * inUseECI;
            }
        }

        /// <summary>
        /// Brings a reinforcement or connection allowance in line with the element it is for.
        /// </summary>
        private static void FollowParent(CarboElement element, CarboCalculationOptions options, Func<int, CarboElement> findLine)
        {
            element.parentLeftOut = false;

            if (element.ParentLineId <= 0 || findLine == null)
                return;

            CarboElement parent = findLine(element.ParentLineId);

            //Deleted, or purged: the allowance is on its own from here and keeps the volume it had.
            if (parent == null)
                return;

            element.parentLeftOut = parent.countsInCalculation(options.Substructure) == false;

            if (element.FollowsParentVolume == true)
                element.Volume = parent.Volume;
        }

        private static double GetMaterialECI(CarboMaterial material, CarboCalculationOptions options)
        {
            material.CalculateTotals();

            double total = 0;

            if (options.A13)
                total += material.ECI_A1A3;
            if (options.A4)
                total += material.ECI_A4;
            if (options.A5)
                total += material.ECI_A5;
            if (options.B)
                total += material.ECI_B1B5;
            if (options.C)
                total += material.ECI_C1C4;
            if (options.D)
                total += material.ECI_D;
            if (options.Sequestration)
                total += material.ECI_Seq;
            if (options.Additional)
                total += material.ECI_Mix;

            return total;
        }

        private static KeyValuePair<int, string> Key(CarboElement element)
        {
            return new KeyValuePair<int, string>(element.GroupId, element.Correction ?? "");
        }

        /// <summary>
        /// Works out each correction once, on the volume of the group it was typed into.
        ///
        /// "*0.5" could be worked out on every element by itself, but "+5" is 5 m³ for the group and
        /// not 5 m³ for each element in it. So a correction is always a question about the group's
        /// volume, and the answer is shared out over its elements by volume.
        /// </summary>
        private static Dictionary<KeyValuePair<int, string>, Corrected> GetCorrections(IList<CarboElement> elements)
        {
            Dictionary<KeyValuePair<int, string>, Corrected> result = new Dictionary<KeyValuePair<int, string>, Corrected>();

            foreach (CarboElement element in elements)
            {
                if (element.IsCounted == false || element.Material == null)
                    continue;

                Corrected corrected;

                if (result.TryGetValue(Key(element), out corrected) == false)
                {
                    corrected = new Corrected();
                    result.Add(Key(element), corrected);
                }

                corrected.Volume += element.Volume;
                corrected.Count++;
            }

            foreach (KeyValuePair<KeyValuePair<int, string>, Corrected> entry in result)
                entry.Value.Result = Evaluate(entry.Value.Volume, entry.Key.Value);

            return result;
        }

        /// <summary>
        /// The volume after a correction, or the volume itself when there is no correction or it
        /// does not come to a usable number.
        ///
        /// A correction is free text that reaches StringToFormula, and a division by zero there
        /// returns Infinity rather than throwing: a reinforcement material without a density gives
        /// "*(172/0)", and 108 of the 605 Okobaudat rows have none. Infinity then flowed into every
        /// total without saying why. Falling back keeps it wrong in a bounded, visible way instead.
        /// </summary>
        internal static double Evaluate(double volume, string correction)
        {
            if (Utils.isValidExpression(correction) == false)
                return volume;

            double evaluated = new StringToFormula().Eval(volume.ToString(CultureInfo.InvariantCulture) + correction);

            if (double.IsNaN(evaluated) || double.IsInfinity(evaluated))
                return volume;

            return evaluated;
        }

        private class Corrected
        {
            public double Volume;
            public double Result;
            public int Count;

            public double Of(double elementVolume)
            {
                //Nothing to share it out by: "+5" on a group of zero is still 5.
                if (Volume == 0)
                    return elementVolume + Result / Count;

                return elementVolume * (Result / Volume);
            }
        }
    }
}
