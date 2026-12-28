using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace CarboLifeAPI.Data
{
    /// <summary>
    /// Opens the project files of version 1, which kept the calculation in groups: each group had a
    /// material, a waste factor, a correction and so on, and its own copies of the elements.
    ///
    /// Everything a group said is written onto its elements here, once, on opening. Nothing else in
    /// the application knows about the old layout, and this reader has to stay for as long as there
    /// are projects from before it.
    /// </summary>
    public static class CarboLegacyProject
    {
        private const string legacyRoot = "CarboProject";

        /// <summary>Everything but the groups and the elements reads the same as it does now.</summary>
        private static readonly XmlSerializer projectSerializer =
            new XmlSerializer(typeof(CarboProject), new XmlRootAttribute(legacyRoot));

        private static readonly XmlSerializer groupsSerializer = new XmlSerializer(typeof(LegacyGroups));

        internal static bool IsLegacyFile(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (XmlReader reader = XmlReader.Create(fs))
            {
                reader.MoveToContent();
                return reader.LocalName == legacyRoot;
            }
        }

        /// <summary>
        /// Before a project of the old layout is saved over, keeps that file as
        /// "name (old format).clcx". Does nothing for any other file, or when it is there already.
        /// </summary>
        internal static void KeepCopy(string path)
        {
            if (File.Exists(path) == false)
                return;

            try
            {
                if (IsLegacyFile(path) == false)
                    return;
            }
            catch (XmlException)
            {
                //Not a project at all. Saving over it is what the user asked for.
                return;
            }

            string copy = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),
                Path.GetFileNameWithoutExtension(path) + " (old format)" + Path.GetExtension(path));

            if (File.Exists(copy) == false)
                File.Copy(path, copy);
        }

        internal static CarboProject Read(string path)
        {
            CarboProject project;
            LegacyGroups legacy;

            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                project = (CarboProject)projectSerializer.Deserialize(fs);

            project.FileVersion = 1;

            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                legacy = (LegacyGroups)groupsSerializer.Deserialize(fs);

            //The file also held the elements as they were imported, before any grouping. Those are
            //only of use when they were never grouped: otherwise the groups hold copies of them.
            List<CarboElement> imported = project.getAllElements.ToList();
            project.getAllElements.Clear();

            List<LegacyGroup> groups = legacy.getGroupList.Where(g => g != null).ToList();

            if (groups.Count == 0)
            {
                foreach (CarboElement element in imported)
                    project.AddElement(element);

                return project;
            }

            Convert(project, groups);

            return project;
        }

        private static void Convert(CarboProject project, List<LegacyGroup> groups)
        {
            GiveUniqueIds(groups);

            foreach (LegacyGroup group in groups)
            {
                group.RepairOrigin();
                group.Lines = GetLines(group);
            }

            foreach (CarboElement element in groups.SelectMany(g => g.Lines))
                project.getAllElements.Add(element);

            List<LegacyGroup> parents = groups.Where(g => g.IsAllowance() == false).ToList();
            ILookup<long, CarboElement> everywhere = parents.SelectMany(g => g.Lines)
                .Where(e => e.IsTypedVolume == false).ToLookup(e => e.Id);

            foreach (LegacyGroup allowance in groups.Where(g => g.IsAllowance()))
                LinkAllowance(allowance, parents.FirstOrDefault(g => g.OriginalId.ToString() == allowance.VolumeLink), everywhere);
        }

        /// <summary>
        /// The number of a group is all that holds its elements together now, so two groups cannot
        /// have the same one. An allowance goes on finding its parent under the number it had.
        /// </summary>
        private static void GiveUniqueIds(List<LegacyGroup> groups)
        {
            HashSet<int> used = new HashSet<int>();
            int next = Math.Max(0, groups.Max(g => g.Id)) + 1;

            foreach (LegacyGroup group in groups)
            {
                group.OriginalId = group.Id;

                //0 is an element that has not been grouped.
                if (group.Id == 0 || used.Contains(group.Id))
                    group.Id = next++;

                used.Add(group.Id);
            }
        }

        private static List<CarboElement> GetLines(LegacyGroup group)
        {
            List<CarboElement> lines = group.AllElements.Where(e => e != null).ToList();

            if (lines.Count == 0)
            {
                CarboElement typed = CarboGroup.NewTypedVolume();
                typed.Category = group.Category;
                typed.Volume = group.Volume;
                typed.isExisting = group.isExisting;
                typed.isDemolished = group.isDemolished;
                typed.isSubstructure = group.isSubstructure;
                typed.AdditionalData = group.additionalData;
                typed.rcDensity = group.RcDensity;
                lines.Add(typed);
            }

            foreach (CarboElement line in lines)
            {
                line.LineId = 0;
                line.GroupId = group.Id;
                line.GroupCategory = group.Category;
                line.GroupSubCategory = group.SubCategory;
                line.Description = group.Description;

                line.Material = group.Material ?? new CarboMaterial();
                line.CarboMaterialName = line.Material.Name;

                line.Correction = group.Correction;
                line.CorrectionDescription = group.CorrectionDescription;
                line.Waste = group.Waste;
                line.WasteDescription = group.WasteDescription;
                line.Additional = group.Additional;
                line.AdditionalDescription = group.AdditionalDescription;
                line.inUseProperties = group.inUseProperties == null ? new CarboB1B7Properties() : group.inUseProperties.Copy();

                line.MatchConfidence = group.MatchConfidence;
                line.MatchNote = group.MatchNote;
                line.MaterialSource = group.MaterialSource;
                line.Origin = group.Origin;
            }

            return lines;
        }

        /// <summary>
        /// Finds the element each line of a reinforcement or connection group was made for. The old
        /// files only say which group it was made for, and later on not even that when elements were
        /// moved, so it goes by Revit id.
        /// </summary>
        private static void LinkAllowance(LegacyGroup allowance, LegacyGroup parent, ILookup<long, CarboElement> everywhere)
        {
            if (allowance.Lines[0].IsTypedVolume == true)
            {
                if (parent != null && parent.Lines[0].IsTypedVolume == true)
                    Link(allowance.Lines[0], parent.Lines[0]);

                return;
            }

            ILookup<long, CarboElement> inParent = parent == null
                ? null
                : parent.Lines.Where(e => e.IsTypedVolume == false).ToLookup(e => e.Id);

            foreach (IGrouping<long, CarboElement> copies in allowance.Lines.GroupBy(e => e.Id))
            {
                List<CarboElement> originals = inParent != null && inParent.Contains(copies.Key)
                    ? inParent[copies.Key].ToList()
                    : everywhere[copies.Key].ToList();

                if (originals.Count == 0)
                    continue;

                List<CarboElement> lines = copies.ToList();

                //One id can be in a group more than once, a wall with two layers of the same
                //concrete. The copies were made in the parent's order, so they pair up.
                if (originals.Count == lines.Count)
                {
                    for (int i = 0; i < lines.Count; i++)
                        Link(lines[i], originals[i]);

                    continue;
                }

                //Otherwise the one of the same size is the best answer there is.
                foreach (CarboElement line in lines)
                {
                    CarboElement match = originals.FirstOrDefault(o => SameVolume(o, line)) ?? originals[0];
                    Link(line, match);

                    if (originals.Count > 1)
                        originals.Remove(match);
                }
            }
        }

        private static void Link(CarboElement line, CarboElement parent)
        {
            line.ParentLineId = parent.LineId;

            //An allowance could be left behind when the model was updated. It keeps the volume the
            //project was calculated with, because opening a project must not change its result.
            line.FollowsParentVolume = SameVolume(line, parent);
        }

        private static bool SameVolume(CarboElement a, CarboElement b)
        {
            return Math.Abs(a.Volume - b.Volume) <= 1e-9 * Math.Max(Math.Abs(a.Volume), Math.Abs(b.Volume));
        }

        // ---- The layout of the old file, as far as it is still needed ----

        [XmlRoot(legacyRoot)]
        public class LegacyGroups
        {
            [XmlArrayItem("CarboGroup")]
            public List<LegacyGroup> getGroupList { get; set; } = new List<LegacyGroup>();
        }

        public class LegacyGroup
        {
            public int Id { get; set; }
            public string Category { get; set; } = "";
            public string SubCategory { get; set; } = "";
            public string Description { get; set; } = "";
            public double Volume { get; set; }
            public string VolumeLink { get; set; }
            public string Correction { get; set; } = "";
            public string CorrectionDescription { get; set; } = "";
            public double Waste { get; set; }
            public string WasteDescription { get; set; } = "";
            public double Additional { get; set; }
            public string AdditionalDescription { get; set; } = "";
            public CarboB1B7Properties inUseProperties { get; set; } = new CarboB1B7Properties();
            public CarboMaterial Material { get; set; }
            public List<CarboElement> AllElements { get; set; } = new List<CarboElement>();
            public bool isExisting { get; set; }
            public bool isDemolished { get; set; }
            public bool isSubstructure { get; set; }
            public string additionalData { get; set; }
            public double MatchConfidence { get; set; } = 1;
            public string MatchNote { get; set; } = "";
            public CarboMaterialSource MaterialSource { get; set; }
            public double RcDensity { get; set; }
            public CarboGroupOrigin Origin { get; set; }
            public bool isAutoReinforcementGroup { get; set; }
            public bool isAutoConnectionGroup { get; set; }

            [XmlIgnore]
            public int OriginalId;

            [XmlIgnore]
            public List<CarboElement> Lines;

            public bool IsAllowance()
            {
                return Origin == CarboGroupOrigin.Reinforcement
                    || Origin == CarboGroupOrigin.SteelConnection
                    || Origin == CarboGroupOrigin.TimberConnection;
            }

            /// <summary>
            /// A file from before Origin existed only has the two flags, and those cannot tell a
            /// steel allowance from a timber one, so the category the generator wrote splits them.
            /// </summary>
            public void RepairOrigin()
            {
                if (Origin != CarboGroupOrigin.Other)
                    return;

                if (isAutoReinforcementGroup == true)
                    Origin = CarboGroupOrigin.Reinforcement;
                else if (isAutoConnectionGroup == true)
                    Origin = Category == CarboGroupCategories.TimberConnections
                        ? CarboGroupOrigin.TimberConnection
                        : CarboGroupOrigin.SteelConnection;
            }
        }
    }
}
