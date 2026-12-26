using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows;
using System.Xml;
using System.Xml.Serialization;

namespace CarboLifeAPI.Data
{
    //Reading and writing project files, and the snapshots for undo.
    public partial class CarboProject
    {
        /// <summary>
        /// The root of a project file. Files made before the elements held everything start with
        /// "CarboProject", see CarboLegacyProject. It was changed on purpose: an older version of
        /// the app refuses a file with another root, where it would have opened one it only half
        /// understands and shown a project without any groups.
        /// </summary>
        internal const string FileRoot = "CarboLifeProject";

        //3: the allowances have a rate. Version 2 would leave it out and count them at the full volume.
        private const int currentFileVersion = 3;

        /// <summary>
        /// Which layout the file has. Raise currentFileVersion when a change means an older version
        /// of the app would read the file wrongly.
        /// </summary>
        public int FileVersion { get; set; } = currentFileVersion;

        /// <summary>
        /// The materials the elements are made of, each one once. Only filled while a file or a
        /// snapshot is written or read: CarboElement.Material is where the material is.
        /// </summary>
        public List<CarboMaterial> UsedMaterials { get; set; }

        private static readonly XmlSerializer serializer = new XmlSerializer(typeof(CarboProject));

        /// <summary>Opens a project file, of this version or an older one. Null when it cannot.</summary>
        public CarboProject DeSerializeXML(string myPath)
        {
            if (File.Exists(myPath) == false)
                return null;

            try
            {
                CarboProject project;

                if (CarboLegacyProject.IsLegacyFile(myPath) == true)
                {
                    project = CarboLegacyProject.Read(myPath);
                }
                else
                {
                    using (FileStream fs = new FileStream(myPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        project = (CarboProject)serializer.Deserialize(fs);

                    if (project.FileVersion > currentFileVersion)
                    {
                        MessageBox.Show("This project was saved by a newer version of Carbo Life Calculator. " +
                            "Please update the application to open it.", "Project not opened", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return null;
                    }
                }

                project.CompleteReading();
                project.filePath = myPath;
                project.justSaved = false;

                return project;
            }
            catch (Exception ex)
            {
                //The serialiser only says where it stopped. The reason is in the exception inside.
                MessageBox.Show(ex.InnerException == null ? ex.Message : ex.Message + Environment.NewLine + ex.InnerException.Message);
                return null;
            }
        }

        /// <summary>
        /// Gives the elements their material back and works out the results, so a project never
        /// shows figures that were left in the file by an older calculation.
        /// </summary>
        private void CompleteReading()
        {
            if (UsedMaterials != null)
            {
                foreach (CarboElement element in elementList)
                {
                    if (element.MaterialRef > 0 && element.MaterialRef <= UsedMaterials.Count)
                        element.Material = UsedMaterials[element.MaterialRef - 1];
                }

                UsedMaterials = null;
            }

            //A project carries its own copy of the material database, so an existing file
            //gets the built in "<Empty>" material here rather than only new ones having it.
            if (CarboDatabase != null)
                CarboDatabase.EnsureSystemMaterials();

            GiveOldAllowancesARate();

            FileVersion = currentFileVersion;

            EC = 0;
            Calculate(getCalculationOptions());
        }

        /// <summary>Numbers the materials in use, ready to be written.</summary>
        private void CollectUsedMaterials()
        {
            Dictionary<CarboMaterial, int> numbers = new Dictionary<CarboMaterial, int>();
            UsedMaterials = new List<CarboMaterial>();

            foreach (CarboElement element in elementList)
            {
                if (element.Material == null)
                {
                    element.MaterialRef = 0;
                    continue;
                }

                int number;

                if (numbers.TryGetValue(element.Material, out number) == false)
                {
                    UsedMaterials.Add(element.Material);
                    number = UsedMaterials.Count;
                    numbers.Add(element.Material, number);
                }

                element.MaterialRef = number;
            }
        }

        /// <summary>
        /// Saves the project. The first time it is saved over a file of an older version, that file
        /// is kept next to it, because the older version cannot open the new one.
        /// </summary>
        public bool SerializeXML(string myPath)
        {
            try
            {
                CollectUsedMaterials();

                //delete all resultdata
                foreach (CarboMaterial cm in UsedMaterials)
                {
                    cm.materiaA4Properties.calcResult = "";
                }

                foreach (CarboMaterial cm in CarboDatabase.CarboMaterialList)
                {
                    cm.materiaA4Properties.calcResult = "";
                    cm.materialC1C4Properties.c2Properties.calcResult = "";
                    cm.materialC1C4Properties.calcResult = "";
                }

                CarboLegacyProject.KeepCopy(myPath);

                PathUtils.SaveSafely(myPath, stream => serializer.Serialize(stream, this));
                justSaved = true;
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
                return false;
            }
            finally
            {
                UsedMaterials = null;
            }
        }

        /// <summary>
        /// The whole project as compressed XML, for undo. Two snapshots of the same state are
        /// byte for byte equal, which is how an unchanged project is told apart from an edit.
        ///
        /// justSaved and filePath are written blank: saving is not an edit, and undoing must not
        /// move the project back to a file name it had before a Save As.
        /// </summary>
        public byte[] ToSnapshot()
        {
            bool savedFlag = justSaved;
            string savedPath = filePath;

            try
            {
                justSaved = false;
                filePath = "";
                CollectUsedMaterials();

                using (MemoryStream ms = new MemoryStream())
                {
                    //Entitize, or net48 writes \r\n raw and reads it back as \n, so multi-line text changes.
                    XmlWriterSettings settings = new XmlWriterSettings { NewLineHandling = NewLineHandling.Entitize };

                    using (GZipStream zip = new GZipStream(ms, CompressionLevel.Fastest))
                    using (XmlWriter writer = XmlWriter.Create(zip, settings))
                        serializer.Serialize(writer, this);

                    return ms.ToArray();
                }
            }
            finally
            {
                UsedMaterials = null;
                justSaved = savedFlag;
                filePath = savedPath;
            }
        }

        /// <summary>Reads back a <see cref="ToSnapshot"/>. The caller sets filePath and justSaved.</summary>
        public static CarboProject FromSnapshot(byte[] snapshot)
        {
            CarboProject project;

            using (MemoryStream ms = new MemoryStream(snapshot))
            using (GZipStream zip = new GZipStream(ms, CompressionMode.Decompress))
                project = (CarboProject)serializer.Deserialize(zip);

            project.CompleteReading();

            return project;
        }
    }
}
