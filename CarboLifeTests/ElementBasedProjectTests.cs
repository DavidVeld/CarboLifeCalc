using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>
    /// The elements hold everything and a group is only the elements that share a number. These are
    /// about what follows from that: old files that still have groups, and moving elements around.
    /// Every material here is 2 tCO₂e per m³, see TestProjects.
    /// </summary>
    public class ElementBasedProjectTests
    {
        private const double Precision = 1e-9;

        // ---- Files of the old layout ----

        private const string OldMaterial = "<Material><Name>Test material</Name><Density>1000</Density>" +
            "<ECI_A1A3_Override>true</ECI_A1A3_Override><ECI_A4_Override>true</ECI_A4_Override><ECI_A5_Override>true</ECI_A5_Override>" +
            "<ECI_C1C4_Override>true</ECI_C1C4_Override><ECI_D_Override>true</ECI_D_Override><ECI_Seq_Override>true</ECI_Seq_Override>" +
            "<ECI_A1A3>2</ECI_A1A3></Material>";

        private static string OldElement(long id, double volume)
        {
            return "<CarboElement><Id>" + id + "</Id><Name>Element " + id + "</Name><Volume>" + volume +
                "</Volume><includeInCalc>true</includeInCalc></CarboElement>";
        }

        private static string OldGroup(int id, string category, string fields, params string[] elements)
        {
            return "<CarboGroup><Id>" + id + "</Id><Category>" + category + "</Category>" + fields + OldMaterial +
                "<AllElements>" + string.Concat(elements) + "</AllElements></CarboGroup>";
        }

        private static string OldFile(params string[] groups)
        {
            return "<?xml version=\"1.0\"?><CarboProject><Name>Old</Name>" +
                "<getGroupList>" + string.Concat(groups) + "</getGroupList>" +
                "<calculateA0>false</calculateA0><calculateA13>true</calculateA13><calculateA4>false</calculateA4>" +
                "<calculateA5>false</calculateA5><calculateB>false</calculateB><calculateB67>false</calculateB67>" +
                "<calculateC>false</calculateC><calculateD>false</calculateD><calculateSeq>false</calculateSeq>" +
                "<calculateAdd>false</calculateAdd><calculateSubStructure>true</calculateSubStructure>" +
                "<UncertFact>0</UncertFact><A0Global>0</A0Global></CarboProject>";
        }

        private static void InFolder(Action<string> test)
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                test(folder);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static CarboProject OpenOld(params string[] groups)
        {
            CarboProject project = null;

            InFolder(folder =>
            {
                string path = Path.Combine(folder, "old.clcx");
                File.WriteAllText(path, OldFile(groups));
                project = new CarboProject().DeSerializeXML(path);
            });

            project.CalculateProject();
            return project;
        }

        [Fact]
        public void An_old_file_keeps_its_groups_and_puts_their_settings_on_the_elements()
        {
            CarboProject project = OpenOld(
                OldGroup(4, "Walls", "<Description>Core</Description><Waste>10</Waste><Correction>*0.5</Correction>", OldElement(1, 2), OldElement(2, 4)),
                OldGroup(7, "Floors", "", OldElement(3, 5)));

            Assert.Equal(new[] { 4, 7 }, project.getGroupList.Select(g => g.Id));
            Assert.Equal(new[] { "Walls", "Floors" }, project.getGroupList.Select(g => g.Category));

            foreach (CarboElement element in project.getGroupList[0].AllElements)
            {
                Assert.Equal("Core", element.Description);
                Assert.Equal("*0.5", element.Correction);
                Assert.Equal(10, element.Waste);
                Assert.Equal("Test material", element.Material.Name);
            }

            //6 m³ halved and 10% waste is 3.3 m³, and 5 m³.
            Assert.Equal(6.6, project.getGroupList[0].EC, Precision);
            Assert.Equal(16.6, project.EC, Precision);
        }

        [Fact]
        public void Two_groups_with_one_number_in_an_old_file_stay_two_groups()
        {
            CarboProject project = OpenOld(
                OldGroup(1, "Walls", "", OldElement(1, 1)),
                OldGroup(1, "Floors", "", OldElement(2, 3)));

            Assert.Equal(new[] { "Walls", "Floors" }, project.getGroupList.Select(g => g.Category));
            Assert.Equal(8, project.EC, Precision);
        }

        [Fact]
        public void A_typed_volume_in_an_old_file_is_kept()
        {
            CarboProject project = OpenOld(OldGroup(1, "Walls", "<Volume>7</Volume>"));

            CarboGroup group = project.getGroupList.Single();
            Assert.Empty(group.AllElements);
            Assert.Equal(7, group.Volume, Precision);
            Assert.Equal(14, project.EC, Precision);
        }

        [Fact]
        public void Reinforcement_in_an_old_file_finds_the_elements_it_was_made_for()
        {
            //Element 1 is there twice, a wall with two layers of the same concrete.
            CarboProject project = OpenOld(
                OldGroup(1, "Walls", "", OldElement(1, 1), OldElement(1, 2), OldElement(2, 4)),
                OldGroup(2, "Reinforcement", "<Origin>Reinforcement</Origin><VolumeLink>1</VolumeLink><Correction>*0.1</Correction>",
                    OldElement(1, 1), OldElement(1, 2), OldElement(2, 4)));

            Assert.Equal(15.4, project.EC, Precision);

            CarboGroup walls = project.getGroupList[0];
            walls.AllElements[1].Volume = 12;
            walls.AllElements[2].includeInCalc = false;
            project.CalculateProject();

            //The second layer grew and took its reinforcement along, the third was left out with it.
            Assert.Equal(1.3, project.getGroupList[1].TotalVolume, Precision);
            Assert.Equal(28.6, project.EC, Precision);
        }

        [Fact]
        public void The_old_file_is_kept_the_first_time_it_is_saved_over()
        {
            InFolder(folder =>
            {
                string path = Path.Combine(folder, "job.clcx");
                string kept = Path.Combine(folder, "job (old format).clcx");
                string old = OldFile(OldGroup(1, "Walls", "", OldElement(1, 1)));
                File.WriteAllText(path, old);

                CarboProject project = new CarboProject().DeSerializeXML(path);
                Assert.True(project.SerializeXML(path));
                Assert.Equal(old, File.ReadAllText(kept));

                Assert.True(project.SerializeXML(path));
                Assert.Equal(old, File.ReadAllText(kept));
                Assert.Equal(2, Directory.GetFiles(folder).Length);

                project = new CarboProject().DeSerializeXML(path);
                project.CalculateProject();
                Assert.Equal(2, project.EC, Precision);
            });
        }

        // ---- Files of this layout, and undo ----

        /// <summary>Settings on a group, a typed volume and an element left out.</summary>
        private static CarboProject Varied()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup group = project.getGroupList.Single();
            group.Description = "First line\r\nSecond line";
            group.Correction = "+5";
            group.Waste = 25;
            group.AllElements[2].includeInCalc = false;

            CarboGroup typed = new CarboGroup();
            typed.Material = TestProjects.Material("Another material");
            typed.Category = "Typed";
            typed.Volume = 4;
            typed.Waste = 0;
            project.AddGroup(typed);

            project.CalculateProject();
            return project;
        }

        [Fact]
        public void A_saved_project_opens_the_same()
        {
            InFolder(folder =>
            {
                CarboProject project = Varied();
                string path = Path.Combine(folder, "job.clcx");
                Assert.True(project.SerializeXML(path));

                CarboProject read = new CarboProject().DeSerializeXML(path);
                read.CalculateProject();

                Assert.Equal(project.EC, read.EC, Precision);
                Assert.Equal(project.getGroupList.Select(g => g.EC), read.getGroupList.Select(g => g.EC));
                Assert.Equal(new[] { "Test material", "Another material" }, read.getGroupList.Select(g => g.MaterialName));
                Assert.Equal(4, read.getGroupList[1].Volume, Precision);
                Assert.Empty(read.getGroupList[1].AllElements);
                Assert.Single(Directory.GetFiles(folder));
            });
        }

        [Fact]
        public void An_undo_snapshot_of_an_undone_project_is_the_same_snapshot()
        {
            CarboProject project = Varied();
            byte[] snapshot = project.ToSnapshot();

            Assert.Equal(snapshot, CarboProject.FromSnapshot(snapshot).ToSnapshot());
        }

        // ---- The calculation ----

        [Fact]
        public void The_elements_add_up_to_their_group_with_an_added_volume()
        {
            CarboGroup group = Varied().getGroupList[0];

            //Two of the three elements count: 2 m³ + 5 m³ and 25% waste, shared equally.
            Assert.Equal(8.75, group.TotalVolume, Precision);
            Assert.Equal(new[] { 4.375, 4.375, 0 }, group.AllElements.Select(e => Math.Round(e.Volume_Total, 9)));
            Assert.Equal(17.5, group.EC, Precision);
        }

        [Fact]
        public void Elements_can_be_grouped_by_anything()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            IReadOnlyList<CarboElement> elements = project.getGroupList.Single().AllElements;
            elements[0].LevelName = "Ground";
            elements[1].LevelName = "First";
            elements[2].LevelName = "Ground";
            project.CalculateProject();

            List<CarboGroup> levels = project.GroupElementsBy(e => e.LevelName);

            Assert.Equal(new[] { 4.0, 2.0 }, levels.Select(g => g.EC));

            levels[1].Waste = 50;
            project.CalculateProject();
            Assert.Equal(7, project.EC, Precision);
            Assert.Single(project.getGroupList);
        }

        // ---- Changing the groups ----

        [Fact]
        public void Moving_elements_leaves_the_total_alone()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup group = project.getGroupList.Single();

            CarboGroup moved = project.MoveToNewGroup(group.AllElements.Take(1).ToList(), "Moved");
            moved.Correction = "*3";
            project.CalculateProject();

            Assert.Equal(2, project.getGroupList.Count);
            Assert.Equal(4, group.EC, Precision);
            Assert.Equal(6, moved.EC, Precision);
            Assert.Equal("Moved", moved.Description);
            Assert.NotEqual("Moved", group.Description);
        }

        [Fact]
        public void A_group_that_loses_its_last_element_is_gone()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.RemoveElements(project.getGroupList.Single().AllElements);
            project.CalculateProject();

            Assert.Empty(project.getGroupList);
            Assert.Equal(0, project.EC, Precision);
        }

        [Fact]
        public void Merging_takes_the_settings_of_the_first_and_keeps_typed_volumes()
        {
            CarboProject project = Varied();
            project.getGroupList[0].Correction = "";
            project.DuplicateGroup(project.getGroupList[1]);

            CarboGroup merged = project.MergeGroups(project.getGroupList.ToList());
            project.CalculateProject();

            //2 m³ of elements and twice 4 m³ typed, all with the 25% waste of the first.
            Assert.Same(merged, project.getGroupList.Single());
            Assert.Equal(12.5, merged.TotalVolume, Precision);
            Assert.Equal("Test material", merged.MaterialName);
        }

        [Fact]
        public void Purging_a_group_keeps_its_volume()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.PurgeElements(project.getGroupList.Single());
            project.CalculateProject();

            Assert.Empty(project.getGroupList.Single().AllElements);
            Assert.Equal(3, project.getGroupList.Single().Volume, Precision);
            Assert.Equal(6, project.EC, Precision);
        }

        [Fact]
        public void A_group_added_from_another_project_is_a_copy()
        {
            CarboProject source = TestProjects.ThreeElementProject();
            CarboProject target = TestProjects.ThreeElementProject();

            target.AddGroup(source.getGroupList.Single());
            target.getGroupList[1].Correction = "*2";
            source.CalculateProject();
            target.CalculateProject();

            Assert.Equal(18, target.EC, Precision);
            Assert.Equal(6, source.EC, Precision);
        }
    }
}
