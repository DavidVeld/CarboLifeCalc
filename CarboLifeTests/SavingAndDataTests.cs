using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>Saving, copying, and the data files the application ships with.</summary>
    public class SavingAndDataTests
    {
        [Fact]
        public void A_failed_save_leaves_the_previous_file_whole()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "project.clcx");

            try
            {
                PathUtils.SaveSafely(path, s => s.Write(new byte[] { 1, 2, 3 }, 0, 3));

                Assert.Throws<InvalidOperationException>(() => PathUtils.SaveSafely(path, s =>
                {
                    s.WriteByte(9);
                    throw new InvalidOperationException();
                }));
                Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));

                PathUtils.SaveSafely(path, s => s.WriteByte(4));
                Assert.Equal(new byte[] { 4 }, File.ReadAllBytes(path));

                Assert.Single(Directory.GetFiles(folder));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void A_project_survives_being_saved_over_and_opened_while_read_only()
        {
            string path = Path.GetTempFileName();

            try
            {
                CarboProject project = TestProjects.ThreeElementProject();
                project.Name = "Saved";
                Assert.True(project.SerializeXML(path));
                File.SetAttributes(path, FileAttributes.ReadOnly);

                CarboProject read = new CarboProject().DeSerializeXML(path);

                Assert.Equal("Saved", read.Name);
                Assert.Equal(3, read.getGroupList.Single().AllElements.Count);
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
        }

        [Fact]
        public void A_copied_database_keeps_its_template_name_and_shares_nothing()
        {
            CarboDatabase database = new CarboDatabase();
            database.templateName = "UserMaterials";
            database.AddMaterial(TestProjects.Material());

            CarboDatabase copy = database.Copy();

            Assert.Equal("UserMaterials", copy.templateName);
            Assert.NotSame(database.GetExcactMatch("Test material").materiaA4Properties,
                copy.GetExcactMatch("Test material").materiaA4Properties);
        }

        [Fact]
        public void A_copied_group_is_still_existing()
        {
            CarboGroup group = new CarboGroup { isExisting = true, additionalData = "Zone A" };

            Assert.True(group.Copy().isExisting);
            Assert.True(((CarboGroup)group.Clone()).isExisting);
            Assert.Equal("Zone A", group.Copy().additionalData);
        }

        [Theory]
        [InlineData("0", true, 0)]
        [InlineData("0.225", true, 0.225)]
        [InlineData("", false, 0)]
        [InlineData("none", false, 0)]
        public void A_typed_zero_is_told_apart_from_text(string text, bool isNumber, double expected)
        {
            double value;
            Assert.Equal(isNumber, DataExportUtils.TryReadCsvDouble(text, out value));
            Assert.Equal(expected, value);
        }

        [Fact]
        public void Every_row_of_the_default_mapping_file_points_to_a_material_in_its_template()
        {
            CarboMapFile map = CarboMapFile.LoadFromXml(PathUtils.GetDefaultMappingPath());
            Assert.NotEmpty(map.mappingTable);

            foreach (var template in map.mappingTable.GroupBy(row => row.templateName))
            {
                CarboDatabase database = CarboDatabase.LoadTemplate(Path.Combine(PathUtils.GetMaterialsDir(), template.Key + ".cxml"));

                foreach (CarboMapElement row in template)
                    Assert.True(database.GetExcactMatch(row.carboNAME) != null, template.Key + ": " + row.carboNAME);
            }
        }
    }
}
