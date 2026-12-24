using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace CarboLifeAPI.Data
{
    //Bringing a project in line with a newer version of the model.
    public partial class CarboProject
    {
        /// <summary>
        /// Updates the project with the elements of a new import. Elements that are still there keep
        /// everything the user set, new ones join the group they belong in, and the ones that have
        /// gone from the model go here too, each with its reinforcement and connections.
        /// </summary>
        /// <param name="projectWithElements">The new import, which is only read</param>
        public void UpdateProject(CarboProject projectWithElements)
        {
            string message = UpdateElements(projectWithElements.getAllElements);

            MessageBox.Show(message, "Results", MessageBoxButton.OK);
        }

        /// <summary>The update itself. Returns what it did, for the user.</summary>
        internal string UpdateElements(IEnumerable<CarboElement> imported)
        {
            // 1. An element that is there already (same id, same material) gets the new quantities.
            // 2. One that is new, or no longer belongs in its group, joins a group or gets a new one.
            // 3. Elements that are not in the model any more are taken out, and groups go with them.
            // 4. The allowances follow their elements.
            List<CarboElement> incoming = imported
                .Where(e => e.IsTypedVolume == false && e.ParentLineId == 0).Select(e => e.CopyMe()).ToList();

            //What the model says now, recorded before the calculation overwrites it.
            foreach (CarboElement ce in incoming)
                ce.RememberImportedValues();

            foreach (CarboElement ce in elementList)
                ce.isUpdated = false;

            int totalOldElements = getImportedElements().Count();
            int updatedElements = 0;
            int newElementsInGroup = 0;
            int newElementsWithNoGroup = 0;

            //Which allowance groups each group had, noted before any element comes or goes.
            List<AllowanceOfGroup> allowances = getAllowancesOfGroups();
            Dictionary<CarboGroupOrigin, CarboMaterial> allowanceMaterials = getAllowanceMaterials();

            //Elements that are still there but no longer belong in the group they were in, with
            //what they were. They join another group, or get a copy of their old one.
            Dictionary<CarboElement, CarboElement> moved = new Dictionary<CarboElement, CarboElement>();

            //The groups made during this update, with the number of the group each was made after,
            //0 for one that was not made after any.
            Dictionary<int, int> madeAfter = new Dictionary<int, int>();

            ILookup<long, CarboElement> existing = getImportedElements().ToLookup(e => e.Id);
            List<CarboElement> toPlace = new List<CarboElement>();

            for (int i = incoming.Count - 1; i >= 0; i--)
            {
                if (UpdateElement(incoming[i], existing, moved) == true)
                    updatedElements++;
                else
                    toPlace.Add(incoming[i]);
            }

            foreach (CarboElement ceNew in toPlace)
            {
                CarboElement host = getImportedElements().FirstOrDefault(ceOld =>
                    ceOld.MaterialName == ceNew.MaterialName && belongTogether(ceOld, ceNew));

                ceNew.LineId = 0;
                ceNew.isUpdated = true;

                if (host != null)
                {
                    AddElementToGroup(ceNew, host);
                    newElementsInGroup++;
                    continue;
                }

                newElementsWithNoGroup++;

                CarboElement movedFrom;

                if (moved.TryGetValue(ceNew, out movedFrom) == true)
                {
                    NewGroupLike(movedFrom, movedFrom, ceNew, madeAfter);
                    continue;
                }

                //The same material in the same category has been mapped already, by the user or the
                //mapping file, so the new group follows that choice.
                CarboElement similar = getImportedElements().FirstOrDefault(e =>
                    e.Category == ceNew.Category && e.MaterialName == ceNew.MaterialName);

                if (similar != null)
                    NewGroupLike(similar, null, ceNew, madeAfter);
                else
                    NewGroup(ceNew, madeAfter);
            }

            List<CarboElement> gone = getImportedElements().Where(e => e.isUpdated == false).ToList();
            int groupsBefore = elementList.Select(e => e.GroupId).Distinct().Count();

            RemoveWithAllowances(gone);

            int deletedGroups = groupsBefore - elementList.Select(e => e.GroupId).Distinct().Count();

            AddMissingAllowances(allowances, allowanceMaterials, madeAfter, new HashSet<CarboElement>(toPlace));

            RefreshAllowances();

            justSaved = false;

            return "Project updated: " + Environment.NewLine +
                "Old nr of elements: " + totalOldElements + Environment.NewLine +
                "New nr of elements: " + incoming.Count + Environment.NewLine +
                "Nr of elements updated: " + updatedElements + Environment.NewLine +
                "Nr of elements added to groups: " + newElementsInGroup + Environment.NewLine +
                "Nr of elements added to new groups: " + newElementsWithNoGroup + Environment.NewLine +
                "Elements deleted: " + gone.Count + Environment.NewLine +
                "Groups deleted: " + deletedGroups + Environment.NewLine;
        }

        /// <summary>The elements that came from the model, without the allowances made for them.</summary>
        private IEnumerable<CarboElement> getImportedElements()
        {
            return getModelElements().Where(e => IsAllowance(e) == false);
        }

        private static bool IsAllowance(CarboElement element)
        {
            return element.Origin == CarboGroupOrigin.Reinforcement
                || element.Origin == CarboGroupOrigin.SteelConnection
                || element.Origin == CarboGroupOrigin.TimberConnection;
        }

        /// <summary>
        /// Refreshes the element that is there already. When the model has changed something the
        /// groups are made by, a correction, a phase, the substructure tick, it no longer belongs in
        /// its group: it is listed in moved and left to be placed again.
        /// </summary>
        private bool UpdateElement(CarboElement ceNew, ILookup<long, CarboElement> existing, Dictionary<CarboElement, CarboElement> moved)
        {
            //An element can be there more than once, in several subcategories or split groups. The one
            //it still matches in full comes first, so the others are not taken for a change.
            foreach (CarboElement ceOld in existing[ceNew.Id].OrderBy(e => belongTogether(e, ceNew) ? 0 : 1))
            {
                if (ceOld.MaterialName != ceNew.MaterialName || ceOld.isUpdated == true)
                    continue;

                //A file saved by an older version does not know what the model said. The first
                //update records it, and changes are seen from the next one on. Guessing instead
                //would undo corrections the user typed into the group.
                if (ceOld.ImportedCorrection == null)
                    ceOld.ImportedCorrection = ceNew.ImportedCorrection;
                if (ceOld.ImportedGrade == null)
                    ceOld.ImportedGrade = ceNew.ImportedGrade;

                if (belongTogether(ceOld, ceNew) == false)
                {
                    //Whether it is ticked into the calculation is the user's choice, not the model's.
                    ceNew.includeInCalc = ceOld.includeInCalc;
                    moved[ceNew] = ceOld;
                    return false;
                }

                ceOld.Volume = ceNew.Volume;
                ceOld.Volume_Total = 0;
                ceOld.Name = ceNew.Name;
                ceOld.Area = ceNew.Area;
                ceOld.Level = ceNew.Level;
                ceOld.LevelName = ceNew.LevelName;
                ceOld.isSubstructure = ceNew.isSubstructure;
                ceOld.AdditionalData = ceNew.AdditionalData;
                ceOld.rcDensity = ceNew.rcDensity;
                ceOld.ImportedCorrection = ceNew.ImportedCorrection;
                ceOld.ImportedGrade = ceNew.ImportedGrade;

                ceOld.isUpdated = true;

                return true;
            }

            return false;
        }

        /// <summary>
        /// Whether the model describes two elements alike enough to share a group. The same rules,
        /// and the same settings, as the grouping of a new import, see CarboElementImporter.
        ///
        /// It compares what the model said about both, not what the user set since: a correction
        /// typed into the group in the app is theirs, and is no reason to split it.
        /// </summary>
        private bool belongTogether(CarboElement ceOld, CarboElement ceNew)
        {
            if (ceOld.Category != ceNew.Category ||
                ceOld.SubCategory != ceNew.SubCategory ||
                ceOld.isDemolished != ceNew.isDemolished ||
                ceOld.isExisting != ceNew.isExisting)
                return false;

            CarboGroupSettings settings = RevitImportSettings;

            if (settings.IncludeSubStructure == true && ceOld.isSubstructure != ceNew.isSubstructure)
                return false;

            if (settings.IncludeAdditionalParameter == true && (ceOld.AdditionalData ?? "") != (ceNew.AdditionalData ?? ""))
                return false;

            if (settings.mapReinforcement == true && ceOld.rcDensity != ceNew.rcDensity)
                return false;

            //Not known for an element saved by an older version and no longer in the model. Then the
            //correction it has now is the best answer there is.
            if (settings.IncludeCorrectionParameter == true &&
                sameImported(ceOld.ImportedCorrection ?? ceOld.Correction, ceNew.ImportedCorrection) == false)
                return false;

            if (settings.IncludeGradeParameter == true && ceOld.ImportedGrade != null &&
                sameImported(ceOld.ImportedGrade, ceNew.ImportedGrade) == false)
                return false;

            return true;
        }

        private static bool sameImported(string first, string second)
        {
            return (first ?? "").Trim() == (second ?? "").Trim();
        }

        private void NewGroup(CarboElement ceNew, Dictionary<int, int> madeAfter)
        {
            CarboGroup.StartImportedGroup(ceNew);
            ceNew.Description = "New Group";

            CarboGroup newGroup = new CarboGroup(null, new List<CarboElement> { ceNew }, false);
            newGroup.setMaterial(CarboDatabase.getClosestMatch(ceNew.MaterialName));

            AddGroup(newGroup);
            madeAfter[newGroup.Id] = 0;
        }

        /// <summary>
        /// A group for an element that fits none of the existing ones, made after one the user has
        /// already set up: its material, waste, additional and life are kept, and only what the
        /// model says about the element is different.
        /// </summary>
        /// <param name="source">An element of the group to follow</param>
        /// <param name="ceOld">The element as it was in that group, null when it is a new element</param>
        /// <param name="ceNew">The element as it is in the model now</param>
        /// <param name="madeAfter">Records which group the new one was made after</param>
        private void NewGroupLike(CarboElement source, CarboElement ceOld, CarboElement ceNew, Dictionary<int, int> madeAfter)
        {
            string importedCorrection = ceNew.Correction;

            ceNew.JoinGroupOf(source);

            //The category can be typed over in the app, so it stays unless the model's has changed.
            if (ceOld == null || ceOld.Category != ceNew.Category)
                ceNew.GroupCategory = ceNew.Category;

            ceNew.GroupSubCategory = ceNew.SubCategory;

            //A correction typed into the group stays, unless it is the correction in the model that
            //has changed, or the element was never in that group.
            if (ceOld == null || sameImported(ceOld.ImportedCorrection, ceNew.ImportedCorrection) == false)
            {
                ceNew.Correction = importedCorrection;
                ceNew.CorrectionDescription = "";
            }

            CarboGroup newGroup = new CarboGroup(null, new List<CarboElement> { ceNew }, false);
            newGroup.getDescription(RevitImportSettings, ceNew.ImportedGrade);

            AddGroup(newGroup);

            int original;
            madeAfter[newGroup.Id] = madeAfter.TryGetValue(source.GroupId, out original) && original != 0 ? original : source.GroupId;
        }

        /// <summary>Takes elements out, with the reinforcement and connections made for them.</summary>
        private void RemoveWithAllowances(List<CarboElement> elements)
        {
            HashSet<int> lineIds = new HashSet<int>(elements.Select(e => e.LineId));

            elementList.RemoveLines(elements.Concat(
                elementList.Where(e => e.ParentLineId > 0 && lineIds.Contains(e.ParentLineId))).ToList());
        }

        /// <summary>
        /// An allowance group as it was before the update, and one of the groups it was made for.
        /// </summary>
        private class AllowanceOfGroup
        {
            public int ParentGroupId;
            public int GroupId;

            /// <summary>One line of the allowance and the element it is for, as they were.</summary>
            public CarboElement Line;
            public CarboElement Parent;
        }

        private List<AllowanceOfGroup> getAllowancesOfGroups()
        {
            return elementList
                .Where(e => IsAllowance(e) && e.Material != null && elementList.FindLine(e.ParentLineId) != null)
                .Select(e => new { Line = e, Parent = elementList.FindLine(e.ParentLineId) })
                //A typed volume does not change with the model.
                .Where(p => p.Parent.IsTypedVolume == false)
                .GroupBy(p => new { Allowance = p.Line.GroupId, Parent = p.Parent.GroupId })
                .Select(g => new AllowanceOfGroup
                {
                    ParentGroupId = g.Key.Parent,
                    GroupId = g.Key.Allowance,
                    //Copies, so what they were is still known when the elements have gone.
                    Line = g.First().Line.CopyMe(),
                    Parent = g.First().Parent.CopyMe()
                })
                .ToList();
        }

        /// <summary>
        /// The kinds of allowance group this project has, reinforcement and connections, each with
        /// the material it is made of.
        /// </summary>
        private Dictionary<CarboGroupOrigin, CarboMaterial> getAllowanceMaterials()
        {
            Dictionary<CarboGroupOrigin, CarboMaterial> result = new Dictionary<CarboGroupOrigin, CarboMaterial>();

            foreach (CarboElement element in elementList)
            {
                if (IsAllowance(element) && element.Material != null && result.ContainsKey(element.Origin) == false)
                    result.Add(element.Origin, element.Material);
            }

            return result;
        }

        /// <summary>
        /// Gives the elements this update brought in the reinforcement and connections that belong
        /// with them. What was there already follows its element by itself.
        ///
        /// An element that joined a group gets what that group had, with a material or a rate the
        /// user has changed on it. A group made after another one follows that group's allowances,
        /// and an entirely new one gets the ones the project was already using. A group that had
        /// none before is left without: the user may have deleted it.
        /// </summary>
        private void AddMissingAllowances(List<AllowanceOfGroup> allowances,
            Dictionary<CarboGroupOrigin, CarboMaterial> materials, Dictionary<int, int> madeAfter, HashSet<CarboElement> placed)
        {
            foreach (AllowanceOfGroup allowance in allowances)
            {
                HashSet<int> covered = new HashSet<int>(elementList
                    .Where(e => e.GroupId == allowance.GroupId).Select(e => e.ParentLineId));

                List<CarboElement> uncovered = getImportedElements()
                    .Where(e => e.GroupId == allowance.ParentGroupId && placed.Contains(e) && covered.Contains(e.LineId) == false).ToList();

                foreach (CarboElement element in uncovered)
                {
                    CarboElement line = getAllowanceElement(element, allowance.Line.Material, allowance.Line.Origin, allowance.Line.rcDensity);
                    line.JoinGroupOf(allowance.Line);
                    elementList.AddToGroup(line);
                }
            }

            List<CarboGroup> newAllowances = new List<CarboGroup>();

            foreach (CarboGroup parent in getGroupList.Where(g => madeAfter.ContainsKey(g.Id)).ToList())
            {
                if (parent.IsAutoGenerated() == true || parent.Material == null)
                    continue;

                int source = madeAfter[parent.Id];

                if (source != 0)
                {
                    foreach (AllowanceOfGroup existing in allowances.Where(a => a.ParentGroupId == source))
                    {
                        CarboGroup followed = getAllowanceLike(existing, parent);

                        if (followed != null)
                            newAllowances.Add(followed);
                    }

                    continue;
                }

                foreach (KeyValuePair<CarboGroupOrigin, CarboMaterial> allowance in materials)
                {
                    CarboGroup newAllowance = null;

                    if (allowance.Key == CarboGroupOrigin.Reinforcement &&
                        SameMaterialCategory(parent.Material.Category, RevitImportSettings.RCMaterialCategory))
                    {
                        newAllowance = getRCGroup(parent, allowance.Value);
                    }
                    else if (allowance.Key == CarboGroupOrigin.SteelConnection &&
                        RevitImportSettings.SteelConnectionPercentage > 0 &&
                        SameMaterialCategory(parent.Material.Category, RevitImportSettings.SteelMaterialCategory))
                    {
                        newAllowance = getConnectionGroup(parent, allowance.Value, RevitImportSettings.SteelConnectionPercentage,
                            CarboGroupCategories.SteelConnections, "steel", CarboGroupOrigin.SteelConnection);
                    }
                    else if (allowance.Key == CarboGroupOrigin.TimberConnection &&
                        RevitImportSettings.TimberConnectionPercentage > 0 &&
                        SameMaterialCategory(parent.Material.Category, RevitImportSettings.TimberMaterialCategory))
                    {
                        newAllowance = getConnectionGroup(parent, allowance.Value, RevitImportSettings.TimberConnectionPercentage,
                            CarboGroupCategories.TimberConnections, "timber", CarboGroupOrigin.TimberConnection);
                    }

                    if (newAllowance != null)
                        newAllowances.Add(newAllowance);
                }
            }

            AddGroups(newAllowances);
        }

        /// <summary>
        /// Repeats on every allowance what the model says now about the element it is for. The
        /// volume is not in here, that is part of the calculation.
        /// </summary>
        private void RefreshAllowances()
        {
            foreach (CarboElement line in elementList.Where(IsAllowance))
            {
                CarboElement parent = elementList.FindLine(line.ParentLineId);

                if (parent == null || parent.IsTypedVolume == true)
                    continue;

                line.Name = getAllowanceName(line.Origin, parent);
                line.Area = parent.Area;
                line.Level = parent.Level;
                line.LevelName = parent.LevelName;
                line.isSubstructure = parent.isSubstructure;
                line.AdditionalData = parent.AdditionalData;
            }
        }

        /// <summary>
        /// The allowance of one group, made again for a group that was made after it.
        /// </summary>
        private CarboGroup getAllowanceLike(AllowanceOfGroup allowance, CarboGroup parent)
        {
            CarboElement line = allowance.Line;
            CarboElement source = allowance.Parent;

            //Another reinforcement rate in the model replaces the one that was there.
            if (line.Origin == CarboGroupOrigin.Reinforcement &&
                RevitImportSettings.mapReinforcement == true && source.rcDensity != parent.RcDensity)
                return getRCGroup(parent, line.Material);

            List<CarboElement> lines = parent.Lines
                .Select(ce => getAllowanceElement(ce, line.Material, line.Origin, line.rcDensity)).ToList();

            foreach (CarboElement element in lines)
                element.JoinGroupOf(line);

            CarboGroup result = new CarboGroup(null, lines, false);
            result.SubCategory = parent.SubCategory;

            //An allowance's correction is its parent's with its own share behind it. One that does
            //not start that way was typed in by the user, and is kept as it is.
            string sourceCorrection = source.Correction ?? "";
            string correction = line.Correction ?? "";

            if (correction.StartsWith(sourceCorrection, StringComparison.Ordinal) == true)
                result.Correction = (parent.Correction ?? "") + correction.Substring(sourceCorrection.Length);

            const string substructureNote = " (Substructure)";
            string description = (line.Description ?? "").Replace(substructureNote, "");
            result.Description = parent.isSubstructure ? description + substructureNote : description;

            return result;
        }
    }
}
