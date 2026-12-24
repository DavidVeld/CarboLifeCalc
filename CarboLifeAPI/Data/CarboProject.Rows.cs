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
        Level,
        Phase,
        Substructure,
        AdditionalData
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
        public List<CarboGroup> GetRows(CarboHeading by, CarboHeading thenBy = CarboHeading.None)
        {
            Dictionary<string, double> elevations = GetElevations();
            double total = getGroupList.Sum(g => g.EC);
            List<CarboGroup> rows = new List<CarboGroup>();

            foreach (CarboGroup group in getGroupList)
            {
                var parts = group.Lines
                    .GroupBy(e => new { First = HeadingOf(e, by), Second = HeadingOf(e, thenBy) })
                    .Select(g => g.ToList()).ToList();

                if (parts.Count == 1)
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
            return rows
                .OrderBy(r => HeadingOrder(r, by, elevations))
                .ThenBy(r => HeadingOrder(r, thenBy, elevations))
                .ToList();
        }

        /// <summary>The heading a row of GetRows goes under.</summary>
        public static string GetHeading(CarboGroup row, CarboHeading by)
        {
            return HeadingOf(row.Lines[0], by);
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
                case CarboHeading.Level:
                    return TextOr(element.LevelName, NoLevel);
                case CarboHeading.Phase:
                    return Phases[PhaseOf(element)];
                case CarboHeading.Substructure:
                    return element.isSubstructure ? "Substructure" : "Superstructure";
                case CarboHeading.AdditionalData:
                    return TextOr(element.AdditionalData, "No additional data");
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
