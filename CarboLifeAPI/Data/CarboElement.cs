using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace CarboLifeAPI.Data
{
    /// <summary>
    /// One quantity of one material, with everything the calculation needs to know about it. The
    /// project is a list of these and nothing else: a CarboGroup is only a way of looking at the
    /// ones that share a GroupId.
    ///
    /// Three kinds, told apart by IsTypedVolume and Origin: an element from the model, a volume
    /// typed in by the user with no element behind it, and a generated reinforcement or connection
    /// allowance, which names the element it belongs to in ParentLineId.
    /// </summary>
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

        /// <summary>The grade from the model, or that of the material when the model has none.</summary>
        public string ModelGrade
        {
            get { return string.IsNullOrWhiteSpace(ImportedGrade) ? Grade : ImportedGrade; }
        }

        /// <summary>
        /// Identifies this record within its project. Id cannot: a layered wall gives several
        /// records with the same Revit id, and each reinforcement allowance repeats its parent's.
        /// Given out by CarboElementList, so it is unique and is never typed in.
        /// </summary>
        public int LineId { get; set; }

        /// <summary>
        /// Which row of the calculation grid this element is shown in, 0 when it has not been
        /// grouped yet. Only a label: see CarboGroup.
        /// </summary>
        public int GroupId
        {
            get { return groupId; }
            set
            {
                if (groupId == value)
                    return;

                groupId = value;

                if (ownerList != null)
                    ownerList.MarkGroupsStale();
            }
        }
        private int groupId;

        /// <summary>
        /// The category and subcategory it is reported under. Category and SubCategory are what the
        /// model said, these start the same and are the ones the user can type over.
        /// </summary>
        public string GroupCategory { get; set; }
        public string GroupSubCategory { get; set; }
        public string Description { get; set; }

        /// <summary>
        /// What it is made of. Shared by every element on the same material and written to the file
        /// once, in CarboProject.UsedMaterials, with MaterialRef saying which one.
        /// </summary>
        [XmlIgnore]
        public CarboMaterial Material { get; set; }

        /// <summary>Position in CarboProject.UsedMaterials from 1, only meaningful in a file.</summary>
        public int MaterialRef { get; set; }

        public string CorrectionDescription { get; set; }

        /// <summary>Waste, in percent.</summary>
        public double Waste { get; set; }
        public string WasteDescription { get; set; }

        /// <summary>Extra carbon in kgCO₂e/kg, on top of the material's own.</summary>
        public double Additional { get; set; }
        public string AdditionalDescription { get; set; }

        /// <summary>In use carbon and the replacement count. Every element has its own.</summary>
        public CarboB1B7Properties inUseProperties { get; set; }

        /// <summary>See CarboGroup.MatchConfidence, MatchNote and MaterialSource.</summary>
        public double MatchConfidence { get; set; }
        public string MatchNote { get; set; }
        public CarboMaterialSource MaterialSource { get; set; }

        public CarboGroupOrigin Origin { get; set; }

        /// <summary>
        /// True for a volume typed in by the user, which has no element in the model behind it.
        /// </summary>
        public bool IsTypedVolume { get; set; }

        /// <summary>
        /// On a reinforcement or connection allowance, the LineId of the element it is for, 0 when
        /// that is not known. The allowance is left out with that element, see parentLeftOut.
        /// </summary>
        public int ParentLineId { get; set; }

        /// <summary>
        /// On an allowance, that its volume is worked out from the element it is for, see
        /// AllowanceRate. False when the two already differed in an older file, when the user typed
        /// another volume, or when it was put in a group that is no allowance of the same kind.
        /// </summary>
        public bool FollowsParentVolume { get; set; }

        /// <summary>
        /// How much allowance there is for each m³ of the element it is for, after that element's
        /// own correction: kg for reinforcement, m³ for connections.
        ///
        /// Null on an allowance from an older file that could not be read as a rate. That one has
        /// the volume of its element, and its share is part of the text in Correction.
        /// </summary>
        public double? AllowanceRate { get; set; }

        //Written only when they say something. A project repeats these for every element.
        public bool ShouldSerializeGroupSubCategory() { return string.IsNullOrEmpty(GroupSubCategory) == false; }
        public bool ShouldSerializeCorrectionDescription() { return string.IsNullOrEmpty(CorrectionDescription) == false; }
        public bool ShouldSerializeWasteDescription() { return string.IsNullOrEmpty(WasteDescription) == false; }
        public bool ShouldSerializeAdditional() { return Additional != 0; }
        public bool ShouldSerializeAdditionalDescription() { return string.IsNullOrEmpty(AdditionalDescription) == false; }
        public bool ShouldSerializeMatchConfidence() { return MatchConfidence != 1; }
        public bool ShouldSerializeMatchNote() { return string.IsNullOrEmpty(MatchNote) == false; }
        public bool ShouldSerializeIsTypedVolume() { return IsTypedVolume; }
        public bool ShouldSerializeParentLineId() { return ParentLineId != 0; }
        public bool ShouldSerializeFollowsParentVolume() { return FollowsParentVolume == false; }
        public bool ShouldSerializeAllowanceRate() { return AllowanceRate != null; }

        /// <summary>
        /// Whether the last calculation counted this element. See countsInCalculation.
        /// </summary>
        [XmlIgnore]
        public bool IsCounted { get; internal set; }

        /// <summary>The list this element is in, null while it is on its own.</summary>
        [NonSerialized]
        internal CarboElementList ownerList;

        /// <summary>
        /// The properties set for a whole group at a time. They read the same on every element of
        /// a group, so there is no point in offering them to split one by.
        /// </summary>
        public static readonly string[] GroupWideProperties =
        {
            "GroupCategory", "GroupSubCategory", "Description", "CorrectionDescription",
            "WasteDescription", "AdditionalDescription", "MatchNote"
        };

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

            GroupCategory = "";
            GroupSubCategory = "";
            Description = "";
            Material = new CarboMaterial();
            CorrectionDescription = "";
            WasteDescription = "";
            AdditionalDescription = "";
            inUseProperties = new CarboB1B7Properties();
            MatchConfidence = 1;
            MatchNote = "";
            FollowsParentVolume = true;
            IsCounted = true;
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

        /// <summary>
        /// True when this element's carbon is part of the project total: it is ticked into the
        /// calculation, it is not substructure while substructure is switched off, and it is not
        /// the allowance of an element that is left out.
        ///
        /// The one definition of "counted". CarboCalculation decides the totals with it and the
        /// heat map decides what to colour with it; when the two were written
        /// separately the heat map coloured elements the total had left out.
        /// </summary>
        public bool countsInCalculation(bool calculateSubStructure)
        {
            if (includeInCalc == false || parentLeftOut == true)
                return false;

            //A typed volume has always been counted, whatever the substructure switch says.
            if (isSubstructure == true && calculateSubStructure == false && IsTypedVolume == false)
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

        /// <summary>
        /// A copy that belongs to no project yet. It gets a LineId of its own when it is added to
        /// one that already holds this element.
        /// </summary>
        public CarboElement CopyMe()
        {
            CarboElement clone = (CarboElement)MemberwiseClone();

            clone.ownerList = null;
            clone.isUpdated = false;
            clone.inUseProperties = inUseProperties == null ? null : inUseProperties.Copy();

            return clone;
        }

        public object Clone()
        {
            return CopyMe();
        }

        /// <summary>
        /// Takes over everything that is set for a group as a whole from one of its elements, which
        /// is what putting an element in a group means. What the model says about this element -
        /// its volume, name, level, phase, whether it is ticked - stays its own.
        /// </summary>
        internal void JoinGroupOf(CarboElement member)
        {
            GroupId = member.GroupId;
            GroupCategory = member.GroupCategory;
            GroupSubCategory = member.GroupSubCategory;
            Description = member.Description;

            Material = member.Material;
            CarboMaterialName = member.Material == null ? CarboMaterialName : member.Material.Name;

            Correction = member.Correction;
            CorrectionDescription = member.CorrectionDescription;
            Waste = member.Waste;
            WasteDescription = member.WasteDescription;
            Additional = member.Additional;
            AdditionalDescription = member.AdditionalDescription;
            inUseProperties = member.inUseProperties == null ? new CarboB1B7Properties() : member.inUseProperties.Copy();

            MatchConfidence = member.MatchConfidence;
            MatchNote = member.MatchNote;
            MaterialSource = member.MaterialSource;

            //An allowance among other things is only a volume from here on, the one it has now.
            if (Origin != member.Origin && ParentLineId > 0)
            {
                FollowsParentVolume = false;
                AllowanceRate = null;
            }

            Origin = member.Origin;
        }
    }
}
