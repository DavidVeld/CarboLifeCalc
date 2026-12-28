using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Xml.Serialization;

namespace CarboLifeAPI.Data
{
    //The groups. They are not stored: they are the elements that share a GroupId, and moving an
    //element to another group is changing that number.
    public partial class CarboProject
    {
        private ObservableCollection<CarboGroup> groupViews;
        private ReadOnlyObservableCollection<CarboGroup> readOnlyGroupViews;

        /// <summary>
        /// The elements by group. The list and the groups in it stay the same objects while the
        /// elements change, so a grid can stay bound to it. It cannot be added to: use AddGroup,
        /// DeleteGroup and the others here.
        /// </summary>
        [XmlIgnore]
        public ReadOnlyObservableCollection<CarboGroup> getGroupList
        {
            get
            {
                RefreshGroups();
                return readOnlyGroupViews;
            }
        }

        /// <summary>
        /// Groups the elements by anything: a level, a material, a phase. The totals of the result
        /// are up to date whenever they are read, and setting a property on one of these groups
        /// sets it on its elements.
        /// </summary>
        /// <example>project.GroupElementsBy(e => e.LevelName)</example>
        public List<CarboGroup> GroupElementsBy<TKey>(Func<CarboElement, TKey> key)
        {
            return elementList.Where(e => e.GroupId != 0)
                .GroupBy(key)
                .Select(g => new CarboGroup(this, g.ToList(), true))
                .ToList();
        }

        /// <summary>
        /// Brings the groups in line with the elements, if any came, went or moved since last time.
        /// </summary>
        internal void RefreshGroups()
        {
            if (groupViews == null)
            {
                groupViews = new ObservableCollection<CarboGroup>();
                readOnlyGroupViews = new ReadOnlyObservableCollection<CarboGroup>(groupViews);
            }

            if (elementList.GroupsAreStale == false)
                return;

            //First, because the changes below reach a bound grid, which reads this again.
            elementList.MarkGroupsCurrent();

            Dictionary<int, List<CarboElement>> byId = new Dictionary<int, List<CarboElement>>();
            List<int> order = new List<int>();

            foreach (CarboElement element in elementList)
            {
                if (element.GroupId == 0)
                    continue;

                List<CarboElement> lines;

                if (byId.TryGetValue(element.GroupId, out lines) == false)
                {
                    lines = new List<CarboElement>();
                    byId.Add(element.GroupId, lines);
                    order.Add(element.GroupId);
                }

                lines.Add(element);
            }

            //The groups there were, by the number they are known under.
            Dictionary<int, CarboGroup> known = new Dictionary<int, CarboGroup>(groupIds);
            List<CarboGroup> wanted = new List<CarboGroup>();

            groupIds.Clear();

            foreach (int id in order)
            {
                CarboGroup group;

                if (known.TryGetValue(id, out group) == true)
                    group.SetLines(this, byId[id]);
                else
                    group = new CarboGroup(this, byId[id], false);

                groupIds.Add(id, group);
                wanted.Add(group);
            }

            HashSet<CarboGroup> staying = new HashSet<CarboGroup>(wanted);

            for (int i = groupViews.Count - 1; i >= 0; i--)
            {
                if (staying.Contains(groupViews[i]) == false)
                {
                    groupViews[i].Detach();
                    groupViews.RemoveAt(i);
                }
            }

            for (int i = 0; i < wanted.Count; i++)
            {
                if (i < groupViews.Count && ReferenceEquals(groupViews[i], wanted[i]))
                    continue;

                int from = groupViews.IndexOf(wanted[i]);

                if (from >= 0)
                    groupViews.RemoveAt(from);

                groupViews.Insert(i, wanted[i]);
            }
        }

        private readonly Dictionary<int, CarboGroup> groupIds = new Dictionary<int, CarboGroup>();

