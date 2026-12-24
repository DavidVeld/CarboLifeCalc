using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CarboLifeAPI.Data
{
    /// <summary>
    /// Every element of a project: the one place its quantities are kept. It hands out the LineIds
    /// and tells the project when its groups have to be worked out again.
    ///
    /// The order matters to the screen and the reports, which show the groups in the order their
    /// first element has here.
    /// </summary>
    public class CarboElementList : Collection<CarboElement>
    {
        private readonly Dictionary<int, CarboElement> byLineId = new Dictionary<int, CarboElement>();
        private int lastLineId;

        internal bool GroupsAreStale { get; private set; } = true;

        internal void MarkGroupsStale()
        {
            GroupsAreStale = true;
        }

        internal void MarkGroupsCurrent()
        {
            GroupsAreStale = false;
        }

        /// <summary>The element with this LineId, null when there is none.</summary>
        public CarboElement FindLine(int lineId)
        {
            CarboElement found;
            return byLineId.TryGetValue(lineId, out found) ? found : null;
        }

        /// <summary>
        /// Adds an element next to the ones it shares a group with, so a group stays where it is on
        /// screen when elements come and go. A new group goes last.
        /// </summary>
        internal void AddToGroup(CarboElement element)
        {
            for (int i = Count - 1; i >= 0; i--)
            {
                if (this[i].GroupId == element.GroupId)
                {
                    Insert(i + 1, element);
                    return;
                }
            }

            Add(element);
        }

        /// <summary>Takes out several elements in one pass.</summary>
        internal void RemoveLines(IEnumerable<CarboElement> elements)
        {
            HashSet<CarboElement> leaving = new HashSet<CarboElement>(elements.Where(e => e.ownerList == this));

            if (leaving.Count == 0)
                return;

            List<CarboElement> staying = this.Where(e => leaving.Contains(e) == false).ToList();

            foreach (CarboElement element in leaving)
                Release(element);

            //Straight to the storage: none of the ones that stay change owner or number.
            Items.Clear();
            foreach (CarboElement element in staying)
                Items.Add(element);

            MarkGroupsStale();
        }

        protected override void InsertItem(int index, CarboElement item)
        {
            Adopt(item);
            base.InsertItem(index, item);
        }

        protected override void SetItem(int index, CarboElement item)
        {
            if (ReferenceEquals(this[index], item))
                return;

            Release(this[index]);
            Adopt(item);
            base.SetItem(index, item);
        }

        protected override void RemoveItem(int index)
        {
            Release(this[index]);
            base.RemoveItem(index);
        }

        protected override void ClearItems()
        {
            foreach (CarboElement element in this)
                element.ownerList = null;

            byLineId.Clear();
            MarkGroupsStale();
            base.ClearItems();
        }

        private void Adopt(CarboElement element)
        {
            if (element == null)
                throw new ArgumentNullException("element");

            //In two lists at once, a change made in one project would silently change the other.
            if (element.ownerList != null)
                throw new InvalidOperationException("The element is in a project already. Add a copy of it, see CarboElement.CopyMe.");

            if (element.LineId <= 0 || byLineId.ContainsKey(element.LineId))
                element.LineId = lastLineId + 1;

            lastLineId = Math.Max(lastLineId, element.LineId);

            byLineId.Add(element.LineId, element);
            element.ownerList = this;
            MarkGroupsStale();
        }

        private void Release(CarboElement element)
        {
            byLineId.Remove(element.LineId);
            element.ownerList = null;
            MarkGroupsStale();
        }
    }
}
