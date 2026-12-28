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
        [InlineData("ground columns", "")]
        public void The_filter_finds_the_elements_with_every_word(string filter, string ids)
        {
            CarboProject project = ToSort();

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
            elements[0].Grade = "C40";
            elements[1].Grade = "C30";

            Assert.Equal(new[] { "C30", "C40", "No grade" },
                Headings(project.GetRows(CarboHeading.Grade), CarboHeading.Grade));
            Assert.Equal(new[] { "Element 1", "Element 2", "Element 3" },
                Headings(project.GetRows(CarboHeading.ElementName), CarboHeading.ElementName));
        }
    }
}
