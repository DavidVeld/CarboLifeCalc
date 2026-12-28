using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CarboLifeAPI.Data
{
    /// <summary>
    /// A set of elements looked at together: a row of the calculation grid.
    ///
    /// It holds no quantities. Every number is added up from the elements when it is asked for, and
    /// setting a property sets it on every element, so a group and its elements cannot disagree.
    /// The project makes its groups from CarboElement.GroupId, see CarboProject.getGroupList, and
    /// CarboProject.GroupElementsBy makes them from anything else.
    ///
    /// A group made with new stands on its own until CarboProject.AddGroup takes its elements in.
    /// It starts with one typed volume, which the first real element replaces.
    /// </summary>
    public class CarboGroup : ICloneable
    {
        /// <summary>What a group shows for a property its elements do not agree on.</summary>
        public const string Varies = "Varies";

        private List<CarboElement> lines;

        /// <summary>True for a selection of elements that is not one of the project's own groups.</summary>
        private readonly bool isSelection;

        /// <summary>
        /// True for a row with only some of the elements of a group, see CarboProject.GetRows.
        /// Changing it would leave the group with two settings: change GetOwnGroup instead.
        /// </summary>
        public bool IsPart { get { return isSelection && Project != null; } }

        /// <summary>The project this is a group of, null while it stands on its own.</summary>
        internal CarboProject Project { get; private set; }

        public CarboGroup()
        {
            CarboElement typed = NewTypedVolume();
            typed.GroupId = -999;

            lines = new List<CarboElement> { typed };
        }

        /// <summary>A group of its own around one element from an import, which is copied.</summary>
        public CarboGroup(CarboElement carboElement)
        {
            CarboElement element = carboElement.CopyMe();
            element.GroupId = -999;
            StartImportedGroup(element);
            element.Description = "New Group";

            lines = new List<CarboElement> { element };
        }

        /// <summary>A way of looking at elements that are somewhere else already.</summary>
        /// <param name="project">The project they are in, null for elements on their own</param>
        /// <param name="elements">At least one element</param>
        /// <param name="selection">True when they do not have to share a GroupId</param>
        internal CarboGroup(CarboProject project, List<CarboElement> elements, bool selection)
        {
            isSelection = selection;
            Project = project;
            lines = elements;
        }

        internal static CarboElement NewTypedVolume()
        {
            CarboElement typed = new CarboElement();
            typed.IsTypedVolume = true;
            typed.MaterialName = "";
            typed.CarboMaterialName = "";
            typed.Category = "";
            return typed;
        }

        /// <summary>
        /// The first element of a group: it takes over what the model says about it. Anything it
        /// had from a group in another project is dropped, apart from its material.
        /// </summary>
        internal static void StartImportedGroup(CarboElement element)
        {
            CarboElement blank = new CarboElement();
            blank.GroupId = element.GroupId;
            blank.Correction = element.Correction;
            blank.Material = element.Material;
            blank.MatchConfidence = 0;
            element.JoinGroupOf(blank);

            element.GroupCategory = element.Category;
            element.GroupSubCategory = element.SubCategory;
            element.Origin = CarboGroupOrigin.Import;
        }

        // ---- The elements ----

        /// <summary>Everything in the group, a typed volume included.</summary>
        internal List<CarboElement> Lines
        {
            get
            {
                if (Project != null && isSelection == false)
                    Project.RefreshGroups();

                return lines;
            }
        }

        /// <summary>Called by the project when the elements in the group have changed.</summary>
        internal void SetLines(CarboProject project, List<CarboElement> elements)
        {
            Project = project;
            lines = elements;
        }

        /// <summary>The group is not in the project any more. It keeps the elements it had.</summary>
        internal void Detach()
        {
            Project = null;
        }

        /// <summary>
        /// The elements that come from the model, or are generated from one. Empty for a typed
        /// volume. Read only: elements go in and out through AddElement, or through the project
        /// once the group is in one.
        /// </summary>
        public IReadOnlyList<CarboElement> AllElements
        {
            get { return Lines.Where(e => e.IsTypedVolume == false).ToList(); }
        }

        /// <summary>
        /// Puts an element in this group: it gets the group's material, waste, correction and so on,
        /// and takes the place of the volume that was typed in. One that is in another project is
        /// copied, one from another group of the same project moves over.
        /// </summary>
        public void AddElement(CarboElement element)
        {
            if (isSelection == true)
                throw new InvalidOperationException("This is a selection of elements, not a group of the project.");

            List<CarboElement> current = Lines;
            CarboProject project = Project;

            if (current.Contains(element))
                return;

            List<CarboElement> typed = current.Where(e => e.IsTypedVolume).ToList();

            if (project == null)
            {
                if (element.ownerList != null)
                    element = element.CopyMe();

                element.JoinGroupOf(current[0]);
                current.RemoveAll(e => e.IsTypedVolume);
                current.Add(element);
                return;
            }

            project.AddElementToGroup(element, current[0]);
            project.getAllElements.RemoveLines(typed);
        }

        public void AddElements(IEnumerable<CarboElement> elements)
        {
            foreach (CarboElement element in elements.ToList())
                AddElement(element);
        }

        private T First<T>(Func<CarboElement, T> value)
        {
            return value(Lines[0]);
        }

        /// <summary>The text all elements share, or Varies.</summary>
        private string Shared(Func<CarboElement, string> value)
        {
            List<CarboElement> all = Lines;
            string first = value(all[0]) ?? "";

            for (int i = 1; i < all.Count; i++)
            {
                if ((value(all[i]) ?? "") != first)
                    return Varies;
            }

            return first;
        }

        private void SetAll(Action<CarboElement> set)
        {
            foreach (CarboElement element in Lines.ToList())
                set(element);
        }

        // ---- What it is called ----

        public int Id
        {
            get { return First(e => e.GroupId); }
            set { SetAll(e => e.GroupId = value); }
        }

        public string Category
        {
            get { return Shared(e => e.GroupCategory); }
            set
            {
                SetAll(e =>
                {
                    e.GroupCategory = value;

                    //A typed volume has no model to say anything else.
                    if (e.IsTypedVolume)
                        e.Category = value;
                });
            }
        }

        public string SubCategory
        {
            get { return Shared(e => e.GroupSubCategory); }
            set { SetAll(e => e.GroupSubCategory = value); }
        }

        public string Description
        {
            get { return Shared(e => e.Description); }
            set { SetAll(e => e.Description = value); }
        }

        public CarboGroupOrigin Origin
        {
            get { return First(e => e.Origin); }
            set { SetAll(e => e.Origin = value); }
        }

        // ---- What the model says, read from the first element ----

        public bool isExisting
        {
            get { return First(e => e.isExisting); }
            set { SetAll(e => e.isExisting = value); }
        }

        public bool isDemolished
        {
            get { return First(e => e.isDemolished); }
            set { SetAll(e => e.isDemolished = value); }
        }

        /// <summary>True when everything in the group is substructure.</summary>
        public bool isSubstructure
        {
            get { return Lines.All(e => e.isSubstructure); }
            set { SetAll(e => e.isSubstructure = value); }
        }

        public string additionalData
        {
            get { return First(e => e.AdditionalData); }
            set { SetAll(e => e.AdditionalData = value); }
        }

        /// <summary>Reinforcement rate in kg/m³ given by the model, 0 for none.</summary>
        public double RcDensity
        {
            get { return First(e => e.rcDensity); }
            set { SetAll(e => e.rcDensity = value); }
        }

        // ---- Material ----

        public CarboMaterial Material
        {
            get { return First(e => e.Material); }
            set
            {
                SetAll(e =>
                {
                    e.Material = value;
                    e.CarboMaterialName = value == null ? "" : value.Name;
                    e.Grade = value == null ? "" : value.Grade;
                });
            }
        }

        public string MaterialName
        {
            get { return Shared(e => e.Material == null ? "" : e.Material.Name); }
        }

        public string Grade
        {
            get { return Shared(e => e.Material == null ? "" : e.Material.Grade); }
        }

        /// <summary>Changes the material and takes its waste factor with it.</summary>
        internal void setMaterial(CarboMaterial material)
        {
            Material = material;
            Waste = material.WasteFactor;
        }

        // ---- Settings ----

        /// <summary>A volume correction, "*0.5" or "+5", worked out on the group's volume.</summary>
        public string Correction
        {
            get { return Shared(e => e.Correction); }
            set { SetAll(e => e.Correction = value); }
        }

        public string CorrectionDescription
        {
            get { return Shared(e => e.CorrectionDescription); }
            set { SetAll(e => e.CorrectionDescription = value); }
        }

        /// <summary>Waste, in percent.</summary>
        public double Waste
        {
            get { return First(e => e.Waste); }
            set { SetAll(e => e.Waste = value); }
        }

        public string WasteDescription
        {
            get { return Shared(e => e.WasteDescription); }
            set { SetAll(e => e.WasteDescription = value); }
        }

        /// <summary>Any additional embodied carbon, in kgCO₂e/kg.</summary>
        public double Additional
        {
            get { return First(e => e.Additional); }
            set { SetAll(e => e.Additional = value); }
        }

        public string AdditionalDescription
        {
            get { return Shared(e => e.AdditionalDescription); }
            set { SetAll(e => e.AdditionalDescription = value); }
        }

        /// <summary>
        /// The in use values. Every element has its own, so this hands out a copy: to change them,
        /// change the copy and set it back.
        /// </summary>
        public CarboB1B7Properties inUseProperties
        {
            get
            {
                CarboB1B7Properties result = First(e => e.inUseProperties);

                if (result == null)
                    return new CarboB1B7Properties();

                result = result.Copy();
                result.totalValue = Lines.Sum(e => e.inUseProperties == null ? 0 : e.inUseProperties.totalValue);
                return result;
            }
            set { SetAll(e => e.inUseProperties = value == null ? new CarboB1B7Properties() : value.Copy()); }
        }

        // ---- How the material was chosen ----

        /// <summary>
        /// How well the material on this group was matched at import, 0.000 to 1.000.
        /// 1 means it was never auto matched (a manual or generated group), so nothing to review.
        /// Persisted, so a weak mapping is still visible after a save and reload.
        /// </summary>
        public double MatchConfidence
        {
            get { return First(e => e.MatchConfidence); }
            set { SetAll(e => e.MatchConfidence = value); }
        }

        /// <summary>
        /// Why the match needs a look, empty when it does not. Written by the importer from
        /// CarboMatchResult.Explanation, so the reason survives outside the Description text.
        /// </summary>
        public string MatchNote
        {
            get { return Shared(e => e.MatchNote); }
            set { SetAll(e => e.MatchNote = value); }
        }

        /// <summary>
        /// Where the material on this group came from. Outranks MatchConfidence: see
        /// CarboMaterialSource and SetMaterialProvenance.
        /// </summary>
        public CarboMaterialSource MaterialSource
        {
            get { return First(e => e.MaterialSource); }
            set { SetAll(e => e.MaterialSource = value); }
        }

        // ---- Totals ----

        /// <summary>
        /// The volume before corrections and waste. It can only be set on a volume that was typed
        /// in: one that comes from elements is not the user's to change, and setting it does nothing.
        /// </summary>
        public double Volume
        {
            get { return Sum(e => e.IsCounted ? e.Volume : 0); }
            set
            {
                List<CarboElement> all = Lines;

                if (all.Count != 1 || all[0].IsTypedVolume == false || all[0].Volume == value)
                    return;

                all[0].Volume = value;
                all[0].FollowsParentVolume = false;
            }
        }

        /// <summary>The volume with corrections, waste and uncertainty.</summary>
        public double TotalVolume { get { return Sum(e => e.Volume_Total); } }

        public double Mass { get { return Sum(e => e.Mass); } }

        /// <summary>Total CO₂e, in tonnes.</summary>
        public double EC { get { return Sum(e => e.EC) / 1000; } }

        /// <summary>Total kgCO₂e per kg, without the in use carbon and the replacements.</summary>
        public double ECI { get { return ByMass(e => e.ECI); } }

        public double Density
        {
            get
            {
                List<CarboElement> all = Lines;
                double first = DensityOf(all[0]);

                if (all.All(e => DensityOf(e) == first))
                    return first;

                double volume = TotalVolume;
                return volume == 0 ? 0 : Mass / volume;
            }
        }

        private static double DensityOf(CarboElement element)
        {
            return element.Material == null ? 0 : element.Material.Density;
        }

        public double getVolumeECI { get { return Density * ECI; } }

        /// <summary>Its share of the project's material carbon, set by the calculation.</summary>
        public double PerCent { get; private set; }

        /// <summary>
        /// The phase totals in kgCO₂e, whether or not the project counts that phase.
        /// </summary>
        public double getTotalA1A3 { get { return PhaseTotal(e => e.Material.ECI_A1A3); } }
        public double getTotalA4 { get { return PhaseTotal(e => e.Material.ECI_A4); } }
        public double getTotalA5 { get { return PhaseTotal(e => e.Material.ECI_A5); } }
        public double getTotalB1B7 { get { return PhaseTotal(e => e.Material.ECI_B1B5 + e.inUseProperties.totalECI) + getTotalB4; } }

        /// <summary>The replacements. They are part of B1-B7.</summary>
        public double getTotalB4 { get { return PhaseTotal(e => e.inUseProperties.GetReplacementECI(e.Material)); } }

        public double getTotalC1C4 { get { return PhaseTotal(e => e.Material.ECI_C1C4); } }
        public double getTotalD { get { return PhaseTotal(e => e.Material.ECI_D); } }
        public double getTotalSeq { get { return PhaseTotal(e => e.Material.ECI_Seq); } }
        public double getTotalMix { get { return PhaseTotal(e => (e.Material.ECI_Mix + e.Additional)); } }

        private double PhaseTotal(Func<CarboElement, double> perKilogram)
        {
            return Sum(e => e.Mass == 0 || e.Material == null ? 0 : e.Mass * perKilogram(e));
        }

        /// <summary>The replacements that are done by a year of the building's life, in kgCO₂e.</summary>
        internal double GetReplacementsBy(int year, int buildingLife)
        {
            return PhaseTotal(e => e.inUseProperties.GetReplacementECI(e.Material, year, buildingLife));
        }

        private double Sum(Func<CarboElement, double> value)
        {
            double result = 0;

            foreach (CarboElement element in Lines)
                result += value(element);

            return result;
        }

        /// <summary>The value the elements share, or their average by mass when they differ.</summary>
        private double ByMass(Func<CarboElement, double> value)
        {
            List<CarboElement> all = Lines;
            double first = value(all[0]);

            if (all.All(e => value(e) == first))
                return first;

            double mass = Mass;
            return mass == 0 ? 0 : Sum(e => e.Mass * value(e)) / mass;
        }

        internal void SetPercentageOf(double eCTotal)
        {
            double ec = EC;
            PerCent = ec > 0 ? Math.Round(ec / eCTotal * 100, 2) : 0;
        }

        /// <summary>For a part of a group. Not rounded, so that many small parts still add up.</summary>
        internal void SetShareOf(double eCTotal)
        {
            double ec = EC;
            PerCent = ec > 0 ? ec / eCTotal * 100 : 0;
        }

        /// <summary>
        /// Works this group out by itself. In a project it uses the project's own switches; on its
        /// own, in a dialog, every module counts and there is no uncertainty.
        /// </summary>
        public void CalculateTotals()
        {
            CarboProject project = Project;

            if (project != null && isSelection == true)
                project.CalculateGroupsOf(Lines);
            else if (project != null)
                project.CalculateElements(Lines);
            else
                CarboCalculation.Calculate(Lines, new CarboCalculationOptions(), null);
        }

        /// <summary>
        /// True when the material on this group was auto matched and the matcher was not
        /// confident about it. This is what a review list or a row highlight should test.
        /// </summary>
        public bool NeedsMaterialReview()
        {
            //A generated allowance gets its material from the import settings, so there was never
            //a guess on it to review. It is built by copying its parent group, which is where the
            //note it can arrive wearing comes from: that note describes the match made against the
            //parent's Revit material name, the concrete or the steelwork, and says nothing about
            //the rebar or plate material the generator then put on. The generators clear it now,
            //but a project saved before they did still carries the copy, so it is tested here too.
            if (IsAutoGenerated() == true)
                return false;

            return string.IsNullOrEmpty(MatchNote) == false;
        }

        //The description carries a short provenance note about the material, appended after
        //whatever the import wrote. These are the markers it can start with. They are matched as
        //text when a note is replaced, so a group re-mapped twice does not collect two of them.
        private const string reviewMarker = "[CHECK MATERIAL";
        private const string userAssignedMarker = "[USER ASSIGNED]";
        private const string mappingFileMarker = "[FROM MAPPING FILE]";

        /// <summary>
        /// Records where this group's material came from and rewrites the provenance note on the
        /// end of the description to match.
        ///
        /// Anything the user typed before the note is kept; the note itself, from its marker to
        /// the end of the string, is replaced. A material chosen by a person or named by a saved
        /// mapping clears the review flag whatever the original match scored, which is the whole
        /// point: the score describes a guess that has since been settled.
        /// </summary>
        /// <param name="source">Who decided this material.</param>
        /// <param name="confidence">The matcher's score, only meaningful for an auto match.</param>
        /// <param name="reviewNote">Why it needs a look. Ignored unless the source is AutoMatched.</param>
        public void SetMaterialProvenance(CarboMaterialSource source, double confidence, string reviewNote)
        {
            MaterialSource = source;

            string baseText = StripProvenanceNote(Description);

            if (source == CarboMaterialSource.AutoMatched)
            {
                MatchConfidence = confidence;
                MatchNote = reviewNote == null ? "" : reviewNote;

                if (string.IsNullOrEmpty(MatchNote))
                {
                    //A confident automatic match says nothing extra.
                    Description = baseText;
                    return;
                }

                string note = reviewMarker + " "
                            + confidence.ToString("0.00", CultureInfo.InvariantCulture) + "] " + MatchNote;

                Description = Join(baseText, note);
                return;
            }

            //Decided by a person, by a mapping they saved earlier, or by the import settings a
            //generator read: nothing to review.
            MatchConfidence = 1;
            MatchNote = "";

            if (source == CarboMaterialSource.Generated)
            {
                //A generated allowance already says what it is in its own description, and its
                //material can only have come from the settings, so it gets no marker of its own.
                Description = baseText;
                return;
            }

            Description = Join(baseText,
                source == CarboMaterialSource.UserAssigned ? userAssignedMarker : mappingFileMarker);
        }

        /// <summary>
        /// The description with any provenance note taken off the end.
        /// </summary>
        /// <remarks>
        /// The note is a working annotation for the person doing the mapping - "[CHECK MATERIAL
        /// 0.54] REVIEW: Matched 'Steel Generic' [name 1.00, family steel]" - and it was reaching
        /// the OneClick and IStructE description columns verbatim, so it travelled out to
        /// whoever those files were sent to. Anything a document leaving this application puts
        /// in front of a reader should come through here.
        /// </remarks>
        public string GetPlainDescription()
        {
            return StripProvenanceNote(Description);
        }

        /// <summary>Puts something behind the description, before a provenance note.</summary>
        internal void AddToDescription(string text)
        {
            string description = Description ?? "";
            string baseText = StripProvenanceNote(description);
            string note = description.Trim().Substring(baseText.Length).Trim();
            string named = string.IsNullOrEmpty(baseText) ? text : baseText + " - " + text;

            Description = note == "" ? named : Join(named, note);
        }

        /// <summary>
        /// Removes a provenance note previously written by SetMaterialProvenance, leaving the rest
        /// of the description alone.
        /// </summary>
        private static string StripProvenanceNote(string description)
        {
            if (string.IsNullOrEmpty(description))
                return "";

            int cut = -1;

            foreach (string marker in new[] { reviewMarker, userAssignedMarker, mappingFileMarker })
            {
                int at = description.IndexOf(marker, StringComparison.OrdinalIgnoreCase);

                if (at >= 0 && (cut < 0 || at < cut))
                    cut = at;
            }

            if (cut < 0)
                return description.Trim();

            return description.Substring(0, cut).Trim();
        }

        private static string Join(string baseText, string note)
        {
            return string.IsNullOrEmpty(baseText) ? note : baseText + " " + note;
        }

        /// <summary>
        /// True for any group the app generated itself. Those are rebuilt from the settings on
        /// every run, so they must not be pruned or reinforced like a group holding real elements.
        /// </summary>
        public bool IsAutoGenerated()
        {
            return IsAllowance(Origin);
        }

        internal static bool IsAllowance(CarboGroupOrigin origin)
        {
            return origin == CarboGroupOrigin.Reinforcement
                || origin == CarboGroupOrigin.SteelConnection
                || origin == CarboGroupOrigin.TimberConnection;
        }

        /// <summary>Writes the description of an imported group.</summary>
        /// <param name="importSettings">What the groups are made by</param>
        /// <param name="importedGrade">The grade in the model. Grade is the one of the matched material.</param>
        internal void getDescription(CarboGroupSettings importSettings, string importedGrade)
        {
            string description = "";

            //check if substructure note is required.
            if (importSettings.IncludeSubStructure == true && isSubstructure == true)
            {
                description += "(Substructure) ";
            }

            description += this.Category;


            if (this.isExisting == true && this.isDemolished == true)
            {
                description += " Existing & Demolished ";
            }

            if (this.isExisting == true && this.isDemolished == false)
            {
                description += " Existing ";
            }

            if (importSettings.IncludeAdditionalParameter == true && additionalData != "")
            {
                description += additionalData;
            }

            if (importSettings.IncludeGradeParameter == true && importedGrade != "")
            {
                description += " Grade: " + importedGrade;
            }

            if (importSettings.IncludeCorrectionParameter == true && Correction != "")
            {
                description += " Corrected";
            }

            if (importSettings.mapReinforcement == true && RcDensity != 0)
            {
                description += " RC Override";
            }

            //Apply description
            Description = description;

        }

        /// <summary>
        /// This group and copies of its elements, standing on its own.
        /// </summary>
        public CarboGroup Copy()
        {
            CarboGroup result = new CarboGroup(null, Lines.Select(e => e.CopyMe()).ToList(), false);
            result.PerCent = PerCent;
            return result;
        }

        /// <summary>
        /// The same group without its elements: one typed volume of the same size, with the same
        /// settings, standing on its own.
        /// </summary>
        public object Clone()
        {
            CarboGroup result = new CarboGroup(null, new List<CarboElement> { ToTypedVolume() }, false);
            result.CalculateTotals();
            result.PerCent = PerCent;
            return result;
        }

        /// <summary>One typed volume that stands in for all the elements of this group.</summary>
        internal CarboElement ToTypedVolume()
        {
            CarboElement first = Lines[0];
            CarboElement typed = NewTypedVolume();

            typed.JoinGroupOf(first);
            typed.Category = first.GroupCategory;
            typed.Volume = Volume;
            typed.isExisting = first.isExisting;
            typed.isDemolished = first.isDemolished;
            typed.isSubstructure = isSubstructure;
            typed.AdditionalData = first.AdditionalData;
            typed.rcDensity = first.rcDensity;

            if (Lines.All(e => e.LevelName == first.LevelName))
            {
                typed.LevelName = first.LevelName;
                typed.Level = first.Level;
            }

            return typed;
        }
    }
}
