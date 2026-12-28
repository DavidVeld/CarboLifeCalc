using Autodesk.Revit.DB;
using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Ribbon;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CarboLifeUI.UI
{
    /// <summary>
    /// Interaction logic for DataViewer.xaml
    /// </summary>
    public partial class DataViewer : UserControl
    {
        public CarboProject CarboLifeProject;

        public DataViewer()
        {
            try
            {
                InitializeComponent();
            }
            catch(Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void UserControl_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            try
            {

                DependencyObject parent = VisualTreeHelper.GetParent(this);
                Window parentWindow = Window.GetWindow(parent);
                CarboLifeMainWindow mainViewer = parentWindow as CarboLifeMainWindow;

                if (mainViewer != null)
                    CarboLifeProject = mainViewer.getCarbonLifeProject();

                if (CarboLifeProject != null)
                {
                    if (IsVisible)
                        RecallHeadings();

                    //A project Is loaded, Proceed to next
                    SetupInterFace();
                    HideRibbonThing();
                }

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void HideRibbonThing()
        {
            /*
            PropertyInfo pi = typeof(Ribbon).GetProperty("QatAbove", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo mi = pi.GetGetMethod(true);
            QuickAccessToolBar quat = (QuickAccessToolBar)mi.Invoke(ribbon, new object[0]);
            if (quat == null)
            {
                return;
            }

            StackPanel stackPanel = (StackPanel)VisualTreeHelper.GetChild(quat, 0);
            foreach (object child in stackPanel.Children)
            {
                if (child is QuickAccessToolBarCustomizeButton)
                {
                    ((QuickAccessToolBarCustomizeButton)child).Visibility = Visibility.Hidden;
                }
            }
            */
        }

        private void SetupInterFace()
        {
            try
            {
                //ShowRows owns ItemsSource, and refreshData also fills in the TOTAL label,
                //which used to sit on its placeholder text until the first recalculation.
                refreshData();

                //Load images
                string _path = System.Reflection.Assembly.GetExecutingAssembly().Location;
                string imgpath = System.IO.Path.GetDirectoryName(_path);

            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void Dgv_Overview_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CarboGroup carboGroup = (CarboGroup)dgv_Overview.SelectedItem;
            if (carboGroup != null)
                ShowElements(carboGroup);
        }

        /// <summary>The columns the elements are sorted by, for the next list too.</summary>
        private List<SortDescription> elementSorting = new List<SortDescription>();

        /// <summary>
        /// Shows the elements of a row, sorted by the column that was clicked before. When they are
        /// there already the selected ones stay selected.
        /// </summary>
        private void ShowElements(CarboGroup row)
        {
            dgv_Elements.CommitEdit(DataGridEditingUnit.Row, true);

            IReadOnlyList<CarboElement> shown = dgv_Elements.ItemsSource as IReadOnlyList<CarboElement>;
            IReadOnlyList<CarboElement> elements = row == null ? null : row.AllElements;

            if (shown != null && elements != null && shown.SequenceEqual(elements))
            {
                CarboElement current = dgv_Elements.IsKeyboardFocusWithin ? dgv_Elements.CurrentCell.Item as CarboElement : null;
                DataGridColumn column = dgv_Elements.CurrentCell.Column;

                dgv_Elements.Items.Refresh();

                if (current != null && column != null)
                    FocusCell(dgv_Elements, current, column);

                return;
            }

            if (shown != null)
                elementSorting = dgv_Elements.Items.SortDescriptions.ToList();

            dgv_Elements.ItemsSource = elements;

            if (elements == null || elementSorting.Count == 0)
                return;

            dgv_Elements.Items.SortDescriptions.Clear();

            foreach (SortDescription sort in elementSorting)
                dgv_Elements.Items.SortDescriptions.Add(sort);

            foreach (DataGridColumn column in dgv_Elements.Columns)
            {
                column.SortDirection = elementSorting.Where(d => d.PropertyName == column.SortMemberPath)
                    .Select(d => (ListSortDirection?)d.Direction).FirstOrDefault();
            }
        }

        /// <summary>
        /// A tick was changed. It is in the element at once, not when the row is left: a click on
        /// the ribbon or on a column title does not leave the row, and lost it.
        /// </summary>
        private void Dgv_Elements_SourceUpdated(object sender, DataTransferEventArgs e)
        {
            //When the click is done with: this makes new cells.
            Dispatcher.BeginInvoke(new Action(() => ApplyAndRefresh()), DispatcherPriority.Background);
        }

        /// <summary>
        /// The Delete key takes the selected elements out of the project. The grid shows a list made
        /// for it, so removing the rows there would leave the elements in the calculation.
        /// </summary>
        private void Dgv_Elements_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Delete || e.OriginalSource is TextBox)
                return;

            List<CarboElement> selected = dgv_Elements.SelectedItems.OfType<CarboElement>().ToList();

            if (selected.Count == 0)
                return;

            e.Handled = true;
            CarboLifeProject.RemoveElements(selected);
            ApplyAndRefresh();
        }

        private void Btn_Calculate_Click(object sender, RoutedEventArgs e)
        {
            Calculate();
        }

        private void Calculate()
        {
            CarboLifeProject.CalculateProject();
            refreshData();
        }

        /// <summary>
        /// Deletes the selected groups.
        ///
        /// Wired to Click, not PreviewMouseDown. A destructive action on mouse-down fires while
        /// the button is still held, so pressing and dragging away still deleted; and being a
        /// tunnelling preview event it ran before the button's own behaviour.
        /// </summary>
        private void Mnu_DeleteGroup_Click(object sender, RoutedEventArgs e)
        {
            var selectedGroups = dgv_Overview.SelectedItems.Cast<CarboGroup>().ToList();

            if (!selectedGroups.Any())
            {
                MessageBox.Show("Please select one or more groups to delete.",
                                "No Selection",
                                MessageBoxButton.OK,
                                MessageBoxImage.Information);
                return;
            }

            // Confirm deletion
            var confirm = MessageBox.Show(
                $"Are you sure you want to delete {selectedGroups.Count} group(s)?" + (selectedGroups.Any(g => g.IsPart)
                    ? " Of a group that is under several headings, or not shown whole because of the filter, only the selected part is deleted." : ""),
                "Confirm Deletion",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
                return;

            // Perform deletion
            foreach (var carboGroup in selectedGroups)
            {
                CarboLifeProject.DeleteGroup(carboGroup);
            }

            CarboLifeProject.CalculateProject();
            refreshData();

            // Notify completion
            MessageBox.Show($"{selectedGroups.Count} group(s) deleted successfully.",
                            "Deletion Complete",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
        }

        /// <summary>
        /// Recalculates the project and puts the result on screen.
        ///
        /// Anything that changes a group, a material or an element should call this rather than
        /// refreshData: that only shows what is already there, so a handler that refreshed without
        /// recalculating left the grid looking updated while the numbers and the TOTAL label were
        /// still the previous ones. The placeholder on that label - "TOTAL: xxx tCO₂e (Recalculate
        /// to refresh)" - is what that used to feel like.
        /// </summary>
        /// <param name="selection">The rows to select, null for the ones that are selected now</param>
        private void ApplyAndRefresh(List<RowKey> selection = null)
        {
            if (CarboLifeProject == null)
                return;

            CarboLifeProject.CalculateProject();
            refreshData(selection);
        }

        public void refreshData()
        {
            refreshData(null);
        }

        private void refreshData(List<RowKey> selection)
        {
            if (CarboLifeProject == null)
                return;

            //A cell still in edit blocks the collection view from refreshing. Under headings the grid
            //deselects the row when that ends.
            List<CarboGroup> selected = dgv_Overview.SelectedItems.OfType<CarboGroup>().ToList();
            dgv_Overview.CommitEdit(DataGridEditingUnit.Row, true);

            //Where the user was, so the grid stops jumping back to the top and losing the row
            //they were working on every time a value changes.
            if (selection == null)
                selection = selected.Select(KeyOf).ToList();

            double scrollOffset = GetVerticalScrollOffset(dgv_Overview);

            ShowRows();

            UpdateTotalLabel();

            RestoreSelection(selection, scrollOffset);
        }

        /// <summary>
        /// Puts the project total on the label. One place, so no path can leave it stale.
        /// </summary>
        private void UpdateTotalLabel()
        {
            double totals = 0;

            if (CarboLifeProject != null && CarboLifeProject.getGroupList != null
                && CarboLifeProject.getGroupList.Count > 0)
            {
                totals = CarboLifeProject.getTotalsGroup().EC;
            }

            string text = "TOTAL: " + Math.Round(totals, 2) + " tCO₂e";

            if (string.IsNullOrWhiteSpace(txt_Filter.Text) == false)
            {
                text += "      FILTERED: " + Math.Round(rows.Sum(r => r.EC), 2) + " tCO₂e in " + rows.Count + (rows.Count == 1 ? " row" : " rows")
                    + ". The rest is not shown, but it is in the total.";
            }

            lbl_Total.Content = text;
        }

        /// <summary>
        /// What a row is recognised by after a refresh, which makes new rows for the parts of a
        /// group. See CarboProject.GetRows.
        /// </summary>
        private struct RowKey
        {
            public int GroupId;
            public string Heading;
            public string InnerHeading;
        }

        private RowKey KeyOf(CarboGroup row)
        {
            return new RowKey
            {
                GroupId = row.Id,
                Heading = CarboProject.GetHeading(row, groupBy),
                InnerHeading = CarboProject.GetHeading(row, thenBy)
            };
        }

        private List<RowKey> GetSelectedRows()
        {
            return dgv_Overview.SelectedItems.OfType<CarboGroup>().Select(KeyOf).ToList();
        }

        /// <summary>
        /// Reselects the rows that were selected before the refresh and scrolls back to where the
        /// user was. A key without a heading selects the first row of its group.
        /// </summary>
        private void RestoreSelection(List<RowKey> selection, double scrollOffset)
        {
            if (selection == null || selection.Count == 0)
            {
                ShowElements(dgv_Overview.SelectedItem as CarboGroup);
                return;
            }

            try
            {
                List<CarboGroup> selected = rows.Where(r => selection.Contains(KeyOf(r)))
                    .Concat(selection.Where(k => k.Heading == null)
                        .Select(k => rows.FirstOrDefault(r => r.Id == k.GroupId)).Where(r => r != null))
                    .Distinct().ToList();

                dgv_Overview.SelectedItems.Clear();

                foreach (CarboGroup row in selected)
                    dgv_Overview.SelectedItems.Add(row);

                //The element grid below follows the selection, so put it back too.
                ShowElements(selected.FirstOrDefault());

                SetVerticalScrollOffset(dgv_Overview, scrollOffset);
            }
            catch
            {
                //Losing the selection is not worth an error dialog.
            }
        }

        private static double GetVerticalScrollOffset(DependencyObject grid)
        {
            ScrollViewer viewer = FindScrollViewer(grid);
            return viewer != null ? viewer.VerticalOffset : 0;
        }

        private static void SetVerticalScrollOffset(DependencyObject grid, double offset)
        {
            if (offset <= 0)
                return;

            ScrollViewer viewer = FindScrollViewer(grid);

            if (viewer != null)
                viewer.ScrollToVerticalOffset(offset);
        }

        /// <summary>
        /// The DataGrid's own scroll viewer, which only exists once the template has been applied.
        /// </summary>
        private static ScrollViewer FindScrollViewer(DependencyObject parent)
        {
            if (parent == null)
                return null;

            ScrollViewer found = parent as ScrollViewer;

            if (found != null)
                return found;

            int count = VisualTreeHelper.GetChildrenCount(parent);

            for (int i = 0; i < count; i++)
            {
                ScrollViewer child = FindScrollViewer(VisualTreeHelper.GetChild(parent, i));

                if (child != null)
                    return child;
            }

            return null;
        }

        private void Btn_Material_Click(object sender, RoutedEventArgs e)
        {

            if (dgv_Overview.SelectedItems.Count > 0)
            {
                try
                {
                    //Select all the groups
                    var selectedItems = dgv_Overview.SelectedItems;
                    IList<CarboGroup> selectedGroups = new List<CarboGroup>();

                    // ... Add all Names to a List.
                    foreach (var item in selectedItems)
                    {
                        CarboGroup cg = item as CarboGroup;
                        selectedGroups.Add(cg);
                    }

                    if (selectedGroups.Count > 0)
                    {
                        CarboGroup carboGroup = selectedGroups[0];

                        MaterialSelector materialEditor = new MaterialSelector(carboGroup.Material.Name, CarboLifeProject.CarboDatabase);
                        materialEditor.ShowDialog();
                        //If okay change the materials and re-calculate project
                        if (materialEditor.isAccepted == true)
                        {
                            foreach (CarboGroup cg in selectedGroups)
                            {
                                //Nothing for the reinforcement of a group that was just made timber.
                                CarboLifeProject.UpdateMaterial(CarboLifeProject.GetOwnGroup(cg), materialEditor.selectedMaterial);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
            }





            CarboLifeProject.CalculateProject();
            refreshData();

        }

        private void Mnu_NewGroup_Click(object sender, RoutedEventArgs e)
        {
            CarboLifeProject.CreateNewGroup();
            ClearFilter();
            ApplyAndRefresh();
        }

        //A second Mnu_DeleteGroup_Click taking RoutedEventArgs used to live here. It was never
        //wired to anything - the XAML pointed at the MouseButtonEventArgs overload - and it
        //deleted a single group with no confirmation, so it would have been the worse of the two
        //had anyone connected it.

        /// <summary>
        /// The text a cell held before its editor opened. Opening a cell and leaving it without
        /// typing still ends an edit, and the volume warning below used to fire for that too.
        /// </summary>
        private string cellTextAtEditStart = null;

        private bool isEditingCell = false;

        /// <summary>A cell was changed and what depends on it is not on screen yet.</summary>
        private bool refreshAfterEdit = false;

        private void Dgv_Overview_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            //From the cell, not from the editor: when typing opens it, the first key is in there.
            TextBlock t = e.Column.GetCellContent(e.Row) as TextBlock;
            cellTextAtEditStart = t == null ? null : t.Text;
            isEditingCell = true;
        }

        /// <summary>
        /// Brings the other rows and the total in line with a cell that was changed: the
        /// reinforcement goes by the volume of its concrete, and every row has a share of the
        /// total. Not while the user is in the next cell, the edit there ends with this too.
        /// </summary>
        private void RefreshAfterEdit()
        {
            if (refreshAfterEdit == false || isEditingCell == true)
                return;

            refreshAfterEdit = false;

            bool hadFocus = dgv_Overview.IsKeyboardFocusWithin;
            DataGridColumn column = dgv_Overview.CurrentCell.Column;
            CarboGroup row = dgv_Overview.CurrentCell.Item as CarboGroup;
            RowKey key = row == null ? new RowKey() : KeyOf(row);

            ApplyAndRefresh();

            if (hadFocus == true && row != null && column != null)
                FocusCell(dgv_Overview, rows.FirstOrDefault(r => KeyOf(r).Equals(key)), column);
        }

        /// <summary>Puts the keyboard back in a cell, so typing goes on where it was.</summary>
        private static void FocusCell(DataGrid grid, object row, DataGridColumn column)
        {
            if (row == null)
                return;

            grid.ScrollIntoView(row, column);
            grid.UpdateLayout();
            grid.CurrentCell = new DataGridCellInfo(row, column);

            FrameworkElement content = column.GetCellContent(row);
            DataGridCell cell = content == null ? null : content.Parent as DataGridCell;

            if (cell != null)
                cell.Focus();
        }

        private void Dgv_Overview_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            ApplyCell(e);

            isEditingCell = false;

            //After the binding, which writes a description or a category when this is done, and before
            //the undo step, which has to have the new totals in it.
            Dispatcher.BeginInvoke(new Action(RefreshAfterEdit), DispatcherPriority.Loaded);
        }

        private void ApplyCell(DataGridCellEditEndingEventArgs e)
        {
            //Escape: nothing to apply and nothing to warn about.
            if (e.EditAction == DataGridEditAction.Cancel)
                return;

            //Opened and left without typing. The cell shows a rounded number, so what is in the box
            //is not written back either.
            TextBox editedBox = e.EditingElement as TextBox;

            if (editedBox != null && cellTextAtEditStart != null && editedBox.Text == cellTextAtEditStart)
            {
                BindingExpression binding = editedBox.GetBindingExpression(TextBox.TextProperty);

                if (binding != null)
                    binding.UpdateTarget();

                return;
            }

            refreshAfterEdit = true;

            //The grid shows numbers invariant ("12.345"), so they are read back invariant first.
            //Utils.ConvertMeToDouble defers "12.345" to the machine culture: 12345 on de-DE.

            if (dgv_Overview != null)
            {
                CarboGroup carboGroup = e.Row.Item as CarboGroup;

                if (carboGroup != null)
                {
                    TextBox t = e.EditingElement as TextBox;
                    DataGridColumn dgc = e.Column;

                    //Part of a group gets a group of its own before it is changed. The row stays on
                    //the same elements, so the edit below, or the binding, reaches only those. The
                    //volume of elements cannot be typed over.
                    if (dgc.Header.ToString().StartsWith("Volume") == false)
                        CarboLifeProject.GetOwnGroup(carboGroup);

                    if (t != null)
                    {
                        //Corrections:
                        if (dgc.Header.ToString().StartsWith("Correction"))
                        {
                            string textExpression = t.Text;
                            if (Utils.isValidExpression(textExpression) == true)
                            {
                                carboGroup.Correction = textExpression;
                                carboGroup.CalculateTotals();
                            }
                            else
                            {
                                carboGroup.Correction = "";
                                carboGroup.CalculateTotals();
                            }
                        }
                        if (dgc.Header.ToString().StartsWith("Volume"))
                        {
                            if (carboGroup.AllElements.Count > 0)
                            {
                                MessageBox.Show("The volume of this group is calculated using the elements' volumes extracted from the 3D model," + Environment.NewLine + " you need to purge the elements before overriding the volume");
                                carboGroup.CalculateTotals();

                                //System.Threading.Thread.Sleep(500);
                                //Calculate();
                            }
                            else
                            {
                                double volumeEdit;
                                if (DataExportUtils.TryReadCsvDouble(t.Text, out volumeEdit) == true)
                                {
                                    carboGroup.Volume = volumeEdit;

                                    carboGroup.CalculateTotals();
                                }
                            }
                        }
                        //Waste
                        //Corrections:
                        if (dgc.Header.ToString().StartsWith("Waste"))
                        {
                            double wastevalue;
                            if (DataExportUtils.TryReadCsvDouble(t.Text, out wastevalue) == true)
                            {
                                carboGroup.Waste = wastevalue;

                                carboGroup.CalculateTotals();
                            }
                        }
                        //Additional:
                        if (dgc.Header.ToString().StartsWith("Additional"))
                        {
                            double additional;
                            if (DataExportUtils.TryReadCsvDouble(t.Text, out additional) == true)
                            {
                                carboGroup.Additional = additional;

                                carboGroup.CalculateTotals();
                            }
                        }

                        //B4:
                        if (dgc.Header.ToString().StartsWith("Group"))
                        {
                            double b4 = DataExportUtils.ReadCsvDouble(t.Text);
                            if (b4 != 0)
                            {
                                CarboB1B7Properties inUse = carboGroup.inUseProperties;
                                inUse.B4 = b4;
                                carboGroup.inUseProperties = inUse;

                                carboGroup.CalculateTotals();
                            }
                        }
                        //The below triggers an error when switching cells too fast, no idea why need to resolve.
                        //dgv_Overview.ItemsSource = null;
                        //dgv_Overview.ItemsSource = CarboLifeProject.getGroupList;
                        //SortData();
                    }
                }
            }
        }

        private void Mnu_DuplicateGroup_Click(object sender, RoutedEventArgs e)
        {
            CarboGroup carboGroup = (CarboGroup)dgv_Overview.SelectedItem;
            if (carboGroup != null)
            {
                CarboLifeProject.DuplicateGroup(carboGroup);
            }
            ApplyAndRefresh();
        }

        private void Mnu_PurgeElements_Click(object sender, RoutedEventArgs e)
        {
            List<CarboGroup> selected = dgv_Overview.SelectedItems.OfType<CarboGroup>().Where(g => g.AllElements.Count > 0).ToList();

            if (selected.Count == 0)
            {
                MessageBox.Show("Please select one or more rows with elements.", "Purge elements", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            MessageBoxResult result = MessageBox.Show("Do you really want to replace the " + selected.Sum(g => g.AllElements.Count) + " elements in " +
                (selected.Count == 1 ? "this row" : "these " + selected.Count + " rows") + " by their volume? The link with the model is lost.",
                "Purge elements", MessageBoxButton.YesNo, MessageBoxImage.Warning);

            if (result != MessageBoxResult.Yes)
                return;

            foreach (CarboGroup row in selected)
            {
                CarboGroup group = CarboLifeProject.GetOwnGroup(row);

                if (group != null)
                    CarboLifeProject.PurgeElements(group);
            }

            ApplyAndRefresh();
        }

        private void Mnu_Reinforce_Click(object sender, RoutedEventArgs e)
        {
            if (dgv_Overview.SelectedItems.Count > 0)
            {
                var selectedItems = dgv_Overview.SelectedItems;
                IList<CarboGroup> selectedGroups = new List<CarboGroup>();

                // ... Add all Names to a List.
                foreach (var item in selectedItems)
                {
                    CarboGroup cg = item as CarboGroup;
                    selectedGroups.Add(cg);
                }

                //One typed volume, so the volumes of the other groups can be added to it.
                CarboGroup bufferGroup = selectedGroups[0].Clone() as CarboGroup;

                for (int i = 1; i <= (selectedGroups.Count - 1); i++)
                {
                    CarboGroup carboGroupTemp = selectedGroups[i];
                    bufferGroup.Volume += carboGroupTemp.Volume;
                }

                if (bufferGroup != null)
                {
                    ReinforcementWindow reinforementWindow = new ReinforcementWindow(CarboLifeProject.CarboDatabase, bufferGroup);
                    reinforementWindow.ShowDialog();

                    if (reinforementWindow.isAccepted == true)
                    {
                        if (reinforementWindow.createNew == true)
                        {
                            CarboLifeProject.AddGroup(reinforementWindow.reinforcementGroup);
                            ClearFilter();
                        }
                        else
                        {
                            foreach (CarboGroup row in selectedGroups)
                            {
                                CarboGroup cg = CarboLifeProject.GetOwnGroup(row);
                                if (cg != null)
                                {
                                    cg.Additional = reinforementWindow.addtionalValue;
                                    cg.AdditionalDescription = reinforementWindow.additionalDescription;
                                }

                            }

                            AskToCountAdditional();
                        }

                    }
                }
            }

            CarboLifeProject.CalculateProject();
            refreshData();
        }

        /// <summary>
        /// Additional carbon is off in a new project, and then what was just entered does nothing.
        /// Asked, because the switch counts every other additional value in the project too.
        /// </summary>
        private void AskToCountAdditional()
        {
            if (CarboLifeProject.calculateAdd == true)
                return;

            MessageBoxResult result = MessageBox.Show("The reinforcement was entered as additional carbon, but additional carbon is switched off in this project, so it is not in the total." +
                Environment.NewLine + Environment.NewLine + "Do you want to switch it on?", "Additional carbon", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
                CarboLifeProject.calculateAdd = true;
        }

        private void Mnu_Metaldeck_Click(object sender, RoutedEventArgs e)
        {
            if (dgv_Overview.SelectedItems.Count > 1)
            {
                MessageBox.Show("Please select a single group", "Metal deck", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            CarboGroup carboGroup = (CarboGroup)dgv_Overview.SelectedItem;

            if (carboGroup != null)
            {
                ProfileWindow ProfileWindowWindow = new ProfileWindow(CarboLifeProject.CarboDatabase, carboGroup);
                ProfileWindowWindow.ShowDialog();

                if (ProfileWindowWindow.isAccepted == true && MayReplaceCorrection(carboGroup) == true)
                {
                    CarboGroup concrete = CarboLifeProject.GetOwnGroup(carboGroup);

                    concrete.Correction = ProfileWindowWindow.correction;
                    concrete.Description += " - Corrected volume";

                    CarboLifeProject.AddGroup(ProfileWindowWindow.profileGroup);
                    ClearFilter();
                }
            }
            ApplyAndRefresh();
        }

        private static bool MayReplaceCorrection(CarboGroup carboGroup)
        {
            if (string.IsNullOrWhiteSpace(carboGroup.Correction))
                return true;

            return MessageBox.Show("This group already has the correction \"" + carboGroup.Correction + "\"." +
                Environment.NewLine + Environment.NewLine + "Do you want to replace it with that of the metal deck? With No nothing is changed.",
                "Metal deck", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }

        // ---- Headings ----

        private static readonly Dictionary<string, CarboHeading> headings = new Dictionary<string, CarboHeading>
        {
            { "None", CarboHeading.None },
            { "Category", CarboHeading.Category },
            { "Material", CarboHeading.Material },
            { "Material type", CarboHeading.MaterialType },
            { "Level", CarboHeading.Level },
            { "Phase", CarboHeading.Phase },
            { "Substructure", CarboHeading.Substructure },
            { "Additional data", CarboHeading.AdditionalData },
            { "Element name", CarboHeading.ElementName },
            { "Model material", CarboHeading.ModelMaterial },
            { "Grade", CarboHeading.Grade }
        };

        private CarboHeading groupBy = CarboHeading.Category;
        private CarboHeading thenBy = CarboHeading.None;

        /// <summary>What the grid shows, see CarboProject.GetRows. Refilled, never replaced.</summary>
        private readonly List<CarboGroup> rows = new List<CarboGroup>();

        /// <summary>The one collection view on the rows, only made again for other headings.</summary>
        private ListCollectionView rowView;

        /// <summary>The headings the user closed. A refresh makes new ones, which start open.</summary>
        private readonly HashSet<string> closedHeadings = new HashSet<string>();

        private void Headings_SelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            //Also raised while the window is being built, before the second list exists.
            if (gal_GroupBy == null || gal_ThenBy == null)
                return;

            //The rows are about to change, the groups they belong to are not.
            List<RowKey> selection = GetSelectedRows()
                .Select(k => new RowKey { GroupId = k.GroupId }).Distinct().ToList();

            groupBy = GetHeadingChoice(gal_GroupBy);
            thenBy = GetHeadingChoice(gal_ThenBy);

            if (groupBy == CarboHeading.None)
                groupBy = thenBy;

            if (thenBy == groupBy)
                thenBy = CarboHeading.None;

            closedHeadings.Clear();
            closedUnfiltered.Clear();
            rowView = null;

            refreshData(selection);

            //The same distance from the top is another place now.
            if (dgv_Overview.SelectedItem != null)
                dgv_Overview.ScrollIntoView(dgv_Overview.SelectedItem);

            if (headingsRecalled == true)
                CarboSettings.RememberHeadings(gal_GroupBy.SelectedValue as string, gal_ThenBy.SelectedValue as string);
        }

        private bool headingsRecalled = false;

        /// <summary>Starts with the headings the user had the last time.</summary>
        private void RecallHeadings()
        {
            if (headingsRecalled == true)
                return;

            CarboSettings settings = new CarboSettings().Load();

            if (headings.ContainsKey(settings.tableGroupBy ?? ""))
                gal_GroupBy.SelectedValue = settings.tableGroupBy;

            if (headings.ContainsKey(settings.tableThenBy ?? ""))
                gal_ThenBy.SelectedValue = settings.tableThenBy;

            headingsRecalled = true;
        }

        // ---- Sorting and filtering ----

        private CarboRowSort sortBy = CarboRowSort.None;
        private bool sortDescending = false;

        /// <summary>
        /// Sorts by the column that was clicked: numbers from the largest, text from A. The second
        /// click turns it round and the third goes back to the order of the project. Not left to
        /// the grid, which would sort through the headings.
        /// </summary>
        private void Dgv_Overview_Sorting(object sender, DataGridSortingEventArgs e)
        {
            e.Handled = true;

            CarboRowSort clicked;

            if (Enum.TryParse(e.Column.SortMemberPath, out clicked) == false)
                return;

            bool firstWay = CarboProject.IsText(clicked) == false;

            if (clicked != sortBy)
            {
                sortBy = clicked;
                sortDescending = firstWay;
            }
            else if (sortDescending == firstWay)
                sortDescending = !firstWay;
            else
                sortBy = CarboRowSort.None;

            refreshData();
        }

        private void MarkSortedColumn()
        {
            foreach (DataGridColumn column in dgv_Overview.Columns)
            {
                bool isSorted = sortBy != CarboRowSort.None && column.SortMemberPath == sortBy.ToString();

                column.SortDirection = isSorted == false ? (ListSortDirection?)null
                    : sortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
            }
        }

        private readonly UiDebouncer filterDelay = new UiDebouncer(300);

        /// <summary>The filter that the rows on screen were made with.</summary>
        private string shownFilter = "";

        /// <summary>What was selected before the filter hid it.</summary>
        private List<RowKey> selectionToFind = new List<RowKey>();

        /// <summary>The headings that were closed before there was a filter.</summary>
        private readonly HashSet<string> closedUnfiltered = new HashSet<string>();

        /// <summary>Filters when the user stops typing for a moment.</summary>
        private void Txt_Filter_TextChanged(object sender, TextChangedEventArgs e)
        {
            filterDelay.Poke(() =>
            {
                List<RowKey> selected = GetSelectedRows();

                if (selected.Count > 0)
                    selectionToFind = selected;

                refreshData(selectionToFind);
            });
        }

        /// <summary>A button is for the rows that go with the filter as it is now.</summary>
        private void Rbn_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            filterDelay.Flush();
        }

        /// <summary>
        /// For a new group, which the filter would hide: it would look as if nothing had happened.
        /// The caller refreshes.
        /// </summary>
        private void ClearFilter()
        {
            txt_Filter.Text = "";
            filterDelay.Cancel();
        }

        /// <summary>For another project. It is shown when the page is.</summary>
        public void ForgetFilter()
        {
            ClearFilter();
            shownFilter = "";
            closedHeadings.Clear();
            closedUnfiltered.Clear();
            selectionToFind.Clear();
        }

        /// <summary>
        /// Opens the headings for a new filter, so what it finds can be seen, and closes them again
        /// when it is gone.
        /// </summary>
        private void SetHeadingsForFilter()
        {
            string filter = txt_Filter.Text.Trim();

            if (filter == shownFilter)
                return;

            if (shownFilter == "")
            {
                closedUnfiltered.Clear();
                closedUnfiltered.UnionWith(closedHeadings);
            }

            closedHeadings.Clear();

            if (filter == "")
                closedHeadings.UnionWith(closedUnfiltered);

            shownFilter = filter;
        }

        private void Btn_CollapseAll_Click(object sender, RoutedEventArgs e)
        {
            closedHeadings.Clear();

            foreach (RowKey key in rows.Select(KeyOf))
            {
                closedHeadings.Add(key.Heading);

                if (thenBy != CarboHeading.None)
                    closedHeadings.Add(key.Heading + "\n" + key.InnerHeading);
            }

            //Out of sight, a selected row would still be changed by the buttons.
            dgv_Overview.CommitEdit(DataGridEditingUnit.Row, true);
            dgv_Overview.SelectedItems.Clear();
            refreshData();
        }

        private void Btn_ExpandAll_Click(object sender, RoutedEventArgs e)
        {
            closedHeadings.Clear();
            refreshData();
        }

        /// <summary>
        /// Gives the selected rows that are part of a group a group of their own, with what they
        /// were found under in the description.
        /// </summary>
        private void Mnu_SeparateRows_Click(object sender, RoutedEventArgs e)
        {
            List<CarboGroup> parts = dgv_Overview.SelectedItems.OfType<CarboGroup>().Where(r => r.IsPart).ToList();

            if (parts.Count == 0)
            {
                MessageBox.Show("Please select rows that are only part of a group." + Environment.NewLine + Environment.NewLine +
                    "To get those, choose what to group by, a level for example, or type something in the filter.",
                    "Separate rows", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            //Named first: every group that is made leaves less of the one it came from.
            List<string> names = parts.Select(NameOfPart).ToList();
            List<RowKey> selection = new List<RowKey>();

            for (int i = 0; i < parts.Count; i++)
            {
                CarboGroup group = CarboLifeProject.SeparateRow(parts[i], names[i]);

                if (group != null)
                    selection.Add(new RowKey { GroupId = group.Id });
            }

            ApplyAndRefresh(selection);
        }

        /// <summary>The headings that tell a part from the rest of its group, and the filter.</summary>
        private string NameOfPart(CarboGroup part)
        {
            IReadOnlyList<CarboElement> all = CarboLifeProject.getGroupList.First(g => g.Id == part.Id).AllElements;
            List<string> names = new List<string>();

            foreach (CarboHeading by in new[] { groupBy, thenBy })
            {
                if (all.Select(e => CarboProject.GetHeading(e, by)).Distinct().Count() > 1)
                    names.Add(CarboProject.GetHeading(part, by));
            }

            int underHeadings = all.Count(e => CarboProject.GetHeading(e, groupBy) == CarboProject.GetHeading(part, groupBy)
                && CarboProject.GetHeading(e, thenBy) == CarboProject.GetHeading(part, thenBy));

            if (part.AllElements.Count < underHeadings)
                names.Add(txt_Filter.Text.Replace("\"", "").Trim());

            return string.Join(", ", names);
        }

        private static CarboHeading GetHeadingChoice(RibbonGallery gallery)
        {
            CarboHeading result;
            return headings.TryGetValue(gallery.SelectedValue as string ?? "None", out result) ? result : CarboHeading.None;
        }

        /// <summary>
        /// Shows the groups as they are now.
        ///
        /// The view is refreshed in place. Giving the grid a new one on every refresh is what used
        /// to lose the selected row and the scroll position.
        /// </summary>
        private void ShowRows()
        {
            if (CarboLifeProject == null || CarboLifeProject.getGroupList == null)
                return;

            SetHeadingsForFilter();
            rows.Clear();
            rows.AddRange(CarboLifeProject.GetRows(groupBy, thenBy, sortBy, sortDescending, txt_Filter.Text));
            MarkSortedColumn();

            if (rowView != null)
            {
                try
                {
                    rowView.Refresh();
                    return;
                }
                catch (InvalidOperationException)
                {
                    //A view mid-edit refuses to refresh. The edit was ended above, so this is rare.
                }
            }

            rowView = new ListCollectionView(rows);

            if (groupBy != CarboHeading.None)
                rowView.GroupDescriptions.Add(new PropertyGroupDescription(null, new HeadingConverter(groupBy)));

            if (thenBy != CarboHeading.None)
                rowView.GroupDescriptions.Add(new PropertyGroupDescription(null, new HeadingConverter(thenBy)));

            dgv_Overview.ItemsSource = rowView;

            //The grid takes the marks off for a new list.
            MarkSortedColumn();
        }

        private class HeadingConverter : IValueConverter
        {
            private readonly CarboHeading by;

            public HeadingConverter(CarboHeading by)
            {
                this.by = by;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                CarboGroup row = value as CarboGroup;
                return row == null ? "" : CarboProject.GetHeading(row, by);
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            {
                throw new NotSupportedException();
            }
        }

        private void Heading_Loaded(object sender, RoutedEventArgs e)
        {
            Expander heading = (Expander)sender;
            heading.IsExpanded = closedHeadings.Contains(PathOf(heading)) == false;
        }

        private void Heading_Toggled(object sender, RoutedEventArgs e)
        {
            //The event of an inner heading passes through the one it is in.
            if (ReferenceEquals(e.OriginalSource, sender) == false)
                return;

            Expander heading = (Expander)sender;

            if (heading.IsLoaded == false)
                return;

            if (heading.IsExpanded)
                closedHeadings.Remove(PathOf(heading));
            else
                closedHeadings.Add(PathOf(heading));
        }

        /// <summary>A heading with the one it is in, as the same level can be under two categories.</summary>
        private static string PathOf(Expander heading)
        {
            CollectionViewGroup group = heading.DataContext as CollectionViewGroup;
            string name = group == null ? "" : group.Name as string;
            Expander outer = FindParent<Expander>(VisualTreeHelper.GetParent(heading));

            return outer == null ? name : PathOf(outer) + "\n" + name;
        }

        private static T FindParent<T>(DependencyObject from) where T : DependencyObject
        {
            while (from != null && from is T == false)
                from = from is Visual ? VisualTreeHelper.GetParent(from) : LogicalTreeHelper.GetParent(from);

            return from as T;
        }

        // ---- Dragging elements to another group ----

        /// <summary>Where the mouse went down on a selected element, null when it did not.</summary>
        private System.Windows.Point? dragStart;
        private List<CarboElement> draggedElements;
        private DataGridRow dropRow;

        private void Dgv_Elements_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            dragStart = null;

            DataGridCell cell = FindParent<DataGridCell>(e.OriginalSource as DependencyObject);
            DataGridRow row = FindParent<DataGridRow>(cell);

            if (row == null || row.IsSelected == false || Keyboard.Modifiers != ModifierKeys.None)
                return;

            //The tick boxes still have to work.
            if (cell.Column is DataGridCheckBoxColumn && cell.Column.IsReadOnly == false)
                return;

            //The grid would select this row only, or start selecting the rows the mouse passes.
            dragStart = e.GetPosition(dgv_Elements);
            dgv_Elements.Focus();
            e.Handled = true;
        }

        private void Dgv_Elements_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (dragStart == null)
                return;

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                dragStart = null;
                return;
            }

            Vector moved = e.GetPosition(dgv_Elements) - dragStart.Value;

            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            dragStart = null;
            draggedElements = dgv_Elements.SelectedItems.OfType<CarboElement>().ToList();

            try
            {
                DragDrop.DoDragDrop(dgv_Elements, new DataObject("CarboLifeElements", draggedElements.Count), DragDropEffects.Move);
            }
            finally
            {
                draggedElements = null;
                MarkDropRow(null);
            }
        }

        /// <summary>A click without a drag: what the grid would have done when the mouse went down.</summary>
        private void Dgv_Elements_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (dragStart == null)
                return;

            dragStart = null;

            DataGridRow row = FindParent<DataGridRow>(e.OriginalSource as DependencyObject);

            if (row != null)
            {
                //Cleared first: the first of several is the SelectedItem already.
                dgv_Elements.SelectedItems.Clear();
                dgv_Elements.SelectedItem = row.Item;
            }
        }

        private void Dgv_Overview_DragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;

            DataGridRow row = GetDropRow(e);

            e.Effects = row == null ? DragDropEffects.None : DragDropEffects.Move;
            MarkDropRow(row);
            ScrollNearEdge(e.GetPosition(dgv_Overview).Y);
        }

        private void Dgv_Overview_DragLeave(object sender, DragEventArgs e)
        {
            MarkDropRow(null);
        }

        private void Dgv_Overview_Drop(object sender, DragEventArgs e)
        {
            e.Handled = true;

            DataGridRow row = GetDropRow(e);
            MarkDropRow(null);

            if (row != null)
                MoveToGroup(draggedElements, (CarboGroup)row.Item);
        }

        private void MoveToGroup(List<CarboElement> elements, CarboGroup target)
        {
            try
            {
                //Taken first: a row goes by its elements, and some of those are leaving.
                List<RowKey> selection = GetSelectedRows();

                CarboLifeProject.MoveToGroup(elements, target);
                ApplyAndRefresh(selection);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Warning", MessageBoxButton.OK);
            }
        }

        /// <summary>The row under the mouse, null when the elements cannot go there.</summary>
        private DataGridRow GetDropRow(DragEventArgs e)
        {
            DataGridRow row = FindParent<DataGridRow>(e.OriginalSource as DependencyObject);

            return row != null && CarboLifeProject.CanMoveToGroup(draggedElements, row.Item as CarboGroup) ? row : null;
        }

        private void MarkDropRow(DataGridRow row)
        {
            if (ReferenceEquals(row, dropRow))
                return;

            foreach (DataGridCell cell in CellsOf(dropRow))
                cell.ClearValue(BackgroundProperty);

            dropRow = row;

            foreach (DataGridCell cell in CellsOf(dropRow))
                cell.Background = Brushes.LightSkyBlue;
        }

        private List<DataGridCell> CellsOf(DataGridRow row)
        {
            if (row == null)
                return new List<DataGridCell>();

            return dgv_Overview.Columns.Select(c => c.GetCellContent(row))
                .Where(content => content != null).Select(content => content.Parent).OfType<DataGridCell>().ToList();
        }

        /// <summary>So that a group that is not on screen can be reached during a drag.</summary>
        private void ScrollNearEdge(double y)
        {
            ScrollViewer viewer = FindScrollViewer(dgv_Overview);

            if (viewer == null)
                return;

            //Over the column titles at the top, or the scroll bar at the bottom.
            if (y < 35)
                viewer.LineUp();
            else if (y > dgv_Overview.ActualHeight - 25)
                viewer.LineDown();
        }

        private void Btn_ShowHideCorrections_Click(object sender, RoutedEventArgs e)
        {
            if (chx_AdvancedShow.IsChecked == true)
            {
                //column_Volume.Visibility = Visibility.Visible;
                column_Correction.Visibility = System.Windows.Visibility.Visible;
                column_Addition.Visibility = System.Windows.Visibility.Visible;
                column_Waste.Visibility = System.Windows.Visibility.Visible;
                column_B4.Visibility = System.Windows.Visibility.Visible;
                column_B1B7ECI.Visibility = System.Windows.Visibility.Visible;
            }
            else
            {
                // column_Volume.Visibility = Visibility.Hidden;
                column_Correction.Visibility = System.Windows.Visibility.Hidden;
                column_Addition.Visibility = System.Windows.Visibility.Hidden;
                column_Waste.Visibility = System.Windows.Visibility.Hidden;
                column_B4.Visibility = System.Windows.Visibility.Hidden;
                column_B1B7ECI.Visibility = System.Windows.Visibility.Hidden;
            }
        }

        private void Mnu_MoveToNewGroup_Click(object sender, RoutedEventArgs e)
        {
            //IList<DataGridCellInfo> selectedElementList = dgv_Elements.SelectedCells;
            try
            {
                List<CarboElement> selectedCarboElementList = new List<CarboElement>();

                selectedCarboElementList = dgv_Elements.SelectedItems.Cast<CarboElement>().ToList();

                if (selectedCarboElementList.Count > 0)
                {

                    CarboGroup selectedCarboGroup = (CarboGroup)dgv_Overview.SelectedItem;
                    List<RowKey> selection = GetSelectedRows();

                    CarboLifeProject.MoveToNewGroup(selectedCarboElementList, "Copy of: " + selectedCarboGroup.Description);

                    MessageBox.Show(selectedCarboElementList.Count + " elements moved to new group", "Message", MessageBoxButton.OK);

                    ApplyAndRefresh(selection);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Warning", MessageBoxButton.OK);
            }

            //List<CarboElement> selectedElement = dgv_Elements.SelectedCells;
        }

        private void Mnu_MergeGroup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<CarboGroup> selectedCarboGroupList = new List<CarboGroup>();
                selectedCarboGroupList = dgv_Overview.SelectedItems.Cast<CarboGroup>().ToList();


                if (selectedCarboGroupList != null && selectedCarboGroupList.Count > 1)
                {
                    if (CarboProject.CanMergeGroups(selectedCarboGroupList) == false)
                    {
                        MessageBox.Show("Reinforcement and connection groups cannot be merged with other groups. They are made again from the settings, " +
                            "and the elements merged into them would be lost.", "Merge groups", MessageBoxButton.OK, MessageBoxImage.Information);
                        return;
                    }

                    CarboLifeProject.MergeGroups(selectedCarboGroupList);
                }

                ApplyAndRefresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Warning", MessageBoxButton.OK);
            }
        }

        private void Btn_Collaps_Click(object sender, RoutedEventArgs e)
        {
            double length = grd_Elements.Height.Value;
            if (length > 0)
            {
                grd_Elements.Height = new GridLength(0, GridUnitType.Pixel);
                btn_Collaps.Content = "▲";
                mnu_EditElements.Visibility = System.Windows.Visibility.Hidden;

            }
            else
            {
                grd_Elements.Height = new GridLength(200, GridUnitType.Pixel);
                btn_Collaps.Content = "▼";
                mnu_EditElements.Visibility = System.Windows.Visibility.Visible;

            }
        }

        private void mnu_CreateMaterialFromElement_Click(object sender, RoutedEventArgs e)
        {
            List<CarboElement> selectedCarboElementList = new List<CarboElement>();
            selectedCarboElementList = dgv_Elements.SelectedItems.Cast<CarboElement>().ToList();

            if (selectedCarboElementList.Count == 1)
            {
                CarboElement newBufferElement = selectedCarboElementList[0];
                string materialName = newBufferElement.MaterialName;
                if (materialName != "")
                {
                    CarboLifeProject.CarboDatabase.AddMaterial(new CarboMaterial(materialName));

                    //The database gained a row, so the grid and the totals are re-read. The new
                    //material carries no carbon yet, so nothing should move - but if it does, the
                    //user sees it now rather than at the next unrelated recalculation.
                    ApplyAndRefresh();
                }
            }
            else
            {
                MessageBox.Show("Please select a element from the list");
            }
        }

        private void mnu_MapElements_Click(object sender, RoutedEventArgs e)
        {
            //Same call the Revit import makes when the user asks for the mapper straight after
            //an import, so both routes leave the project in the same state.
            //
            //The mapper has just changed the materials, so the totals and the grid have to
            //follow. Without this the numbers stayed on screen from before the mapping until
            //the user happened to press Calculate.
            if (MaterialMapper.MapProject(this.CarboLifeProject) == true)
                ApplyAndRefresh();
        }

        private void btn_OpenMaterialEditor_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                //Check if a group has been selected:
                CarboGroup PotentialSelectedCarboGroup = new CarboGroup();

                if (dgv_Overview.SelectedItems.Count > 0)
                {

                    var selectedItems = dgv_Overview.SelectedItems;
                    IList<CarboGroup> selectedGroups = new List<CarboGroup>();

                    // ... Add all Names to a List.
                    foreach (var item in selectedItems)
                    {
                        CarboGroup cg = item as CarboGroup;
                        if (cg != null)
                            selectedGroups.Add(cg);
                    }

                    if (selectedGroups.Count > 0)
                    {
                        PotentialSelectedCarboGroup = selectedGroups[0];
                    }
                }

                if (CarboLifeProject.CarboDatabase.CarboMaterialList.Count > 0)
                {
                    CarboMaterial carbomat = CarboLifeProject.CarboDatabase.CarboMaterialList[0];

                    if (PotentialSelectedCarboGroup.MaterialName != "")
                    {
                        //A group with a valid material was selected
                        carbomat = PotentialSelectedCarboGroup.Material;
                    }

                    if (carbomat == null)
                        carbomat = new CarboMaterial();

                    MaterialEditor materialEditor = new MaterialEditor(carbomat.Name, CarboLifeProject.CarboDatabase);
                    materialEditor.ShowDialog();

                    if (materialEditor.acceptNew == true)
                    {
                        CarboLifeProject.UpdateAllMaterials(materialEditor.returnedDatabase);
                    }
                }
                else
                {
                    MessageBox.Show("There were no materials found in the project, please re-create your project");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
            CarboLifeProject.CalculateProject();
            refreshData();
        }

        private void btn_EditAdvanced_Click(object sender, RoutedEventArgs e)
        {

            List<CarboGroup> selected = dgv_Overview.SelectedItems.OfType<CarboGroup>().ToList();

            if (selected.Count > 0)
            {
                CarboGroup carboGroup = selected[0];
                CarboGroup before = carboGroup.Clone() as CarboGroup;

                //The editor writes into the group as each box loses focus, so it gets a copy:
                //handed the live group, Cancel kept every change.
                GroupAdvancedEditor advancedEditor = new GroupAdvancedEditor(carboGroup.Clone() as CarboGroup, CarboLifeProject.CarboDatabase);
                advancedEditor.ShowDialog();

                if (advancedEditor.isAccepted == true)
                {
                    CarboGroup edited = advancedEditor.group;

                    //Only what was changed. The window shows the first row, and the other rows keep
                    //what they have for the rest.
                    bool correction = edited.Correction != before.Correction;
                    bool correctionText = edited.CorrectionDescription != before.CorrectionDescription;
                    bool waste = edited.Waste != before.Waste || edited.WasteDescription != before.WasteDescription;
                    bool additional = edited.Additional != before.Additional;
                    bool additionalText = edited.AdditionalDescription != before.AdditionalDescription;

                    foreach (CarboGroup row in selected)
                    {
                        if ((correction || correctionText || waste || additional || additionalText) == false)
                            break;

                        CarboGroup group = CarboLifeProject.GetOwnGroup(row);

                        if (group == null)
                            continue;

                        if (correction)
                            group.Correction = edited.Correction;

                        //A correction may just have been written as a factor, with a note about that.
                        if (correction || correctionText)
                            group.CorrectionDescription = edited.CorrectionDescription;

                        if (waste)
                        {
                            group.Waste = edited.Waste;
                            group.WasteDescription = edited.WasteDescription;
                        }

                        if (additional)
                            group.Additional = edited.Additional;

                        if (additionalText)
                            group.AdditionalDescription = edited.AdditionalDescription;
                    }
                }
            }
            else
            {
                MessageBox.Show("Please select a group");
            }

            CarboLifeProject.CalculateProject();
            refreshData();
        }

        private void Mnu_SplitGroup_Click(object sender, RoutedEventArgs e)
        {
            var selectedItems = dgv_Overview.SelectedItems;
            IList<CarboGroup> selectedGroups = new List<CarboGroup>();

            // ... Add all Names to a List.
            foreach (var item in selectedItems)
            {
                CarboGroup cg = item as CarboGroup;
                if (cg != null)
                    selectedGroups.Add(cg);
            }

            //None selected used to crash on selectedGroups[0].
            if (selectedGroups.Count != 1)
                MessageBox.Show("Please select a single group");
            else
            {
                CarboGroup carboGroup = selectedGroups[0];

                GroupWindow splitter = new GroupWindow(carboGroup);
                splitter.ShowDialog();

                if(splitter.dialogOk == true)
                {
                    //What was found gets a group of its own, the rest stays where it is.
                    List<RowKey> selection = GetSelectedRows();
                    CarboLifeProject.MoveToNewGroup(splitter.FoundElements);
                    ApplyAndRefresh(selection);
                }


            }

        }
        private void btn_EditInUseValues_Click(object sender, RoutedEventArgs e)
        {
            var selectedItems = dgv_Overview.SelectedItems;
            IList<CarboGroup> selectedGroups = new List<CarboGroup>();

            // ... Add all Names to a List.
            foreach (var item in selectedItems)
            {
                CarboGroup cg = item as CarboGroup;
                if (cg != null)
                    selectedGroups.Add(cg);
            }

            CarboGroup bufferGroup = null;

            //Get one item to edit.
            if (selectedGroups.Count > 0)
                 bufferGroup = selectedGroups[0].Copy();


            if (bufferGroup != null)
            {
                CarboB1B7Properties propertiesToEdit = bufferGroup.inUseProperties;
                if (propertiesToEdit != null)
                {
                    MaterialLifePicker inUseEditor = new MaterialLifePicker(propertiesToEdit, CarboLifeProject.designLife);
                    inUseEditor.ShowDialog();

                    if (inUseEditor.isAccepted == true)
                    {
                        //Update all the selected CarboGroups
                        foreach (CarboGroup row in selectedGroups)
                        {
                            CarboGroup cg = CarboLifeProject.GetOwnGroup(row);
                            if (cg != null)
                            {
                                cg.inUseProperties = inUseEditor.inUseProperties;

                                //cg.B4Factor = inUseEditor.materialB1B5Properties.B4;
                            }

                        }
                    }
                }

            }

            CarboLifeProject.CalculateProject();
            refreshData();

        }

        private void rbn_Loaded(object sender, RoutedEventArgs e)
        {

        }
        private void RibbonQuickAccessToolBar_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
        }

        private void fe_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;

        }

        /// <summary>
        /// Rebuilds the reinforcement groups: the mapper collects the quantities, then the old
        /// generated groups are replaced by a fresh set. Wired to both the Auto Groups button and
        /// its Reinforcement menu item.
        /// </summary>
        private void Mnu_AutoRCGroups(object sender, RoutedEventArgs e)
        {
            //A RibbonSplitButton shares its Click event with the menu items in its drop down, and it
            //bubbles, so a menu item click would run its own handler and then this one again.
            e.Handled = true;

            //DeSerializeXML is an instance method, so calling it on the reference that was just
            //found to be null threw a NullReferenceException instead of recovering the settings.
            if (CarboLifeProject.RevitImportSettings == null)
            {
                CarboLifeProject.RevitImportSettings = new CarboGroupSettings().DeSerializeXML();
            }

            //Passing the project adds the material and category boxes to the mapper. Without them
            //a project that was imported before those were ever set had nothing to reinforce with,
            //and the command could only report that afterwards.
            MaterialConcreteMapper concreteMapper = new MaterialConcreteMapper(CarboLifeProject.RevitImportSettings, CarboLifeProject);
            concreteMapper.ShowDialog();
            if (concreteMapper.isAccepted == true)
            {
                try
                {
                    CarboLifeProject.RevitImportSettings.rcQuantityMap = concreteMapper.rcMap;
                    CarboLifeProject.RevitImportSettings.RCParameterType = concreteMapper.categoryType;
                    CarboLifeProject.RevitImportSettings.RCParameterName = concreteMapper.categoryName;

                    CarboLifeProject.RevitImportSettings.RCMaterialName = concreteMapper.materialName;
                    CarboLifeProject.RevitImportSettings.RCMaterialCategory = concreteMapper.materialCategory;

                    ClearFilter();

                    //Asking for the groups here switches the allowance on, see CreateReinforcementGroup.
                    int added = CarboLifeProject.CreateReinforcementGroup();

                    CarboLifeProject.CalculateProject();
                    refreshData();

                    if (added == 0)
                    {
                        CarboGroupSettings settings = CarboLifeProject.RevitImportSettings;

                        MessageBox.Show("No reinforcement groups were added." + Environment.NewLine + Environment.NewLine +
                                        WhyNoAllowanceGroups("reinforcement", settings.RCMaterialName,
                                                              settings.RCMaterialCategory, null),
                                        "Reinforcement", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                }
                catch (Exception ex)
                {
                    //Swallowed silently before, so a failed rebuild looked like a rebuild that
                    //found nothing to do. Reported the same way as the connection groups below.
                    MessageBox.Show(ex.Message);
                }
            }
        }

        /// <summary>
        /// Rebuilds the steel connection allowance groups. Asking for them here switches the
        /// allowance on, so it does not matter whether it was ticked at import time.
        /// </summary>
        private void Mnu_AutoSteelConnectionGroups(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            BuildConnectionGroups(true);
        }

        /// <summary>
        /// Rebuilds the timber connection allowance groups. See Mnu_AutoSteelConnectionGroups.
        /// </summary>
        private void Mnu_AutoTimberConnectionGroups(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            BuildConnectionGroups(false);
        }

        /// <summary>
        /// Asks for the settings one kind of connection allowance needs, rebuilds it and reports the
        /// outcome.
        ///
        /// The settings used to be taken straight from the import settings, which are empty in every
        /// project where nobody opened that dialog: the command then built nothing and could only
        /// say afterwards which setting was missing. ConnectionWindow asks first, showing whatever
        /// the project already has, so the command always has something to work with.
        /// </summary>
        /// <param name="steel">True for the steel allowance, false for the timber one</param>
        private void BuildConnectionGroups(bool steel)
        {
            if (CarboLifeProject == null)
                return;

            //See Mnu_AutoRCGroups: this recovers the stored defaults instead of dereferencing null.
            if (CarboLifeProject.RevitImportSettings == null)
            {
                CarboLifeProject.RevitImportSettings = new CarboGroupSettings().DeSerializeXML();
            }

            CarboGroupSettings settings = CarboLifeProject.RevitImportSettings;

            string name = steel ? "steel connection" : "timber connection";

            ConnectionWindow connectionWindow = new ConnectionWindow(CarboLifeProject, steel);
            connectionWindow.ShowDialog();

            if (connectionWindow.isAccepted == false)
                return;

            string material = connectionWindow.SelectedMaterialName;
            string category = connectionWindow.SelectedCategory;
            double percentage = connectionWindow.SelectedPercentage;

            //The generators read these back out of the project, so they are stored before the call.
            if (steel == true)
            {
                settings.SteelConnectionMaterialName = material;
                settings.SteelMaterialCategory = category;
                settings.SteelConnectionPercentage = percentage;
            }
            else
            {
                settings.TimberConnectionMaterialName = material;
                settings.TimberMaterialCategory = category;
                settings.TimberConnectionPercentage = percentage;
            }

            if (connectionWindow.SaveAsDefault == true)
            {
                SaveConnectionDefaults(steel, material, category, percentage);
            }

            try
            {
                ClearFilter();

                int added = steel
                    ? CarboLifeProject.CreateSteelConnectionGroups()
                    : CarboLifeProject.CreateTimberConnectionGroups();

                CarboLifeProject.CalculateProject();
                refreshData();

                if (added == 0)
                {
                    MessageBox.Show("No " + name + " groups were added." + Environment.NewLine + Environment.NewLine +
                                    WhyNoAllowanceGroups(name, material, category, percentage),
                                    "Connections", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                MessageBox.Show(added.ToString() + " " + name + " group(s) added.",
                                "Connections", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        /// <summary>
        /// Stores one connection allowance in the application defaults, so the next project starts
        /// with it instead of asking for the same three values again. The other settings in that
        /// file are left exactly as they are.
        /// </summary>
        /// <param name="steel">True for the steel allowance, false for the timber one</param>
        /// <param name="material">The material the allowance is made of</param>
        /// <param name="category">The material category the allowance is worked out from</param>
        /// <param name="percentage">The allowance as a percentage of the group volume</param>
        private static void SaveConnectionDefaults(bool steel, string material, string category, double percentage)
        {
            try
            {
                CarboSettings appSettings = new CarboSettings().Load();

                if (appSettings == null || appSettings.defaultCarboGroupSettings == null)
                    return;

                if (steel == true)
                {
                    appSettings.defaultCarboGroupSettings.mapSteelConnections = true;
                    appSettings.defaultCarboGroupSettings.SteelConnectionMaterialName = material;
                    appSettings.defaultCarboGroupSettings.SteelMaterialCategory = category;
                    appSettings.defaultCarboGroupSettings.SteelConnectionPercentage = percentage;
                }
                else
                {
                    appSettings.defaultCarboGroupSettings.mapTimberConnections = true;
                    appSettings.defaultCarboGroupSettings.TimberConnectionMaterialName = material;
                    appSettings.defaultCarboGroupSettings.TimberMaterialCategory = category;
                    appSettings.defaultCarboGroupSettings.TimberConnectionPercentage = percentage;
                }

                appSettings.Save();
            }
            catch (Exception ex)
            {
                //The groups themselves are unaffected by this, so it is reported and no more.
                MessageBox.Show("The defaults could not be saved: " + ex.Message,
                                "Connections", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// Works out which setting stopped an allowance from producing anything.
        /// </summary>
        /// <param name="name">What to call the allowance in the message</param>
        /// <param name="material">The material set for it</param>
        /// <param name="category">The material category its parent groups must be in</param>
        /// <param name="percentage">The allowance percentage, null for reinforcement which has none</param>
        private static string WhyNoAllowanceGroups(string name, string material, string category, double? percentage)
        {
            if (string.IsNullOrEmpty(material))
                return "No " + name + " material is set for this project.";

            if (string.IsNullOrEmpty(category))
                return "No material category is set for the " + name + " allowance.";

            if (percentage.HasValue && percentage.Value <= 0)
                return "The " + name + " allowance is set to " + percentage.Value.ToString() + "%.";

            return "No groups use a material in category \"" + category + "\".";
        }

        private void Mnu_RemoveAutoReinforcement(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            RemoveAutoGroups("reinforcement", CarboGroupOrigin.Reinforcement);
        }

        private void Mnu_RemoveSteelConnections(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            RemoveAutoGroups("steel connection", CarboGroupOrigin.SteelConnection);
        }

        private void Mnu_RemoveTimberConnections(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            RemoveAutoGroups("timber connection", CarboGroupOrigin.TimberConnection);
        }

        private void Mnu_RemoveAllAutoGroups(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            //No origins means every generated group.
            RemoveAutoGroups("generated");
        }

        /// <summary>
        /// Drops the generated groups of the given origins and reports what went. Only groups the
        /// app made itself are ever touched, so nothing holding real elements can be lost here.
        /// </summary>
        /// <param name="name">What to call them in the message</param>
        /// <param name="origins">Which generated groups to remove, all of them when left empty</param>
        private void RemoveAutoGroups(string name, params CarboGroupOrigin[] origins)
        {
            if (CarboLifeProject == null)
                return;

            int removed = CarboLifeProject.RemoveAutoGroups(origins);

            if (removed == 0)
            {
                MessageBox.Show("There are no " + name + " groups to remove.",
                                "Remove groups", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            CarboLifeProject.CalculateProject();
            refreshData();

            MessageBox.Show(removed.ToString() + " " + name + " group(s) removed.",
                            "Remove groups", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void mnu_noWaste(object sender, RoutedEventArgs e)
        {
            MessageBoxResult result = MessageBox.Show("Do you want to set the waste of every group in the project to 0%?" +
                (string.IsNullOrWhiteSpace(txt_Filter.Text) ? "" : " That includes the groups that the filter does not show."),
                "Remove waste", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
                return;

            CarboLifeProject.RemoveWaste();
            CarboLifeProject.CalculateProject();
            refreshData();
        }

        //A second mnu_MapElements_Click taking MouseButtonEventArgs used to live here, wired to
        //the ribbon's PreviewMouseDown while an identical RoutedEventArgs copy sat unused higher
        //up. The ribbon now uses Click, so the RoutedEventArgs one is the live handler and this
        //duplicate is gone.

    }
}
