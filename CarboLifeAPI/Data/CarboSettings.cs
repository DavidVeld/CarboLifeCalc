using CarboLifeAPI;
using CarboLifeAPI.Data.Superseded;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Xml.Serialization;

namespace CarboLifeAPI.Data
{
    //[Serializable]
    [XmlRoot(Namespace = "")]
    [XmlType(Namespace = "")]
    public class CarboSettings
    {
        public string templatePath { get; set; }
        public string mappingPath { get; set; }

        public bool useLocal { get; set; }
        public bool firstLaunch { get; set; }
        public int defaultDesignLife { get; set; }
        public string Currency { get; set; }
        public string ecRevitParameter { get; set; }
        public string secretMessage { get; set; }
        public string carboLegendName { get; set; }
        public string carboResultLegendName { get; set; }
        //public string carboDashboardName { get; set; }
        public bool showCars { get; set; }
        public bool showPlanes { get; set; }
        public bool showTrees { get; set; }
        public bool showSCC { get; set; }
        public bool showDeaths { get; set; }
        public List<CarboColourPreset> colourPresets {get; set;}
        public bool launchCircle { get; set; }
        /// <summary>The headings of the calculation table, by their names on screen.</summary>
        public string tableGroupBy { get; set; }
        public string tableThenBy { get; set; }

        public CarboGroupSettings defaultCarboGroupSettings;
        public CarboSettings()
        {
            templatePath = PathUtils.GetDefaultTemplatePath();
            mappingPath = PathUtils.GetDefaultMappingPath();
            useLocal = true;
            firstLaunch = true;
            defaultDesignLife = 60;
            Currency = "£";
            colourPresets = new List<CarboColourPreset>();
            ecRevitParameter = "CLC_EmbodiedCarbon";

            carboLegendName = "CLC_ColourLegend";
            carboResultLegendName = "CLC_ResultsView";
            secretMessage = "";

            showCars = true;
            showPlanes = true;
            showTrees = true;
            showSCC = true;
            showDeaths = false;

            launchCircle = false;
            tableGroupBy = "";
            tableThenBy = "";

            defaultCarboGroupSettings = new CarboGroupSettings();

            if (colourPresets.Count>0)
            {
                CarboColourPreset preset = new CarboColourPreset();
                colourPresets.Add(preset);
            }
        }

        public CarboSettings Load()
        {
            return DeSerializeXML();
        }
        public bool Save()
        {
            return SerializeXML();
        }

        /// <summary>
        /// Keeps the headings of the calculation table for the next time. Without a message when
        /// that fails: nobody asked to save anything.
        /// </summary>
        public static void RememberHeadings(string groupBy, string thenBy)
        {
            try
            {
                //Not with Load, which has messages of its own.
                string path = PathUtils.getSettingsFilePath();
                string problem;
                bool mayReplace;
                CarboSettings settings = File.Exists(path) ? PathUtils.ReadSettings<CarboSettings>(path, out problem, out mayReplace) : null;

                if (settings == null || (settings.tableGroupBy == groupBy && settings.tableThenBy == thenBy))
                    return;

                settings.tableGroupBy = groupBy;
                settings.tableThenBy = thenBy;
                PathUtils.SaveSettings(path, settings);
            }
            catch (Exception)
            {
                //The table goes on without it.
            }
        }

        private CarboSettings DeSerializeXML()
        {
            string mySettingsPath = PathUtils.getSettingsFilePath();

            if (File.Exists(mySettingsPath) == false)
            {
                CarboSettings newsettings = new CarboSettings();
                newsettings.SerializeXML();
                return newsettings;
            }

            string problem;
            bool mayReplace;
            CarboSettings buffer = PathUtils.ReadSettings<CarboSettings>(mySettingsPath, out problem, out mayReplace);

            if (buffer != null)
            {
                if (buffer.defaultCarboGroupSettings.rcQuantityMap.Count == 0)
                {
                    buffer.defaultCarboGroupSettings.rcQuantityMap = getCurrentRCMap();
                }

                return buffer;
            }

            CarboSettings defaults = new CarboSettings();
            defaults.notFromFile = mayReplace == false;

            if (mayReplace)
                defaults.SerializeXML();

            //Said once: the settings are read for every project and every library that is opened.
            if (warnedAbout != problem)
            {
                warnedAbout = problem;
                System.Windows.MessageBox.Show(problem, "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            return defaults;
        }

        private static string warnedAbout = "";

        /// <summary>
        /// Defaults that stand in for a file that could not be read. Saving them would wipe the
        /// user's own settings.
        /// </summary>
        internal bool notFromFile;

        public bool SerializeXML(string path = "")
        {
            string mySettingsPath = "";

            if (path == "")
                mySettingsPath = PathUtils.getSettingsFilePath();
            else
                mySettingsPath = path;

            if (path == "" && notFromFile)
            {
                System.Windows.MessageBox.Show("These settings are not saved, because the settings file could not be read "
                    + "and saving would replace it. Close this window and try again.", "Settings",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            try
            {
                string settingsDir = Path.GetDirectoryName(mySettingsPath);
                if (!string.IsNullOrEmpty(settingsDir) && !Directory.Exists(settingsDir))
                    Directory.CreateDirectory(settingsDir);

                PathUtils.SaveSettings(mySettingsPath, this);
                return true;

            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.Message);
                return false;
            }
        }

        private List<CarboNumProperty> getCurrentRCMap()
        {
            List<CarboNumProperty> result = new List<CarboNumProperty>();

            //Find Profilelist;
            string myPath = Utils.getAssemblyPath() + "\\data\\" + "ReinforcementCats.csv";

            if (File.Exists(myPath))
            {
                DataTable table = Utils.LoadCSV(myPath);
                foreach (DataRow dr in table.Rows)
                {
                    CarboNumProperty property = new CarboNumProperty();

                    string category = dr[0].ToString();
                    double value = DataExportUtils.ReadCsvDouble(dr[1].ToString());

                    property.PropertyName = category;
                    property.Value = value;


                    result.Add(property);
                }
            }
            else
            {
                MessageBox.Show("File: " + myPath + " could not be found, make sure you have the Eol list located in indicated folder");
            }

            return result;

        }
    }
}
