using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace CarboLifeUI.UI
{
    /// <summary>
    /// Interaction logic for MaterialConstructionPicker.xaml
    /// </summary>
    public partial class SyncMaterialsWindow : Window
    {
        internal bool isAccepted;
        public string sourcePath;
        public CarboDatabase projectDatabase;
        private CarboDatabase templateDatabase;

        //What this window changed in the library since it was read or saved. Only this is written,
        //into the file as it is by then: another user may have added to it in the meantime.
        private readonly HashSet<string> changedMaterials = new HashSet<string>();
        private readonly HashSet<string> deletedMaterials = new HashSet<string>();
        private bool replacedLibrary;

        private bool LibraryChanged
        {
            get { return replacedLibrary || changedMaterials.Count > 0 || deletedMaterials.Count > 0; }
        }

        public SyncMaterialsWindow(CarboDatabase returnedDatabase)
        {
            this.projectDatabase = returnedDatabase;
            isAccepted = false;
            sourcePath = "";

            //CarboProject templateProject = new CarboProject();
            //templateDatabase = templateProject.CarboDatabase;

            InitializeComponent();

        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            
            UpdateCombobox();
            cbb_DataBases.Text = "Template";

            refreshProjectMaterials();
            OpenLibrary(PathOf("Template"));

           // UpdateCombobox();
        }

        private void UpdateCombobox()
        {
            //CLS
            cbb_DataBases.ItemsSource = null;
            cbb_DataBases.Items.Clear();

            //Get all file sin online folder:
            string onlinePath = PathUtils.getDownloadedPath();
            string[] files = Directory.GetFiles(onlinePath);

            cbb_DataBases.Items.Add("Template");
            foreach(string file in files)
                cbb_DataBases.Items.Add(System.IO.Path.GetFileNameWithoutExtension(file));

         }

        /// <summary>
        /// Reads a library and shows it. When it cannot be read, the library that was open stays
        /// open, list and file both.
        /// </summary>
        private bool OpenLibrary(string path)
        {
            if (File.Exists(path) == false)
            {
                System.Windows.MessageBox.Show("This library cannot be found: " + Environment.NewLine + path);
                return false;
            }

            //Null when it cannot be read, and then the user has been told.
            CarboDatabase opened = new CarboDatabase().DeSerializeXML(path);

            if (opened == null)
                return false;

            UseLibrary(opened, path);
            return true;
        }

        private void UseLibrary(CarboDatabase library, string path)
        {
            templateDatabase = library;
            sourcePath = path;

            changedMaterials.Clear();
            deletedMaterials.Clear();
            replacedLibrary = false;

            refreshTemplateMaterials();
        }

        /// <summary>Writes what was changed here into the library file.</summary>
        /// <returns>False when it was not written, and then the user has been told</returns>
        private bool SaveLibrary()
        {
            if (LibraryIsOpen() == false)
                return false;

            CarboDatabase library = templateDatabase;

            if (replacedLibrary == false)
            {
                library = File.Exists(sourcePath) ? new CarboDatabase().DeSerializeXML(sourcePath) : null;

                if (library == null)
                {
                    System.Windows.MessageBox.Show("The library was not saved, because its file cannot be read at the moment: "
                        + Environment.NewLine + sourcePath);
                    return false;
                }

                foreach (string name in deletedMaterials)
                    library.deleteMaterial(name);

                CarboDatabase changed = new CarboDatabase();

                foreach (CarboMaterial cm in templateDatabase.CarboMaterialList)
                {
                    if (changedMaterials.Contains(cm.Name))
                        changed.AddMaterial(cm.DeepClone());
                }

                library.SyncMaterials(changed);
            }

            if (library.SerializeXML(sourcePath) == false)
                return false;

            UseLibrary(library, sourcePath);
            return true;
        }

        /// <summary>Offers to save the changes before another library is opened.</summary>
        /// <returns>False when the user wants to stay with this library</returns>
        private bool MayLeaveLibrary()
        {
            if (LibraryChanged == false)
                return true;

            MessageBoxResult answer = System.Windows.MessageBox.Show("Do you want to save the changes to this library first?"
                + Environment.NewLine + sourcePath, "Library changed", MessageBoxButton.YesNoCancel);

            if (answer == MessageBoxResult.Yes)
                return SaveLibrary();

            return answer == MessageBoxResult.No;
        }

        private bool LibraryIsOpen()
        {
            if (templateDatabase != null)
                return true;

            System.Windows.MessageBox.Show("No library is open. Choose one from the list first.");
            return false;
        }

        private void refreshTemplateMaterials()
        {
           
            if (templateDatabase != null)
            {
                liv_TemplateMaterials.Items.Clear();

                foreach (CarboMaterial cm in templateDatabase.CarboMaterialList)
                {
                    liv_TemplateMaterials.Items.Add(cm);
                }

                //Sort list
                CollectionView view = (CollectionView)CollectionViewSource.GetDefaultView(liv_TemplateMaterials.Items);

                if (view != null)
                {
                    view.SortDescriptions.Add(new System.ComponentModel.SortDescription("Category", System.ComponentModel.ListSortDirection.Ascending));
                }
            }
        }

        private void refreshProjectMaterials()
        {
            if (projectDatabase != null)
            {
                liv_CurrentMaterials.Items.Clear();

                foreach (CarboMaterial cm in projectDatabase.CarboMaterialList)
                {
                    liv_CurrentMaterials.Items.Add(cm);

                }

                //Sort list
                CollectionView view = (CollectionView)CollectionViewSource.GetDefaultView(liv_CurrentMaterials.Items);

                if (view != null)
                {
                    view.SortDescriptions.Add(new System.ComponentModel.SortDescription("Category", System.ComponentModel.ListSortDirection.Ascending));
                }
            }
        }

        private void Btn_Accept_Click(object sender, RoutedEventArgs e)
        {
            //The library file is only written when it was changed here.
            if (LibraryChanged && SaveLibrary() == false)
                return;

            isAccepted = true;

            this.Close();
        }

        private void Btn_Cancel_Click(object sender, RoutedEventArgs e)
        {
            isAccepted = false;
            this.Close();
        }

        private void btn_SyncTo_Click(object sender, RoutedEventArgs e)
        {
            if (LibraryIsOpen() == false)
                return;

            if (liv_CurrentMaterials.SelectedItems.Count > 0)
            {
                try
                {
                    MessageBoxResult result = System.Windows.MessageBox.Show("Do you want to update the material template with the current project materials?" + Environment.NewLine +
                        "Materials with exact same names will be overwritten with new values, others will be added to the template file", "Warning", MessageBoxButton.YesNo);

                    if (result == MessageBoxResult.Yes)
                    {
                        CarboDatabase buffer = new CarboDatabase();

                        foreach (object item in liv_CurrentMaterials.SelectedItems)
                        {
                            CarboMaterial cm = item as CarboMaterial;
                            if (cm != null)
                                buffer.AddMaterial(cm);
                        }
                        templateDatabase.SyncMaterials(buffer);

                        foreach (CarboMaterial cm in buffer.CarboMaterialList)
                            changedMaterials.Add(cm.Name);
                    }
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.ToString());
                }
            }
            else
            {
                MessageBoxResult result = System.Windows.MessageBox.Show("Please select a material to synchronise", "Computer says no", MessageBoxButton.YesNo);
            }

            refreshTemplateMaterials();
            refreshProjectMaterials();
        }

        private void btn_OpenFrom_Click(object sender, RoutedEventArgs e)
        {
            try
            { 

                string libraryToOpenPath = Utils.OpenCarboMaterialLibrary();

                if (libraryToOpenPath != "")
                {
                    FileInfo finfo = new FileInfo(libraryToOpenPath);

                    if (MayLeaveLibrary() && OpenLibrary(libraryToOpenPath))
                    {
                        cbb_DataBases.Items.Add(libraryToOpenPath);
                        cbb_DataBases.Text = libraryToOpenPath;
                        openLibraryName = libraryToOpenPath;
                    }
                }
                else
                {

                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.ToString());
            }
            refreshTemplateMaterials();
            //txt_path.Text = sourcePath;
        }

        private void btn_SyncFrom_Click(object sender, RoutedEventArgs e)
        {
            if (liv_TemplateMaterials.SelectedItems.Count > 0)
            {
                try
                {
                    MessageBoxResult result = System.Windows.MessageBox.Show("Do you want to update the project materials with the selected materials from the template?" + Environment.NewLine +
                        "Materials with exact same name will be overwritten, others will be added to the project", "Warning", MessageBoxButton.YesNo);

                    if (result == MessageBoxResult.Yes)
                    {
                        CarboDatabase buffer = new CarboDatabase();

                        foreach (object item in liv_TemplateMaterials.SelectedItems)
                        {
                            CarboMaterial cm = item as CarboMaterial;
                            if(cm != null)
                                buffer.AddMaterial(cm);
                        }
                        projectDatabase.SyncMaterials(buffer);
                    }
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.ToString());
                }
            }
            else
            {
                MessageBoxResult result = System.Windows.MessageBox.Show("Please select a material to synchronise", "Computer says no", MessageBoxButton.YesNo);
            }

            refreshTemplateMaterials();
            refreshProjectMaterials();
        }

        private bool DeleteFromLibrary(string name)
        {
            if (templateDatabase.deleteMaterial(name) == false)
                return false;

            changedMaterials.Remove(name);
            deletedMaterials.Add(name);
            return true;
        }

        private void btn_Delete_Click(object sender, RoutedEventArgs e)
        {
                bool deletedSucces = false;
            int count = 0;

            if (liv_TemplateMaterials.SelectedItems.Count == 1)
            {
                try
                {
                    CarboMaterial cm = liv_TemplateMaterials.SelectedItems[0] as CarboMaterial;

                    if (cm != null)
                    {
                        deletedSucces = DeleteFromLibrary(cm.Name);

                        if (deletedSucces == true)
                            count++;
                    }
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.ToString()); 
                    deletedSucces = false;
                }
            }
            else
            {
                for(int i = liv_TemplateMaterials.SelectedItems.Count; i > 0; i--)
                {
                    try
                    {
                        CarboMaterial cm = liv_TemplateMaterials.SelectedItems[i-1] as CarboMaterial;
                        deletedSucces = DeleteFromLibrary(cm.Name);

                        if (deletedSucces == true)
                            count++;
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show(ex.ToString());
                        deletedSucces = false;
                    }
                }


               // MessageBoxResult result = System.Windows.MessageBox.Show("Please select one material to delete", "Computer says no", MessageBoxButton.YesNo);
            }
            if (count == 1)
            {
                System.Windows.MessageBox.Show(count + " element deleted.", "Success", MessageBoxButton.OK);
            }
            else if(count > 1)
            {
                System.Windows.MessageBox.Show(count + " elements deleted.", "Success", MessageBoxButton.OK);
            }
            else
            {
                System.Windows.MessageBox.Show(0 + " elements deleted.", "Not a success", MessageBoxButton.OK);
            }

            refreshTemplateMaterials();
            refreshProjectMaterials();
        }

        private void btn_Replace_Click(object sender, RoutedEventArgs e)
        {
            if (LibraryIsOpen() == false)
                return;

            try
            {
                MessageBoxResult result = System.Windows.MessageBox.Show("Do you want to replace all materials in the template with project materials?", "Warning", MessageBoxButton.YesNo);

                if (result == MessageBoxResult.Yes)
                {
                    CarboDatabase buffer = new CarboDatabase();

                    buffer = projectDatabase.Copy();

                    if(buffer.CarboMaterialList.Count == projectDatabase.CarboMaterialList.Count)
                    {
                        templateDatabase = buffer;
                        replacedLibrary = true;
                    }    
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.ToString());
            }

            refreshTemplateMaterials();
            refreshProjectMaterials();
        }

        private void btn_OpenOnline_Click(object sender, RoutedEventArgs e)
        {
            OnlineMaterialPicker onlinePicker = new OnlineMaterialPicker();
            onlinePicker.ShowDialog();
            if (onlinePicker.isAccepted == true && onlinePicker.selectionList != null && onlinePicker.selectionList.Count > 0)
            {

                //Download location
                foreach (string file in onlinePicker.selectionList)
                {
                    //download each selected item
                    string filetarget = PathUtils.getDownloadedPath() + file;
                    string filename = System.IO.Path.GetFileNameWithoutExtension(filetarget);
                    try
                    {
                        //To a temporary file first, so a failed download leaves an earlier one alone.
                        string partial = System.IO.Path.GetTempFileName();

                        using (WebClient wc = new WebClient())
                        {
                            wc.Headers.Add("user-agent", @"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/51.0.2704.106 Safari/537.36");

                            //Waits for the file. DownloadFileAsync returned at once, so the list below
                            //was refreshed before the file was there and a failure was never reported.
                            wc.DownloadFile(new System.Uri("https://davidveld.nl/data/" + file), partial);
                        }

                        if (File.Exists(filetarget))
                            File.Delete(filetarget);

                        File.Move(partial, filetarget);
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show("Was not able to download file!" + Environment.NewLine + ex.Message);
                    }
                }

                UpdateCombobox();

            }
        }
        private string openLibraryName = "Template";

        private void cbb_DataBases_DropDownClosed(object sender, EventArgs e)
        {
            string selectedItem = cbb_DataBases.Text;
            string path = PathOf(selectedItem);

            //Closed on the library that is open already: reading it again would drop the changes.
            if (path == sourcePath)
                return;

            if (MayLeaveLibrary() && OpenLibrary(path))
                openLibraryName = selectedItem;
            else
                cbb_DataBases.Text = openLibraryName;
        }

        private static string PathOf(string listedLibrary)
        {
            //A file the user opened or saved is listed by its path.
            if (File.Exists(listedLibrary))
                return listedLibrary;

            if (listedLibrary == "Template")
                return PathUtils.getTemplateFile();

            //this is an online material:
            return PathUtils.getDownloadedPath() + listedLibrary + ".cxml";
        }

        private void btn_Save_Click(object sender, RoutedEventArgs e)
        {
            SaveLibrary();
        }

        private void btn_ReplaceProject_Click(object sender, RoutedEventArgs e)
        {
            if (LibraryIsOpen() == false)
                return;

            try
            {
                MessageBoxResult result = System.Windows.MessageBox.Show("Do you want to replace all materials in the PROJECT with template materials?", "Warning", MessageBoxButton.YesNo);

                if (result == MessageBoxResult.Yes)
                {
                    CarboDatabase buffer = new CarboDatabase();

                    buffer = templateDatabase.Copy();

                    if (buffer.CarboMaterialList.Count == templateDatabase.CarboMaterialList.Count)
                    {
                        projectDatabase.CarboMaterialList.Clear();
                        projectDatabase.CarboMaterialList = new List<CarboMaterial>();
                        projectDatabase = buffer;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.ToString());
            }

            refreshTemplateMaterials();
            refreshProjectMaterials();
        }

        private void btn_SaveAs_Click(object sender, RoutedEventArgs e)
        {
            SaveFileDialog saveFileDialog = new SaveFileDialog();
            saveFileDialog.Filter = "Carbo Material Data Files (*.cxml)|*.cxml";

            var path = saveFileDialog.ShowDialog();
            if (saveFileDialog.FileName != "")
            {
                if (LibraryIsOpen() == false || templateDatabase.SerializeXML(saveFileDialog.FileName) == false)
                    return;

                UseLibrary(templateDatabase, saveFileDialog.FileName);

                cbb_DataBases.Items.Add(saveFileDialog.FileName);
                cbb_DataBases.Text = saveFileDialog.FileName;
                openLibraryName = saveFileDialog.FileName;
            }
        }
    }
}
