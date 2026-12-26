using CarboLifeAPI.Data;
using CarboLifeAPI.Data.Superseded;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>
    /// Reinforcement and connections are a share of the material they are for: so many kg, or so
    /// much volume, for each m³ of it. These check that the share stays right whatever is changed
    /// on that material, before or after the allowance was made.
    /// </summary>
    public class AllowanceTests
    {
        private const double Precision = 1e-6;

        /// <summary>Two elements of concrete, 100 kg/m³ of a steel of 5000 kg/m³ to go with it.</summary>
        private static CarboProject Concrete(double volume, string correction = "")
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.DeleteAllGroups();

            CarboMaterial steel = TestProjects.Material("Test rebar");
            steel.Density = 5000;
            project.CarboDatabase.AddMaterial(steel);

            CarboMaterial bolts = TestProjects.Material("Test bolts");
            bolts.Density = 8000;
            project.CarboDatabase.AddMaterial(bolts);

            CarboGroupSettings settings = project.RevitImportSettings;
            settings.RCMaterialName = steel.Name;
            settings.RCMaterialCategory = "Concrete";
            settings.mapReinforcement = false;
            settings.SteelMaterialCategory = "Steel";
            settings.SteelConnectionMaterialName = bolts.Name;
            settings.SteelConnectionPercentage = 5;
            settings.mapSteelConnections = false;
            settings.mapTimberConnections = false;

            CarboGroup group = new CarboGroup();
            group.Category = "Slabs";
            group.Material = MaterialOf("Concrete");
            group.Correction = correction;
            group.AddElements(new List<CarboElement>
            {
                TestProjects.Element(1, volume * 0.25),
                TestProjects.Element(2, volume * 0.75)
            });

            project.AddGroup(group);
            group.RcDensity = 100;
            project.CalculateProject();
            return project;
        }

        private static CarboMaterial MaterialOf(string category)
        {
            CarboMaterial material = TestProjects.Material("Test " + category);
            material.Category = category;
            material.Id = category.GetHashCode();
            return material;
        }

        private static CarboProject Reinforced(double volume, string correction = "")
        {
            CarboProject project = Concrete(volume, correction);
            Assert.Equal(1, project.CreateReinforcementGroup());
            Rebar(project).Waste = 0;
            project.CalculateProject();
            return project;
        }

        private static CarboGroup Rebar(CarboProject project)
        {
            return project.getGroupList.SingleOrDefault(g => g.Origin == CarboGroupOrigin.Reinforcement);
        }

        [Theory]
        [InlineData("", 2000)]
        [InlineData("*1.1", 2200)]
        [InlineData("+2", 2200)]
        [InlineData("-2", 1800)]
        [InlineData("/2", 1000)]
        public void Reinforcement_goes_by_the_corrected_concrete(string correction, double kilograms)
        {
            Assert.Equal(kilograms, Rebar(Reinforced(20, correction)).Mass, Precision);

            //The order in which it is done makes no difference.
            CarboProject later = Reinforced(20);
            later.getGroupList[0].Correction = correction;
            later.CalculateProject();
            Assert.Equal(kilograms, Rebar(later).Mass, Precision);
        }

        [Fact]
        public void Waste_of_the_concrete_does_not_make_more_reinforcement()
        {
            CarboProject project = Reinforced(20);
            project.getGroupList[0].Waste = 50;
            project.CalculateProject();

            Assert.Equal(2000, Rebar(project).Mass, Precision);
        }

        [Fact]
        public void The_volume_of_reinforcement_is_that_of_the_steel()
        {
            CarboGroup rebar = Rebar(Reinforced(20));

            Assert.Equal(0.4, rebar.Volume, Precision);
            Assert.Equal("", rebar.Correction);
        }

        [Fact]
        public void Another_steel_keeps_the_kilograms()
        {
            CarboProject project = Reinforced(20);
            CarboMaterial light = TestProjects.Material("Light bar");
            light.Density = 2000;

            project.UpdateMaterial(Rebar(project), light);
            project.CalculateProject();

            Assert.Equal(2000, Rebar(project).Mass, Precision);
            Assert.Equal(1, Rebar(project).Volume, Precision);
        }

        [Fact]
        public void The_reinforcement_can_have_a_correction_of_its_own()
        {
            CarboProject project = Reinforced(20, "+2");
            Rebar(project).Correction = "*2";
            project.CalculateProject();

            Assert.Equal(4400, Rebar(project).Mass, Precision);
        }

        [Fact]
        public void Reinforcement_worked_out_by_itself_comes_to_the_same()
        {
            CarboProject project = Reinforced(20, "+2");
            Rebar(project).CalculateTotals();

            Assert.Equal(2200, Rebar(project).Mass, Precision);
        }

        [Fact]
        public void An_element_left_out_takes_its_share_of_the_reinforcement_with_it()
        {
            CarboProject project = Reinforced(20, "*1.1");
            project.getGroupList[0].AllElements.Single(e => e.Id == 1).includeInCalc = false;
            project.CalculateProject();

            Assert.Equal(1650, Rebar(project).Mass, Precision);
        }

        [Fact]
        public void A_rate_of_zero_is_no_reinforcement()
        {
            CarboProject project = Concrete(20);
            project.getGroupList[0].RcDensity = 0;
            project.getGroupList[0].Category = "Blinding";
            project.RevitImportSettings.rcQuantityMap.Add(new CarboNumProperty { PropertyName = "Blinding", Value = 0 });
            project.CreateReinforcementGroup();
            project.CalculateProject();

            Assert.Equal(0, project.getGroupList.Where(g => g.IsAutoGenerated()).Sum(g => g.Mass), Precision);
        }

        [Fact]
        public void Connections_go_by_the_corrected_steel()
        {
            CarboProject project = Concrete(20, "+2");
            project.getGroupList[0].Material = MaterialOf("Steel");
            Assert.Equal(1, project.CreateSteelConnectionGroups());
            project.CalculateProject();

            CarboGroup connections = project.getGroupList[1];
            Assert.Equal(1.1, connections.Volume, Precision);

            project.getGroupList[0].Correction = "*0.5";
            project.CalculateProject();
            Assert.Equal(0.5, connections.Volume, Precision);
        }

        [Fact]
        public void Two_reinforcement_groups_keep_their_own_rate_when_they_are_merged()
        {
            CarboProject project = Reinforced(20);
            CarboGroup second = new CarboGroup();
            second.Material = MaterialOf("Concrete");
            second.AddElements(new List<CarboElement> { TestProjects.Element(3, 10) });
            project.AddGroup(second);
            second.RcDensity = 200;
            project.CreateReinforcementGroup();
            project.CalculateProject();

            List<CarboGroup> rebar = project.getGroupList.Where(g => g.IsAutoGenerated()).ToList();
            Assert.Equal(4000, rebar.Sum(g => g.Mass), Precision);

            project.MergeGroups(rebar);
            project.CalculateProject();
            Assert.Equal(4000, Rebar(project).Mass, Precision);
        }

        [Fact]
        public void Reinforcement_merged_with_its_concrete_is_the_volume_it_had()
        {
            CarboProject project = Reinforced(20);
            project.MergeGroups(project.getGroupList.ToList());
            project.CalculateProject();

            Assert.Equal(20.4, project.getGroupList.Single().Volume, Precision);
        }

        [Fact]
        public void Reinforcement_survives_saving_and_undo()
        {
            CarboProject project = CarboProject.FromSnapshot(Reinforced(20, "+2").ToSnapshot());
            Assert.Equal(2200, Rebar(project).Mass, Precision);

            project.getGroupList[0].Correction = "";
            project.CalculateProject();
            Assert.Equal(2000, Rebar(project).Mass, Precision);
        }

        // ---- Files in which the share is part of the correction ----

        private static CarboProject WithTextShare(string concrete, string rebar)
        {
            CarboProject project = Reinforced(20, concrete);

            foreach (CarboElement element in Rebar(project).AllElements)
                element.AllowanceRate = null;

            Rebar(project).Correction = rebar;
            project.CalculateProject();
            return project;
        }

        [Theory]
        [InlineData("", "*(100/5000)")]
        [InlineData("*0.9", "*0.9*(100/5000)")]
        public void An_older_file_gets_its_rate_back(string concrete, string rebar)
        {
            CarboProject old = WithTextShare(concrete, rebar);
            CarboProject project = CarboProject.FromSnapshot(old.ToSnapshot());

            Assert.Equal(Rebar(old).Mass, Rebar(project).Mass, Precision);
            Assert.Equal("", Rebar(project).Correction);

            project.getGroupList[0].Correction = "*0.5";
            project.CalculateProject();
            Assert.Equal(1000, Rebar(project).Mass, Precision);
        }

        [Theory]
        [InlineData("+2", "+2*(100/5000)")]     //counted at 20 m³ and more
        [InlineData("*0.7", "*(100/5000)")]     //the concrete was corrected afterwards
        [InlineData("", "*(100/7850)")]         //another steel was chosen afterwards
        [InlineData("", "*0.02")]               //typed in by the user
        [InlineData("", "")]
        public void Opening_an_older_file_does_not_change_its_result(string concrete, string rebar)
        {
            CarboProject old = WithTextShare(concrete, rebar);
            CarboProject project = CarboProject.FromSnapshot(old.ToSnapshot());

            Assert.Equal(Rebar(old).Mass, Rebar(project).Mass, Precision);
            Assert.Equal(rebar, Rebar(project).Correction);

            //Until the reinforcement is made again.
            project.CreateReinforcementGroup();
            Rebar(project).Waste = 0;
            project.CalculateProject();
            Assert.Equal(100 * project.getGroupList[0].TotalVolume, Rebar(project).Mass, Precision);
        }

        // ---- A material chosen after the allowances were made ----

        [Fact]
        public void A_group_that_becomes_concrete_gets_reinforcement()
        {
            CarboProject project = Concrete(20);
            project.getGroupList[0].Material = MaterialOf("Glass");
            project.CreateReinforcementGroup();
            Assert.Null(Rebar(project));

            project.UpdateMaterial(project.getGroupList[0], MaterialOf("Concrete"));
            project.CalculateProject();

            Assert.Equal(2000, Rebar(project).AllElements.Sum(e => e.Mass) / (1 + Rebar(project).Waste / 100), Precision);
        }

        [Fact]
        public void A_group_that_is_no_longer_concrete_loses_its_reinforcement()
        {
            CarboProject project = Reinforced(20);
            project.RevitImportSettings.mapSteelConnections = true;

            project.UpdateMaterial(project.getGroupList[0], MaterialOf("Steel"));
            project.CalculateProject();

            Assert.Null(Rebar(project));
            Assert.Equal(1, project.getGroupList.Single(g => g.Origin == CarboGroupOrigin.SteelConnection).Volume, Precision);
        }

        [Fact]
        public void Nothing_is_added_when_the_allowance_is_switched_off()
        {
            CarboProject project = Concrete(20);
            project.getGroupList[0].Material = MaterialOf("Glass");

            project.UpdateMaterial(project.getGroupList[0], MaterialOf("Concrete"));

            Assert.Single(project.getGroupList);
        }

        [Fact]
        public void Another_concrete_leaves_the_reinforcement_alone()
        {
            CarboProject project = Reinforced(20);
            Rebar(project).Correction = "*2";

            project.UpdateMaterial(project.getGroupList[0], MaterialOf("Concrete"));
            Assert.Equal("*2", Rebar(project).Correction);

            project.DeleteGroup(Rebar(project));
            project.UpdateMaterial(project.getGroupList[0], MaterialOf("Concrete"));
            Assert.Null(Rebar(project));
        }

        [Fact]
        public void Mapping_a_material_brings_the_reinforcement_with_it()
        {
            CarboProject project = Concrete(20);
            CarboMaterial concrete = MaterialOf("Concrete");
            project.CarboDatabase.AddMaterial(concrete);
            project.getGroupList[0].Material = MaterialOf("Glass");

            foreach (CarboElement element in project.getAllElements)
                element.MaterialName = "In the model";

            project.CreateReinforcementGroup();
            project.carboMaterialMap = new List<CarboMapElement>
            {
                new CarboMapElement
                {
                    revitName = "In the model",
                    category = "Slabs",
                    carboNAME = concrete.Name,
                    templateName = project.CarboDatabase.templateName
                }
            };

            project.mapAllMaterials();
            project.CalculateProject();

            Assert.Equal("Concrete", project.getGroupList[0].Material.Category);
            Assert.NotNull(Rebar(project));
        }
    }
}