        /// <summary>
        /// Adds an element from an import. It is a copy that goes in, and it counts once
        /// CreateGroups has given it a group and a material.
        /// </summary>
        public void AddElement(CarboElement carboElement)
        {
            CarboElement element = carboElement.CopyMe();
            element.GroupId = 0;
            element.LineId = 0;

            elementList.Add(element);
            justSaved = false;
        }

        /// <summary>
        /// Gives the imported elements their groups and their materials.
        /// </summary>
        public void CreateGroups()
        {
            //Before anything is calculated: the calculation overwrites both. See UpdateProject.
            foreach (CarboElement ce in elementList)
                ce.RememberImportedValues();

            CarboElementImporter.GroupElements(this);
            CalculateProject();
        }

        /// <summary>
        /// Replaces the whole model by elements from a file: their groups, their materials and the
        /// allowances that are switched on in the import settings, as an import from Revit does.
        /// </summary>
        /// <returns>What the user should know about the allowances, empty when there is nothing</returns>
        public string ReplaceModel(IEnumerable<CarboElement> elements)
        {
            List<CarboElement> imported = elements.ToList();

            //The elements go too: left in, the previous import's came back in the new groups.
            DeleteAllGroups();

            //Added, not replaced by id: a concrete row and its "Reinforcement of" row share one id,
            //and replacing turned the slab into its own volume of steel.
            foreach (CarboElement ce in imported)
                AddElement(ce);

            CreateGroups();

            CarboGroupSettings settings = RevitImportSettings;

            if (settings.mapReinforcement == false && settings.mapSteelConnections == false && settings.mapTimberConnections == false)
                return "";

            //An export of this application has the allowances in it as rows of their own.
            if (imported.Any(ce => CarboGroupCategories.IsGeneratedAllowance(ce.Category)))
                return "The file has reinforcement or connections in it already, so no allowances were added.";

            if (settings.mapReinforcement)
                CreateReinforcementGroup();

            CreateConnectionGroups();
            CalculateProject();

            int added = getGroupList.Count(g => g.IsAutoGenerated());

            return added == 0
                ? "The import settings ask for reinforcement or connection allowances, but no group was found to add them to."
                : added + " reinforcement or connection allowance group(s) were added, as the import settings say.";
        }

        public bool CreateNewGroup(string category = "")
        {
            CarboGroup newGroup = new CarboGroup();
            newGroup.Origin = CarboGroupOrigin.Manual;

            if (category != "")
                newGroup.Category = category;

            return AddGroup(newGroup);
        }

        public void AddGroups(IEnumerable<CarboGroup> groups)
        {
            foreach (CarboGroup cg in groups.ToList())
                AddGroup(cg);
        }

        /// <summary>
        /// Adds a group that was made on its own, or a copy of one that is in another project.
        /// </summary>
        public bool AddGroup(CarboGroup newGroup)
        {
            if (newGroup.Project == this)
            {
                MessageBox.Show("new group already exists");
                return false;
            }

            if (newGroup.Project != null)
                newGroup = newGroup.Copy();

            List<CarboElement> lines = newGroup.Lines;
            int id = getNewId();

            foreach (CarboElement element in lines)
            {
                element.GroupId = id;
                elementList.Add(element);
            }

            //The object handed in becomes the group in the list, so the caller can go on using it.
            groupIds[id] = newGroup;
            newGroup.SetLines(this, lines);

            justSaved = false;
            return true;
        }

        private int getNewId()
        {
            return elementList.Count == 0 ? 1 : Math.Max(0, elementList.Max(e => e.GroupId)) + 1;
        }

        /// <summary>Puts an element in the group another element is in.</summary>
        internal void AddElementToGroup(CarboElement element, CarboElement member)
        {
            if (element.ownerList == elementList)
                elementList.Remove(element);
            else if (element.ownerList != null)
                element = element.CopyMe();

            element.JoinGroupOf(member);
            elementList.AddToGroup(element);
            justSaved = false;
        }

