using System;
using System.Collections.Generic;
using System.Linq;

namespace CarboLifeAPI
{
    /// <summary>
    /// What a Revit import could not take in as it was, so it can be said in one message.
    /// Kept free of Revit types so the text can be tested without Revit.
    /// </summary>
    public class CarboImportReport
    {
        /// <summary>The material name of an element that has a volume but no material in Revit.</summary>
        public const string NoMaterialName = "No material";

        /// <summary>The ids of elements that raised an error while they were read.</summary>
        public HashSet<long> Unread { get; } = new HashSet<long>();

        private readonly Dictionary<long, string> noMaterial = new Dictionary<long, string>();
        private readonly Dictionary<long, string> notMeasured = new Dictionary<long, string>();
        private readonly HashSet<string> links = new HashSet<string>();

        public void AddNoMaterial(long id, string category)
        {
            noMaterial[id] = category;
        }

        public void AddNotMeasured(long id, string category)
        {
            notMeasured[id] = category;
        }

        public void AddLink(string name)
        {
            links.Add(name);
        }

        /// <summary>The message for the user, empty when everything came in as it is.</summary>
        public string Text()
        {
            const int maxIds = 20;
            List<string> parts = new List<string>();

            if (Unread.Count > 0)
            {
                parts.Add(Unread.Count + " element(s) could not be read completely. All or part of them is missing from the calculation." +
                    Environment.NewLine + "Element ids: " + string.Join(", ", Unread.Take(maxIds)) + (Unread.Count > maxIds ? ", ..." : ""));
            }

            if (noMaterial.Count > 0)
            {
                parts.Add(noMaterial.Count + " element(s) have no material in Revit: " + perCategory(noMaterial) + "." +
                    Environment.NewLine + "They are counted, with a guessed material. Look for \"" + NoMaterialName +
                    "\" or \"Generic\" and choose the right one.");
            }

            if (notMeasured.Count > 0)
            {
                parts.Add(notMeasured.Count + " element(s) have a material but Revit gives no volume for it, so they are not counted: " +
                    perCategory(notMeasured) + ".");
            }

            if (links.Count > 0)
            {
                parts.Add("Elements in linked models are not counted: " + string.Join(", ", links.OrderBy(n => n)) + "." +
                    Environment.NewLine + "Open a linked model and import it by itself to count it.");
            }

            return string.Join(Environment.NewLine + Environment.NewLine, parts);
        }

        private static string perCategory(Dictionary<long, string> elements)
        {
            return string.Join(", ", elements.Values
                .GroupBy(category => category)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => group.Key)
                .Select(group => group.Key + " " + group.Count()));
        }
    }
}
