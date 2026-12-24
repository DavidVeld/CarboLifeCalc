using CarboLifeAPI.Data.Superseded;
using Microsoft.Office.Interop.Excel;
using Microsoft.Vbe.Interop;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.ConstrainedExecution;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Xml.Serialization;


namespace CarboLifeAPI.Data
{
    [Serializable]
    public class CarboProject
    {
        public CarboGroupSettings RevitImportSettings { get; set; }
        public CarboDatabase CarboDatabase { get; set; }
        public CarboEnergyProperties energyProperties { get; set; }
        public string Name { get; set; }
        public string Number { get; set; }

        /// <summary>
        /// The building type, which decides the benchmark the overview graph rates the project
        /// against. It has to be one of the BuildingType names in data\Letidata.csv: the combo box
        /// is filled from that file and the benchmark lookup compares the text exactly.
        /// See DefaultBuildingType and ResolveBuildingType.
        /// </summary>
        public string Category { get; set; }
        public string Description { get; set; }

        /// <summary>
        /// The building type a new project starts on.
        ///
        /// It must be spelled the way data\Letidata.csv spells it, odd capital and all. The old
        /// default, "Structure", is not a row in that file, so the combo box had nothing to select
        /// and came up blank, and both benchmark lookups returned null - the SCORS graph drew its
        /// bands with no indicator arrow on them until someone picked a type by hand.
        /// </summary>
        public const string DefaultBuildingType = "IstructE Structure";
        public double SocialCost { get; set; }
        //Calculated Values
        public double EE { get; set; }
        public double EC { get; set; }
        //public double Value { get; set; }
        public double Area { get; set; }
        public double AreaNew { get; set; }

        /// <summary>
        /// Uncertanty Factor, this is used to calculate the uncertainty of the project, it is a factor that is multiplied with the total EC value per element. Range = 0 - 1;
        /// </summary>
        public double UncertFact { get; set; }

        public string filePath { get; set; }

        /// <summary>
        /// This propery sets whether the elements analyses is only a part of a building, if false this is a refurb.
        /// </summary>
        public bool totalAreaIsNew { get; set; }

        //Global Calculations:
        /// <summary>
        /// A0 global in kgCo2
        /// </summary>
        public double A0Global { get; set; }
        public double A0GlobalUncert 
        { get 
            { return (A0Global * (1 + UncertFact)); 
            } 
        }


        /// <summary>
        /// tCo2
        /// </summary>
        public double A5Global { get; set; }

        //public double A5Factor { get; set; }
        public double A5AreaFactor { get; set; }
        /// <summary>
        /// tCo2
        /// </summary>
        public double b675Global { get; set; }

        public double B67Factor { get; set; }
        public double demoArea { get; set; }
        public double C1Factor { get; set; }

        /// <summary>
        /// tCo2
        /// </summary>
        public double C1Global { get; set; }

        //Absolute total including Global Values
        public double ECTotal { get; set; }
        /// <summary>
        /// This is the materialmap that can be used to map the materials.
        /// </summary>
        /// 

        //Calc Switches
        public bool calculateA0 { get; set; }
        public bool calculateA13 { get; set; }
        public bool calculateA4 { get; set; }
        public bool calculateA5 { get; set; }
        public bool calculateB { get; set; }
        public bool calculateB67 { get; set; }
        public bool calculateC { get; set; }
        public bool calculateD { get; set; }
        public bool calculateAdd { get; set; }
        public bool calculateSeq { get; set; }

        /// <summary>
        /// Defines Whether Substructure Volumes Are Included
        /// </summary>
        public bool calculateSubStructure { get; set; }

        public string valueUnit { get; set; }
        public int designLife { get; set; }

        public List<CarboMapElement> carboMaterialMap  { get; set; }
        public List<CarboLevel> carboLevelList { get; set; }

        private ObservableCollection<CarboElement> elementList;

        private ObservableCollection<CarboGroup> groupList;
        public ObservableCollection<CarboElement> getAllElements
        {
            get { return elementList; }
        }

        /// <summary>
        /// All Groups
        /// </summary>
        public ObservableCollection<CarboGroup> getGroupList
        {
            get {return groupList;}
        }


        //System field
        public bool justSaved;

        /// <summary>
        /// Raised at the end of every CalculateProject. The pages recalculate after each edit,
        /// so this is where the main window learns that the project may have changed and takes
        /// an undo snapshot.
        /// </summary>
        [field: NonSerialized]
        public event EventHandler Calculated;

        public CarboGroup getTotalsGroup()
        {
            CarboGroup newGroup = new CarboGroup();
            newGroup.Category = "Total";
            newGroup.Material = null;
            newGroup.Description = "Totals";
            newGroup.Volume = 0;
            newGroup.Density = 0;
            newGroup.Mass = 0;
            newGroup.ECI = 0;
            newGroup.EC = 0;
            newGroup.Id = getNewId();
            //double totals = 0;


            foreach (CarboGroup cgr in getGroupList)
            {
                newGroup.EC += cgr.EC;
                newGroup.Mass += cgr.Mass;
                newGroup.Volume += cgr.Volume;
                newGroup.TotalVolume += cgr.TotalVolume;

                newGroup.Density += newGroup.Mass / newGroup.TotalVolume;


                foreach (CarboElement ca in cgr.AllElements)
                {
                    newGroup.AllElements.Add(ca.CopyMe());
                }
            }
            newGroup.EC = Math.Round(newGroup.EC, 2);
            newGroup.PerCent = 100;

            return newGroup;
        }

        public void SetGroups(ObservableCollection<CarboGroup> groupList)
        {
            this.groupList = groupList;
        }

        /// <summary>
        /// Generates a new CarboProject
        /// </summary>
        public CarboProject()
        {
            //UserPaths
            PathUtils.CheckFileLocations();

            CarboSettings settings = new CarboSettings().Load();

            ApplyProjectDefaults(settings);

            CarboDatabase = new CarboDatabase();
            CarboDatabase = CarboDatabase.DeSerializeXML("");
        }

        /// <summary>
        /// Every default a new project starts with, in one place.
        ///
        /// The two constructors used to carry their own copy of this list and they disagreed:
        /// C1Factor was 35 here and 3.40 there, a ten fold difference in demolition carbon
        /// decided purely by which overload the caller happened to use (3.40 is the value the
        /// sample project and the shipped settings carry, so 35 was the stray one). calculateSeq
        /// and A5Global differed too, and worst of all this overload built a fresh
        /// CarboGroupSettings instead of reading the user's saved defaults, so a project created
        /// through it silently ignored the company import settings the whole sharing feature
        /// exists to distribute.
        /// </summary>
        private void ApplyProjectDefaults(CarboSettings settings)
        {
            //The import settings the user, or the company, has actually configured.
            RevitImportSettings = settings.defaultCarboGroupSettings != null
                ? settings.defaultCarboGroupSettings
                : new CarboGroupSettings();

            groupList = new ObservableCollection<CarboGroup>();
            elementList = new ObservableCollection<CarboElement>();
            carboLevelList = new List<CarboLevel>();
            energyProperties = new CarboEnergyProperties();

            Name = "New Project";
            Number = "000000";
            Category = DefaultBuildingType;
            Description = "New Project";
            valueUnit = string.IsNullOrEmpty(settings.Currency) ? "£" : settings.Currency;
            Area = 1;
            AreaNew = 1;
            totalAreaIsNew = true;

            //C1 Global
            demoArea = 0;
            C1Global = 0;
            C1Factor = 3.40; // kg CO₂e per m2

            //A Global
            //Held in kg, like every other reader of A0Global: the project settings box divides by
            //1000 to show tonnes and multiplies by 1000 on the way back in. The old seed of 1 was
            //one kilogram, which came up as "0.001" in a box labelled tCO₂e and read as a number
            //somebody had chosen rather than a placeholder.
            //
            //Area is still 1 here, so this is the one tonne floor. The import calls SeedA0FromArea
            //again once it knows the real GIA; see GetSeedA0.
            A0Global = GetSeedA0(Area);

            //Recomputed by CalculateProject from AreaNew and A5AreaFactor, so this is only a seed.
            A5Global = 0;
            A5AreaFactor = 20; //kg CO₂e per m2

            //Social
            SocialCost = DefaultSocialCostPerTCO2;

            //New projects don't need to be saved
            justSaved = true;

            calculateA0 = true;
            calculateA13 = true;
            calculateA4 = true;
            calculateA5 = true;
            calculateB = false;
            calculateB67 = false;
            calculateSeq = true;
            calculateC = true;
            calculateD = false;
            calculateAdd = false;

            designLife = settings.defaultDesignLife;

            calculateSubStructure = true;

            UncertFact = RevitImportSettings.UncertaintyFactor;
        }

        /// <summary>
        /// The rate a new project's A0 allowance is seeded at, in kg CO₂e per m² of GIA.
        ///
        /// A0 is the pre-construction stage: site investigations, surveys, and the design work
        /// itself. RICS WLCA 2nd edition makes it optional for buildings and says it is normally
        /// assumed to be zero for them, and neither the IStructE SCORS bands nor the LETI targets
        /// contain any A0 at all - both rate A1-A5. So there is no published rate to copy, and
        /// this is deliberately a token: enough to appear in the breakdown and be noticed, small
        /// enough that nobody could mistake it for an assessed figure.
        ///
        /// A rate rather than a fixed tonnage because getUpfrontTotals feeds A0 into the number
        /// that is divided by GIA and rated against those bands. A flat 10 tCO₂e - what this used
        /// to be - is 0.55 kgCO₂e/m² on a 20,000 m² tower and 55 on a 200 m² house, which on the
        /// IStructE scale is more than the whole width of the A++ band. At a rate it is 1 kgCO₂e/m²
        /// on both, and the rating moves by the same negligible amount whatever the project size.
        /// </summary>
        public const double DefaultA0RatePerM2 = 1.0;

        /// <summary>
        /// The seed is rounded up to a whole tonne, so the project settings box - which reads in
        /// tonnes - always shows a round number rather than "0.237".
        /// </summary>
        private const double a0SeedRoundingKg = 1000;

        /// <summary>
        /// The A0 allowance a project of this floor area starts on, in kg CO₂e.
        ///
        /// <see cref="DefaultA0RatePerM2"/> per m², rounded up to the next whole tonne, and never
        /// less than one: a project too small to reach a tonne still had preliminary studies done
        /// on it, and zero would drop A0 out of the breakdown entirely.
        /// </summary>
        /// <param name="area">Gross internal area in m²</param>
        public static double GetSeedA0(double area)
        {
            //An area that is missing, zero or nonsense still gets the floor rather than a
            //NaN carried into every total downstream.
            if (area > 0 == false || double.IsInfinity(area))
                return a0SeedRoundingKg;

            double kg = area * DefaultA0RatePerM2;

            //The GIA can arrive as 3000.0000000000005 from the square feet Revit stores it in,
            //and rounding that up would hand back four tonnes where three was meant. Settled to
            //the milligram first, which is far below anything the rounding below can see.
            double tonnes = Math.Ceiling(Math.Round(kg, 6) / a0SeedRoundingKg);

            if (tonnes < 1)
                tonnes = 1;

            return tonnes * a0SeedRoundingKg;
        }

        /// <summary>
        /// Puts the A0 allowance back on the seed for this project's floor area.
        ///
        /// Only for a project being created: A0 is a figure the user owns and edits in the
        /// project settings, so unlike A5Global and C1Global it is never recomputed by
        /// CalculateProject. Updating an existing project must not call this.
        /// </summary>
        public void SeedA0FromArea()
        {
            A0Global = GetSeedA0(Area);
        }

        /// <summary>
        /// Settles Category on one of the building types the benchmark data actually offers, and
        /// returns it, so the caller can select it in a combo box knowing it is there.
        ///
        /// A project saved before DefaultBuildingType was a real benchmark name carries
        /// "Structure", and a project can also carry a type since removed from Letidata.csv.
        /// Either way it selected nothing in the combo box and matched no benchmark, and the
        /// value is written into the CSV and JSON exports as well, so it is repaired here rather
        /// than papered over in the interface.
        /// </summary>
        /// <param name="availableTypes">The building types the data file offers.</param>
        /// <returns>The building type now on the project.</returns>
        public string ResolveBuildingType(IEnumerable<string> availableTypes)
        {
            List<string> types = new List<string>();

            if (availableTypes != null)
            {
                foreach (string type in availableTypes)
                {
                    if (string.IsNullOrEmpty(type) == false)
                        types.Add(type);
                }
            }

            //Nothing to check against: Letidata.csv is missing or empty, which the list loader
            //already reports. Replacing the project's own value on top of that would only lose it.
            if (types.Count == 0)
                return Category;

            foreach (string type in types)
            {
                if (string.Equals(type, Category, StringComparison.OrdinalIgnoreCase) == true)
                {
                    //Adopt the file's spelling: the benchmark lookup compares the text exactly, so
                    //a project written with different capitals would otherwise still find nothing.
                    Category = type;
                    return Category;
                }
            }

            //Not a type this data knows. Prefer the default, and fall back to the first row only
            //if a rewritten data file no longer carries it.
            Category = types.Contains(DefaultBuildingType) == true ? DefaultBuildingType : types[0];

            return Category;
        }


