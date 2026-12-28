using CarboLifeAPI.Data;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>
    /// The calculation grid under headings, and moving elements from one group to another.
    /// Every material here is 2 tCO₂e per m³, see TestProjects.
    /// </summary>
    public class GroupByTests
    {
        private const double Precision = 1e-9;

        /// <summary>One group of 1 m³ elements: two on First, at 3 m, and one on Ground.</summary>
        private static CarboProject TwoLevels()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            IReadOnlyList<CarboElement> elements = project.getGroupList.Single().AllElements;

            foreach (CarboElement element in elements)
            {
                element.LevelName = "First";
                element.Level = 3;
            }

            elements[2].LevelName = "Ground";
            elements[2].Level = 0;

            project.CalculateProject();
            return project;
        }

        private static CarboGroup AddSecondGroup(CarboProject project)
        {
            CarboGroup group = new CarboGroup();
            group.Material = TestProjects.Material("Second material");
            group.Category = "Second";
            group.Waste = 50;
            group.AddElement(TestProjects.Element(4, 1));

            project.AddGroup(group);
            project.CalculateProject();
            return group;
        }

        private static string[] Headings(IEnumerable<CarboGroup> rows, CarboHeading by)
        {
            return rows.Select(r => CarboProject.GetHeading(r, by)).ToArray();
        }

        [Theory]
        [InlineData(CarboHeading.Category, "Test,Second")]
        [InlineData(CarboHeading.Material, "Test material,Second material")]
        public void What_a_group_shares_gives_the_groups_themselves(CarboHeading by, string headings)
        {
            CarboProject project = TwoLevels();
            AddSecondGroup(project);

            List<CarboGroup> rows = project.GetRows(by);

            Assert.Equal(project.getGroupList, rows);
            Assert.Equal(headings.Split(','), Headings(rows, by));
            Assert.All(rows, r => Assert.False(r.IsPart));
        }

        [Fact]
        public void A_group_on_two_levels_gives_a_row_on_each_from_the_bottom_up()
        {
            CarboProject project = TwoLevels();
            CarboGroup second = AddSecondGroup(project);

            List<CarboGroup> rows = project.GetRows(CarboHeading.Level);

            Assert.Equal(new[] { "Ground", "First", "No level" }, Headings(rows, CarboHeading.Level));
            Assert.Equal(new[] { 2.0, 4.0, 3.0 }, rows.Select(r => r.EC));
            Assert.Equal(100, rows.Sum(r => r.PerCent), 0.01);
            Assert.Same(second, rows[2]);
            Assert.True(rows[0].IsPart);
            Assert.Equal(2, project.getGroupList.Count);
        }

        [Fact]
        public void Headings_can_go_inside_headings()
        {
            CarboProject project = TwoLevels();
            project.getGroupList.Single().AllElements[0].isExisting = true;

            List<CarboGroup> rows = project.GetRows(CarboHeading.Phase, CarboHeading.Level);

            Assert.Equal(new[] { "New", "New", "Existing" }, Headings(rows, CarboHeading.Phase));
            Assert.Equal(new[] { "Ground", "First", "First" }, Headings(rows, CarboHeading.Level));
        }

        [Fact]
        public void Changing_a_part_leaves_the_rest_of_the_group_alone()
        {
            CarboProject project = TwoLevels();
            CarboGroup ground = project.GetRows(CarboHeading.Level)[0];

            project.GetOwnGroup(ground).Waste = 50;
            project.CalculateProject();

            //4 on First as it was, 2 on Ground and half again.
            Assert.Equal(7, project.EC, Precision);
            Assert.Equal(new[] { 0.0, 50.0 }, project.getGroupList.Select(g => g.Waste));

            //The row follows its elements, and is not split off a second time.
            Assert.Same(project.getGroupList[1], project.GetOwnGroup(ground));
            Assert.Equal(project.getGroupList[1].Id, ground.Id);
        }

        [Theory]
        [InlineData("*2", "*2")]
        [InlineData("+3", "*2")]
        public void Splitting_a_part_off_changes_no_quantity(string correction, string expected)
        {
            CarboProject project = TwoLevels();
            project.getGroupList.Single().Correction = correction;
            project.CalculateProject();
            Assert.Equal(12, project.EC, Precision);

            project.GetOwnGroup(project.GetRows(CarboHeading.Level)[0]);
            project.CalculateProject();

            Assert.Equal(12, project.EC, Precision);
            Assert.Equal(new[] { expected, expected }, project.getGroupList.Select(g => g.Correction));
        }

        [Fact]
        public void A_moved_element_takes_the_settings_of_its_new_group()
        {
            CarboProject project = TwoLevels();
            CarboGroup first = project.getGroupList.Single();
            CarboGroup second = AddSecondGroup(project);
            CarboElement element = first.AllElements[0];

            Assert.Equal(1, project.MoveToGroup(new[] { element, second.AllElements[0] }, second));
            project.CalculateProject();

            Assert.Equal(new[] { first, second }, project.getGroupList);
            Assert.Equal(new[] { 4L, 1L }, second.AllElements.Select(e => e.Id));
            Assert.Equal("Second material", element.CarboMaterialName);
            Assert.Equal("First", element.LevelName);
            Assert.Equal(3, element.EC / 1000, Precision);
            Assert.Equal(10, project.EC, Precision);
        }

        [Fact]
        public void A_typed_volume_stays_unless_it_is_empty()
        {
            CarboProject project = TwoLevels();
            List<CarboElement> elements = project.getGroupList.Single().AllElements.ToList();
            project.CreateNewGroup("Empty");
            project.CreateNewGroup("Typed");
            CarboGroup empty = project.getGroupList[1];
            CarboGroup typed = project.getGroupList[2];
            typed.Volume = 5;

            project.MoveToGroup(elements.Take(1), empty);
            project.MoveToGroup(elements.Skip(1).Take(1), typed);

            Assert.Equal(new[] { 1.0, 1.0, 6.0 }, project.getGroupList.Select(g => g.Volume));
        }

        [Fact]
        public void Nothing_moves_into_or_out_of_the_reinforcement()
        {
            CarboProject project = TwoLevels();
            CarboGroup group = project.getGroupList.Single();
            CarboGroup reinforcement = AddSecondGroup(project);
            reinforcement.Origin = CarboGroupOrigin.Reinforcement;

            Assert.Equal(0, project.MoveToGroup(group.AllElements, reinforcement));
            Assert.Equal(0, project.MoveToGroup(reinforcement.AllElements, group));
            Assert.Equal(3, group.AllElements.Count);
            Assert.Single(reinforcement.AllElements);
        }

        [Fact]
        public void A_purged_part_stays_on_its_level()
        {
            CarboProject project = TwoLevels();

            project.PurgeElements(project.GetOwnGroup(project.GetRows(CarboHeading.Level)[0]));
            project.CalculateProject();

            List<CarboGroup> rows = project.GetRows(CarboHeading.Level);
            Assert.Equal(new[] { "Ground", "First" }, Headings(rows, CarboHeading.Level));
            Assert.Equal(new[] { 2.0, 4.0 }, rows.Select(r => r.EC));
        }

        /// <summary>Of the three elements of TwoLevels, two on First, and a heavier group without a level.</summary>
        private static CarboProject ToSort()
        {
            CarboProject project = TwoLevels();
            CarboGroup second = AddSecondGroup(project);
            second.AllElements[0].Volume = 5;
            project.getGroupList[0].Description = "Slabs";
            second.Description = "columns";
            project.CalculateProject();
            return project;
        }

        [Theory]
        [InlineData(CarboRowSort.EC, true, "No level,First,Ground")]
        [InlineData(CarboRowSort.EC, false, "Ground,First,No level")]
        [InlineData(CarboRowSort.Volume, true, "No level,First,Ground")]
        //A sum of these means nothing, so the levels stay from the bottom up.
        [InlineData(CarboRowSort.Waste, true, "Ground,First,No level")]
        [InlineData(CarboRowSort.Description, true, "Ground,First,No level")]
        public void Quantities_sort_the_headings_too(CarboRowSort sort, bool descending, string headings)
        {
            List<CarboGroup> rows = ToSort().GetRows(CarboHeading.Level, CarboHeading.None, sort, descending);

            Assert.Equal(headings.Split(','), Headings(rows, CarboHeading.Level));
        }

        [Theory]
        [InlineData(CarboRowSort.EC, true, "columns,Slabs,Slabs")]
        [InlineData(CarboRowSort.Waste, false, "Slabs,Slabs,columns")]
        [InlineData(CarboRowSort.Description, false, "columns,Slabs,Slabs")]
        [InlineData(CarboRowSort.Description, true, "Slabs,Slabs,columns")]
        public void Rows_sort_under_their_heading(CarboRowSort sort, bool descending, string descriptions)
        {
            CarboProject project = ToSort();
            project.getGroupList[1].Category = "Test";

            List<CarboGroup> rows = project.GetRows(CarboHeading.Category, CarboHeading.Level, CarboRowSort.None);
            Assert.Equal(3, rows.Count);

            rows = project.GetRows(CarboHeading.None, CarboHeading.None, sort, descending);
            Assert.Equal(descriptions.Split(',').Distinct(), rows.Select(r => r.Description));

            rows = project.GetRows(CarboHeading.Category, CarboHeading.None, sort, descending);
            Assert.Equal(descriptions.Split(',').Distinct(), rows.Select(r => r.Description));
        }

        [Fact]
        public void Every_column_sorts_and_none_changes_a_result()
        {
            CarboProject project = ToSort();
            double before = project.EC;

            foreach (CarboRowSort sort in System.Enum.GetValues(typeof(CarboRowSort)))
            {
                foreach (CarboHeading by in System.Enum.GetValues(typeof(CarboHeading)))
                {
                    List<CarboGroup> rows = project.GetRows(by, CarboHeading.Level, sort, true);

                    Assert.Equal(by == CarboHeading.ElementName ? 4 : 3, rows.Count);
                    Assert.Equal(before, rows.Sum(r => r.EC), Precision);
                }
            }

            project.CalculateProject();
            Assert.Equal(before, project.EC, Precision);
            Assert.Equal(2, project.getGroupList.Count);
        }

        [Theory]
        [InlineData("", "1,2,3,4")]
        [InlineData("  ", "1,2,3,4")]
        [InlineData("GROUND", "3")]
        [InlineData("slabs first", "1,2")]
        [InlineData("second material", "4")]
        [InlineData("element 2", "2")]
        [InlineData("\"element 2\"", "2")]
        [InlineData("\"2 element\"", "")]
        [InlineData("\"slabs", "1,2,3")]
        [InlineData("4", "4")]
        //Not in "Level 10", and not in the id 1200.
        [InlineData("level 1", "4")]
        [InlineData("20", "")]
        [InlineData("200", "1")]
        [InlineData("new", "")]
        [InlineData("existing", "2")]
        [InlineData("c30", "3")]
        [InlineData("model steel", "3")]
        [InlineData("zone", "2")]
        [InlineData("timber", "4")]
        [InlineData("ground columns", "")]
        public void The_filter_finds_the_elements_with_every_word(string filter, string ids)
        {
            CarboProject project = ToSort();
            IReadOnlyList<CarboElement> first = project.getGroupList[0].AllElements;
            first[0].Name = "Wall 200";
            first[1].isExisting = true;
            first[1].AdditionalData = "Zone A";
            first[2].ImportedGrade = "C30/37";
            first[2].MaterialName = "Model steel";
            CarboElement second = project.getGroupList[1].AllElements[0];
            second.LevelName = "Level 1";
            second.Material.Category = "Timber";

            CarboGroup other = new CarboGroup();
            other.Material = TestProjects.Material("Other");
            other.AddElement(TestProjects.Element(1200, 1));
            other.Material.Category = first[0].Material.Category = "Concrete";
            other.AllElements[0].Name = "";
            other.AllElements[0].LevelName = "Level 10";
            project.AddGroup(other);
            project.CalculateProject();

            if (filter.Trim() == "")
                ids += ",1200";

            List<CarboGroup> rows = project.GetRows(CarboHeading.Category, CarboHeading.None, CarboRowSort.None, false, filter);

            Assert.Equal(ids, string.Join(",", rows.SelectMany(r => r.AllElements).Select(e => e.Id)));
        }

        [Fact]
        public void Changing_a_filtered_row_changes_only_what_was_found()
        {
            CarboProject project = ToSort();
            CarboGroup found = project.GetRows(CarboHeading.Category, CarboHeading.None, CarboRowSort.None, false, "ground").Single();
            Assert.True(found.IsPart);
            Assert.Equal(2, found.EC, Precision);

            project.GetOwnGroup(found).Waste = 50;
            project.CalculateProject();

            //4 on First, 3 on Ground and 5 m³ with 50% waste.
            Assert.Equal(4 + 3 + 15, project.EC, Precision);
        }

        [Fact]
        public void Separated_rows_are_groups_that_say_what_they_were_under()
        {
            CarboProject project = ToSort();
            double before = project.EC;

            foreach (CarboGroup row in project.GetRows(CarboHeading.Level))
                project.SeparateRow(row, CarboProject.GetHeading(row, CarboHeading.Level));

            project.CalculateProject();

            Assert.Equal(before, project.EC, Precision);
            Assert.Equal(new[] { "Slabs - First", "Slabs - Ground", "columns" }, project.getGroupList.Select(g => g.Description));
            Assert.All(project.GetRows(CarboHeading.Level), r => Assert.False(r.IsPart));
        }

        [Fact]
        public void The_new_headings_go_by_the_alphabet()
        {
            CarboProject project = TwoLevels();
            IReadOnlyList<CarboElement> elements = project.getGroupList.Single().AllElements;
            elements[0].ImportedGrade = "C40";
            elements[1].ImportedGrade = "C30";

            //Which gives the elements the grade of the material.
            project.CalculateProject();

            Assert.Equal(new[] { "C30", "C40", "No grade" },
                Headings(project.GetRows(CarboHeading.Grade), CarboHeading.Grade));
            Assert.Equal(new[] { "Element 1", "Element 2", "Element 3" },
                Headings(project.GetRows(CarboHeading.ElementName), CarboHeading.ElementName));
        }

        [Fact]
        public void A_part_leaves_with_its_own_share_of_a_correction()
        {
            //3 m³ and "+3" is 12 t, so each of the three elements is 4.
            foreach (string correction in new[] { "+3", "-5" })
            {
                double each = correction == "+3" ? 4 : -4.0 / 3;

                System.Action<System.Action<CarboProject, CarboGroup>, double> check = (change, expected) =>
                {
                    CarboProject project = TwoLevels();
                    project.getGroupList.Single().Correction = correction;
                    project.CalculateProject();
                    Assert.Equal(3 * each, project.EC, Precision);

                    CarboGroup ground = project.GetRows(CarboHeading.Level)[0];
                    Assert.Equal(each, ground.EC, Precision);

                    change(project, ground);
                    project.CalculateProject();
                    Assert.Equal(expected, project.EC, 1e-6);
                };

                check((p, row) => p.GetOwnGroup(row), 3 * each);
                check((p, row) => p.MoveToNewGroup(row.AllElements), 3 * each);
                check((p, row) => p.DeleteGroup(row), 2 * each);
                check((p, row) => p.DuplicateGroup(row), 4 * each);
                check((p, row) => p.MergeGroups(new[] { row }), 3 * each);
                check((p, row) => p.PurgeElements(p.GetOwnGroup(row)), 3 * each);
                check((p, row) => p.MergeGroups(p.GetRows(CarboHeading.ElementName).Take(2)), 3 * each);
                check((p, row) => p.MergeGroups(p.GetRows(CarboHeading.Level)), 3 * each);
            }
        }

        [Fact]
        public void A_correction_on_no_volume_is_shared_out()
        {
            CarboProject project = TwoLevels();
            CarboGroup group = project.getGroupList.Single();
            group.Correction = "+3";

            foreach (CarboElement element in group.AllElements)
                element.Volume = 0;

            project.CalculateProject();
            Assert.Equal(6, project.EC, Precision);

            project.GetOwnGroup(project.GetRows(CarboHeading.Level)[0]);
            project.CalculateProject();

            Assert.Equal(new[] { "+2", "+1" }, project.getGroupList.Select(g => g.Correction));
            Assert.Equal(6, project.EC, Precision);
        }

        [Theory]
        [InlineData("Slabs", "Slabs - Ground")]
        [InlineData("", "Ground")]
        [InlineData("Slabs [USER ASSIGNED]", "Slabs - Ground [USER ASSIGNED]")]
        [InlineData("[USER ASSIGNED]", "Ground [USER ASSIGNED]")]
        public void The_name_of_a_part_goes_before_the_note_about_its_material(string description, string expected)
        {
            CarboProject project = TwoLevels();
            project.getGroupList.Single().Description = description;

            CarboGroup group = project.SeparateRow(project.GetRows(CarboHeading.Level)[0], "Ground");

            Assert.Equal(expected, group.Description);
            Assert.Equal(expected.Replace("[USER ASSIGNED]", "").Trim(), group.GetPlainDescription());
        }

        [Fact]
        public void A_row_that_is_gone_is_not_mistaken_for_what_is_left_of_its_group()
        {
            CarboProject project = TwoLevels();
            project.getGroupList.Single().AllElements[1].LevelName = "Second";
            List<CarboGroup> rows = project.GetRows(CarboHeading.Level);
            CarboGroup whole = AddSecondGroup(project);

            project.RemoveElements(rows[0].AllElements);
            project.RemoveElements(whole.AllElements);

            Assert.Null(project.GetOwnGroup(rows[0]));
            Assert.Null(project.GetOwnGroup(whole));
            Assert.Null(project.SeparateRow(rows[0], "Gone"));
            project.UpdateMaterial(null, TestProjects.Material("Other"));
            Assert.Equal("Test material", project.getGroupList.Single().MaterialName);
        }

        [Fact]
        public void Reinforcement_does_not_merge_with_anything_else()
        {
            CarboProject project = TwoLevels();
            CarboGroup group = project.getGroupList.Single();
            CarboGroup second = AddSecondGroup(project);

            Assert.True(CarboProject.CanMergeGroups(new[] { group, second }));
            second.Origin = CarboGroupOrigin.Reinforcement;
            Assert.False(CarboProject.CanMergeGroups(new[] { group, second }));
            Assert.True(CarboProject.CanMergeGroups(new[] { second, second }));
        }

        [Theory]
        [InlineData(CarboHeading.Category, CarboRowSort.Category, false, "Second,Test")]
        [InlineData(CarboHeading.Category, CarboRowSort.Category, true, "Test,Second")]
        [InlineData(CarboHeading.Material, CarboRowSort.MaterialName, false, "Second material,Test material")]
        [InlineData(CarboHeading.Material, CarboRowSort.Category, false, "Test material,Second material")]
        public void A_column_with_the_headings_sorts_the_headings(CarboHeading by, CarboRowSort sort, bool descending, string headings)
        {
            List<CarboGroup> rows = ToSort().GetRows(by, CarboHeading.None, sort, descending);

            Assert.Equal(headings.Split(','), Headings(rows, by));
        }

        [Fact]
        public void The_headings_inside_do_not_move_the_ones_outside()
        {
            CarboProject project = ToSort();
            project.getGroupList[1].AllElements[0].LevelName = "Basement";
            project.getGroupList[1].AllElements[0].Level = -3;

            List<CarboGroup> rows = project.GetRows(CarboHeading.Category, CarboHeading.Level);
            Assert.Equal(new[] { "Test Ground", "Test First", "Second Basement" }, Both(rows));

            //5 m³ in the basement, 2 on First and 1 on Ground.
            rows = project.GetRows(CarboHeading.Category, CarboHeading.Level, CarboRowSort.Volume, true);
            Assert.Equal(new[] { "Second Basement", "Test First", "Test Ground" }, Both(rows));

            rows = project.GetRows(CarboHeading.Category, CarboHeading.Level, CarboRowSort.Volume, false);
            Assert.Equal(new[] { "Test Ground", "Test First", "Second Basement" }, Both(rows));
        }

        private static string[] Both(List<CarboGroup> rows)
        {
            return rows.Select(r => CarboProject.GetHeading(r, CarboHeading.Category) + " " + CarboProject.GetHeading(r, CarboHeading.Level)).ToArray();
        }

        [Fact]
        public void The_material_headings_say_what_they_are_called()
        {
            CarboProject project = TwoLevels();
            CarboElement element = project.getGroupList.Single().AllElements[0];
            element.MaterialName = "From the model";
            element.Material.Category = "Concrete";

            CarboGroup row = project.GetRows(CarboHeading.ElementName).First(r => r.AllElements[0] == element);

            Assert.Equal("From the model", CarboProject.GetHeading(row, CarboHeading.ModelMaterial));
            Assert.Equal("Concrete", CarboProject.GetHeading(row, CarboHeading.MaterialType));
        }

        [Theory]
        [InlineData(CarboRowSort.Volume)]
        [InlineData(CarboRowSort.TotalVolume)]
        [InlineData(CarboRowSort.Mass)]
        [InlineData(CarboRowSort.EC)]
        [InlineData(CarboRowSort.PerCent)]
        [InlineData(CarboRowSort.Density)]
        [InlineData(CarboRowSort.ECI)]
        [InlineData(CarboRowSort.Waste)]
        [InlineData(CarboRowSort.Additional)]
        [InlineData(CarboRowSort.B4)]
        [InlineData(CarboRowSort.InUseECI)]
        public void Every_number_sorts_by_what_its_column_shows(CarboRowSort sort)
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.DeleteAllGroups();

            //In every column another group is the largest than in the one it could be mistaken for.
            System.Action<string, double, double, double, double, double, double, double, string> add =
                (name, volume, density, eci, waste, additional, b4, inUse, correction) =>
            {
                CarboGroup group = new CarboGroup();
                group.Material = TestProjects.Material(name);
                group.Material.Density = density;
                group.Material.ECI_A1A3 = eci;
                group.Description = name;
                group.AddElement(TestProjects.Element(project.getGroupList.Count + 1, volume));
                project.AddGroup(group);
                group.Waste = waste;
                group.Additional = additional;
                group.Correction = correction;
                group.inUseProperties = new CarboB1B7Properties { B4 = b4, totalECI = inUse };
            };

            add("a", 9, 100, 1, 1, 5, 2, 7, "*0.1");
            add("b", 5, 900, 2, 8, 3, 9, 1, "");
            add("c", 7, 500, 9, 4, 8, 4, 3, "");
            project.CalculateProject();

            Dictionary<CarboRowSort, System.Func<CarboGroup, double>> shown = new Dictionary<CarboRowSort, System.Func<CarboGroup, double>>
            {
                { CarboRowSort.Volume, g => g.Volume }, { CarboRowSort.TotalVolume, g => g.TotalVolume }, { CarboRowSort.Mass, g => g.Mass },
                { CarboRowSort.EC, g => g.EC }, { CarboRowSort.PerCent, g => g.PerCent }, { CarboRowSort.Density, g => g.Density },
                { CarboRowSort.ECI, g => g.ECI }, { CarboRowSort.Waste, g => g.Waste }, { CarboRowSort.Additional, g => g.Additional },
                { CarboRowSort.B4, g => g.inUseProperties.B4 }, { CarboRowSort.InUseECI, g => g.inUseProperties.totalECI }
            };

            IEnumerable<string> expected = project.getGroupList.OrderByDescending(shown[sort]).Select(g => g.Description).ToList();
            Assert.Equal(expected, project.GetRows(CarboHeading.None, CarboHeading.None, sort, true).Select(r => r.Description));
            Assert.Equal(expected.Reverse(), project.GetRows(CarboHeading.None, CarboHeading.None, sort, false).Select(r => r.Description));
        }
    }
}
