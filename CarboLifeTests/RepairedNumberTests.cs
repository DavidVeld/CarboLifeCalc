using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>Numbers that were wrong before the audit, each with a sum that can be done by hand.</summary>
    public class RepairedNumberTests
    {
        private const double Precision = 1e-6;

        /// <summary>Two groups of 1 m³, one of brick and one of clay, both in the database.</summary>
        private static CarboProject BrickAndClay()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.DeleteAllGroups();

            foreach (string name in new[] { "Brick", "Clay" })
            {
                CarboMaterial material = TestProjects.Material(name);
                material.Category = "Masonry";
                material.WasteFactor = 0;
                material.Id = -1;
                project.CarboDatabase.AddMaterial(material);

                CarboGroup group = new CarboGroup();
                group.Category = name;
                group.Material = material;
                group.AddElements(new List<CarboElement> { TestProjects.Element(project.getGroupList.Count + 1, 1) });
                project.AddGroup(group);
            }

            project.CalculateProject();
            return project;
        }

        private static CarboGroup GroupOf(CarboProject project, string category)
        {
            return project.getGroupList.Single(g => g.Category == category);
        }

        [Fact]
        public void A_changed_density_reaches_the_groups()
        {
            CarboProject project = BrickAndClay();
            CarboDatabase edited = project.CarboDatabase.Copy();
            edited.GetExcactMatch("Brick").Density = 500;

            project.UpdateAllMaterials(edited);
            project.CalculateProject();

            Assert.Equal(500, GroupOf(project, "Brick").Mass, Precision);
            Assert.Equal(1000, GroupOf(project, "Clay").Mass, Precision);
        }

        [Fact]
        public void A_renamed_material_is_still_the_same_one()
        {
            CarboProject project = BrickAndClay();
            CarboDatabase edited = project.CarboDatabase.Copy();
            edited.GetExcactMatch("Brick").Density = 500;
            edited.GetExcactMatch("Brick").Name = "Light brick";

            project.UpdateAllMaterials(edited);

            Assert.Equal("Light brick", GroupOf(project, "Brick").MaterialName);
            Assert.Equal("Clay", GroupOf(project, "Clay").MaterialName);
        }

        [Fact]
        public void A_new_material_does_not_take_the_place_of_a_deleted_one()
        {
            CarboProject project = BrickAndClay();
            CarboDatabase edited = project.CarboDatabase.Copy();

            Assert.True(edited.deleteMaterial("Clay"));
            CarboMaterial glass = TestProjects.Material("Glass");
            glass.Id = -1;
            edited.AddMaterial(glass);

            project.UpdateAllMaterials(edited);

            Assert.Equal("Clay", GroupOf(project, "Clay").MaterialName);
        }

        [Fact]
        public void Choosing_a_material_leaves_the_other_groups_alone()
        {
            CarboProject project = BrickAndClay();
            CarboGroup brick = GroupOf(project, "Brick");
            brick.Waste = 10;
            brick.SetMaterialProvenance(CarboMaterialSource.AutoMatched, 0.4, "Please check");

            project.UpdateMaterial(GroupOf(project, "Clay"), project.CarboDatabase.GetExcactMatch("Brick"));

            Assert.Equal("Brick", GroupOf(project, "Clay").MaterialName);
            Assert.Equal(10, brick.Waste);
            Assert.Equal("Please check", brick.MatchNote);
        }

        [Fact]
        public void Demolition_is_shared_out_over_the_weight()
        {
            CarboC1C4Properties c1 = new CarboC1C4Properties { c4landfP = 0, c4reUseP = 0, c1BaseValue = 3.4 };

            c1.calculate();
            Assert.Equal(0, c1.value, Precision);

            c1.c1density = 500;
            c1.calculate();
            Assert.Equal(0.0068, c1.value, Precision);
        }

        [Fact]
        public void A_copy_of_the_end_of_life_settings_is_separate()
        {
            CarboC1C4Properties original = new CarboC1C4Properties();
            CarboC1C4Properties copy = original.Copy();
            copy.c4landfV = 9;
            copy.c2Properties.materialDensity = 9;

            Assert.Equal(0.013, original.c4landfV);
            Assert.NotEqual(9, original.c2Properties.materialDensity);
        }

        [Fact]
        public void Charts_by_category_and_level_have_all_of_the_total()
        {
            CarboProject project = TestProjects.ThreeElementProject();

            CarboGroup typed = new CarboGroup();
            typed.Category = "Foundations";
            typed.Material = TestProjects.Material();
            typed.Volume = 2;
            project.AddGroup(typed);
            project.CalculateProject();

            List<CarboElement> elements = project.getElementsForCharts();
            List<CarboDataPoint> merged = CarboCalcTextUtils.ConvertResultTableToDataPointsMergedPlus(elements);

            Assert.Equal(10, merged.Sum(p => p.Value), Precision);
            Assert.Equal(4, merged.Single(p => p.Name == "Foundations").Value, Precision);
            Assert.Equal(10, CarboCalcTextUtils.ConvertResultTableToDataPointsSubSuperStruct(elements).Sum(p => p.Value), Precision);

            //They have no element in the model, so the heat map and the write-back do not get them.
            Assert.Equal(3, project.getElementsFromGroups().Count());
        }

        [Fact]
        public void The_phases_in_the_report_add_up_to_its_total()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup group = project.getGroupList[0];
            CarboB1B7Properties inUse = group.inUseProperties;
            inUse.designLifeToEnd = false;
            inUse.elementdesignlife = 5;
            inUse.calculate(project.designLife);
            group.inUseProperties = inUse;
            group.Additional = 0.5;
            project.calculateAdd = true;
            project.calculateB = true;
            project.CalculateProject();

            //3000 kg at 2 for A1-A3 and 0.5 for what was added, and its replacement at 2.
            string html = (string)typeof(ReportBuilder).GetMethod("writeReportTable", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { project });

            Assert.Equal(13.5, project.getTotalEC(), Precision);
            Assert.Equal(3, html.Split(new[] { "<B>6000</B>" }, StringSplitOptions.None).Length);
            Assert.Contains("<B>1500</B>", html);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void One_element_does_not_decide_the_correction_of_all(bool correctedFirst)
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.DeleteAllGroups();
            project.RevitImportSettings.IncludeCorrectionParameter = false;

            for (int i = 0; i < 2; i++)
            {
                CarboElement element = TestProjects.Element(i + 1, 1);
                element.MaterialName = "Test";
                element.Category = "Walls";
                element.Correction = (i == 0) == correctedFirst ? "*0.5" : "";
                project.AddElement(element);
            }

            project.CreateGroups();

            foreach (CarboGroup group in project.getGroupList)
                group.Waste = 0;

            project.CalculateProject();
            Assert.Equal(1.5, project.getGroupList.Sum(g => g.TotalVolume), Precision);
        }

        [Fact]
        public void Every_element_gets_its_own_reinforcement_rate()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboMaterial steel = TestProjects.Material("Test rebar");
            steel.WasteFactor = 0;
            project.CarboDatabase.AddMaterial(steel);

            CarboGroup group = project.getGroupList[0];
            group.Material.Category = "Concrete";
            group.AllElements[0].rcDensity = 100;
            group.AllElements[1].rcDensity = 200;
            group.AllElements[2].rcDensity = 300;

            project.RevitImportSettings.RCMaterialName = steel.Name;
            project.RevitImportSettings.RCMaterialCategory = "Concrete";
            project.CreateReinforcementGroup();
            project.CalculateProject();

            CarboGroup rebar = project.getGroupList.Single(g => g.Origin == CarboGroupOrigin.Reinforcement);
            Assert.Equal(600, rebar.Mass, Precision);
            Assert.Contains("100 to 300 kg/m³", rebar.Description);
        }
    }
}