        /// <summary>
        /// Generates a new CarboProject
        /// </summary>
        /// <param name="selectedTemplateFile">Optional path to a selected template "" uses the set default template</param>
        public CarboProject(string selectedTemplateFile = "")
        {
            //UserPaths
            PathUtils.CheckFileLocations();

            CarboSettings settings = new CarboSettings().Load();

            ApplyProjectDefaults(settings);

            CarboDatabase = new CarboDatabase();

            string template = selectedTemplateFile ?? "";

            if (template.EndsWith("cxml", StringComparison.OrdinalIgnoreCase))
            {
                CarboDatabase = CarboDatabase.DeSerializeXML(template);
            }
            else if (template.EndsWith("csv", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    List<CarboMaterial> materiallist = DataExportUtils.GetMaterialDatabaseFromCVSFile(template);

                    foreach (CarboMaterial cm in materiallist)
                    {

                        CarboDatabase.CarboMaterialList.Add(cm);
                    }
                }
                catch(Exception ex)
                {
                    MessageBox.Show("Error importing materials from CSV, please review","Error",MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }

            //No usable template was named, so fall back to the configured default rather than
            //carrying on with an empty database. An empty database matches every material to a
            //blank row, which prices the whole project at zero without saying anything.
            //A database holding nothing but the built in material is still empty for this purpose.
            if (CarboDatabase == null || CarboDatabase.CarboMaterialList == null
                || CarboDatabase.CarboMaterialList.Count(m => m != null && m.IsSystemEmpty() == false) == 0)
            {
                CarboDatabase = new CarboDatabase().DeSerializeXML("");
            }

            //A CSV import builds the list by hand, so make sure the built in material is there too.
            if (CarboDatabase != null)
                CarboDatabase.EnsureSystemMaterials();

            UncertFact = RevitImportSettings.UncertaintyFactor;

        }

        /// <summary>
        /// Generates groups from the lose elements.
        /// </summary>
        public void CreateGroups()
        {
            //get default group settings;
            //CarboSettings groupSettings = new CarboSettings().Load();
            //groupSettings = groupSettings.DeSerializeXML();

            //Before anything is calculated: the calculation overwrites both. See UpdateProject.
            foreach (CarboElement ce in this.elementList)
                ce.RememberImportedValues();

            this.groupList = CarboElementImporter.GroupElementsAdvanced(this.elementList, RevitImportSettings, CarboDatabase);
            CalculateProject();
        }
        /// <summary>
        /// Update all the groups with the current materials in the database.
        /// </summary>
        public void UpdateAllMaterials()
        {
            List<string> updatedmaterials = new List<string>();
                foreach (CarboGroup gr in this.groupList)
                {
                try
                {
                    CarboMaterial cm = CarboDatabase.GetExcactMatch(gr.Material.Name);
                    if (cm != null)
                    {
                        if (cm.ECI != gr.ECI)
                        {
                            //The material has been changed, update required. 
                            gr.Material = cm;

                            if (gr.AllElements.Count > 0)
                            {
                                gr.RefreshValuesFromElements();
                            }

                            gr.CalculateTotals();

                            updatedmaterials.Add(gr.MaterialName);
                        }
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
            }
        }

        /// <summary>
        /// Updates the project with the elements inside another carbogroup
        /// </summary>
        /// <param name="newProject"></param>
        public void UpdateProject(CarboProject projectWithElements)
        {
            int totalNewElements;
            int totalOldElements;
            int updatedElements = 0;
            int newElementsInGroup = 0;
            int newElementsWithNoGroup = 0;
            int deletedElements = 0;
            int deletedGroups = 0;

            //Replace All Elements iterate though each element in the new list and the following things can happen:
            // 0. Elements that dont exist in the old file need to be deleted. This will be done first to schrink the search table
            // 1. The item was found (id match and material match) the volumes are then replaced
            // 2. The element wasnt found, and thus it needs to be added to a group, or a new group will be made for it.
            // 4. cleanup, groups without elements, that had elements before will need to be deleted.
            // 5. compound elements need to be reviewed for the future, as they can be trcky to deal with atm.

            totalNewElements = projectWithElements.elementList.Count;
            totalOldElements = this.elementList.Count;

            //Update the element list;
            this.elementList = new ObservableCollection<CarboElement>();
            foreach (CarboElement ce in projectWithElements.elementList)
            {
                CarboElement ceNew = new CarboElement();
                ceNew = ce.CopyMe();
                this.elementList.Add(ceNew);
            }

            //this.elementList = new List<CarboElement>(projectWithElements.elementList);

            //What the model says now, recorded before the calculation overwrites it.
            foreach (CarboElement ce in projectWithElements.elementList)
                ce.RememberImportedValues();

            //The generated allowances are rebuilt from their parent groups at the end, so what was
            //there is noted before any parent is added or removed.
            Dictionary<CarboGroupOrigin, CarboMaterial> allowances = getAllowanceMaterials();
            List<CarboGroup> groupsBefore = getGroupList.ToList();

            //Elements that are still there but no longer belong in the group they were in, with
            //what they were. They join another group, or get a copy of their old one.
            Dictionary<CarboElement, KeyValuePair<CarboGroup, CarboElement>> moved =
                new Dictionary<CarboElement, KeyValuePair<CarboGroup, CarboElement>>();

            //The groups made during this update, with the group each was made after.
            Dictionary<CarboGroup, CarboGroup> madeAfter = new Dictionary<CarboGroup, CarboGroup>();

            //Clear the project so we can track the updates.
            foreach (CarboElement ce in elementList)
            {
                ce.isUpdated = false;
            }
            foreach (CarboGroup cg in getGroupList)
            {
                if (cg.AllElements.Count > 0)
                {
                    foreach (CarboElement ce in cg.AllElements)
                    {
                        ce.isUpdated = false;
                    }
                }
            }

            Dictionary<long, List<KeyValuePair<CarboGroup, CarboElement>>> existingElements = getImportedElementsById();

            //1 Update similar elements and flag the ones that are done.
            for (int i = projectWithElements.elementList.Count - 1; i >= 0; i--)
            {
                CarboElement ceNew = projectWithElements.elementList[i] as CarboElement;
                if (ceNew != null)
                {
                    bool isfoundinGroup = false;
                    //bool isfoundinElementList = false;

                    //Check and update the groups: the groups
                    isfoundinGroup = updateinGroups(ceNew, existingElements, moved);

                    //if the element was found and updated, 
                    if (isfoundinGroup == true)
                    {
                        //remove from list, it has been done;
                        updatedElements++;
                        projectWithElements.elementList.RemoveAt(i);
                        //ceNew.isUpdated = true;
                    }
                }

            }

            //Elements that wern't flagged in the new list must be new, they need to be added to the right group.
            for (int i = projectWithElements.elementList.Count - 1; i >= 0; i--)
            {
                CarboElement ceNew = projectWithElements.elementList[i] as CarboElement;
                if (ceNew != null)
                {
                    //each element will be assesed individually.
                    //Look through the element list:
                    if (ceNew.isUpdated == false)
                    {
                        bool insertedinGroup = false;

                        //Check and update the groups: the groups
                        insertedinGroup = insertinGroups(ceNew);

                        if (insertedinGroup == true)
                        {
                            //The element was found in an existing group and was updated
                            newElementsInGroup++;
                            projectWithElements.elementList.RemoveAt(i);
                        }
                        else
                        {
                            //Elements that wern't flagged in the new list must need their own new group;
                            //A new group need to be made for this element;
                            newElementsWithNoGroup++;

                            KeyValuePair<CarboGroup, CarboElement> origin;

                            if (moved.TryGetValue(ceNew, out origin) == true)
                                NewGroupLike(origin.Key, origin.Value, ceNew, madeAfter);
                            else
                            {
                                //The same material in the same category has been mapped already, by
                                //the user or the mapping file, so the new group follows that choice.
                                CarboGroup similar = getGroupList.FirstOrDefault(g =>
                                    g.IsAutoGenerated() == false && g.Material != null && g.AllElements.Any(e =>
                                        e.Category == ceNew.Category && e.MaterialName == ceNew.MaterialName));

                                if (similar != null)
                                    NewGroupLike(similar, null, ceNew, madeAfter);
                                else
                                    this.NewGroup(ceNew);
                            }

                            //The materialname was given by the elements, the values now need to be matched with a own one.
                            //cg.MaterialName = closestGroupMaterial.Name;
                            //cg.setMaterial(closestGroupMaterial);


                            projectWithElements.elementList.RemoveAt(i);

                        }
                    }
                }
            }

            //Remove all the elements in groups that werent updated, and delete the groups if empty
            for (int i = this.groupList.Count - 1; i >= 0; i--)
            {
                CarboGroup group = this.groupList[i] as CarboGroup;

                if (group != null && group.IsAutoGenerated() == false)
                {
                    bool deletegroup = false;

                    if (group.AllElements.Count > 0)
                    {
                        for (int j = group.AllElements.Count - 1; j >= 0; j--)
                        {
                            CarboElement ce = group.AllElements[j] as CarboElement;
                            if (ce != null)
                            {
                                if (ce.isUpdated == false)
                                {
                                    //We found a element that doesnt exist anymore
                                    group.AllElements.RemoveAt(j);
                                    deletedElements++;
                                }
                            }
                        }
                        //if the group is empty after all the elemetns are deleted, remove the group;
                        if(group.AllElements.Count == 0)
                        {
                            deletegroup = true;
                        }
                    }

                    if (deletegroup == true)
                    {
                        this.groupList.RemoveAt(i);
                        deletedGroups++;
                    }
                }
            }

            updateAllowances(allowances, groupsBefore, madeAfter);

            //getElementsFromGroups;

            string message =
                "Project updated: " + Environment.NewLine +
                "Old nr of elements: " + totalOldElements + Environment.NewLine +
                "New nr of elements: " + totalNewElements + Environment.NewLine +
                "Nr of elements updated: " + updatedElements + Environment.NewLine +
                "Nr of elements added to groups: " + newElementsInGroup + Environment.NewLine +
                "Nr of elements added to new groups: " + newElementsWithNoGroup + Environment.NewLine +
                "Elements deleted: " + deletedElements + Environment.NewLine +
                "Groups deleted: " + deletedGroups + Environment.NewLine;

            justSaved = false;

            MessageBox.Show(message, "Results", MessageBoxButton.OK);
        }

        private void NewGroup(CarboElement ceNew)
        {
            try
            {
                ceNew.isUpdated = true;
                CarboGroup newGroup = new CarboGroup(ceNew);

                CarboMaterial closestGroupMaterial = CarboDatabase.getClosestMatch(ceNew.MaterialName);
                //cg.MaterialName = closestGroupMaterial.Name;
                newGroup.setMaterial(closestGroupMaterial);
                closestGroupMaterial.CalculateTotals();

                this.AddGroup(newGroup);
            }
            catch
            { 
            }
        }

        /// <summary>
        /// A group for an element that fits none of the existing ones, made after a group the user
        /// has already set up: its material, waste, additional and life are kept, and only what the
        /// model says about the element is different.
        /// </summary>
        /// <param name="source">The group to follow</param>
        /// <param name="ceOld">The element as it was in that group, null when it is a new element</param>
        /// <param name="ceNew">The element as it is in the model now</param>
        /// <param name="madeAfter">Records which group the new one was made after</param>
        private void NewGroupLike(CarboGroup source, CarboElement ceOld, CarboElement ceNew,
            Dictionary<CarboGroup, CarboGroup> madeAfter)
        {
            CarboGroup newGroup = source.Clone() as CarboGroup;

            //The category can be typed over in the app, so it stays unless the model's has changed.
            if (ceOld == null || ceOld.Category != ceNew.Category)
                newGroup.Category = ceNew.Category;

            newGroup.SubCategory = ceNew.SubCategory;
            newGroup.isExisting = ceNew.isExisting;
            newGroup.isDemolished = ceNew.isDemolished;
            newGroup.isSubstructure = ceNew.isSubstructure;
            newGroup.additionalData = ceNew.AdditionalData;
            newGroup.RcDensity = ceNew.rcDensity;
            newGroup.Grade = ceNew.Grade;

            //A correction typed into the group stays, unless it is the correction in the model that
            //has changed, or the element was never in that group.
            if (ceOld == null || sameImported(ceOld.ImportedCorrection, ceNew.ImportedCorrection) == false)
            {
                newGroup.Correction = ceNew.Correction;
                newGroup.CorrectionDescription = "";
            }

            newGroup.getDescription(RevitImportSettings);

            ceNew.isUpdated = true;
            newGroup.AllElements.Add(ceNew);

            this.AddGroup(newGroup);

            CarboGroup original;
            madeAfter[newGroup] = madeAfter.TryGetValue(source, out original) ? original : source;
        }

        private bool insertinGroups(CarboElement ceNew)
        {
            foreach (CarboGroup cg in getGroupList)
            {
                //The generated groups hold copies of other groups' elements, never new ones.
                if (cg.IsAutoGenerated() == true)
                    continue;

                foreach (CarboElement ceOld in cg.AllElements)
                {
                    if (ceOld.MaterialName == ceNew.MaterialName && belongTogether(cg, ceOld, ceNew) == true)
                    {
                        ceNew.isUpdated = true;
                        cg.AllElements.Add(ceNew);
                        justSaved = false;

                        return true;
                    }
                }
            }

            //element is not found this will be put in a new group;
            justSaved = false;

            return false;
        }

        /// <summary>
        /// Whether the model describes two elements alike enough to share a group. The same rules,
        /// and the same settings, as the grouping of a new import, see
        /// CarboElementImporter.AddToCarboGroupV2.
        ///
        /// It compares what the model said about both, not the group's own values: a correction the
        /// user typed into the group in the app is theirs, and is no reason to split it.
        /// </summary>
        private bool belongTogether(CarboGroup group, CarboElement ceOld, CarboElement ceNew)
        {
            if (ceOld.Category != ceNew.Category ||
                ceOld.SubCategory != ceNew.SubCategory ||
                ceOld.isDemolished != ceNew.isDemolished ||
                ceOld.isExisting != ceNew.isExisting)
                return false;

            CarboGroupSettings settings = RevitImportSettings;

            if (settings.IncludeSubStructure == true && ceOld.isSubstructure != ceNew.isSubstructure)
                return false;

            if (settings.IncludeAdditionalParameter == true && (ceOld.AdditionalData ?? "") != (ceNew.AdditionalData ?? ""))
                return false;

            if (settings.mapReinforcement == true && ceOld.rcDensity != ceNew.rcDensity)
                return false;

            //Not known for an element saved by an older version and no longer in the model. Then the
            //group's own correction is the best answer there is.
            if (settings.IncludeCorrectionParameter == true &&
                sameImported(ceOld.ImportedCorrection ?? group.Correction, ceNew.ImportedCorrection) == false)
                return false;

            if (settings.IncludeGradeParameter == true && ceOld.ImportedGrade != null &&
                sameImported(ceOld.ImportedGrade, ceNew.ImportedGrade) == false)
                return false;

            return true;
        }

        private static bool sameImported(string first, string second)
        {
            return (first ?? "").Trim() == (second ?? "").Trim();
        }

        /// <summary>Every element that came from the model, by Id, with the group it is in.</summary>
        private Dictionary<long, List<KeyValuePair<CarboGroup, CarboElement>>> getImportedElementsById()
        {
            Dictionary<long, List<KeyValuePair<CarboGroup, CarboElement>>> result =
                new Dictionary<long, List<KeyValuePair<CarboGroup, CarboElement>>>();

            foreach (CarboGroup cg in getGroupList)
            {
                if (cg.IsAutoGenerated() == true)
                    continue;

                foreach (CarboElement ce in cg.AllElements)
                {
                    List<KeyValuePair<CarboGroup, CarboElement>> sameId;

                    if (result.TryGetValue(ce.Id, out sameId) == false)
                    {
                        sameId = new List<KeyValuePair<CarboGroup, CarboElement>>();
                        result.Add(ce.Id, sameId);
                    }

                    sameId.Add(new KeyValuePair<CarboGroup, CarboElement>(cg, ce));
                }
            }

            return result;
        }

        [Obsolete]
        private bool updateinElementList(CarboElement ceNew)
        {
            bool result = false;
            //check all existing elements for its 
            foreach (CarboElement ceOld in elementList)
            {
                bool isSimilar = isElementSimilar(ceOld, ceNew);
                if (ceOld.Id == ceNew.Id && ceOld.MaterialName == ceNew.MaterialName && ceOld.isUpdated == false)
                {
                    //A match was found, update the element

                        //These two match, we can update the volume
                        ceOld.Volume = ceNew.Volume;
                        ceOld.Volume_Total = 0;
                        //not sure about the below:
                        ceOld.Category = ceNew.Category;
                        ceOld.Category = ceNew.SubCategory;

                        //Set Flags
                        ceOld.isUpdated = true;
                    justSaved = false;

                    return true;
                }
            }
            //element is not found 
            return result;
        }

        /// <summary>
        /// Refreshes the element in the group it is already in. When the model has changed something
        /// the groups are made by, a correction, a phase, the substructure tick, it no longer belongs
        /// there: it is listed in moved and left for UpdateProject to place again.
        /// </summary>
        private bool updateinGroups(CarboElement ceNew,
            Dictionary<long, List<KeyValuePair<CarboGroup, CarboElement>>> existingElements,
            Dictionary<CarboElement, KeyValuePair<CarboGroup, CarboElement>> moved)
        {
            justSaved = false;

            List<KeyValuePair<CarboGroup, CarboElement>> sameId;

            if (existingElements.TryGetValue(ceNew.Id, out sameId) == false)
                return false;

            //An element can be there more than once, in several subcategories or split groups. The one
            //it still matches in full comes first, so the others are not taken for a change.
            foreach (KeyValuePair<CarboGroup, CarboElement> existing in sameId.OrderBy(e =>
                belongTogether(e.Key, e.Value, ceNew) ? 0 : 1))
            {
                CarboElement ceOld = existing.Value;

                if (isElementSimilar(ceOld, ceNew) == false)
                    continue;

                //A file saved by an older version does not know what the model said. The first
                //update records it, and changes are seen from the next one on. Guessing instead
                //would undo corrections the user typed into the group.
                if (ceOld.ImportedCorrection == null)
                    ceOld.ImportedCorrection = ceNew.ImportedCorrection;
                if (ceOld.ImportedGrade == null)
                    ceOld.ImportedGrade = ceNew.ImportedGrade;

                if (belongTogether(existing.Key, ceOld, ceNew) == false)
                {
                    //Whether it is ticked into the calculation is the user's choice, not the model's.
                    ceNew.includeInCalc = ceOld.includeInCalc;
                    moved[ceNew] = existing;
                    return false;
                }

                ceOld.Volume = ceNew.Volume;
                ceOld.Volume_Total = 0;
                ceOld.Name = ceNew.Name;
                ceOld.Area = ceNew.Area;
                ceOld.Level = ceNew.Level;
                ceOld.LevelName = ceNew.LevelName;
                ceOld.isSubstructure = ceNew.isSubstructure;
                ceOld.AdditionalData = ceNew.AdditionalData;
                ceOld.rcDensity = ceNew.rcDensity;
                ceOld.ImportedCorrection = ceNew.ImportedCorrection;
                ceOld.ImportedGrade = ceNew.ImportedGrade;

                //Set Flags
                ceOld.isUpdated = true;

                return true;
            }

            //element is not found 
            return false;
        }

        /// <summary>
        /// The kinds of allowance group this project has, reinforcement and connections, each with
        /// the material it is made of.
        /// </summary>
        private Dictionary<CarboGroupOrigin, CarboMaterial> getAllowanceMaterials()
        {
            Dictionary<CarboGroupOrigin, CarboMaterial> result = new Dictionary<CarboGroupOrigin, CarboMaterial>();

            foreach (CarboGroup cg in getGroupList)
            {
                if (cg.IsAutoGenerated() == true && cg.Material != null && result.ContainsKey(cg.Origin) == false)
                    result.Add(cg.Origin, cg.Material);
            }

            return result;
        }

        /// <summary>
        /// Brings the reinforcement and connection groups in line with their parent groups after an
        /// update from the model. They hold copies of the parent's elements, and kept the volumes of
        /// the previous import.
        ///
        /// A group that is there is refilled rather than made again, so a material or a rate the
        /// user has changed on it stays. A group whose parent is gone goes too. A parent made after
        /// another group follows that group's allowances, with what the user changed on them, and
        /// an entirely new parent gets the ones the project was already using. A parent that had
        /// none before is left without: the user may have deleted it.
        /// </summary>
        /// <param name="allowances">The kinds of allowance the project had before the update</param>
        /// <param name="groupsBefore">The groups the project had before the update</param>
        /// <param name="madeAfter">The groups this update made after another one, with that one</param>
        private void updateAllowances(Dictionary<CarboGroupOrigin, CarboMaterial> allowances, List<CarboGroup> groupsBefore,
            Dictionary<CarboGroup, CarboGroup> madeAfter)
        {
            if (allowances.Count == 0)
                return;

            foreach (CarboGroup allowance in getGroupList.Where(g => g.IsAutoGenerated()).ToList())
            {
                //Without either there is nothing to refill it from, or with.
                if (string.IsNullOrEmpty(allowance.VolumeLink) == true || allowance.Material == null)
                    continue;

                CarboGroup parent = getGroupList.FirstOrDefault(g =>
                    g.IsAutoGenerated() == false && g.Id.ToString() == allowance.VolumeLink);

                if (parent == null)
                {
                    groupList.Remove(allowance);
                    continue;
                }

                //A parent without elements has a typed volume, which an update does not touch.
                if (parent.AllElements.Count == 0)
                    continue;

                double rate = allowance.AllElements.Count > 0 ? allowance.AllElements[0].rcDensity : allowance.RcDensity;

                allowance.AllElements = parent.AllElements
                    .Select(ce => getAllowanceElement(ce, allowance.Material, allowance.Origin, rate))
                    .ToList();
            }

            List<CarboGroup> newAllowances = new List<CarboGroup>();

            foreach (CarboGroup parent in getGroupList.Except(groupsBefore).ToList())
            {
                if (parent.IsAutoGenerated() == true || parent.Material == null)
                    continue;

                CarboGroup source;
                madeAfter.TryGetValue(parent, out source);

                foreach (KeyValuePair<CarboGroupOrigin, CarboMaterial> allowance in allowances)
                {
                    if (source != null)
                    {
                        foreach (CarboGroup existing in groupsBefore.Where(g =>
                            g.Origin == allowance.Key && g.Material != null && g.VolumeLink == source.Id.ToString()))
                        {
                            CarboGroup followed = getAllowanceLike(existing, source, parent);

                            if (followed != null)
                                newAllowances.Add(followed);
                        }

                        continue;
                    }

                    CarboGroup newAllowance = null;

                    if (allowance.Key == CarboGroupOrigin.Reinforcement &&
                        SameMaterialCategory(parent.Material.Category, RevitImportSettings.RCMaterialCategory))
                    {
                        newAllowance = getRCGroup(parent, allowance.Value);
                    }
                    else if (allowance.Key == CarboGroupOrigin.SteelConnection &&
                        RevitImportSettings.SteelConnectionPercentage > 0 &&
                        SameMaterialCategory(parent.Material.Category, RevitImportSettings.SteelMaterialCategory))
                    {
                        newAllowance = getConnectionGroup(parent, allowance.Value, RevitImportSettings.SteelConnectionPercentage,
                            CarboGroupCategories.SteelConnections, "steel", CarboGroupOrigin.SteelConnection);
                    }
                    else if (allowance.Key == CarboGroupOrigin.TimberConnection &&
                        RevitImportSettings.TimberConnectionPercentage > 0 &&
                        SameMaterialCategory(parent.Material.Category, RevitImportSettings.TimberMaterialCategory))
                    {
                        newAllowance = getConnectionGroup(parent, allowance.Value, RevitImportSettings.TimberConnectionPercentage,
                            CarboGroupCategories.TimberConnections, "timber", CarboGroupOrigin.TimberConnection);
                    }

                    if (newAllowance != null)
                        newAllowances.Add(newAllowance);
                }
            }

            AddGroups(newAllowances);
        }

        /// <summary>
        /// The allowance of one group, made again for a group that was made after it.
        /// </summary>
        /// <param name="allowance">The reinforcement or connection group to follow</param>
        /// <param name="source">The group that allowance belongs to</param>
        /// <param name="parent">The group that needs one like it</param>
        private CarboGroup getAllowanceLike(CarboGroup allowance, CarboGroup source, CarboGroup parent)
        {
            string sourceCorrection = source.Correction ?? "";
            string correction = allowance.Correction ?? "";

            //Another reinforcement rate in the model replaces the one that was there.
            if (allowance.Origin == CarboGroupOrigin.Reinforcement &&
                RevitImportSettings.mapReinforcement == true && source.RcDensity != parent.RcDensity)
                return getRCGroup(parent, allowance.Material);

            CarboGroup result = allowance.Clone() as CarboGroup;

            result.VolumeLink = parent.Id.ToString();
            result.SubCategory = parent.SubCategory;
            result.Grade = parent.Grade;
            result.RcDensity = parent.RcDensity;
            result.isExisting = parent.isExisting;
            result.isDemolished = parent.isDemolished;
            result.isSubstructure = parent.isSubstructure;
            result.additionalData = parent.additionalData;

            //An allowance's correction is its parent's with its own share behind it. One that does
            //not start that way was typed in by the user, and is kept as it is.
            if (correction.StartsWith(sourceCorrection, StringComparison.Ordinal) == true)
                result.Correction = (parent.Correction ?? "") + correction.Substring(sourceCorrection.Length);

            const string substructureNote = " (Substructure)";
            string description = (result.Description ?? "").Replace(substructureNote, "");
            result.Description = parent.isSubstructure ? description + substructureNote : description;

            double rate = allowance.AllElements.Count > 0 ? allowance.AllElements[0].rcDensity : allowance.RcDensity;

            result.AllElements = parent.AllElements
                .Select(ce => getAllowanceElement(ce, allowance.Material, allowance.Origin, rate))
                .ToList();

            return result;
        }

        /// <summary>
        /// The copy of a parent's element that goes into its reinforcement or connection group.
        /// </summary>
        /// <param name="ce">The element of the parent group</param>
        /// <param name="material">The material of the allowance</param>
        /// <param name="origin">Which allowance it is for</param>
        /// <param name="rcRate">The reinforcement rate in kg/m3, only used for reinforcement</param>
        private static CarboElement getAllowanceElement(CarboElement ce, CarboMaterial material, CarboGroupOrigin origin, double rcRate)
        {
            CarboElement result = ce.CopyMe();

            //Not the parent's tick: leaveOutAllowancesOfExcludedElements follows that, so the
            //allowance comes back when the element does.
            result.includeInCalc = true;

            //The category this allowance belongs to, which is what the merged graphs
            //report it under, see CarboCalcTextUtils.getMergedCategoryName.
            result.SubCategory = ce.Category;
            result.MaterialName = material.Name;
            result.CarboMaterialName = material.Name;

            if (origin == CarboGroupOrigin.Reinforcement)
            {
                result.Category = CarboGroupCategories.Reinforcement;
                result.Name = "Reinforcement of " + ce.Name;
                result.rcDensity = rcRate;
            }
            else
            {
                result.Category = origin == CarboGroupOrigin.TimberConnection
                    ? CarboGroupCategories.TimberConnections
                    : CarboGroupCategories.SteelConnections;
                result.Name = "Connections of " + ce.Name;
            }

            return result;
        }

        private bool isElementSimilar(CarboElement ceOld, CarboElement ceNew)
        {
            bool result = false;

            if (ceOld.Id == ceNew.Id &&
                ceOld.MaterialName == ceNew.MaterialName &&
                ceOld.isUpdated == false)
            {
                return true;

            }
            return result;
        }


        /// <summary>
        /// After creating a mapping list, you can use this method to update all map all the groups in a project.
        /// </summary>
        /// <summary>
        /// Applies carboMaterialMap to every imported group.
        /// </summary>
        /// <param name="source">
        /// Who supplied the map. A map the user just built in the material mapper marks the groups
        /// it covers as UserAssigned, the saved defaultmappingfile.xml marks them as MappingFile.
        /// Either way the group stops being flagged for review: the material has been decided,
        /// whatever the matcher's original guess scored. Rows the user left unchanged in the
        /// mapper are skipped, see CarboMapElement.IsChangedByUser.
        /// </param>
        public void mapAllMaterials(CarboMaterialSource source = CarboMaterialSource.MappingFile)
        {
            if (carboMaterialMap != null)
            {
                if (carboMaterialMap.Count > 0)
                {
                    foreach (CarboGroup gr in this.groupList)
                    {
                        try
                        {
                            //Generated groups take their material from the import settings, not
                            //from the mapping file, and they are rebuilt from those settings on
                            //every run. Letting the map swap the material here left the group's
                            //Correction still dividing by the OLD material's density - a
                            //reinforcement group's correction is "*(kg per m3 / rebar density)" -
                            //so the allowance silently came out at the wrong mass.
                            if (gr.IsAutoGenerated() == true)
                                continue;

                            //MApping only works where elements are imported from Revit and the group contains elements
                            if (gr.AllElements != null && gr.AllElements.Count > 0)
                            {
                                //First see if a change is required;
                                //Find the map file of this group using a single element in the group;
                                CarboMapElement mapElement = GetMapItem(gr.AllElements[0].MaterialName, gr.Category, this.CarboDatabase.templateName);
                                //A row the user left alone in the mapper changes nothing, so the
                                //group keeps its note: "[FROM MAPPING FILE]" stays, rather than
                                //turning into "[USER ASSIGNED]" for a choice nobody made.
                                if (mapElement != null && mapElement.IsChangedByUser() == false)
                                    continue;

                                if (mapElement != null)
                                {
                                    //Get the material from the mapping name;
                                    CarboMaterial cm = CarboDatabase.GetExcactMatch(mapElement.carboNAME);

                                    if (cm != null)
                                    {
                                        //see if the material need changing;
                                        if (cm.Name != gr.MaterialName)
                                        {
                                            //Only update if the mapping file suggest a change.
                                            gr.Material = cm;
                                            gr.Waste = cm.WasteFactor;
                                            gr.Density = cm.Density;
                                            gr.RefreshValuesFromElements();
                                            gr.CalculateTotals();

                                        }

                                        //Stamped whether or not the material actually changed. A
                                        //map that names the material the matcher already guessed
                                        //is a confirmation of that guess, and used to leave the
                                        //group still wearing its "[CHECK MATERIAL 0.42] REVIEW"
                                        //note purely because nothing needed swapping.
                                        gr.SetMaterialProvenance(source, 1, "");
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(ex.Message);
                        }
                    }
                }
            }
            else
            {
                MessageBox.Show("Please setup your material map first.");
            }
        }

        /*
        private CarboMapElement GetMapItem(string materialName, string category, string template)
        {
            CarboMapElement result = null;

            if (carboMaterialMap != null)
            {
                if (carboMaterialMap.Count > 0)
                {
                    foreach (CarboMapElement mapE in carboMaterialMap)
                    {
                        try
                        {
                            if(mapE.category == category && mapE.revitName == materialName && mapE.templateName == template)
                            {
                                return mapE;
                            }
                        }
                        catch
                        {
                            return null;
                        }
                    }
                }
            }
            return result;
        }
        */

        private CarboMapElement GetMapItem(string materialName, string category, string template)
        {
            if (carboMaterialMap == null || carboMaterialMap.Count == 0)
                return null;

            // Use LINQ for cleaner, faster lookup
            return carboMaterialMap.FirstOrDefault(e =>
                string.Equals(e.revitName, materialName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.category, category, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.templateName, template, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Resets all the isupadtedflags in all the elements and groups, usefull if you want to make precise selections
        /// </summary>
        public void ResetElementFlags()
        {
            foreach(CarboElement ce in elementList)
            {
                ce.isUpdated = false;
            }
            foreach(CarboGroup cg in groupList)
            {
                if(cg.AllElements.Count > 0)
                {
                    foreach (CarboElement ce in cg.AllElements)
                    {
                        ce.isUpdated = false;
                    }
                }
            }
        }


        public List<CarboDataPoint> getMaterialTotals()
        {
            List<CarboDataPoint> valueList = new List<CarboDataPoint>();
            try
            {

                foreach (CarboGroup CarboGroup in this.groupList)
                {

                    CarboDataPoint newelement = new CarboDataPoint();
                    newelement.Name = CarboGroup.MaterialName;
                    newelement.Value = CarboGroup.EC;

                    bool merged = false;

                    //Add a new databoint, orr add value if exists
                    if (valueList.Count > 0)
                    {
                        foreach (CarboDataPoint pp in valueList)
                        {
                            if (pp.Name == newelement.Name)
                            {
                                pp.Value += newelement.Value;
                                merged = true;
                                break;
                            }
                        }
                    }
                    if (merged == false)
                        valueList.Add(newelement);
                }
            }
            catch
            {
                return null;
            }
            
            //Values should return now;
            return valueList;
        }

        public List<CarboDataPoint> getCategoryTotals()
        {
            List<CarboDataPoint> valueList = new List<CarboDataPoint>();
            try
            {

                foreach (CarboGroup CarboGroup in this.groupList)
                {

                    CarboDataPoint newelement = new CarboDataPoint();
                    newelement.Name = CarboGroup.Category;
                    newelement.Value = CarboGroup.EC;

                    bool merged = false;

                    //Add a new databoint, orr add value if exists
                    if (valueList.Count > 0)
                    {
                        foreach (CarboDataPoint pp in valueList)
                        {
                            if (pp.Name == newelement.Name)
                            {
                                pp.Value += newelement.Value;
                                merged = true;
                                break;
                            }
                        }
                    }
                    if (merged == false)
                        valueList.Add(newelement);
                }
            }
            catch
            {
                return null;
            }

            //Values should return now;
            return valueList;
        }

        /// <summary>
        /// Returns a list of the project totals (12 items)
        /// A1-A3, A4, A5 (Material), A5(Global), B1-B7, C1-C4, C1(Global), D, Sequestration, Additional)
        /// These are net values(based on the corrected converted Total Volume
        /// </summary>
        /// <returns>Returns a list of the project totals (12 items) in kgCO₂</returns>
        public List<CarboDataPoint> getPhaseTotals(bool calculateAll = false)
        {
            List<CarboDataPoint> valueList = new List<CarboDataPoint>();
            try
            {
                CarboDataPoint cb_A1A3 = new CarboDataPoint("A1-A3", 0);
                CarboDataPoint cb_A4 = new CarboDataPoint("A4", 0);
                CarboDataPoint cb_A5 = new CarboDataPoint("A5(Material)",0);

                CarboDataPoint cb_B1B5 = new CarboDataPoint("B1-B7", 0);
                CarboDataPoint cb_C1C4 = new CarboDataPoint("C1-C4", 0);

                CarboDataPoint cb_D = new CarboDataPoint("D", 0);
                CarboDataPoint cb_Seq = new CarboDataPoint("Sequestration", 0);
                CarboDataPoint Added = new CarboDataPoint("Additional", 0);

                //These are global calculated values through settings

                CarboDataPoint cb_A0 = new CarboDataPoint("A0(Global)", this.A0GlobalUncert);
                CarboDataPoint cb_A5Global = new CarboDataPoint("A5(Global)", this.A5Global * 1000);
                CarboDataPoint cb_C1Global = new CarboDataPoint("C1(Global)", this.C1Global * 1000);
                CarboDataPoint cb_B67D2 = new CarboDataPoint("Energy B6-B7 + D2 (Global)", getEnergyGlobal() * 1000);

                //A
                if (calculateA0 == true || calculateAll == true)
                    valueList.Add(cb_A0);

                if (calculateA13 == true || calculateAll == true)
                    valueList.Add(cb_A1A3);

                if(calculateA4 == true || calculateAll == true)
                    valueList.Add(cb_A4);

                if (calculateA5 == true || calculateAll == true)
                {
                    valueList.Add(cb_A5);
                    valueList.Add(cb_A5Global);
                }

                if(calculateB == true || calculateAll == true)
                    valueList.Add(cb_B1B5);

                if(calculateB67 == true || calculateAll == true)
                    valueList.Add(cb_B67D2);

                if (calculateC == true || calculateAll == true)
                {
                    valueList.Add(cb_C1C4);
                    valueList.Add(cb_C1Global);
                }

                if (calculateD == true || calculateAll == true)
                    valueList.Add(cb_D);

                if(calculateSeq == true || calculateAll == true)
                    valueList.Add(cb_Seq);

                if (calculateAdd == true || calculateAll == true)
                    valueList.Add(Added);


                foreach (CarboGroup CarboGroup in this.groupList)
                {
                    double EC_A1A3 = CarboGroup.getTotalA1A3;
                    double EC_A4 = CarboGroup.getTotalA4;
                    double EC_A5 = CarboGroup.getTotalA5;
                    double EC_B1B7 = CarboGroup.getTotalB1B7;
                    double EC_C1C4 = CarboGroup.getTotalC1C4;
                    double EC_D = CarboGroup.getTotalD;
                    double EC_Seq = CarboGroup.getTotalSeq;
                    double EC_Add = CarboGroup.getTotalMix;

                    if (valueList.Count > 0)
                    {
                        foreach (CarboDataPoint pp in valueList)
                        {
                            string ppName = pp.Name;

                            if (ppName == "A1-A3")
                            {
                                pp.Value += EC_A1A3;
                            }
                            else if (ppName == "A4")
                            {
                                pp.Value += EC_A4;
                            }
                            else if (ppName == "A5(Material)")
                            {
                                pp.Value += EC_A5;
                            }
                            else if (ppName == "B1-B7")
                            {
                                pp.Value += EC_B1B7;
                            }
                            else if (ppName == "C1-C4")
                            {
                                pp.Value += EC_C1C4;
                            }
                            else if (ppName == "D")
                            {
                                pp.Value += EC_D;
                            }
                            else if (ppName == "Additional")
                            {
                                pp.Value += EC_Add;
                            }
                            else if (ppName == "Sequestration")
                            {
                                pp.Value += EC_Seq;
                            }
                            else
                            {
                                pp.Value += 0;
                            }
                        }
                    }

                }
            }
            catch
            {
                return null;
            }

            //Values should return now;
            return valueList;
        }

        internal List<CarboMaterial> getUsedmaterials()
        {
            List<CarboMaterial> result = new List<CarboMaterial>();

            foreach (CarboGroup group in getGroupList)
            {
                //get material from group
                CarboMaterial material = group.Material;
                bool isunique = true;
                
                foreach (CarboMaterial mat in result)
                {
                    if (material.Name == mat.Name)
                    {
                        isunique = false;
                        break;
                    }
                }
                    if(isunique == true)
                        result.Add(material);
            }
            return result;
        }
        /// <summary>
        /// The operational energy carbon, B6 + B7 - D2, in tCO₂e with the uncertainty factor on,
        /// as the energy figures currently stand.
        ///
        /// The one place this number is made. It used to be written out four times and they
        /// disagreed: CalculateProject applied the uncertainty factor, getTotalEC and
        /// getPhaseTotals did not, and CalculateProjectByPhase added it whether B6/B7 was switched
        /// on or not. So with any uncertainty set, the Overview total, the phase chart and the two
        /// halves of the LCAx export all carried different energy carbon. Uncertainty applies to
        /// every module, operational energy included, exactly as it does to A0, A5 and C1.
        ///
        /// Reads energyProperties.value rather than b675Global so a total asked for straight after
        /// the energy dialog is edited is current, not one CalculateProject behind.
        /// </summary>
        private double getEnergyGlobal()
        {
            if (energyProperties == null)
                return 0;

            return (energyProperties.value / 1000) * (1 + UncertFact);
        }

        /// <summary>
        /// Returns the toal EC including the global values
        /// </summary>
        /// <returns>EC based on selection in tCO2e</returns>
        public double getTotalEC() 
        {
            double totalMaterials = getTotalsGroup().EC;

            double totalA0 = 0;
            double totalA5 = 0;
            double totalC1 = 0;
            double totalB6B7 = 0;

            if(calculateA0 == true)
                totalA0 = this.A0GlobalUncert / 1000;

            if (calculateA5 == true)
                totalA5 = A5Global;

            if (calculateC == true)
                totalC1 = C1Global;

            if (calculateB67 == true)
                totalB6B7 = getEnergyGlobal();


            double totalTotal = totalMaterials + totalA0 + totalA5 + totalC1 + totalB6B7;

            this.ECTotal = totalTotal;

            return totalTotal;
        }
        /// <summary>
        /// Returns the total social carbon costs
        /// </summary>
        /// <returns></returns>
        public double getTotalSocialCost()
        {
            double result = getTotalEC() * SocialCost;

            return result;
        }

        //This will attempt to create a calc for summary: 
        /// <summary>
        /// This value returns the project in bits of text you can use to build a report 
        /// </summary>
        /// <returns> 
        /// 0. All Phase groups
        /// 1. Values
        /// 2. A bit of Text
        /// </returns>
        public List<string> getCalcText()
        {
            this.CalculateProject();

            List<string> result = new List<string>();

            string phaseGroup = "";
            string resultvalues = "";

            //Get the datavalues:
            List<CarboDataPoint> PieceListLifePoint = new List<CarboDataPoint>();

            //Get all data:
            PieceListLifePoint = getPhaseTotals();


            //Add A0
            if (calculateA0 == true)
            {
                phaseGroup += "A0  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "A0(Global)") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //Add A1-A5
            if (calculateA13 == true)
            {
                phaseGroup += "A1-A3  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "A1-A3") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //A4
            if (calculateA4 == true)
            {
                phaseGroup += "A4  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "A4") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //A5
            if (calculateA5 == true)
            {
                phaseGroup += "A5(Material)  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "A5(Material)") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            if (calculateA5 == true)

            {
                phaseGroup += "A5(Global)  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "A5(Global)") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //B
            if (calculateB == true)
            {
                phaseGroup += "B1-B7  " + Environment.NewLine; 
                resultvalues += Utils.getString(PieceListLifePoint, "B1-B7") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }
            if (calculateB67 == true)
            {
                phaseGroup += "B6-B7 + D2(Energy)  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "Energy B6-B7 + D2 (Global)") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //C
            if (calculateC == true)
            {
                phaseGroup += "C1-C4  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "C1-C4") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //C
            if (calculateC == true)
            {
                phaseGroup += "C1(Global)  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "C1(Global)") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //D
            if (calculateD == true)
            {
                phaseGroup += "D  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "D") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //Sequestration
            if (calculateSeq == true)
            {
                phaseGroup += "Sequestration  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "Sequestration") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            //Add
            if (calculateAdd == true)
            {
                phaseGroup += "Additional  " + Environment.NewLine;
                resultvalues += Utils.getString(PieceListLifePoint, "Additional") + Environment.NewLine;
            }
            else
            {
                //result += Math.Round(0f, 1) + Environment.NewLine;
            }

            result.Add(phaseGroup);
            result.Add(resultvalues);

            return result;
        }

        // Equivalence factors used in the summary text (getGeneralText).
        // Sources and derivations are documented in the wiki (05. The Calculation, Equivalences).

        /// <summary>
        /// Average UK car, one year: DESNZ 2025 average car (unknown fuel) ~0.17 kgCO2e/km incl. well-to-tank,
        /// times ~11,300 km/year (DfT National Travel Survey, ~7,000 miles/car/year).
        /// </summary>
        public const double EquivalenceTCO2PerCarYear = 2.0;

        /// <summary>
        /// One passenger, one-way London to New York: ~5,570 km great circle + 8% DESNZ uplift = ~6,000 km,
        /// times the DESNZ 2025 long-haul average-cabin factor incl. radiative forcing (0.153 kgCO2e/pkm).
        /// </summary>
        public const double EquivalenceTCO2PerFlight = 0.9;

        /// <summary>
        /// Trees (Spruce or Fir) needed to absorb one tonne of CO2e over 30 years: ~0.1 tCO2e stored per planted tree
        /// by year 30 in a UK conifer stand (Woodland Carbon Code lookup tables, moderate yield class).
        /// </summary>
        public const double EquivalenceTreesPerTCO2 = 10;

        /// <summary>
        /// Mortality cost of carbon: 4,434 tCO2e emitted in 2020 causes one excess death globally by 2100
        /// (Bressler 2021, Nature Communications 12:4467, central estimate, DICE baseline scenario).
        /// </summary>
        public const double EquivalenceTCO2PerDeath = 4434;

        /// <summary>
        /// Default social cost of carbon per tCO2e for new projects: UK Green Book central value for 2026 (£264, 2020 prices).
        /// </summary>
        public const double DefaultSocialCostPerTCO2 = 264;

        /// <summary>A total in kg per m2 of GIA, or a note when there is no GIA to divide by.</summary>
        private string getPerAreaText(double total)
        {
            if (Area <= 0)
                return "not available, no GIA is set";

            return Math.Round(total / Area, 0).ToString("N") + " kgCO₂e/m²";
        }

        public string getGeneralText()
        {
            CarboSettings carboSettings = new CarboSettings();
            carboSettings = carboSettings.Load();

            bool showCars = carboSettings.showCars;
            bool showTrees = carboSettings.showTrees;
            bool showPlanes = carboSettings.showPlanes;
            bool showSCC = carboSettings.showSCC;
            bool showDeaths = carboSettings.showDeaths;



            string result = "";
            double calculatedCo2 = this.getTotalEC();

            //Get the social carbon costs
            double socialCarbonCost = Math.Round(this.SocialCost * calculatedCo2, 0, MidpointRounding.AwayFromZero);
            //Most projects emit far less than 4,434 tCO2e, so keep two decimals rather than rounding them to zero people.
            double carbonDeathCost = Math.Round(calculatedCo2 / EquivalenceTCO2PerDeath, 2, MidpointRounding.AwayFromZero);
            string carbonDeathText = carbonDeathCost < 10 ? carbonDeathCost.ToString("0.##") : carbonDeathCost.ToString("N0");

            double carCarbon = Math.Round(calculatedCo2 / EquivalenceTCO2PerCarYear, 2);
            double planeCarbon = Math.Round(calculatedCo2 / EquivalenceTCO2PerFlight, 2);
            double treesNeeded = Math.Round(calculatedCo2 * EquivalenceTreesPerTCO2, 0);

            string peopleUnits = "people";

            if(carbonDeathCost == 1)
            {
                peopleUnits = "person";
            }

            string generalText = "";
            double totalsUpf = getUpfrontTotals();

            double totalsEmb = getEmbodiedTotals();
            double area = Math.Round(Area,0);

            generalText += "The calculated values are based on an uncertainty factor of: " + Math.Round((UncertFact * 100), 0).ToString("N") + " %" + Environment.NewLine;
            generalText += "and a GIA of: " + Math.Round((area), 0).ToString("N") + " m2." + Environment.NewLine;

            generalText += Environment.NewLine;

            generalText += "The Upfront Carbon Footprint (A0-A5) is: " + Math.Round((totalsUpf / 1000), 0).ToString("N") + " tCO₂e" + Environment.NewLine;
            generalText += "The Embodied Carbon Footprint (A0-C & Seq) is: " + Math.Round((totalsEmb / 1000), 0).ToString("N") + " tCO₂e" + Environment.NewLine;

            generalText += "The Upfront Carbon Intensity (A0-A5): " + getPerAreaText(totalsUpf) + Environment.NewLine;
            generalText += "The Embodied Carbon Intensity (A0-C): " + getPerAreaText(totalsEmb) + Environment.NewLine;

            generalText += Environment.NewLine;
            if (showCars == true)
            {
                generalText += "This equals the emissions of " + carCarbon.ToString() + " average UK cars driven for one year (" + EquivalenceTCO2PerCarYear.ToString("0.0") + " tCO₂e/car/year)" + Environment.NewLine;
            }

            if (showPlanes == true)
            {
                generalText += "This is equivalent to " + planeCarbon.ToString() + " passengers flying one-way from London to New York (" + EquivalenceTCO2PerFlight.ToString("0.0") + " tCO₂e/passenger)" + Environment.NewLine;
            }

            if (showTrees == true)
            {
                generalText += "Absorbing this would take " + treesNeeded.ToString("N0") + " trees (Spruce or Fir) growing for 30 years (" + EquivalenceTreesPerTCO2.ToString("0") + " trees/tCO₂e)" + Environment.NewLine;
            }

            if (showSCC == true)
            {
                generalText += "The Social Carbon Cost of this project is: " + this.valueUnit + " " + socialCarbonCost.ToString("N") + " (at " + this.valueUnit + " " + this.SocialCost.ToString("N0") + "/tCO₂e)" + Environment.NewLine;
            }

            if (showDeaths == true)
            {
                generalText += "Between now and 2100 this is estimated to cause the death of: " + carbonDeathText + " " + peopleUnits + " (" + EquivalenceTCO2PerDeath.ToString("N0") + " tCO₂e/death, Bressler 2021)" + Environment.NewLine;
            }

            result = generalText;

            return result;
        }



        /// <summary>
        /// This is the main function that refreshes the entire projects calculation
        /// </summary>
        public void CalculateProject()
        {
         
            EC = 0;
            ECTotal = 0;
            double globalTotals = 0;

            double uncertaintyFactor = 1 + UncertFact;


            leaveOutAllowancesOfExcludedElements();

            //This Will calculate all totals of MATERIAL SPECIFIC VALUES and set all the individual element values;
            foreach (CarboGroup cg in groupList)
            {
                cg.CalculateTotals(calculateA13, calculateA4, calculateA5, calculateB, calculateC, calculateD, calculateSeq, calculateAdd, calculateSubStructure, UncertFact);
                //EE += cg.EE;
                EC += cg.EC;
            }

            foreach (CarboGroup cg in groupList)
            {
                cg.SetPercentageOf(EC);
            }

            //Once all Group Totals are calculated, print back the ECI and EC to each individual element.
            bakeToElements();

            setElementotals();

            //Set Global Values if required

            if (calculateA0 == true)
                globalTotals += A0GlobalUncert / 1000;
            else { }
            //Ignore

            if (calculateA5 == true)
            {
                //this.A5Global = ((A5Factor * (Value / 100000)) / 1000) * uncertaintyFactor;
                this.A5Global = ((AreaNew * A5AreaFactor) / 1000) * uncertaintyFactor;
                globalTotals += this.A5Global;

            }
            else { }
            //Ignore

            if (calculateC == true)
            {
                this.C1Global = ((demoArea * C1Factor) / 1000) * uncertaintyFactor;
                globalTotals += this.C1Global ;
            }
            else { }
            //Ignore

            //Always worked out, so b675Global is never left over from an earlier design life or
            //energy figure; whether it is COUNTED is the flag's business, here and in getTotalEC.
            if (energyProperties != null)
                energyProperties.calculate(this.designLife);

            this.b675Global = getEnergyGlobal();

            if (calculateB67 == true)
                globalTotals += this.b675Global;

            //Msterial Properties + Globals = total

            ECTotal = EC + globalTotals;

            justSaved = false;

            Calculated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Leaves the reinforcement and connection allowance of an element out of the calculation
        /// when the element itself is left out, unticked or substructure while that is off.
        ///
        /// The allowance groups hold copies of their parent's elements, each with its own tick, so
        /// taking a wall out used to leave its reinforcement in the total.
        /// </summary>
        private void leaveOutAllowancesOfExcludedElements()
        {
            List<CarboGroup> allowances = groupList.Where(g => g.IsAutoGenerated() && g.AllElements != null).ToList();

            if (allowances.Count == 0)
                return;

            List<CarboGroup> parents = groupList.Where(g => g.IsAutoGenerated() == false && g.AllElements != null).ToList();
            ILookup<long, CarboElement> everywhere = parents.SelectMany(g => g.AllElements).ToLookup(e => e.Id);

            foreach (CarboGroup allowance in allowances)
            {
                CarboGroup parent = parents.FirstOrDefault(g => g.Id.ToString() == allowance.VolumeLink);
                ILookup<long, CarboElement> inParent = parent == null ? null : parent.AllElements.ToLookup(e => e.Id);

                foreach (IGrouping<long, CarboElement> copies in allowance.AllElements.GroupBy(e => e.Id))
                {
                    //Moved, split or merged into another group: then it is looked up by Id anywhere.
                    List<CarboElement> originals = inParent != null && inParent.Contains(copies.Key)
                        ? inParent[copies.Key].ToList()
                        : everywhere[copies.Key].ToList();

                    List<bool> leftOut = originals
                        .Select(e => e.countsInCalculation(calculateSubStructure) == false).ToList();

                    int i = 0;

                    //One Id can be in a group more than once, a wall with two layers of the same
                    //concrete. The copies are made in the parent's order, so they pair up one to one.
                    //When they no longer do, the allowance only goes when every original has gone.
                    foreach (CarboElement copy in copies)
                    {
                        copy.parentLeftOut = leftOut.Count == copies.Count()
                            ? leftOut[i]
                            : leftOut.Count > 0 && leftOut.All(o => o);
                        i++;
                    }
                }
            }
        }

        /// <summary>
        /// Iterates over all Grouped elments and applies most accurate information;
        /// </summary>
        private void bakeToElements()
        {
            foreach (CarboGroup cg in groupList)
            {
                if (cg.AllElements != null)
                {
                    if (cg.AllElements.Count > 0)
                    {
                        for (int i = 0; i <= cg.AllElements.Count - 1; i++)
                        {
                            CarboElement ce = cg.AllElements[i];
                            ce.ECI = cg.ECI;
                            ce.Correction = cg.Correction;

                            //Built from the same terms as CarboGroup's own EC line, so the
                            //element carbon adds up to the group carbon. It used to be
                            //cg.ECI * ce.Mass, which left out the B1-B7 in-use carbon and the
                            //B4 replacement count, so the sum of the elements never reconciled
                            //with the group total the report prints.
                            //Group EC is in tonnes, an element carries kg.
                            double inuseECI = calculateB && cg.inUseProperties != null ? cg.inUseProperties.totalECI : 0;
                            double replacements = cg.inUseProperties != null ? cg.inUseProperties.B4 : 1;

                            ce.EC = (cg.ECI + inuseECI) * ce.Mass * replacements;
                        }
                    }
                }
            }


        }

        /// <summary>
        /// Forces the Project to calculate by phase, even if is is not set by the project. Leaving blank will result in a full report of all phases.
        ///
        /// TO REFACTOR. This is a second, hand-maintained copy of the totals in CalculateProject,
        /// differing only in reading its per-module flags from arguments rather than from the
        /// project, and in skipping setElementotals. Two copies of one calculation drift, and
        /// this one had: A0 was added in kilograms to a sum of tonnes, a thousandfold error that
        /// survived because nothing calls this with fullResult true. It is corrected below.
        ///
        /// Two differences are still outstanding and want a proper look, not a patch:
        ///
        ///  - A5 and C1 are computed inline here and thrown away, where CalculateProject assigns
        ///    this.A5Global and this.C1Global. After a call to this method those properties still
        ///    hold whatever the last CalculateProject left, and DataExportUtils reads them. Fixing
        ///    it changes what this writes to the object rather than only what it returns, so it
        ///    needs testing against the exports. B6/B7 no longer has this problem: both methods
        ///    take it from getEnergyGlobal.
        ///
        ///  - The right end state is one calculation taking the module flags as a parameter,
        ///    with both entry points calling it. Worth doing when there is room to test the
        ///    exports and the overview graphs against it, rather than on the way to a release.
        /// </summary>
        /// <param name="cA13"></param>
        /// <param name="cA4"></param>
        /// <param name="cA5"></param>
        /// <param name="cB"></param>
        /// <param name="cC"></param>
        /// <param name="cD"></param>
        /// <param name="cSeq"></param>
        /// <param name="cAdd"></param>
        public void CalculateProjectByPhase(bool cA13 = true, bool cA4 = true, bool cA5 = true, bool cB = true, bool cC = true, bool cD = true, bool cSeq = true, bool cAdd = true, bool cEnergyUse = true, bool cA0 = true)
        {

            EC = 0;
            ECTotal = 0;
            double globalTotals = 0;
            double uncertaintyFactor = 1 + UncertFact;


            leaveOutAllowancesOfExcludedElements();

            //This Will calculate all totals and set all the individual element values;
            foreach (CarboGroup cg in groupList)
            {
                cg.CalculateTotals(cA13, cA4, cA5, cB, cC, cD, cSeq, cAdd, calculateSubStructure, UncertFact);
                //EE += cg.EE;
                EC += cg.EC;
            }

            foreach (CarboGroup cg in groupList)
            {
                cg.SetPercentageOf(EC);
            }

            //Set element totals This is not done for a phase calculation
            //setElementotals();
            //Set Global Values if required

            if (cA0 == true)
                //Kilograms to tonnes, as CalculateProject does. A0Global is held in kg while EC
                //and every other term of this sum are in tonnes, so leaving the division out put
                //A0 in a thousand times over: on a 5,000 m2 project that is 5,500 tCO2e added
                //where 5.5 was meant, several times the whole structural total.
                //
                //It never showed, because the only callers are getResultTable and
                //getByElementTable with fullResult true and nothing passes that today. The tables
                //they return carry no A0 column either - the damage was to ECTotal, which this
                //method overwrites and CarboCompare, the phase pie chart and the LCAx export all
                //read afterwards.
                globalTotals += A0GlobalUncert / 1000;
            else { }
            //Ignore

            if (cA5 == true)
                globalTotals += ((AreaNew * A5AreaFactor) / 1000) * uncertaintyFactor;

            else { }
            //Ignore

            if (cC == true)
                globalTotals += ((demoArea * C1Factor) / 1000) * uncertaintyFactor;

            else { }
            //Ignore

            //cEnergyUse, not the project's calculateB67: this method takes its module flags as
            //arguments, and reading the project's flag for this one alone meant the energy was
            //calculated by one switch and added to the total regardless of either.
            if (cEnergyUse == true)
            {
                if (energyProperties != null)
                    energyProperties.calculate(this.designLife);

                globalTotals += getEnergyGlobal();
            }

            ECTotal = EC + globalTotals;



            justSaved = false;

        }


        private void setElementotals()
        {
            //Generate a new ALL elements list from the calculated values in the Groups.
            //The buffer is indexed by element Id so imprinting below is a O(1) lookup per element
            //instead of a scan through the whole buffer.
            List<CarboElement> orderedBuffer;
            Dictionary<Int64, CarboElement> elementbuffer = buildElementTotalsBuffer(out orderedBuffer);

            //Now Imprint them into the elements totals
            foreach (CarboGroup cg in groupList)
            {
                if (cg.AllElements != null)
                {
                    if (cg.AllElements.Count > 0)
                    {
                        for (int i = 0; i<=cg.AllElements.Count - 1; i++)
                        {
                            CarboElement ce = cg.AllElements[i];
                            ce.CarboMaterialName = cg.MaterialName;

                            addBufferToElement(elementbuffer, ce);
                        }
                    }
                }
            }

            justSaved = false;
        }

        /// <summary>
        /// Returns a full list of elements with their Revit element totals, useful if elements are constructred using layer or parts. This is a copy 0f the elements containing their id's and total mass, volue EC and ECi values.
        /// </summary>
        /// <returns></returns>
        public List<CarboElement> getTemporaryElementListWithTotals()
        {
            List<CarboElement> orderedBuffer;
            buildElementTotalsBuffer(out orderedBuffer);

            return orderedBuffer;
        }

        /// <summary>
        /// Builds the cumulative totals per Revit element id. Elements that are split over more than one
        /// group (layered or part based elements) are merged into a single buffer entry.
        /// </summary>
        /// <param name="orderedBuffer">The same buffer entries in the order they were first encountered.</param>
        /// <returns>The buffer entries keyed on element Id.</returns>
        private Dictionary<Int64, CarboElement> buildElementTotalsBuffer(out List<CarboElement> orderedBuffer)
        {
            Dictionary<Int64, CarboElement> elementbuffer = new Dictionary<Int64, CarboElement>();
            orderedBuffer = new List<CarboElement>();

            foreach (CarboGroup cg in groupList)
            {
                if (cg.AllElements != null)
                {
                    if (cg.AllElements.Count > 0)
                    {
                        foreach (CarboElement ce in cg.AllElements)
                        {
                            addToBuffer(elementbuffer, orderedBuffer, ce);
                        }
                    }
                }
            }

            justSaved = false;

            return elementbuffer;
        }
        /// <summary>
        /// Get a list of all the elemetns from the Groups, these contain all the calculated and cumulitive data 
        /// </summary>
        /// <returns></returns>
        public IEnumerable<CarboElement> getElementsFromGroups()
        {
            List<CarboElement> elementbuffer = new List<CarboElement>();
            List<CarboElement> SortedList = new List<CarboElement>();

            foreach (CarboGroup cg in groupList)
            {
                if (cg.AllElements != null)
                {
                    if (cg.AllElements.Count > 0)
                    {
                        foreach (CarboElement ce in cg.AllElements)
                        {
                            elementbuffer.Add(ce.CopyMe());
                        }
                    }
                }
            }

            if(elementbuffer.Count > 0)
                SortedList = elementbuffer.OrderBy(o => o.Id).ToList();

            return SortedList;

        }

        /// <summary>
        /// Copies the cumulative totals held in the buffer back onto a grouped element.
        /// </summary>
        private static void addBufferToElement(Dictionary<Int64, CarboElement> elementbuffer, CarboElement cElement)
        {
            CarboElement buffer_CE;

            if (elementbuffer.TryGetValue(cElement.Id, out buffer_CE))
            {
                //Set the values;
                cElement.EC_Cumulative = buffer_CE.EC_Cumulative;
                cElement.ECI_Cumulative = buffer_CE.ECI_Cumulative;
                cElement.Volume_Cumulative = buffer_CE.Volume_Cumulative;

                //Do not add mass!
            }
        }

        /// <summary>
        /// Adds an element to the totals buffer, merging it with an earlier entry that shares its Id.
        /// </summary>
        private static void addToBuffer(Dictionary<Int64, CarboElement> elementbuffer, List<CarboElement> orderedBuffer, CarboElement cElement)
        {
            CarboElement buffer_CE;

            if (elementbuffer.TryGetValue(cElement.Id, out buffer_CE))
            {
                //Merge Elements
                //double density = buffer_CE.EC_Total / (buffer_CE.Volume * buffer_CE.ECI_Total);
                double volume_Cumulative = buffer_CE.Volume_Cumulative + cElement.Volume_Total;
                double mass_Cumulative = buffer_CE.Mass + cElement.Mass;

                double EC_Cumulative = buffer_CE.EC_Cumulative + cElement.EC;
                //Calculate combined ECI.
                //No mass means every part of this element is left out of the calculation, since
                //an excluded part carries zero mass (CarboElement.ClearTotals). 0/0 is NaN, and a
                //NaN in the buffer sets the scale of the whole heat map, so keep the ECI it had.
                double ECI_Cumulative = mass_Cumulative > 0
                    ? EC_Cumulative / mass_Cumulative
                    : buffer_CE.ECI_Cumulative;

                //Total EC:
                buffer_CE.EC_Cumulative = EC_Cumulative;
                //Total Volume
                buffer_CE.Volume_Cumulative = volume_Cumulative;
                //Total ECI
                buffer_CE.ECI_Cumulative = ECI_Cumulative;
                //mass Total
                buffer_CE.Mass = mass_Cumulative;
                //Density Total
                // n/a
            }
            else
            {
                //The element doesnt exist yet in the list; add to the list as a new element.
                CarboElement newElement = new CarboElement();
                newElement.Id = cElement.Id;
                newElement.Volume = cElement.Volume;


                newElement.ECI_Cumulative = cElement.ECI;

                //Recalculate:
                newElement.EC = cElement.ECI * cElement.Mass;

                newElement.EC_Cumulative = cElement.EC;

                //Volume_Total, the adjusted volume, not Volume, the gross one.
                //Every other member of the cumulative family is built from adjusted figures:
                //Mass below accumulates cElement.Mass, which is density x Volume_Total, and
                //EC_Cumulative accumulates the adjusted carbon. Seeding this one with the gross
                //volume meant Mass_Cumulative / Volume_Cumulative did not come back to the
                //density, and for an element split across groups the total was the gross volume
                //of the first group plus the adjusted volume of the rest.
                newElement.Volume_Cumulative = cElement.Volume_Total;

                newElement.Mass = cElement.Mass;

                elementbuffer.Add(newElement.Id, newElement);
                orderedBuffer.Add(newElement);
            }
        }
       
        /*
        public void GenerateDummyList()
        {
            //Create a large list of dummy elements;
            elementList = new ObservableCollection<CarboElement>();

            Random rnd = new Random(1000);

            for (int i = 0; i<100; i++)
            {
                double volume = rnd.Next(10, 100);  // creates a random Volume
                int value1 = rnd.Next(1, 5);  // creates a random Volume
                int value2 = rnd.Next(1, 5);  // creates a random Volume

                string materialName = CarboElementImporter.getRandomMaterial(value1);
                string category = CarboElementImporter.getRandomCategory(value2);
                int id = rnd.Next(10000, 20000);

                CarboElement carboLifeElement = new CarboElement();

                carboLifeElement.Id = id;
                carboLifeElement.MaterialName = materialName;
                carboLifeElement.Volume = volume;
                carboLifeElement.Category = category;
                carboLifeElement.SubCategory = "";
                carboLifeElement.Density = 1000;
                //carboLifeElement.Material = new CarboMaterial(materialName);

                elementList.Add(carboLifeElement);
            }

            CalculateProject();
        }
        */

        public void Audit()
        {
            //Check if all groups have unique Id;
            List<int> ids = new List<int>();
            bool renumberGroupIds = false;

            //find error
            //The id was added to the list BEFORE asking whether the list already held it, so the
            //answer was always yes and every project had every group renumbered on every single
            //load. Check first, then record.
            foreach(CarboGroup cg in groupList)
            {
                int idToCheck = cg.Id;

                if (ids.Contains(idToCheck) == true)
                {
                    renumberGroupIds = true;
                    break;
                }

                ids.Add(idToCheck);
            }
            //Fix
            if(renumberGroupIds == true)
            {
                int idnr = 10000;
                foreach (CarboGroup cg in groupList)
                {
                    cg.Id = idnr;
                    idnr++;
                }
            }
            justSaved = false;

        }
        public ObservableCollection<CarboGroup> GetGroupsWithoutElements()
        {
            ObservableCollection<CarboGroup> result = new ObservableCollection<CarboGroup>();

            foreach (CarboGroup cg in groupList)
            {
                if (cg.AllElements.Count == 0)
                    result.Add(cg);
            }

            return result;
        }
        public bool CreateNewGroup(string category = "")
        {
            bool result = false;

            CarboGroup newGroup = new CarboGroup();
            newGroup.Origin = CarboGroupOrigin.Manual;

            if(category != "")
                newGroup.Category = category;

            int id = getNewId();
            newGroup.Id = id;

            AddGroup(newGroup);

            justSaved = false;

            return result;
        }
        public void AddGroups(ObservableCollection<CarboGroup> groupList)
        {
            foreach(CarboGroup cg in groupList)
            {
                AddGroup(cg);
            }

            justSaved = false;
        }
        public void AddGroups(List<CarboGroup> groupList)
        {
            foreach (CarboGroup cg in groupList)
            {
                AddGroup(cg);
            }

            justSaved = false;
        }
        private int getNewId()
        {
            int id = 0;
            foreach(CarboGroup cg in groupList)
            {
                if(cg.Id > id)
                {
                    id = cg.Id;
                }
            }
            return id + 1;
        }
        public void UpdateGroup(CarboGroup carboGroup)
        {
            for (int i = 0; i < groupList.Count; i++)
            {
                CarboGroup cg = groupList[i];
                // Update selected group per se. 
                // 
                if (cg.Id == carboGroup.Id)
                {
                    cg = carboGroup.Copy();

                    //cg.copyValues(carboGroup);

                    cg.CalculateTotals();
                    break;
                }
            }
        }

        public List<Int64> GetElementIdList()
        {
            List<Int64> validElements = new List<Int64>();
            try

            {
                if (groupList.Count > 0)
                {
                    IEnumerable<CarboElement> listOfElement = getElementsFromGroups();

                    foreach (CarboElement element in listOfElement)
                    {
                        validElements.Add(element.Id);
                    }
                }
                else if(elementList.Count > 0)
                {
                    IEnumerable<CarboElement> listOfElement = getAllElements;

                    foreach (CarboElement element in listOfElement)
                    {
                        validElements.Add(element.Id);
                    }
                }
            }
            catch(Exception ex)
            {
                
            }
            //Notes.Select(x => x.Author).Distinct();

            return validElements.Distinct().ToList();
        }
        public void DuplicateGroup(CarboGroup carboGroup)
        {
            CarboGroup newCarboGroup = carboGroup.Copy();
            newCarboGroup.Copy();
            newCarboGroup.Description +=  "- Copy";

            AddGroup(newCarboGroup);

            justSaved = false;

        }
        public void PurgeElements(CarboGroup carboGroup)
        {
            foreach (CarboGroup cg in groupList)
            {
                if (cg.Id == carboGroup.Id)
                {
                    cg.TrucateElements();
                }
            }
        }
        public bool AddGroup(CarboGroup newGroup)
        {
            bool result = false;

            if (!(groupList.Contains(newGroup)))
            {
                newGroup.Id = getNewId();
                groupList.Add(newGroup);
            }
            else
            {
                MessageBox.Show("new group already exists");
                return false;
            }
            justSaved = false;

            return result;

        }
        public void UpdateMaterial(CarboGroup TargetGroup, CarboMaterial NewMaterial)
        {
            if (NewMaterial != null)
            {
                foreach (CarboGroup cg in groupList)
                {
                    // Update selected group per se. 
                    // 
                    if (cg.Id == TargetGroup.Id)
                    {
                        cg.MaterialName = NewMaterial.Name;
                        cg.Material = NewMaterial;
                        cg.Waste = NewMaterial.WasteFactor;

                        //Picked by hand in the material selector, so this group is settled and
                        //stops carrying the matcher's review note. Same reasoning as the mapper.
                        cg.SetMaterialProvenance(CarboMaterialSource.UserAssigned, 1, "");
                    }

                    //Update all idential materials
                    if (cg.Material.Id == NewMaterial.Id)
                    {
                        cg.MaterialName = NewMaterial.Name;
                        cg.Material = NewMaterial;
                        cg.Waste = NewMaterial.WasteFactor;

                        cg.SetMaterialProvenance(CarboMaterialSource.UserAssigned, 1, "");
                    }
                }
            }

            justSaved = false;

        }
        public void DeleteGroup(CarboGroup groupToDelete)
        {
            groupList.Remove(groupToDelete);
            CalculateProject();
        }
        public void AddElement(CarboElement carboElement)
        {
            elementList.Add(carboElement);
            justSaved = false;
        }
        public CarboProject DeSerializeXML(string myPath)
        { 
            if (File.Exists(myPath))
            {
                try
                {
                    XmlSerializer ser = new XmlSerializer(typeof(CarboProject));
                    CarboProject bufferproject;

                    using (FileStream fs = new FileStream(myPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        bufferproject = ser.Deserialize(fs) as CarboProject;
                        bufferproject.justSaved = false;
                    }
                    bufferproject.filePath = myPath;
                    bufferproject.UpgradeGroupOrigins();

                    //A project carries its own copy of the material database, so an existing file
                    //gets the built in "<Empty>" material here rather than only new ones having it.
                    if (bufferproject.CarboDatabase != null)
                        bufferproject.CarboDatabase.EnsureSystemMaterials();

                     return bufferproject;
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show(ex.Message);
                    return null;
                }
            }
            return null;
        }
        /// <summary>
        /// A file written before CarboGroup.Origin existed carries only the two legacy flags, so
        /// every group in it reads back as Other. Called straight after loading, this recovers the
        /// origin of the generated groups from those flags. Groups that were neither reinforcement
        /// nor a connection allowance stay Other: the file simply never recorded which they were.
        /// </summary>
        internal void UpgradeGroupOrigins()
        {
            if (groupList == null)
                return;

            foreach (CarboGroup grp in groupList)
            {
                if (grp != null)
                    grp.UpgradeOriginFromLegacyFlags();
            }
        }

        public bool SerializeXML(string myPath)
        {
            try
            {
                foreach(CarboGroup grp in groupList)
                {
                    grp.Material.materiaA4Properties.calcResult = "";
                }
                
                XmlSerializer ser = new XmlSerializer(typeof(CarboProject));

                //delete all resultdata
                foreach (CarboMaterial cm in CarboDatabase.CarboMaterialList)
                {
                    cm.materiaA4Properties.calcResult = "";
                    cm.materialC1C4Properties.c2Properties.calcResult = "";
                    cm.materialC1C4Properties.calcResult = "";
                }

                PathUtils.SaveSafely(myPath, stream => ser.Serialize(stream, this));
                justSaved = true;
                return true;

            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.Message);
                return false;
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

                using (MemoryStream ms = new MemoryStream())
                {
                    //Entitize, or net48 writes \r\n raw and reads it back as \n, so multi-line text changes.
                    System.Xml.XmlWriterSettings settings = new System.Xml.XmlWriterSettings { NewLineHandling = System.Xml.NewLineHandling.Entitize };

                    using (System.IO.Compression.GZipStream zip = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest))
                    using (System.Xml.XmlWriter writer = System.Xml.XmlWriter.Create(zip, settings))
                        new XmlSerializer(typeof(CarboProject)).Serialize(writer, this);

                    return ms.ToArray();
                }
            }
            finally
            {
                justSaved = savedFlag;
                filePath = savedPath;
            }
        }

        /// <summary>Reads back a <see cref="ToSnapshot"/>. The caller sets filePath and justSaved.</summary>
        public static CarboProject FromSnapshot(byte[] snapshot)
        {
            CarboProject project;

            using (MemoryStream ms = new MemoryStream(snapshot))
            using (System.IO.Compression.GZipStream zip = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Decompress))
                project = (CarboProject)new XmlSerializer(typeof(CarboProject)).Deserialize(zip);

            //As in DeSerializeXML: the database constructor adds "<Empty>" and the XML adds it again.
            if (project.CarboDatabase != null)
                project.CarboDatabase.EnsureSystemMaterials();

            return project;
        }

        /// <summary>
        /// This Method will re-calculate the design life consequences of a project
        /// It will need to go through all groups to ensure the replacement factor is adjusted
        /// It will need to go throuhg the energy spent totals to adjust thevalues.
        /// </summary>
        /// <param name="designLifeNew"></param>
        public void SetDesignLife(int designLifeNew)
        {
            this.designLife = designLifeNew;

            //First The Energy
            energyProperties.calculate(designLifeNew);

            //The Groups.
            foreach(CarboGroup group in groupList)
            {
                //Calculate Factor;
                group.inUseProperties.calculate(designLifeNew);
            }

            this.CalculateProject();
        }

        /// <summary>
        /// Upfront Carbon is A0 - A5 in kgCO2
        /// </summary>
        /// <returns></returns>
        public double getUpfrontTotals(bool substructure = false)
        {
            double result = 0;
            CalculateProject();
            //
            List<CarboDataPoint> data = getPhaseTotals(true);

            foreach (CarboDataPoint dp in data)
            {
                if (dp.Name == "A0(Global)")
                    result += dp.Value;
                if (dp.Name == "A1-A3")
                    result += dp.Value;
                if (dp.Name == "A4")
                    result += dp.Value;
                if (dp.Name == "A5(Material)")
                    result += dp.Value;
                if (dp.Name == "A5(Global)")
                    result += dp.Value;
            }


            return result;
        }

        /// <summary>
        /// Embodied Carbon is A0 - C in kgCO2
        /// </summary>
        /// <returns></returns>
        public double getEmbodiedTotals(bool substructure = false)
        {
            CalculateProject();

            double result = getUpfrontTotals(substructure);

            List<CarboDataPoint> data = getPhaseTotals(true);
            foreach (CarboDataPoint dp in data)
            {
                if (dp.Name == "B1-B7")
                    result += dp.Value;
                if (dp.Name == "C1-C4")
                    result += dp.Value;
                if (dp.Name == "C1(Global)")
                    result += dp.Value;
                if (dp.Name == "Sequestration")
                    result += dp.Value;
            }

            return result;
        }
        /// <summary>
        /// Removes every group the app generated itself with one of the given origins, and returns
        /// how many went. Regenerating calls this first so a rebuild never doubles up, and the
        /// remove commands in the interface call it on its own.
        /// </summary>
        /// <param name="origins">Which generated groups to remove, all of them when left empty</param>
        public int RemoveAutoGroups(params CarboGroupOrigin[] origins)
        {
            int removed = 0;

            for (int i = groupList.Count - 1; i >= 0; i--)
            {
                CarboGroup grp = groupList[i] as CarboGroup;

                if (grp == null || grp.IsAutoGenerated() == false)
                    continue;

                //An empty list means every generated group.
                if (origins != null && origins.Length > 0 && Array.IndexOf(origins, grp.Origin) < 0)
                    continue;

                grp.AllElements.Clear();
                groupList.RemoveAt(i);
                removed++;
            }

            if (removed > 0)
                justSaved = false;

            return removed;
        }

        /// <summary>
        /// Rebuilds the reinforcement allowance groups and switches the allowance on. Asking for
        /// them is the same intent as ticking the box at import, and recording it keeps them through
        /// a later rebuild instead of the switch quietly dropping them again.
        /// </summary>
        /// <returns>How many groups were added</returns>
        public int CreateReinforcementGroup()
        {
            RevitImportSettings.mapReinforcement = true;

            //The exact row first, the matcher only as a fallback for a name stored before the
            //current template: the name normally comes straight out of this database's own list,
            //and the matcher would hand back a best effort guess for it. See getConnectionGroups.
            CarboMaterial exactMaterial = CarboDatabase.GetExcactMatch(RevitImportSettings.RCMaterialName);

            CarboMaterial reinforcementMaterial = exactMaterial != null
                ? exactMaterial.DeepClone()
                : CarboDatabase.getClosestMatch(RevitImportSettings.RCMaterialName);

            //Delete all the previous reinforcement groups;
            RemoveAutoGroups(CarboGroupOrigin.Reinforcement);

            //The reinforcement quantities are kg per m3 of concrete, and turning those into a
            //volume of the reinforcement material means dividing by that material's density.
            //Without one there is no conversion to make: the old code built "*(172/0)" and let
            //the resulting Infinity run through TotalVolume, Mass, EC and the project total.
            //108 of the 605 Okobaudat rows have no density, so this is reachable by choosing
            //one of them in the import settings. Reported once here, not once per group.
            if (reinforcementMaterial == null || reinforcementMaterial.Density <= 0)
            {
                MessageBox.Show(
                    "The reinforcement material \"" +
                    (reinforcementMaterial != null && string.IsNullOrEmpty(reinforcementMaterial.Name) == false
                        ? reinforcementMaterial.Name
                        : RevitImportSettings.RCMaterialName) +
                    "\" has no density, so reinforcement quantities cannot be converted into a volume." +
                    Environment.NewLine + Environment.NewLine +
                    "No reinforcement groups were created. Choose a reinforcement material that has a density " +
                    "in the import settings, or give that material a density in the database.",
                    "Reinforcement", MessageBoxButton.OK, MessageBoxImage.Warning);

                return 0;
            }

            //the project should now be without automated groups
            //create the reinforcment groups
            List<CarboGroup> newRCGroups = new List<CarboGroup>();

            foreach(CarboGroup grp in groupList)
            {
                if (grp == null || grp.IsAutoGenerated() == true)
                    continue;

                //A group whose material never came through cannot be matched on category, and
                //dereferencing it threw the command out. See getConnectionGroups.
                if (grp.Material == null)
                    continue;

                if (SameMaterialCategory(grp.Material.Category, RevitImportSettings.RCMaterialCategory))
                {
                    //this is a RC group that needs to be mapped
                    CarboGroup rcGroup = getRCGroup(grp, reinforcementMaterial);
                    if(rcGroup != null)
                    {
                        newRCGroups.Add(rcGroup);
                    }
                }
            }
            if(newRCGroups.Count > 0)
            {
                AddGroups(newRCGroups);
            }

            return newRCGroups.Count;
        }

        /// <summary>
        /// Whether a group's material category is the one an allowance was asked for.
        ///
        /// This is the gate that decides whether a group gets an allowance at all, and it was a
        /// case sensitive ==. The main application picks the category from a list built out of the
        /// project's own groups so it always agreed, but a template that spells it "concrete", or
        /// a Grasshopper definition where the same value is typed into a text input - CarboCroc's
        /// Carbo Allowances component defaults it to "Concrete" - produced no groups whatsoever
        /// and said nothing about why.
        /// </summary>
        private static bool SameMaterialCategory(string groupCategory, string wantedCategory)
        {
            if (groupCategory == null || wantedCategory == null)
                return false;

            return string.Equals(groupCategory.Trim(), wantedCategory.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private CarboGroup getRCGroup(CarboGroup grp, CarboMaterial reinforcementMaterial)
        {
            CarboGroup result = grp.Copy();
            result.AllElements.Clear();

            result.setMaterial(reinforcementMaterial);
            result.Origin = CarboGroupOrigin.Reinforcement;
            result.VolumeLink = grp.Id.ToString();

            //The material above came out of the import settings, so this group was never a guess.
            //Copying the parent brought the parent's match score and review note with it, and
            //those describe the match made against the parent's concrete material name: left in
            //place every reinforcement group turned up in the review list, quoting a note about
            //the concrete while showing the rebar material.
            result.SetMaterialProvenance(CarboMaterialSource.Generated, 1, "");

            //if there is an override to the values check this now?
            CarboNumProperty rcDensityProperty = null;

            //Says which row of the map answered, so an approximate match can be shown in the
            //description rather than passing itself off as the rate somebody asked for.
            CarboRcCategoryMatch rcMatch = null;

            if (result.RcDensity == 0)
            {
                //Was a plain ==, so only a category spelt exactly as the csv spells it found its
                //rate and everything else silently took the 100 kg/m3 default below. The category
                //is typed into a Revit parameter by hand as often as it comes from the Revit
                //category name, so case, spacing and a plural all have to be forgiven.
                rcMatch = CarboRcCategoryMatcher.Match(RevitImportSettings.rcQuantityMap, result.Category);

                if (rcMatch.Found == true)
                    rcDensityProperty = rcMatch.Property;
            }
            else
            {
                rcDensityProperty = new CarboNumProperty
                {
                    PropertyName = "Manually Specified",
                    Value = result.RcDensity
                };
            }

            if(rcDensityProperty == null)
            {
                rcDensityProperty = new CarboNumProperty();
                rcDensityProperty.PropertyName = "Not Specified";
                rcDensityProperty.Value = 100;
            }


            //The correction turns kg of rebar per m3 of concrete into a volume of the
            //reinforcement material, so it divides by that material's density. A material with
            //no density cannot carry that conversion: the expression became "*(172/0)", which
            //StringToFormula evaluates to Infinity rather than throwing, and the whole project
            //total went infinite with nothing on screen to explain it. 108 of the 605 Okobaudat
            //rows have a density of zero, so this is reachable by picking one in the settings.
            //CreateReinforcementGroup reports this once, before the loop. Silent here.
            if (reinforcementMaterial == null || reinforcementMaterial.Density <= 0)
                return null;

            //correction, if a correction exists add it to the existing;
            //This builds an expression that gets parsed back by StringToFormula, so it must be invariant.
            string rcCorrection = "*(" + rcDensityProperty.Value.ToString(CultureInfo.InvariantCulture)
                + "/" + reinforcementMaterial.Density.ToString(CultureInfo.InvariantCulture) + ")";

            if (result.Correction != "")
            {
                result.Correction = result.Correction + rcCorrection;
            }
            else
            {
                result.Correction = rcCorrection;
            }

            //Description;
            result.Category = CarboGroupCategories.Reinforcement;
            result.Description = grp.Category + " reinforcement " + rcDensityProperty.Value.ToString() + " kg/m³";

            //A rate reached through anything but an exact row name is a reading of what the
            //category was meant to say, so the row it settled on is named here. Without it the
            //group looks identical to one that matched outright, and a category quietly matched
            //to the wrong row would be invisible.
            if (rcMatch != null && rcMatch.IsApproximate == true)
            {
                result.Description += " (matched to \"" + rcDensityProperty.PropertyName + "\")";
            }

            if (result.isSubstructure == true)
            {
                result.Description += " (Substructure)";
            }

            //based on the values set a volume;
            if (grp.AllElements.Count > 0)
            {
                //this is the script for element based groups

                foreach(CarboElement ce in grp.AllElements)
                {
                    result.AllElements.Add(getAllowanceElement(ce, reinforcementMaterial, CarboGroupOrigin.Reinforcement, rcDensityProperty.Value));
                }
            }
            else
            {
                //this is the script for non-element based groups
                //No element needs to be created at the moment.

            }

            return result;
        }

        /// <summary>
        /// Rebuilds the connection allowance groups that are switched on, steel and timber. This is
        /// the import's entry point, the interface asks for one type at a time.
        /// An allowance is a percentage of the volume of the group it belongs to, the connection
        /// equivalent of CreateReinforcementGroup.
        /// </summary>
        public void CreateConnectionGroups()
        {
            //Delete all the previously generated connection groups;
            RemoveAutoGroups(CarboGroupOrigin.SteelConnection, CarboGroupOrigin.TimberConnection);

            List<CarboGroup> newConnectionGroups = new List<CarboGroup>();

            if (RevitImportSettings.mapSteelConnections == true)
            {
                newConnectionGroups.AddRange(getSteelConnectionGroups());
            }

            if (RevitImportSettings.mapTimberConnections == true)
            {
                newConnectionGroups.AddRange(getTimberConnectionGroups());
            }

            if (newConnectionGroups.Count > 0)
            {
                AddGroups(newConnectionGroups);
            }
        }

        /// <summary>
        /// Rebuilds the steel connection allowance groups and switches the allowance on, leaving the
        /// timber ones alone. Asking for them is the same intent as ticking the box at import, and
        /// recording it keeps them through a later rebuild.
        /// </summary>
        /// <returns>How many groups were added</returns>
        public int CreateSteelConnectionGroups()
        {
            RevitImportSettings.mapSteelConnections = true;

            RemoveAutoGroups(CarboGroupOrigin.SteelConnection);

            List<CarboGroup> newConnectionGroups = getSteelConnectionGroups();

            if (newConnectionGroups.Count > 0)
            {
                AddGroups(newConnectionGroups);
            }

            return newConnectionGroups.Count;
        }

        /// <summary>
        /// Rebuilds the timber connection allowance groups and switches the allowance on, leaving the
        /// steel ones alone. See CreateSteelConnectionGroups.
        /// </summary>
        /// <returns>How many groups were added</returns>
        public int CreateTimberConnectionGroups()
        {
            RevitImportSettings.mapTimberConnections = true;

            RemoveAutoGroups(CarboGroupOrigin.TimberConnection);

            List<CarboGroup> newConnectionGroups = getTimberConnectionGroups();

            if (newConnectionGroups.Count > 0)
            {
                AddGroups(newConnectionGroups);
            }

            return newConnectionGroups.Count;
        }

        private List<CarboGroup> getSteelConnectionGroups()
        {
            return getConnectionGroups(
                RevitImportSettings.SteelMaterialCategory,
                RevitImportSettings.SteelConnectionMaterialName,
                RevitImportSettings.SteelConnectionPercentage,
                CarboGroupCategories.SteelConnections, "steel", CarboGroupOrigin.SteelConnection);
        }

        private List<CarboGroup> getTimberConnectionGroups()
        {
            return getConnectionGroups(
                RevitImportSettings.TimberMaterialCategory,
                RevitImportSettings.TimberConnectionMaterialName,
                RevitImportSettings.TimberConnectionPercentage,
                CarboGroupCategories.TimberConnections, "timber", CarboGroupOrigin.TimberConnection);
        }

        /// <summary>
        /// Builds a connection allowance group for every group whose material sits in the given category.
        /// </summary>
        /// <param name="materialCategory">The template category the parent groups must be in</param>
        /// <param name="connectionMaterialName">The material used for the allowance</param>
        /// <param name="percentage">The allowance as a percentage of the parent group's volume</param>
        /// <param name="groupCategory">The category the generated groups get</param>
        /// <param name="volumeName">How to name the parent volume in the description</param>
        /// <param name="origin">Marks the generated groups as steel or timber allowances</param>
        private List<CarboGroup> getConnectionGroups(string materialCategory, string connectionMaterialName,
                                                    double percentage, string groupCategory, string volumeName,
                                                    CarboGroupOrigin origin)
        {
            List<CarboGroup> result = new List<CarboGroup>();

            //Without these there is nothing to add, or nothing to add it to.
            if (percentage <= 0 || string.IsNullOrEmpty(connectionMaterialName) || string.IsNullOrEmpty(materialCategory))
                return result;

            //The name is picked from this database's own material list, so the row is normally
            //right there. The matcher is the fallback for a name stored before the current
            //template, and it never returns null: it hands back a best effort, or a sentinel
            //when the database is empty. Taking the exact row first keeps what the connection
            //dialog previewed and what gets built the same material.
            CarboMaterial exactMaterial = CarboDatabase.GetExcactMatch(connectionMaterialName);

            CarboMaterial connectionMaterial = exactMaterial != null
                ? exactMaterial.DeepClone()
                : CarboDatabase.getClosestMatch(connectionMaterialName);

            if (connectionMaterial == null)
                return result;

            foreach (CarboGroup grp in groupList)
            {
                //Generated groups are allowances themselves, they must not get allowances of their own.
                if (grp == null || grp.IsAutoGenerated() == true)
                    continue;

                //A group whose material never came through - an older file, or a failed import -
                //cannot be matched on category. Dereferencing it threw a NullReferenceException
                //out of the command, where skipping it just leaves that group without an allowance.
                if (grp.Material == null)
                    continue;

                if (SameMaterialCategory(grp.Material.Category, materialCategory))
                {
                    CarboGroup connectionGroup = getConnectionGroup(grp, connectionMaterial, percentage, groupCategory, volumeName, origin);
                    if (connectionGroup != null)
                    {
                        result.Add(connectionGroup);
                    }
                }
            }

            return result;
        }

        private CarboGroup getConnectionGroup(CarboGroup grp, CarboMaterial connectionMaterial, double percentage,
                                              string groupCategory, string volumeName, CarboGroupOrigin origin)
        {
            CarboGroup result = grp.Copy();
            result.AllElements.Clear();

            result.setMaterial(connectionMaterial);
            result.Origin = origin;
            result.VolumeLink = grp.Id.ToString();

            //Same as getRCGroup: the connection material came out of the import settings, and the
            //match score and review note copied off the parent belong to the parent's steel or
            //timber material, not to the plate or fixing material now on this group.
            result.SetMaterialProvenance(CarboMaterialSource.Generated, 1, "");

            //The allowance is a fraction of the volume of the group it belongs to.
            //This builds an expression that gets parsed back by StringToFormula, so it must be invariant.
            string connectionCorrection = "*(" + (percentage / 100).ToString(CultureInfo.InvariantCulture) + ")";

            if (result.Correction != "")
            {
                result.Correction = result.Correction + connectionCorrection;
            }
            else
            {
                result.Correction = connectionCorrection;
            }

            result.Category = groupCategory;
            result.Description = grp.Category + " connection allowance " + percentage.ToString() + "% of " + volumeName + " volume";

            if (result.isSubstructure == true)
            {
                result.Description += " (Substructure)";
            }

            //based on the values set a volume;
            if (grp.AllElements.Count > 0)
            {
                //this is the script for element based groups
                foreach (CarboElement ce in grp.AllElements)
                {
                    result.AllElements.Add(getAllowanceElement(ce, connectionMaterial, origin, 0));
                }
            }

            return result;
        }

        public List<string> getSortedLevelList()
        {
            List<string> levelList = new List<string>();
            try
            {
                IList<CarboElement> elementList = getElementsFromGroups().ToList();
                levelList = elementList.Select(x => x.LevelName).Distinct().ToList();
            
            }
            catch (Exception ex) { }

            return levelList;
        }

        public void DeleteAllGroups()
        {
            try
            {
                this.groupList.Clear();
            }
            catch (Exception ex) { }
        }

        /// <summary>
        /// The groups whose material the matcher was not confident about, worst first.
        /// </summary>
        public List<CarboGroup> getGroupsNeedingMaterialReview()
        {
            List<CarboGroup> result = new List<CarboGroup>();

            if (groupList == null)
                return result;

            foreach (CarboGroup grp in groupList)
            {
                if (grp != null && grp.NeedsMaterialReview() == true)
                    result.Add(grp);
            }

            result.Sort(delegate (CarboGroup a, CarboGroup b)
            {
                return a.MatchConfidence.CompareTo(b.MatchConfidence);
            });

            return result;
        }

        /// <summary>
        /// How many groups the material matcher was actually asked about.
        ///
        /// The generated allowances take their material from the import settings and can never be
        /// flagged for review, so counting them in the total only makes the fraction look better
        /// than it is. This is the denominator for "n of m were matched with low confidence".
        /// </summary>
        public int getMatchableGroupCount()
        {
            int matched = 0;

            if (groupList == null)
                return matched;

            foreach (CarboGroup grp in groupList)
            {
                if (grp != null && grp.IsAutoGenerated() == false)
                    matched++;
            }

            return matched;
        }

        /// <summary>
        /// A short report on the groups that need their material checked, or null when there are
        /// none. Meant to be shown once after an import: the per group note was previously only
        /// written into the description text, which nothing read, so a weak or zero density
        /// match went into the totals with nothing to draw the eye to it.
        /// </summary>
        /// <param name="maxLines">How many groups to name before summarising the rest.</param>
        public string getMaterialReviewSummary(int maxLines = 8)
        {
            List<CarboGroup> flagged = getGroupsNeedingMaterialReview();

            if (flagged.Count == 0)
                return null;

            StringBuilder sb = new StringBuilder();

            int matched = getMatchableGroupCount();

            sb.AppendLine(flagged.Count + " of " + matched +
                          " groups were given a material the matcher is not confident about.");
            sb.AppendLine("Their carbon is included in the totals. Check them before issuing anything.");
            sb.AppendLine();

            int shown = 0;
            foreach (CarboGroup grp in flagged)
            {
                if (shown >= maxLines)
                    break;

                sb.AppendLine("- " + grp.Category + " / " + grp.MaterialName +
                              "  (" + grp.MatchConfidence.ToString("0.00", CultureInfo.InvariantCulture) + ")");
                sb.AppendLine("    " + grp.MatchNote);
                shown++;
            }

            if (flagged.Count > shown)
                sb.AppendLine("- and " + (flagged.Count - shown) + " more, see the Description column.");

            return sb.ToString();
        }

        /// <summary>
        /// Read-only check over every group, its material and its elements, looking for the
        /// states that produce a wrong number without producing an error.
        ///
        /// Deliberately reports rather than repairs: several of these have more than one sensible
        /// repair and the right one depends on what the user meant. Run it before issuing a
        /// report, and after any bulk operation such as applying a mapping file.
        /// </summary>
        /// <returns>One line per problem, empty when nothing was found.</returns>
        public List<string> VerifyProject()
        {
            List<string> findings = new List<string>();

            if (groupList == null)
                return findings;

            foreach (CarboGroup grp in groupList)
            {
                if (grp == null)
                {
                    findings.Add("A group in the list is empty.");
                    continue;
                }

                string who = grp.Category + " / " + grp.MaterialName;

                if (grp.Material == null)
                {
                    findings.Add(who + ": has no material at all.");
                    continue;
                }

                //Everything here is volume x density x carbon factor, so a group with volume but
                //no density contributes nothing however real its geometry is.
                if (grp.Material.Density <= 0 && grp.Volume > 0)
                {
                    findings.Add(who + ": the material has no density, so this group is worth zero "
                                 + "carbon despite holding " + grp.Volume.ToString("0.###", CultureInfo.InvariantCulture) + " m3.");
                }

                if (double.IsNaN(grp.EC) || double.IsInfinity(grp.EC)
                    || double.IsNaN(grp.Mass) || double.IsInfinity(grp.Mass))
                {
                    findings.Add(who + ": mass or carbon is not a number. Check the correction \""
                                 + grp.Correction + "\".");
                }

                if (grp.NeedsMaterialReview() == true)
                {
                    findings.Add(who + ": material matched at "
                                 + grp.MatchConfidence.ToString("0.00", CultureInfo.InvariantCulture)
                                 + ". " + grp.MatchNote);
                }

                //The generated allowances carry a correction that was worked out from the
                //material's density at the moment they were built. If the material has been
                //changed since, the correction is stale and the allowance is the wrong size.
                //This is the check that catches a mapping file having rewritten a generated group.
                if (grp.Origin == CarboGroupOrigin.Reinforcement)
                    VerifyReinforcementCorrection(grp, who, findings);

                //An element should carry the material of the group it sits in.
                if (grp.AllElements != null)
                {
                    foreach (CarboElement ce in grp.AllElements)
                    {
                        if (ce == null)
                            continue;

                        if (string.IsNullOrEmpty(ce.CarboMaterialName) == false
                            && string.Equals(ce.CarboMaterialName, grp.MaterialName, StringComparison.OrdinalIgnoreCase) == false)
                        {
                            findings.Add(who + ": element " + ce.Id + " still says \"" + ce.CarboMaterialName
                                         + "\" while its group is on \"" + grp.MaterialName + "\".");
                            break;  //One per group is enough to point at it.
                        }
                    }
                }
            }

            return findings;
        }

        /// <summary>
        /// Checks that a reinforcement group's correction still matches the density of the
        /// material it is now carrying. See VerifyProject.
        /// </summary>
        private static void VerifyReinforcementCorrection(CarboGroup grp, string who, List<string> findings)
        {
            if (grp.Material == null || grp.Material.Density <= 0)
                return;     //Already reported as a density problem above.

            if (grp.AllElements == null || grp.AllElements.Count == 0)
                return;

            double rcDensity = grp.AllElements[0].rcDensity;

            if (rcDensity <= 0)
                return;

            string expected = "*(" + rcDensity.ToString(CultureInfo.InvariantCulture)
                            + "/" + grp.Material.Density.ToString(CultureInfo.InvariantCulture) + ")";

            if (string.IsNullOrEmpty(grp.Correction) || grp.Correction.EndsWith(expected) == false)
            {
                findings.Add(who + ": the reinforcement correction \"" + grp.Correction
                             + "\" does not match " + rcDensity.ToString("0.###", CultureInfo.InvariantCulture)
                             + " kg/m3 over a density of " + grp.Material.Density.ToString("0.###", CultureInfo.InvariantCulture)
                             + ". The allowance is the wrong size; rebuild the reinforcement groups.");
            }
        }

        public void RemoveWaste()
        {
            foreach(CarboGroup grp in groupList)
            {
                grp.Waste = 0;
            }
            this.CalculateProject();
        }

    }
}
