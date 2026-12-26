using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>Csv files, settings files and material libraries, going in and out.</summary>
    public class FileHandlingTests : IDisposable
    {
        private readonly string folder;
        private readonly CultureInfo original = Thread.CurrentThread.CurrentCulture;

        public FileHandlingTests()
        {
            folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        public void Dispose()
        {
            Thread.CurrentThread.CurrentCulture = original;
            Directory.Delete(folder, true);
        }

        private string FileWith(string name, string content)
        {
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, content, new UTF8Encoding(true));
            return path;
        }

        [Theory]
        [InlineData("en-GB")]
        [InlineData("de-DE")]
        [InlineData("nl-NL")]
        public void A_semicolon_file_has_decimal_commas(string culture)
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);

            string path = FileWith("elements.csv",
                "Id;Name;Material Name;Volume (m3);Area (m2)\r\n"
                + "1;Slab, ground floor;Concrete;1,250;1.234,5\r\n"
                + "2;Wall;Concrete;0,225;-3\r\n"
                + "3;Beam;Steel;2.5;1,5E-3\r\n");

            List<CarboElement> elements = DataExportUtils.GetElementsFromCVSFile(path);

            Assert.Equal(new[] { 1.25, 0.225, 2.5 }, elements.Select(e => e.Volume));
            Assert.Equal(new[] { 1234.5, -3, 0.0015 }, elements.Select(e => e.Area));
            Assert.Equal("Slab, ground floor", elements[0].Name);
        }

        [Fact]
        public void A_comma_file_keeps_its_thousands_and_its_text()
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("en-GB");

            DataTable table = Utils.LoadCSV(FileWith("comma.csv", "Name,Value\r\n\"1,5\",\"1,250\"\r\n"));

            Assert.Equal("1,5", table.Rows[0][0]);
            Assert.Equal(1250, DataExportUtils.ReadCsvDouble(table.Rows[0][1].ToString()));
        }

        [Fact]
        public void A_csv_file_is_written_with_its_mark_and_replaces_the_old_one()
        {
            string path = FileWith("out.csv", "a much longer earlier file");

            Assert.True(DataExportUtils.WriteCVSFile("kg/m³\r\n", path));
            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(path).Take(3));
            Assert.Equal("kg/m³\r\n", File.ReadAllText(path));
        }

        [Fact]
        public void A_csv_row_does_not_overwrite_another_material_with_its_id()
        {
            CarboDatabase library = Library(Named("My brick", 290549, 0.2));

            CarboDatabase.CsvMaterialImport report;
            Assert.True(library.SyncCSVMaterials(Library(Named("Their timber", 290549, 0.4)), false, out report));

            Assert.Equal(0.2, library.CarboMaterialList.Single(m => m.Name == "My brick").ECI_A1A3);
            Assert.NotEqual(290549, library.CarboMaterialList.Single(m => m.Name == "Their timber").Id);
            Assert.Equal(new[] { "Their timber" }, report.Added);
            Assert.Equal(new[] { "Their timber" }, report.Renumbered);
        }

        [Fact]
        public void A_csv_row_without_an_id_updates_the_material_with_its_name()
        {
            CarboDatabase library = Library(Named("Brick", 290549, 0.2));

            CarboDatabase.CsvMaterialImport report;
            Assert.True(library.SyncCSVMaterials(Library(Named("Brick", 0, 0.3), Named("Brick", 0, 0.9), Named("", 0, 1)), false, out report));

            CarboMaterial brick = library.CarboMaterialList.Single(m => m.Name == "Brick");
            Assert.Equal(0.3, brick.ECI_A1A3);
            Assert.Equal(290549, brick.Id);
            Assert.Equal(brick.ECI_A1A3 + brick.ECI_A4 + brick.ECI_A5 + brick.ECI_B1B5 + brick.ECI_C1C4 + brick.ECI_D
                + brick.ECI_Seq + brick.ECI_Mix, brick.ECI, 10);

            Assert.Equal(new[] { "Brick" }, report.Updated);
            Assert.Equal(2, report.Skipped.Count);
        }

        [Fact]
        public void Replacing_the_library_renames_by_id_and_deletes_the_rest()
        {
            CarboDatabase library = Library(Named("Old name", 1000, 0.2), Named("Not in file", 1001, 0.5));
            library.CarboMaterialList.Single(m => m.Id == 1000).materiaA4Properties.calcResult = "kept";

            CarboDatabase.CsvMaterialImport report;
            Assert.True(library.SyncCSVMaterials(Library(Named("New name", 1000, 0.2)), true, out report));

            CarboMaterial renamed = library.CarboMaterialList.Single(m => m.IsSystemEmpty() == false);
            Assert.Equal("New name", renamed.Name);
            Assert.Equal("kept", renamed.materiaA4Properties.calcResult);
            Assert.Equal(new[] { "Not in file" }, report.Deleted);
        }

        [Fact]
        public void A_damaged_settings_file_is_kept_beside_the_new_one()
        {
            string path = FileWith("settings.xml", "<CarboSettings><templatePath>half a fi");

            string problem;
            bool mayReplace;
            Assert.Null(PathUtils.ReadSettings<CarboSettings>(path, out problem, out mayReplace));

            Assert.True(mayReplace);
            Assert.Contains("settings.xml.bak", problem);
            Assert.Equal(File.ReadAllText(path), File.ReadAllText(path + ".bak"));
        }

        [Fact]
        public void A_settings_file_in_use_is_read_again_and_never_replaced()
        {
            string path = Path.Combine(folder, "settings.xml");
            PathUtils.SaveSettings(path, new CarboSettings { templatePath = "somewhere" });

            string problem;
            bool mayReplace;

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Null(PathUtils.ReadSettings<CarboSettings>(path, out problem, out mayReplace));
                Assert.False(mayReplace);
                Assert.NotEqual("", problem);
            }

            FileStream busy = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using (new Timer(_ => busy.Dispose(), null, 250, Timeout.Infinite))
            {
                CarboSettings read = PathUtils.ReadSettings<CarboSettings>(path, out problem, out mayReplace);
                Assert.Equal("somewhere", read.templatePath);
            }
        }

        [Fact]
        public void Opening_a_project_does_not_write_the_settings()
        {
            new CarboProject();
            string path = PathUtils.getSettingsFilePath();
            DateTime written = File.GetLastWriteTimeUtc(path);

            Thread.Sleep(50);
            new CarboProject();

            Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        }

        private static CarboDatabase Library(params CarboMaterial[] materials)
        {
            CarboDatabase library = new CarboDatabase();
            library.CarboMaterialList.RemoveAll(m => m.IsSystemEmpty() == false);
            library.CarboMaterialList.AddRange(materials);
            return library;
        }

        private static CarboMaterial Named(string name, int id, double a1a3)
        {
            CarboMaterial material = TestProjects.Material(name);
            material.Id = id;
            material.ECI_A1A3_Override = true;
            material.ECI_A1A3 = a1a3;
            return material;
        }
    }
}
