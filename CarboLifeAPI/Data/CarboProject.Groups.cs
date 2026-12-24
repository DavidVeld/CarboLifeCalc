using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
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
        /// Makes one group of several, with the settings of the first. Typed volumes are added up.
        /// </summary>
        public CarboGroup MergeGroups(IEnumerable<CarboGroup> groups)
        {
            List<CarboElement> lines = groups.Where(g => g.Project == this).SelectMany(g => g.Lines).ToList();

            if (lines.Count == 0)
                return null;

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
                elementList.RemoveLines(groupToDelete.Lines);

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

        /// <summary>
        /// The start of an allowance for a group: one line for each of the group's own, linked to
        /// it, made of another material.
        /// </summary>
        private static CarboGroup NewAllowanceGroup(CarboGroup parent, CarboMaterial material, CarboGroupOrigin origin, double rcRate)
        {
            CarboGroup result = new CarboGroup(null,
                parent.Lines.Select(ce => getAllowanceElement(ce, material, origin, rcRate)).ToList(), false);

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
        /// <param name="rcRate">The reinforcement rate in kg/m3, only used for reinforcement</param>
        private static CarboElement getAllowanceElement(CarboElement ce, CarboMaterial material, CarboGroupOrigin origin, double rcRate)
        {
            CarboElement result = ce.CopyMe();

            result.Origin = origin;
            result.LineId = 0;
            result.ParentLineId = ce.LineId;
            result.FollowsParentVolume = true;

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
                result.rcDensity = rcRate;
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