        /// <summary>
        /// Takes elements out of their groups and gives them one of their own, with the settings
        /// the first one had. Their reinforcement and connections stay linked to them.
        /// </summary>
        /// <param name="elements">Elements of this project</param>
        /// <param name="description">What to call the new group, null to keep the description</param>
        /// <returns>The new group, null when there was nothing to move</returns>
        public CarboGroup MoveToNewGroup(IEnumerable<CarboElement> elements, string description = null)
        {
            List<CarboElement> moving = elements.Where(e => e != null && e.ownerList == elementList).Distinct().ToList();

            if (moving.Count == 0)
                return null;

            DivideCorrections(moving);

            int id = getNewId();

            elementList.RemoveLines(moving);

            CarboElement first = moving[0];
            first.GroupId = id;

            if (description != null)
                first.Description = description;

            foreach (CarboElement element in moving)
            {
                if (element != first)
                    element.JoinGroupOf(first);

                elementList.Add(element);
            }

            justSaved = false;
            RefreshGroups();
            return groupIds[id];
        }

        /// <summary>
        /// Whether groups can become one. Reinforcement and connections are made again from the
        /// settings, and anything else that was merged into them would be lost with that.
        /// </summary>
        public static bool CanMergeGroups(IEnumerable<CarboGroup> groups)
        {
            List<CarboGroupOrigin> origins = groups.Select(g => g.Origin).Distinct().ToList();

            return origins.Count == 1 || origins.Any(CarboGroup.IsAllowance) == false;
        }

        /// <summary>
        /// Makes one group of several, with the settings of the first. Typed volumes are added up.
        /// </summary>
        public CarboGroup MergeGroups(IEnumerable<CarboGroup> groups)
        {
            List<CarboElement> lines = groups.Where(g => g.Project == this).SelectMany(g => g.Lines).ToList();

            if (lines.Count == 0)
                return null;

            //Before the typed volumes go, which are in what a correction is worked out on.
            DivideCorrections(lines);

            List<CarboElement> typed = lines.Where(e => e.IsTypedVolume).ToList();

            if (typed.Count > 1)
            {
                typed[0].Volume = typed.Sum(e => e.Volume);
                typed[0].FollowsParentVolume = false;
                elementList.RemoveLines(typed.Skip(1));
            }

            return MoveToNewGroup(lines);
        }

        public void DuplicateGroup(CarboGroup carboGroup)
        {
            CarboGroup newCarboGroup = carboGroup.Copy();
            newCarboGroup.Description += "- Copy";

            if (carboGroup.IsPart)
            {
                CarboGroup whole = getGroupList.First(g => g.Id == carboGroup.Id);
                string correction = CorrectionOfPart(whole, carboGroup.Lines);

                if (correction != whole.Correction && carboGroup.Lines.Count < whole.Lines.Count)
                {
                    newCarboGroup.Correction = correction;

                    if (string.IsNullOrEmpty(newCarboGroup.CorrectionDescription))
                        newCarboGroup.CorrectionDescription = "Was " + whole.Correction;
                }
            }

            AddGroup(newCarboGroup);
        }

        /// <summary>
        /// Replaces the elements of a group by one typed volume of the same size.
        /// </summary>
        public void PurgeElements(CarboGroup carboGroup)
        {
            IReadOnlyList<CarboElement> elements = carboGroup.AllElements;

            if (carboGroup.Project != this || elements.Count == 0)
                return;

            CarboElement typed = carboGroup.ToTypedVolume();
            typed.Description += " Removed: " + elements[0].Name;

            List<CarboElement> lines = carboGroup.Lines;
            elementList.AddToGroup(typed);
            elementList.RemoveLines(lines);

            justSaved = false;
        }

        /// <summary>Takes elements out of the project.</summary>
        public void RemoveElements(IEnumerable<CarboElement> elements)
        {
            elementList.RemoveLines(elements.ToList());
            justSaved = false;
        }

