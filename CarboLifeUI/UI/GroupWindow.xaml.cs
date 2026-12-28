using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace CarboLifeUI.UI
{
    /// <summary>
    /// Interaction logic for UserControl1.xaml
    /// </summary>
    public partial class GroupWindow : Window
    {
        private CarboGroup carboGroup;
        private List<CarboElement> elementList;

        private ObservableCollection<CarboElement> passedElementList;
        private ObservableCollection<CarboElement> filteredElementList;

        public bool dialogOk;

        /// <summary>The titles of the columns, for the properties that go by another name there.</summary>
        private static readonly Dictionary<string, string> titles = new Dictionary<string, string>
        {
            { "MaterialName", "Model material" },
            { "CarboMaterialName", "Material" },
            { "LevelName", "Level" },
            { "ModelGrade", "Grade" },
            { "Grade", "Material grade" }
        };

        /// <summary>The elements that were found, which are to get a group of their own.</summary>
        public IEnumerable<CarboElement> FoundElements
        {
            get { return filteredElementList; }
        }

        public GroupWindow(CarboGroup groupToSplit)
        {
            dialogOk = false;
            carboGroup = groupToSplit;
            elementList = carboGroup.AllElements.ToList();
            passedElementList = new ObservableCollection<CarboElement>();
            filteredElementList = new ObservableCollection<CarboElement>();


            InitializeComponent();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            dialogOk = false;

            if (elementList.Count > 0)
            {
                foreach (var prop in elementList[0].GetType().GetProperties())
                {
                    //What is the same for a whole group cannot split it.
                    if (prop.PropertyType == typeof(string) && CarboElement.GroupWideProperties.Contains(prop.Name) == false)
                    cbb_MainGroup.Items.Add(titles.ContainsKey(prop.Name) ? titles[prop.Name] : prop.Name);
                }
            
            cbb_MainGroup.Text = "Name";
        }
            //load elements
            //passedElementList = getDataTablefromList(elementList);

            if (passedElementList != null)
            {
                dgv_Preview.ItemsSource = elementList;
            }
        }

        
        private void Btn_Cancel_Click(object sender, RoutedEventArgs e)
        {
            dialogOk = false;
            this.Close();
        }

        private void Btn_Import_Click(object sender, RoutedEventArgs e)
        {
            //Accepting before Split, or with a split that left one side empty, emptied the group
            //and added a copy still carrying its volume, so that carbon was counted twice.
            if (passedElementList.Count == 0 || filteredElementList.Count == 0)
            {
                MessageBox.Show("Split the group first: both parts need at least one element.");
                return;
            }

            dialogOk = true;

            this.Close();
        }

        private void btn_Split_Click(object sender, RoutedEventArgs e)
        {
            string queryGroup = cbb_MainGroup.Text;

            if (titles.ContainsValue(queryGroup))
                queryGroup = titles.First(t => t.Value == queryGroup).Key;

            string query = txt_SplitValue.Text;

            if (queryGroup != "" && query != "")
            {
                GroupQueryUtils searchContainer = new GroupQueryUtils(elementList, queryGroup, query);
                searchContainer.TrySearch();

                if(searchContainer.Result == true)
                {
                    passedElementList = searchContainer.PassedElementList;
                    filteredElementList = searchContainer.FilteredElementList;

                    dgv_Preview.ItemsSource = passedElementList;
                    dgv_Preview2.ItemsSource = filteredElementList;
                }

            }
        }



    }
}
