using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>LCAx and IFC files: what comes in has to be what the file says.</summary>
    public class ImportTests
    {
        private const int Precision = 6;

        private static JsonExportUtils.LcaxImportResult ThroughLCAx(CarboProject project, Func<string, string> edit = null)
        {
            string path = Path.GetTempFileName();

            try
            {
                Assert.True(JsonExportUtils.ExportToLCAx(path, project));

                if (edit != null)
                    File.WriteAllText(path, edit(File.ReadAllText(path)));

                return JsonExportUtils.ImportLCAx(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static CarboProject ProjectWithEverything()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup group = project.getGroupList[0];

            project.designLife = 60;
            project.calculateA5 = true;
            project.calculateB = true;
            project.calculateC = true;
            group.Material.ECI_Mix = 0.03;
            group.Correction = "*0.5";
            group.Waste = 5;
            group.Additional = 0.07;

            CarboB1B7Properties inUse = new CarboB1B7Properties { designLifeToEnd = false, elementdesignlife = 25, B1 = 0.01, B2 = 0.02 };
            inUse.calculate(project.designLife);
            group.inUseProperties = inUse;

            project.UncertFact = 0.1;
            project.Area = 1500;
            project.AreaNew = 900;
            project.demoArea = 300;
            project.C1Factor = 7;
            project.A5AreaFactor = 13;
            project.energyProperties.ElectricityUsedPerYear = 4321;
            project.energyProperties.decabornisationFactor = 3;
            project.calculateAdd = true;
            project.calculateB67 = true;
            project.CalculateProject();

            return project;
        }

        [Fact]
        public void LCAx_round_trip_keeps_every_figure()
        {
            CarboProject project = ProjectWithEverything();
            Assert.True(project.getGroupList[0].inUseProperties.B4 > 1);

            JsonExportUtils.LcaxImportResult imported = ThroughLCAx(project);
            CarboProject read = imported.Project;

            Assert.Equal(project.getTotalEC(), read.getTotalEC(), Precision);
            Assert.Equal(project.A5Global, read.A5Global, Precision);
            Assert.Equal(project.C1Global, read.C1Global, Precision);
            Assert.Equal(project.b675Global, read.b675Global, Precision);
            Assert.Equal(900, read.AreaNew);
            Assert.Equal(300, read.demoArea);

            CarboGroup before = project.getGroupList[0];
            CarboGroup after = read.getGroupList[0];
            Assert.Equal(before.EC, after.EC, Precision);
            Assert.Equal(before.getTotalB1B7, after.getTotalB1B7, Precision);
            Assert.Equal(before.getTotalMix, after.getTotalMix, Precision);
            Assert.Equal(before.inUseProperties.B4, after.inUseProperties.B4);
            Assert.Equal(before.AllElements.Select(e => e.Id), after.AllElements.Select(e => e.Id));

            Assert.Contains(imported.Notes, n => n.StartsWith("The total is the same"));
        }

        [Fact]
        public void LCAx_import_says_so_when_the_total_is_another_one()
        {
            JsonExportUtils.LcaxImportResult imported = ThroughLCAx(ProjectWithEverything(),
                json => json.Replace("\"demolishedAreaM2\"", "\"somethingElse\""));

            Assert.Contains(imported.Notes, n => n.StartsWith("THE TOTAL IS DIFFERENT"));
        }

        [Fact]
        public void LCAx_import_prices_every_product_of_a_build_up_with_its_own_material()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboMaterial steel = TestProjects.Material("Build-up steel");
            steel.Density = 7850;
            steel.ECI_A1A3 = 2;
            steel.CalculateTotals();
            CarboGroup second = new CarboGroup();
            second.Material = steel;
            second.AddElement(TestProjects.Element(77, 0.3));
            project.AddGroup(second);
            project.CalculateProject();

            //One assembly with the products of all groups, as another tool writes a build-up.
            LCAx.Lcax file = JsonExportUtils.convertToLCAx(project);
            LCAx.Assembly all = file.Assemblies.Values.First();
            foreach (LCAx.Assembly other in file.Assemblies.Values.Skip(1).ToList())
            {
                foreach (KeyValuePair<string, LCAx.Product> product in other.Products)
                    all.Products.Add(other.Id + product.Key, product.Value);
            }
            string only = file.Assemblies.Keys.First();
            foreach (string key in file.Assemblies.Keys.Skip(1).ToList())
                file.Assemblies.Remove(key);
            Assert.Equal(only, file.Assemblies.Keys.Single());

            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(file));
                CarboProject read = JsonExportUtils.ImportLCAx(path).Project;

                Assert.Equal(project.getGroupList.Count, read.getGroupList.Count);
                Assert.Equal(project.EC, read.EC, Precision);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void LCAx_material_replaces_the_one_of_the_library_with_its_name()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboMaterial known = new CarboProject().CarboDatabase.CarboMaterialList.First(m => m.IsSystemEmpty() == false).DeepClone();
            known.ECI_A1A3_Override = true;
            known.ECI_A1A3 = 12.5;
            known.CalculateTotals();
            project.getGroupList[0].Material = known;
            project.CalculateProject();

            CarboProject read = ThroughLCAx(project).Project;
            Assert.Equal(12.5, read.CarboDatabase.CarboMaterialList.Single(m => m.Name == known.Name).ECI_A1A3);

            double total = read.EC;
            read.UpdateAllMaterials(read.CarboDatabase.Copy());
            read.CalculateProject();
            Assert.Equal(total, read.EC, Precision);
        }

        private static string Ifc(string units, string material, string quantity = "35.")
        {
            return "ISO-10303-21;HEADER;FILE_SCHEMA(('IFC4'));ENDSEC;DATA;\n"
                + "#1=IFCPROJECT('p',$,'P',$,$,$,$,$,#2);\n"
                + "#2=IFCUNITASSIGNMENT((#3,#4));\n"
                + "#3=IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.);\n"
                + units
                + "#10=IFCWALL('guid',$,'Wall',$,'Type A',$,$,'12345',$);\n"
                + "#11=IFCELEMENTQUANTITY('q',$,'Qto',$,$,(#12));\n"
                + "#12=IFCQUANTITYVOLUME('NetVolume',$,$," + quantity + ",$);\n"
                + "#13=IFCRELDEFINESBYPROPERTIES('r',$,$,$,(#10),#11);\n"
                + "#14=IFCRELASSOCIATESMATERIAL('m',$,$,$,(#10),#20);\n"
                + material
                + "#30=IFCMATERIAL('Concrete C32/40',$,'Concrete');\n"
                + "#31=IFCMATERIAL('Mineral wool',$,'Insulation');\n"
                + "#32=IFCMATERIAL('Air',$,$);\n"
                + "ENDSEC;END-ISO-10303-21;";
        }

        private const string CubicMetres = "#4=IFCSIUNIT(*,.VOLUMEUNIT.,$,.CUBIC_METRE.);\n";

        [Fact]
        public void An_IFC_wall_is_split_by_the_thickness_of_its_layers()
        {
            CarboIFCImporter importer = new CarboIFCImporter();
            List<CarboElement> elements = importer.ImportFromText(Ifc(CubicMetres,
                "#20=IFCMATERIALLAYERSET((#21,#22,#23,#24),'set');\n"
                + "#21=IFCMATERIALLAYER(#30,75.,$);\n#22=IFCMATERIALLAYER(#31,200.,$);\n"
                + "#23=IFCMATERIALLAYER(#32,0.,$);\n#24=IFCMATERIALLAYER(#30,75.,$);\n"));

            Assert.Equal(35, elements.Sum(e => e.Volume), Precision);
            Assert.Equal(15, elements.Where(e => e.MaterialName == "Concrete C32/40").Sum(e => e.Volume), Precision);
            Assert.Equal(20, elements.Single(e => e.MaterialName == "Mineral wool").Volume, Precision);
            Assert.Equal("Insulation", elements.Single(e => e.MaterialName == "Mineral wool").MaterialCategoryName);
            Assert.All(elements, e => Assert.Equal(12345, e.Id));
            Assert.Contains(importer.Warnings, w => w.Contains("split by layer thickness"));
        }

        [Fact]
        public void An_air_gap_of_an_IFC_wall_carries_nothing()
        {
            List<CarboElement> elements = new CarboIFCImporter().ImportFromText(Ifc(CubicMetres,
                "#20=IFCMATERIALLAYERSET((#21,#22),'set');\n#21=IFCMATERIALLAYER(#30,100.,$);\n#22=IFCMATERIALLAYER(#32,50.,$);\n",
                "15."));

            Assert.Equal(10, elements.Single(e => e.includeInCalc).Volume, Precision);
            Assert.Equal("Air", elements.Single(e => e.includeInCalc == false).MaterialName);
        }

        [Fact]
        public void An_IFC_prefix_belongs_to_the_metre_of_a_cubic_metre()
        {
            List<CarboElement> elements = new CarboIFCImporter().ImportFromText(Ifc(
                "#4=IFCSIUNIT(*,.VOLUMEUNIT.,.MILLI.,.CUBIC_METRE.);\n", "#20=IFCMATERIALLAYERSETUSAGE(#30);\n", "2500000000."));

            Assert.Equal(2.5, elements.Single().Volume, Precision);
        }

        [Fact]
        public void IFC_materials_without_thicknesses_are_reported()
        {
            CarboIFCImporter importer = new CarboIFCImporter();
            List<CarboElement> elements = importer.ImportFromText(Ifc(CubicMetres, "#20=IFCMATERIALLIST((#30,#31));\n"));

            Assert.Equal(35, elements.Single().Volume);
            Assert.Contains(importer.Warnings, w => w.Contains("several materials"));
        }

        [Fact]
        public void A_file_import_builds_the_allowances_that_are_switched_on()
        {
            CarboProject project = new CarboProject();
            CarboMaterial concrete = project.CarboDatabase.CarboMaterialList.First(m => m.Category == "Concrete" && m.Density > 0);
            CarboMaterial rebar = project.CarboDatabase.CarboMaterialList.First(m => m.Name.IndexOf("rebar", StringComparison.OrdinalIgnoreCase) >= 0 && m.Density > 0);

            project.RevitImportSettings.mapReinforcement = true;
            project.RevitImportSettings.mapSteelConnections = false;
            project.RevitImportSettings.mapTimberConnections = false;
            project.RevitImportSettings.RCMaterialCategory = concrete.Category;
            project.RevitImportSettings.RCMaterialName = rebar.Name;

            CarboElement slab = TestProjects.Element(1, 10);
            slab.Category = "Floors";
            slab.MaterialName = concrete.Name;
            slab.MaterialCategoryName = concrete.Category;

            Assert.Contains("1 reinforcement", project.ReplaceModel(new[] { slab }));
            Assert.Single(project.getGroupList, g => g.Origin == CarboGroupOrigin.Reinforcement);

            //Its own export has the reinforcement as rows, and must not get it a second time.
            List<CarboElement> rows = project.getGroupList.SelectMany(g => g.AllElements).Select(e => e.CopyMe()).ToList();
            double total = project.EC;

            CarboProject again = new CarboProject();
            again.RevitImportSettings = project.RevitImportSettings;
            Assert.Contains("already", again.ReplaceModel(rows));
            Assert.DoesNotContain(again.getGroupList, g => g.IsAutoGenerated());
        }
    }
}