        public void DeleteGroup(CarboGroup groupToDelete)
        {
            if (groupToDelete.Project == this)
            {
                if (groupToDelete.IsPart)
                    DivideCorrections(groupToDelete.Lines);

                elementList.RemoveLines(groupToDelete.Lines);
            }

            CalculateProject();
        }

        /// <summary>Empties the project: every element, group and typed volume goes.</summary>
        public void DeleteAllGroups()
        {
            elementList.Clear();
            justSaved = false;
        }

        /// <summary>
        /// Removes every group the app generated itself with one of the given origins, and returns
        /// how many went. Regenerating calls this first so a rebuild never doubles up, and the
        /// remove commands in the interface call it on its own.
        /// </summary>
        /// <param name="origins">Which generated groups to remove, all of them when left empty</param>
        public int RemoveAutoGroups(params CarboGroupOrigin[] origins)
        {
            List<CarboGroup> leaving = getGroupList.Where(g => g.IsAutoGenerated() &&
                (origins == null || origins.Length == 0 || origins.Contains(g.Origin))).ToList();

            elementList.RemoveLines(leaving.SelectMany(g => g.Lines).ToList());

            if (leaving.Count > 0)
                justSaved = false;

            return leaving.Count;
        }

        // ---- Reinforcement and connection allowances ----

        private static readonly CarboGroupOrigin[] allowanceKinds =
        {
            CarboGroupOrigin.Reinforcement, CarboGroupOrigin.SteelConnection, CarboGroupOrigin.TimberConnection
        };

        /// <summary>
        /// Changes the materials of groups, and brings the allowances in line with it. A group that
        /// has become concrete gets its reinforcement, one that is no longer concrete loses it, and
        /// the same goes for the connections of steel and timber.
        ///
        /// The groups that stay what they were keep what they have: an allowance the user has
        /// changed or deleted there is their choice.
        /// </summary>
        private void ChangeMaterials(Action change)
        {
            Dictionary<int, string> before = getGroupList.Where(g => g.IsAutoGenerated() == false)
                .ToDictionary(g => g.Id, g => g.Material == null ? null : g.Material.Category);
            Dictionary<CarboGroupOrigin, CarboMaterial> inUse = getAllowanceMaterials();

            change();

            List<CarboGroup> changed = getGroupList.Where(g => before.ContainsKey(g.Id) && g.Material != null
                && SameMaterialCategory(g.Material.Category, before[g.Id]) == false).ToList();

            if (changed.Count == 0)
                return;

            foreach (CarboGroupOrigin kind in allowanceKinds)
            {
                List<CarboGroup> entered = changed.Where(g => GetsAllowance(g.Material.Category, kind)
                    && GetsAllowance(before[g.Id], kind) == false).ToList();
                List<CarboGroup> left = changed.Where(g => GetsAllowance(before[g.Id], kind)
                    && GetsAllowance(g.Material.Category, kind) == false).ToList();

                HashSet<int> leaving = new HashSet<int>(left.SelectMany(g => g.Lines).Select(e => e.LineId));
                elementList.RemoveLines(elementList.Where(e => e.Origin == kind && leaving.Contains(e.ParentLineId)).ToList());

                if (entered.Count == 0 || AllowanceIsOn(kind) == false)
                    continue;

                //The material the project uses for it already, so what the user has chosen there
                //goes for these groups too.
                CarboMaterial material;

                if (inUse.TryGetValue(kind, out material) == false)
                    material = getMaterialOfSettings(kind);

                if (material != null)
                    AddGroups(entered.Select(g => getAllowanceGroup(g, material, kind)).Where(g => g != null));
            }
        }

