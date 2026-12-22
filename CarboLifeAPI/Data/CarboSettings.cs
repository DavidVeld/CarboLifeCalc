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
        private CarboSettings DeSerializeXML()
        {
            string mySettingsPath = PathUtils.getSettingsFilePath();

            if (File.Exists(mySettingsPath))
            {
                try
                {
                    XmlSerializer ser = new XmlSerializer(typeof(CarboSettings));
                    CarboSettings buffer;

                    using (FileStream fs = new FileStream(mySettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        buffer = ser.Deserialize(fs) as CarboSettings;
                    }

                    if (buffer.defaultCarboGroupSettings.rcQuantityMap.Count == 0)
                    {
                        buffer.defaultCarboGroupSettings.rcQuantityMap = getCurrentRCMap();
                    }

                    return buffer;
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(
                        "Settings file could not be loaded and will be reset to defaults.\n\nDetails: " + ex.Message);

                    CarboSettings newSettings = new CarboSettings();
                    newSettings.SerializeXML();
                    return newSettings;
                }
            }
            else
            {
                CarboSettings newsettings = new CarboSettings();
                newsettings.SerializeXML();
                return newsettings;
            }
        }
        public bool SerializeXML(string path = "")
        {
            string mySettingsPath = "";

            if (path == "")
                mySettingsPath = PathUtils.getSettingsFilePath();
            else
                mySettingsPath = path;

            try
            {
                string settingsDir = Path.GetDirectoryName(mySettingsPath);
                if (!string.IsNullOrEmpty(settingsDir) && !Directory.Exists(settingsDir))
                    Directory.CreateDirectory(settingsDir);

                XmlSerializer ser = new XmlSerializer(typeof(CarboSettings));

                using (FileStream fs = new FileStream(mySettingsPath, FileMode.Create))
                {
                    ser.Serialize(fs, this);
                }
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
