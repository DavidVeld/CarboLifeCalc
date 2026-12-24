using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace CarboLifeAPI.Data
{
    [Serializable]
    public class CarboElement : ICloneable
    {
        /// <summary>
        /// revit id
        /// </summary>
        public Int64 Id { get; set; }
        public string Name { get; set; }
        //Imported Material Name
        public string MaterialName { get; set; }
        //Matched To Material Name
        public string CarboMaterialName { get; set; }
        public string MaterialCategoryName { get; set; }
        public string Grade { get; set; }

        public string Category { get; set; }
        public string SubCategory { get; set; }
        public string Set { get; set; }

        public string AdditionalData { get; set; }
        public double Area { get; set; }

        public string Correction { get; set; }

        public double Volume { get; set; }
        public double Volume_Total { get; set; }

        public double Mass { get; set; }
        public double Density { get; set; }
        public double Level { get; set; }
        public string LevelName { get; set; }
        public double ECI { get; set; }
        public double EC { get; set; }


        public double Volume_Cumulative { get; set; }
        public double ECI_Cumulative { get; set; }
        public double EC_Cumulative { get; set; }

        public bool isDemolished { get; set; }
        public bool isExisting { get; set; }
        public bool isSubstructure { get; set; }
        public bool includeInCalc { get; set; }
        public double rcDensity { get; set; }
        public string GUID { get; set; }


        /// <summary>
        /// The correction and the grade as they were read from the model. Correction and Grade
        /// cannot answer that: the calculation overwrites both, with the group's correction and the
        /// matched material's grade. An update from Revit compares these to see what changed in the
        /// model. Null in a file saved before they existed, which means not known.
        /// </summary>
        public string ImportedCorrection { get; set; }
        public string ImportedGrade { get; set; }

        //public CarboMaterial Material {get;set; }

        [NonSerialized]
        ///This field is used when revit updates a model, improvements for multibuildps are required
        public bool isUpdated;

        /// <summary>
        /// True on the reinforcement or connection copy of an element that is itself left out of
        /// the calculation. Worked out by CarboProject before every calculation and never saved.
        /// Apart from includeInCalc on purpose: an allowance can also be unticked on its own, and
        /// that choice must survive its element being left out and put back.
        /// </summary>
        internal bool parentLeftOut { get; set; }

        public CarboElement()
        {
            Id = -999;
            Name = "";
            MaterialName = "Other";
            MaterialCategoryName = "";
            Grade = "";

            Category = "Other";
            SubCategory = "";
            Set = "";

            AdditionalData = "";
            Area = 0;

            Correction = "";
            rcDensity = 0;
            GUID = "";

            LevelName = "";
            
            Volume = 0;
            Volume_Total = 0;

            Level = 0;
            Density = 0;

            ECI = 0;
            EC = 0;

            ECI_Cumulative = 0;
            EC_Cumulative = 0;
            Volume_Cumulative = 0;

            isDemolished = false;
            isExisting = false;
            isUpdated = false;
            isSubstructure = false;
            includeInCalc = true;
        }

        
        public void setMaterial(CarboMaterial carboMaterial)
        {
            //this.Material = carboMaterial;
            MaterialName = carboMaterial.Name;
            MaterialCategoryName = carboMaterial.Category;
            Density = carboMaterial.Density;
            ECI = carboMaterial.ECI;
            Grade = carboMaterial.Grade;
        }
        
        /// <summary>
        /// Records the correction and grade the model gave this element, before the calculation
        /// overwrites them. Does nothing when they are recorded already.
        /// </summary>
        internal void RememberImportedValues()
        {
            if (ImportedCorrection == null)
                ImportedCorrection = Correction ?? "";

            if (ImportedGrade == null)
                ImportedGrade = Grade ?? "";
        }

        internal void Calculate(CarboMaterial material)
        {
            if(material != null)
            {
                ///This calculation can be made;
                ECI = material.ECI;
                EC = material.ECI * (material.Density * Volume_Total);
                Mass = material.Density * Volume_Total;
                Density = material.Density;
                Grade = material.Grade;
            }

        }

        /// <summary>
        /// True when this element's carbon is part of the project total: it is ticked into the
        /// calculation, it is not substructure while substructure is switched off, and it is not
        /// the allowance of an element that is left out.
        ///
        /// The one definition of "counted". CarboGroup.CalculateTotals decides the group volume
        /// with it and the heat map decides what to colour with it; when the two were written
        /// separately the heat map coloured elements the total had left out.
        /// </summary>
        public bool countsInCalculation(bool calculateSubStructure)
        {
            if (includeInCalc == false || parentLeftOut == true)
                return false;

            if (isSubstructure == true && calculateSubStructure == false)
                return false;

            return true;
        }

        /// <summary>
        /// Zeroes the calculated quantities of an element left out of the calculation.
        ///
        /// Volume, the quantity read from the model, is kept, so ticking the element back in
        /// recalculates it from its own volume. Volume_Total, Mass and EC are results, and a
        /// skipped element used to keep the ones from the last pass it was counted in. The group
        /// total never included them, but the element did: the heat map, the Revit write-back and
        /// the per element exports all showed carbon the project total did not.
        /// </summary>
        internal void ClearTotals()
        {
            Volume_Total = 0;
            Mass = 0;
            EC = 0;
        }

        public CarboElement CopyMe()
        {
            CarboElement clone = new CarboElement();

            clone.Id = this.Id;
            clone.Name = this.Name;
            //Imported Material Name
            clone.MaterialName = this.MaterialName;
            //Matched To Material Name
            clone.CarboMaterialName = this.CarboMaterialName;
            clone.MaterialCategoryName = this.MaterialCategoryName;

            clone.Category = this.Category;
            clone.SubCategory = this.SubCategory;
            clone.Set = this.Set;
            clone.AdditionalData = this.AdditionalData;
            clone.Volume = this.Volume;
            clone.Volume_Total = this.Volume_Total;

            clone.Area = this.Area;

            clone.Mass = this.Mass;
            clone.Density = this.Density;
            clone.Level = this.Level;
            clone.LevelName = this.LevelName;
            clone.Correction = this.Correction;
            clone.Grade = this.Grade;
            clone.rcDensity = this.rcDensity;
            clone.GUID = this.GUID;
            clone.ImportedCorrection = this.ImportedCorrection;
            clone.ImportedGrade = this.ImportedGrade;

            clone.ECI = this.ECI;
            clone.EC = this.EC;
            clone.ECI_Cumulative = this.ECI_Cumulative;
            clone.EC_Cumulative = this.EC_Cumulative;
            clone.Volume_Cumulative = this.Volume_Cumulative;

            clone.isDemolished = this.isDemolished;
            clone.isExisting = this.isExisting;
            clone.isSubstructure = this.isSubstructure;
            clone.includeInCalc = this.includeInCalc;
            clone.parentLeftOut = this.parentLeftOut;

            return clone;
        }

        public object Clone()
        {
            CarboElement clone = new CarboElement();

            clone.Id = this.Id;
            clone.Name = this.Name;
            //Imported Material Name
            clone.MaterialName = this.MaterialName;
            //Matched To Material Name
            clone.CarboMaterialName = this.CarboMaterialName;
            clone.MaterialCategoryName = this.MaterialCategoryName;

            clone.Category = this.Category;
            clone.SubCategory = this.SubCategory;
            clone.Set = this.Set;

            clone.AdditionalData = this.AdditionalData;
            clone.Volume = this.Volume;
            clone.Volume_Total = this.Volume_Total;

            clone.Area = this.Area;

            clone.Mass = this.Mass;
            clone.Density = this.Density;
            clone.Level = this.Level;
            clone.LevelName = this.LevelName;
            clone.Correction = this.Correction;
            clone.Grade = this.Grade;
            clone.rcDensity = this.rcDensity;
            clone.GUID = this.GUID;
            clone.ImportedCorrection = this.ImportedCorrection;
            clone.ImportedGrade = this.ImportedGrade;

            clone.isDemolished = this.isDemolished;
            clone.isExisting = this.isExisting;
            clone.isSubstructure = this.isSubstructure;

            clone.ECI = this.ECI;
            clone.EC = this.EC;
            clone.ECI_Cumulative = this.ECI_Cumulative;
            clone.EC_Cumulative = this.EC_Cumulative;
            clone.Volume_Cumulative = this.Volume_Cumulative;

            clone.includeInCalc = this.includeInCalc;
            clone.parentLeftOut = this.parentLeftOut;

            return clone;
        }
    }
}
