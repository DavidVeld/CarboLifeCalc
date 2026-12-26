using System;
using System.Collections.Generic;
using System.Linq;

namespace CarboLifeAPI.Data
{
    /// <summary>
    /// Turns the elements of an import into groups with a material.
    /// </summary>
    public static class CarboElementImporter
    {
        /// <summary>
        /// Numbers the elements of a project by the group they belong in, and matches the material
        /// of each group with one in the project's database.
        /// </summary>
        internal static void GroupElements(CarboProject project)
        {
            CarboGroupSettings settings = project.RevitImportSettings;

            //One correction each, or one element's would decide for the whole group.
            foreach (CarboElement element in project.getAllElements)
                element.Correction = element.Correction ?? "";

            Dictionary<string, List<CarboElement>> byKey = new Dictionary<string, List<CarboElement>>();
            List<List<CarboElement>> groups = new List<List<CarboElement>>();

            foreach (CarboElement element in project.getAllElements)
            {
                string key = GetGroupKey(element, settings);
                List<CarboElement> group;

                if (byKey.TryGetValue(key, out group) == false)
                {
                    group = new List<CarboElement>();
                    byKey.Add(key, group);
                    groups.Add(group);
                }

                group.Add(element);
            }

            //Kept together, see CarboElementList.
            project.getAllElements.Clear();

            int id = 2000;

            foreach (List<CarboElement> group in groups)
            {
                foreach (CarboElement element in group)
                {
                    CarboGroup.StartImportedGroup(element);
                    element.GroupId = id;
                    project.getAllElements.Add(element);
                }

                id++;
            }

            Utils.MatchLogDelete();

            foreach (CarboGroup group in project.getGroupList)
            {
                string grade = GradeOf(group);

                group.getDescription(settings, grade);
                MatchMaterial(group, grade, project.CarboDatabase);
            }

            //One buffered write for the whole import, instead of a file operation per candidate.
            Utils.MatchLogFlush();
        }

        /// <summary>
        /// What decides whether two imported elements share a group. The settings say which of it
        /// matters; the category, the material, the phase and the correction always do.
        ///
        /// CarboProject.belongTogether asks the same question for an update.
        /// </summary>
        private static string GetGroupKey(CarboElement element, CarboGroupSettings settings)
        {
            List<string> parts = new List<string>
            {
                element.Category,
                element.MaterialName,
                element.isDemolished.ToString(),
                element.isExisting.ToString(),

                //Always: it changes the volume, so elements with another one cannot share a group.
                element.Correction
            };

            if (settings.IncludeSubStructure == true)
                parts.Add(element.isSubstructure.ToString());

            if (settings.IncludeAdditionalParameter == true)
                parts.Add(element.AdditionalData);

            if (settings.IncludeGradeParameter == true)
                parts.Add(element.Grade);

            if (settings.mapReinforcement == true)
                parts.Add(element.rcDensity.ToString("R", System.Globalization.CultureInfo.InvariantCulture));

            //With their lengths in front, so no two lists of parts can give the same text.
            return string.Concat(parts.Select(p => (p == null ? -1 : p.Length) + ":" + p + "|"));
        }

        /// <summary>The grade its elements share. Not that of one of them when they differ.</summary>
        private static string GradeOf(CarboGroup group)
        {
            string grade = group.Lines[0].Grade ?? "";

            return group.Lines.All(e => (e.Grade ?? "") == grade) ? grade : "";
        }

        private static void MatchMaterial(CarboGroup group, string grade, CarboDatabase materialData)
        {
            CarboElement first = group.AllElements[0];

            CarboMatchResult match = materialData.FindMatch(new CarboLookup()
            {
                Name = first.MaterialName,
                MaterialClass = first.MaterialCategoryName,
                Grade = grade,
                ElementCategory = group.Category,
                TemplateName = materialData.templateName
            });

            //An Unmatched result is the zero ECI sentinel, which exists to say "there is
            //no answer here", not to be applied. Writing it onto the group would price a
            //group of real geometry at zero carbon with nothing to show the user why, so
            //the group keeps whatever material it already had and is flagged instead.
            if (match.IsUnmatched == false)
                group.setMaterial(match.Material);

            //Anything the matcher is not confident about is surfaced on the group, so a
            //weak mapping is visible in the UI rather than silently folded into a total.
            //One call records the score, the review note and the note on the description,
            //and it is the same call the mapping file and the material mapper use later,
            //so a group re-decided afterwards cannot end up wearing two provenance notes.
            group.SetMaterialProvenance(CarboMaterialSource.AutoMatched, match.Confidence,
                match.IsReliable ? "" : (match.Explanation ?? "Matched with low confidence."));
        }
    }
}