        /// <summary>Whether groups of a material category get this kind of allowance.</summary>
        private bool GetsAllowance(string materialCategory, CarboGroupOrigin kind)
        {
            switch (kind)
            {
                case CarboGroupOrigin.Reinforcement:
                    return SameMaterialCategory(materialCategory, RevitImportSettings.RCMaterialCategory);
                case CarboGroupOrigin.SteelConnection:
                    return RevitImportSettings.SteelConnectionPercentage > 0
                        && SameMaterialCategory(materialCategory, RevitImportSettings.SteelMaterialCategory);
                default:
                    return RevitImportSettings.TimberConnectionPercentage > 0
                        && SameMaterialCategory(materialCategory, RevitImportSettings.TimberMaterialCategory);
            }
        }

        private bool AllowanceIsOn(CarboGroupOrigin kind)
        {
            switch (kind)
            {
                case CarboGroupOrigin.Reinforcement:
                    return RevitImportSettings.mapReinforcement;
                case CarboGroupOrigin.SteelConnection:
                    return RevitImportSettings.mapSteelConnections;
                default:
                    return RevitImportSettings.mapTimberConnections;
            }
        }

        private CarboMaterial getMaterialOfSettings(CarboGroupOrigin kind)
        {
            string name = kind == CarboGroupOrigin.Reinforcement ? RevitImportSettings.RCMaterialName
                : kind == CarboGroupOrigin.SteelConnection ? RevitImportSettings.SteelConnectionMaterialName
                : RevitImportSettings.TimberConnectionMaterialName;

            return string.IsNullOrEmpty(name) ? null : FindAllowanceMaterial(name);
        }

        /// <summary>
        /// The material for an allowance. The exact row first, the matcher only for a name stored
        /// before the current template: the name normally comes straight out of this database's own
        /// list, and the matcher would hand back a best effort guess for it.
        /// </summary>
        private CarboMaterial FindAllowanceMaterial(string name)
        {
            CarboMaterial exactMaterial = CarboDatabase.GetExcactMatch(name);

            return exactMaterial != null ? exactMaterial.DeepClone() : CarboDatabase.getClosestMatch(name);
        }

        /// <summary>The allowance of one kind for one group, by the settings. Null when it cannot be made.</summary>
        private CarboGroup getAllowanceGroup(CarboGroup parent, CarboMaterial material, CarboGroupOrigin kind)
        {
            switch (kind)
            {
                case CarboGroupOrigin.Reinforcement:
                    return getRCGroup(parent, material);
                case CarboGroupOrigin.SteelConnection:
                    return getConnectionGroup(parent, material, RevitImportSettings.SteelConnectionPercentage,
                        CarboGroupCategories.SteelConnections, "steel", kind);
                default:
                    return getConnectionGroup(parent, material, RevitImportSettings.TimberConnectionPercentage,
                        CarboGroupCategories.TimberConnections, "timber", kind);
            }
        }

        /// <summary>
        /// The older files have the share of an allowance in the text of its correction, behind the
        /// correction of the group it is for: "*0.9*(100/7850)". Here it becomes the rate it stands
        /// for, but only when that comes to the same volume, whatever the volume of the group is.
        /// The others stay the way they were, because opening a project must not change its result.
        /// Making the allowances again, with Auto Groups, gives those a rate too.
        /// </summary>
        private void GiveOldAllowancesARate()
        {
            foreach (CarboGroup group in getGroupList.Where(g => g.IsAutoGenerated() && g.Material != null))
            {
                List<CarboElement> lines = group.Lines;
                List<double?> rates = lines.Select(getRateOfText).ToList();

                //One correction for the whole group, so it is all of it or nothing.
                if (rates.Contains(null))
                    continue;

                for (int i = 0; i < lines.Count; i++)
                {
                    lines[i].AllowanceRate = rates[i];
                    lines[i].Correction = "";
                }
            }
        }

        private static readonly Regex shareText = new Regex(@"\*\(([0-9.eE+-]+)(?:/([0-9.eE+-]+))?\)$");

