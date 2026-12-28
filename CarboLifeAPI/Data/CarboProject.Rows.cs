using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CarboLifeAPI.Data
{
    /// <summary>What the calculation grid can be put under headings by.</summary>
    public enum CarboHeading
    {
        None,
        Category,
        Material,
        MaterialType,
        Level,
        Phase,
        Substructure,
        AdditionalData,
        ElementName,
        ModelMaterial,
        Grade
    }

    /// <summary>
    /// What the rows of the calculation grid can be sorted by. A column of the grid names its own
    /// in SortMemberPath.
    /// </summary>
    public enum CarboRowSort
    {
        None,
        Category,
        MaterialName,
        Description,
        Correction,
        Waste,
        Additional,
        B4,
        InUseECI,
        Density,
        ECI,

        //These add up, so the headings go by them too.
        Volume,
        TotalVolume,
        Mass,
        EC
    }

    //The rows of the calculation grid: the groups, put under headings.
    public partial class CarboProject
    {
        /// <summary>
        /// The groups in the order they go under their headings. A group that belongs under more
        /// than one, a wall type on three levels, gives one row for each, with the elements that
        /// belong there. See CarboGroup.IsPart and GetOwnGroup.
        /// </summary>
        /// <param name="by">The headings</param>
        /// <param name="thenBy">The headings inside those, None for one layer of headings</param>
        /// <param name="sort">Sorts the rows under each heading. By a quantity it sorts the headings
        /// too, by their totals</param>
        /// <param name="descending">Largest first</param>
        /// <param name="filter">Words to find, see IsFound. A group that is found for some of
        /// its elements only gives a row with those</param>
        public List<CarboGroup> GetRows(CarboHeading by, CarboHeading thenBy = CarboHeading.None,
            CarboRowSort sort = CarboRowSort.None, bool descending = false, string filter = "")
        {
            string[] words = (filter ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            Dictionary<string, double> elevations = GetElevations();
            double total = getGroupList.Sum(g => g.EC);
            List<CarboGroup> rows = new List<CarboGroup>();

            foreach (CarboGroup group in getGroupList)
            {
                List<CarboElement> lines = group.Lines;
                var parts = lines.Where(e => IsFound(e, words))
                    .GroupBy(e => new { First = HeadingOf(e, by), Second = HeadingOf(e, thenBy) })
                    .Select(g => g.ToList()).ToList();

                if (parts.Count == 1 && parts[0].Count == lines.Count)
                {
                    rows.Add(group);
                    continue;
                }

                foreach (List<CarboElement> part in parts)
                {
                    CarboGroup row = new CarboGroup(this, part, true);
                    row.SetShareOf(total);
                    rows.Add(row);
                }
            }

            //OrderBy keeps the order of what it finds equal, so the rest stays as it was.
            rows = rows
                .OrderBy(r => HeadingOrder(r, by, elevations)).ThenBy(r => HeadingText(r, by))
                .ThenBy(r => HeadingOrder(r, thenBy, elevations)).ThenBy(r => HeadingText(r, thenBy))
                .ToList();

            return sort == CarboRowSort.None ? rows : SortRows(rows, by, thenBy, sort, descending);
        }

        private static List<CarboGroup> SortRows(List<CarboGroup> rows, CarboHeading by, CarboHeading thenBy,
            CarboRowSort sort, bool descending)
        {
            Func<CarboGroup, string> outer = r => GetHeading(r, by);
            Func<CarboGroup, string> inner = r => outer(r) + "\n" + GetHeading(r, thenBy);

            Dictionary<string, int> outerPlaces = GetPlaces(rows, outer, sort, descending);
            Dictionary<string, int> innerPlaces = GetPlaces(rows, inner, sort, descending);

            var ordered = rows.OrderBy(r => outerPlaces[outer(r)]).ThenBy(r => innerPlaces[inner(r)]);

            if (IsText(sort) == true)
            {
                Func<CarboGroup, string> text = r => TextOf(r, sort);

                return (descending ? ordered.ThenByDescending(text, StringComparer.CurrentCultureIgnoreCase)
                    : ordered.ThenBy(text, StringComparer.CurrentCultureIgnoreCase)).ToList();
            }

            return (descending ? ordered.ThenByDescending(r => NumberOf(r, sort)) : ordered.ThenBy(r => NumberOf(r, sort))).ToList();
        }

        /// <summary>The place of every heading: by its total, or as it was for what does not add up.</summary>
        private static Dictionary<string, int> GetPlaces(List<CarboGroup> rows, Func<CarboGroup, string> heading,
            CarboRowSort sort, bool descending)
        {
            var headings = rows.GroupBy(heading);

            if (sort >= CarboRowSort.Volume)
            {
                headings = descending
                    ? headings.OrderByDescending(h => h.Sum(r => NumberOf(r, sort)))
                    : headings.OrderBy(h => h.Sum(r => NumberOf(r, sort)));
            }

            return headings.Select((h, place) => new { h.Key, place }).ToDictionary(p => p.Key, p => p.place);
        }

        /// <summary>Whether a column holds text, which starts at A. Numbers start at the largest.</summary>
        public static bool IsText(CarboRowSort sort)
        {
            return sort == CarboRowSort.Category || sort == CarboRowSort.MaterialName
                || sort == CarboRowSort.Description || sort == CarboRowSort.Correction;
        }

        private static string TextOf(CarboGroup row, CarboRowSort sort)
        {
            switch (sort)
            {
                case CarboRowSort.Category:
                    return row.Category;
                case CarboRowSort.MaterialName:
                    return row.MaterialName;
                case CarboRowSort.Correction:
                    return row.Correction;
                default:
                    return row.Description;
            }
        }

        private static double NumberOf(CarboGroup row, CarboRowSort sort)
        {
            switch (sort)
            {
                case CarboRowSort.Waste:
                    return row.Waste;
                case CarboRowSort.Additional:
                    return row.Additional;
                case CarboRowSort.B4:
                    return row.inUseProperties.B4;
                case CarboRowSort.InUseECI:
                    return row.inUseProperties.totalECI;
                case CarboRowSort.Density:
                    return row.Density;
                case CarboRowSort.ECI:
                    return row.ECI;
                case CarboRowSort.Volume:
                    return row.Volume;
                case CarboRowSort.TotalVolume:
                    return row.TotalVolume;
                case CarboRowSort.Mass:
                    return row.Mass;
                default:
                    return row.EC;
            }
        }

        /// <summary>
        /// Whether every word is somewhere in what an element says: about its group, its material,
        /// its level or itself. Upper and lower case are the same.
        /// </summary>
        private static bool IsFound(CarboElement element, string[] words)
        {
            if (words.Length == 0)
                return true;

            string[] texts =
            {
                element.GroupCategory, element.Description, element.Category, element.SubCategory, element.Name,
                element.Material == null ? "" : element.Material.Name, element.Material == null ? "" : element.Material.Category,
                element.MaterialName, element.Grade, element.LevelName, element.AdditionalData, Phases[PhaseOf(element)],
                element.IsTypedVolume ? "" : element.Id.ToString(CultureInfo.InvariantCulture)
            };

            return words.All(w => texts.Any(t => t != null && t.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        /// <summary>The heading a row of GetRows goes under.</summary>
        public static string GetHeading(CarboGroup row, CarboHeading by)
        {
            return HeadingOf(row.Lines[0], by);
        }

        /// <summary>The heading an element goes under.</summary>
        public static string GetHeading(CarboElement element, CarboHeading by)
        {
            return HeadingOf(element, by);
        }

        /// <summary>
        /// The group to change when a row of GetRows is changed. A row with only part of a group
        /// gets a group of its own first, so the rest keeps its settings. No quantity changes.
        /// </summary>
        public CarboGroup GetOwnGroup(CarboGroup row)
        {
            if (row.IsPart == false)
                return row;

            List<CarboElement> part = row.Lines;
            CarboGroup group = getGroupList.First(g => g.Id == row.Id);

            if (group.Lines.Count == part.Count)
                return group;

            KeepCorrectedVolume(group);

            int id = getNewId();

            foreach (CarboElement element in part)
                element.GroupId = id;

            justSaved = false;
            RefreshGroups();
            return groupIds[id];
        }

        /// <summary>
        /// Gives a row with part of a group its own group, with something behind the description to
        /// tell it from the rest. See GetOwnGroup.
        /// </summary>
        public CarboGroup SeparateRow(CarboGroup row, string name)
        {
            if (row.IsPart == false)
                return row;

            CarboGroup group = GetOwnGroup(row);

            if (string.IsNullOrWhiteSpace(name) == false)
                group.Description = string.IsNullOrWhiteSpace(group.Description) ? name : group.Description + " - " + name;

            return group;
        }

        /// <summary>
        /// "+5" is 5 m³ for the whole group, so two halves with "+5" each would come to 5 m³ more.
        /// Such a correction is written as the factor it comes to, which can be divided.
        /// </summary>
        private static void KeepCorrectedVolume(CarboGroup group)
        {
            string correction = group.Correction;
            double volume = group.Volume;

            if (volume == 0 || Utils.isValidExpression(correction) == false)
                return;

            double factor = CarboCalculation.Evaluate(volume, correction) / volume;
            double ofHalf = CarboCalculation.Evaluate(volume / 2, correction);

            if (Math.Abs(ofHalf - volume / 2 * factor) <= Math.Abs(volume) * 1e-9)
                return;

            group.Correction = "*" + factor.ToString("0.############", CultureInfo.InvariantCulture);

            if (string.IsNullOrEmpty(group.CorrectionDescription))
                group.CorrectionDescription = "Was " + correction;
        }

        /// <summary>
        /// Whether elements can go to a group. The groups with reinforcement and connections are
        /// made again from the settings, and what does not belong there would be lost.
        /// </summary>
        public bool CanMoveToGroup(IEnumerable<CarboElement> elements, CarboGroup target)
        {
            if (elements == null || target == null || target.Project != this)
                return false;

            List<CarboElement> moving = elements.Where(e => e.GroupId != target.Id).ToList();

            return moving.Count > 0 && moving.All(e => e.ownerList == elementList && e.IsTypedVolume == false
                && (e.Origin == target.Origin || (CarboGroup.IsAllowance(e.Origin) == false && target.IsAutoGenerated() == false)));
        }

        /// <summary>
        /// Moves elements to another group. They get its material, waste, correction and so on.
        /// </summary>
        /// <returns>How many moved: the ones that are in the group already do not count</returns>
        public int MoveToGroup(IEnumerable<CarboElement> elements, CarboGroup target)
        {
            List<CarboElement> moving = elements.Where(e => e.GroupId != target.Id).Distinct().ToList();

            if (CanMoveToGroup(moving, target) == false)
                return 0;

            CarboElement member = target.Lines[0];

            //Next to the others, so the group stays where it is on screen.
            elementList.RemoveLines(moving);

            foreach (CarboElement element in moving)
            {
                element.JoinGroupOf(member);
                elementList.AddToGroup(element);
            }

            //A new group starts with an empty volume, which makes way for the first real element.
            elementList.RemoveLines(elementList
                .Where(e => e.GroupId == member.GroupId && e.IsTypedVolume && e.Volume == 0).ToList());

            justSaved = false;
            return moving.Count;
        }

        private static string HeadingOf(CarboElement element, CarboHeading by)
        {
            switch (by)
            {
                case CarboHeading.Category:
                    return TextOr(element.GroupCategory, "No category");
                case CarboHeading.Material:
                    return TextOr(element.Material == null ? "" : element.Material.Name, "No material");
                case CarboHeading.MaterialType:
                    return TextOr(element.Material == null ? "" : element.Material.Category, "No material type");
                case CarboHeading.Level:
                    return TextOr(element.LevelName, NoLevel);
                case CarboHeading.Phase:
                    return Phases[PhaseOf(element)];
                case CarboHeading.Substructure:
                    return element.isSubstructure ? "Substructure" : "Superstructure";
                case CarboHeading.AdditionalData:
                    return TextOr(element.AdditionalData, "No additional data");
                case CarboHeading.ElementName:
                    return TextOr(element.Name, "No element name");
                case CarboHeading.ModelMaterial:
                    return TextOr(element.IsTypedVolume ? "" : element.MaterialName, "No model material");
                case CarboHeading.Grade:
                    return TextOr(element.Grade, "No grade");
                default:
                    return "";
            }
        }

        private const string NoLevel = "No level";

        private static readonly string[] Phases = { "New", "Existing", "Existing, demolished", "Demolished" };

        private static int PhaseOf(CarboElement element)
        {
            if (element.isExisting)
                return element.isDemolished ? 2 : 1;

            return element.isDemolished ? 3 : 0;
        }

        private static string TextOr(string text, string whenEmpty)
        {
            return string.IsNullOrWhiteSpace(text) ? whenEmpty : text;
        }

        /// <summary>
        /// Levels go from the bottom up and phases in their own order. Everything else stays in the
        /// order of the project, where the first of a heading decides its place.
        /// </summary>
        private static double HeadingOrder(CarboGroup row, CarboHeading by, Dictionary<string, double> elevations)
        {
            CarboElement element = row.Lines[0];

            switch (by)
            {
                case CarboHeading.Level:
                    return elevations[HeadingOf(element, by)];
                case CarboHeading.Phase:
                    return PhaseOf(element);
                case CarboHeading.Substructure:
                    return element.isSubstructure ? 0 : 1;
                default:
                    return 0;
            }
        }

        /// <summary>There can be hundreds of these, so they go by the alphabet.</summary>
        private static string HeadingText(CarboGroup row, CarboHeading by)
        {
            return by == CarboHeading.ElementName || by == CarboHeading.ModelMaterial || by == CarboHeading.Grade
                ? GetHeading(row, by) : "";
        }

        /// <summary>The elevation of every level heading.</summary>
        private Dictionary<string, double> GetElevations()
        {
            Dictionary<string, double> result = elementList
                .GroupBy(e => HeadingOf(e, CarboHeading.Level))
                .ToDictionary(g => g.Key, g => g.Min(e => e.Level));

            result[NoLevel] = double.MaxValue;
            return result;
        }
    }
}
