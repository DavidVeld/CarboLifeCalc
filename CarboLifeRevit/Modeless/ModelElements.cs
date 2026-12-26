using System;
using System.Collections.Generic;
using System.Windows;
using Autodesk.Revit.DB;
using CarboLifeAPI;
using CarboLifeRevitCompat;

namespace CarboLifeRevit
{
    /// <summary>
    /// Finds the elements of a Carbo Life project in a Revit model.
    ///
    /// By the unique id, because element ids overlap between models: the number of a beam in
    /// one file is a door in the next. Only an element saved without a unique id is still
    /// looked up by its number.
    /// </summary>
    internal sealed class ModelElements
    {
        private readonly Document doc;
        private readonly Dictionary<long, string> guids = new Dictionary<long, string>();
        private readonly Dictionary<long, Element> found = new Dictionary<long, Element>();

        /// <param name="elementIds">The Revit id and unique id of every element of the project.</param>
        public ModelElements(Document document, IEnumerable<KeyValuePair<long, string>> elementIds)
        {
            doc = document;

            foreach (KeyValuePair<long, string> pair in elementIds)
            {
                if (pair.Key <= 0 || guids.ContainsKey(pair.Key))
                    continue;

                guids.Add(pair.Key, pair.Value);

                Element element = Utils.IsRevitUniqueId(pair.Value)
                    ? doc.GetElement(pair.Value)
                    : doc.GetElement(pair.Key.ToElementId());

                if (element != null)
                    found.Add(pair.Key, element);
            }
        }

        /// <summary>The elements of the project that are not in the model.</summary>
        public int Missing
        {
            get { return guids.Count - found.Count; }
        }

        /// <summary>The element, or null when it was deleted or belongs to another model.</summary>
        public Element Find(long id)
        {
            Element element;
            return found.TryGetValue(id, out element) ? element : null;
        }

        /// <summary>
        /// Whether to go on with this project in this model. Asks when most of the project is
        /// not in the model, and stops when nothing of it is.
        /// </summary>
        public bool BelongTogether()
        {
            if (guids.Count == 0)
                return true;

            if (found.Count == 0)
            {
                MessageBox.Show("None of the " + guids.Count + " elements of this project are in the model \"" + doc.Title + "\"." +
                    Environment.NewLine + Environment.NewLine +
                    "The project was made from another model. Nothing was changed.", "Another model", MessageBoxButton.OK);
                return false;
            }

            if (found.Count * 2 >= guids.Count)
                return true;

            return MessageBox.Show("Only " + found.Count + " of the " + guids.Count + " elements of this project are in the model \"" + doc.Title + "\"." +
                Environment.NewLine + Environment.NewLine +
                "The project may have been made from another model. Do you want to continue with the elements that were found?",
                "Another model", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
        }
    }
}