        private double? getRateOfText(CarboElement line)
        {
            CarboElement parent = elementList.FindLine(line.ParentLineId);

            if (line.AllowanceRate != null || line.FollowsParentVolume == false || parent == null || parent.Material == null)
                return null;

            Match match = shareText.Match(line.Correction ?? "");
            bool isRate = match.Success && match.Groups[2].Success;

            //Kilograms over a density for reinforcement, a fraction for connections.
            if (match.Success == false || isRate != (line.Origin == CarboGroupOrigin.Reinforcement))
                return null;

            double amount;
            double density = 1;

            if (double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out amount) == false)
                return null;

            if (isRate == true && (double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out density) == false
                || density <= 0 || density != line.Material.Density))
                return null;

            //Two volumes, because "+5" is another share of each.
            foreach (double volume in new[] { 1000.0, 500.0 })
            {
                double old = CarboCalculation.Evaluate(volume, line.Correction);
                double now = CarboCalculation.Evaluate(volume, parent.Correction) * amount / density;

                if (Math.Abs(old - now) > 1e-9 * Math.Abs(old))
                    return null;
            }

            return amount;
        }

        /// <summary>
        /// The start of an allowance for a group: one line for each of the group's own, linked to
        /// it, made of another material.
        /// </summary>
        private static CarboGroup NewAllowanceGroup(CarboGroup parent, CarboMaterial material, CarboGroupOrigin origin,
            Func<CarboElement, double> rate)
        {
            CarboGroup result = new CarboGroup(null,
                parent.Lines.Select(ce => getAllowanceElement(ce, material, origin, rate(ce))).ToList(), false);

            result.setMaterial(material);
            result.Origin = origin;

            //The material came out of the import settings, so this group was never a guess. The
            //parent's match score and review note describe the match made against the parent's
            //material name: left in place, every allowance turned up in the review list.
            result.SetMaterialProvenance(CarboMaterialSource.Generated, 1, "");

            return result;
        }

        /// <summary>
        /// The line of a reinforcement or connection group that belongs to one element.
        /// </summary>
        /// <param name="ce">The element it is for</param>
        /// <param name="material">The material of the allowance</param>
        /// <param name="origin">Which allowance it is for</param>
        /// <param name="rate">How much of it, see CarboElement.AllowanceRate</param>
        private static CarboElement getAllowanceElement(CarboElement ce, CarboMaterial material, CarboGroupOrigin origin, double? rate)
        {
            CarboElement result = ce.CopyMe();

            result.Origin = origin;
            result.LineId = 0;
            result.ParentLineId = ce.LineId;
            result.FollowsParentVolume = true;
            result.AllowanceRate = rate;

            //The element's correction is in the volume the allowance is a share of. This one is
            //the allowance's own.
            result.Correction = "";
            result.CorrectionDescription = "";

            //Not the parent's tick: the calculation follows that by itself, see
            //CarboElement.parentLeftOut, so the allowance comes back when the element does.
            result.includeInCalc = true;

            //The category this allowance belongs to, which is what the merged graphs
            //report it under, see CarboCalcTextUtils.getMergedCategoryName.
            result.SubCategory = ce.IsTypedVolume ? ce.GroupCategory : ce.Category;
            result.CarboMaterialName = material.Name;

            if (ce.IsTypedVolume == false)
                result.MaterialName = material.Name;

            result.Name = getAllowanceName(origin, ce);

            if (origin == CarboGroupOrigin.Reinforcement)
            {
                result.Category = CarboGroupCategories.Reinforcement;
                result.rcDensity = rate.GetValueOrDefault();
            }
            else
            {
                result.Category = origin == CarboGroupOrigin.TimberConnection
                    ? CarboGroupCategories.TimberConnections
                    : CarboGroupCategories.SteelConnections;
            }

            return result;
        }

        private static string getAllowanceName(CarboGroupOrigin origin, CarboElement ce)
        {
            return (origin == CarboGroupOrigin.Reinforcement ? "Reinforcement of " : "Connections of ") + ce.Name;
        }
    }
}
