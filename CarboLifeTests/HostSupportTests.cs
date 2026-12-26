using System.Collections.Generic;
using System.Linq;
using CarboLifeAPI;
using CarboLifeAPI.Data;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>The parts of the Revit add-in that can be tested without Revit.</summary>
    public class HostSupportTests
    {
        [Theory]
        [InlineData("60f91daf-3dd7-4283-a86d-24137b73f3da-0001fd0b", true)]
        [InlineData("60F91DAF-3DD7-4283-A86D-24137B73F3DA-0001FD0B", true)]
        [InlineData("60f91daf-3dd7-4283-a86d-24137b73f3da", false)]
        [InlineData("60f91daf-3dd7-4283-a86d-24137b73f3da-0001fd0b_OC1", false)]
        [InlineData("2O2Fr$t4X7Zf8NOew3FL9r", false)]
        [InlineData("1234", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void OnlyARevitUniqueIdIsTakenForOne(string text, bool expected)
        {
            Assert.Equal(expected, Utils.IsRevitUniqueId(text));
        }

        [Fact]
        public void ALegendKeepsTheFirstAndLastValueAndAtMostSoMany()
        {
            List<int> values = Enumerable.Range(1, 400).ToList();
            List<int> shown = Utils.SpreadEvenly(values, 40);

            Assert.Equal(40, shown.Count);
            Assert.Equal(1, shown.First());
            Assert.Equal(400, shown.Last());
            Assert.Equal(40, shown.Distinct().Count());
            Assert.Equal(shown.OrderBy(v => v), shown);

            Assert.Equal(41, Utils.SpreadEvenly(values.Take(41).ToList(), 41).Count);
            Assert.Equal(40, Utils.SpreadEvenly(values.Take(41).ToList(), 40).Distinct().Count());
            Assert.Equal(new[] { 1, 2 }, Utils.SpreadEvenly(new List<int> { 1, 2 }, 40));
            Assert.Empty(Utils.SpreadEvenly(new List<int>(), 40));
        }

        [Fact]
        public void EveryHeatMapKnowsTheUniqueIdOfCountedAndExcludedElements()
        {
            CarboProject project = new CarboProject();
            string material = project.CarboDatabase.CarboMaterialList.First(m => m.Density > 0).Name;

            foreach (long id in new long[] { 1, 2 })
                project.AddElement(new CarboElement
                {
                    Id = id, GUID = "guid" + id, Name = "Slab", MaterialName = material, Category = "Floors",
                    Volume = 1, includeInCalc = id == 1
                });

            project.CreateGroups();
            project.CalculateProject();

            foreach (CarboGraphResult result in new[]
            {
                HeatMapCollector.GetMaterialMassData(project), HeatMapCollector.GetMaterialVolumeData(project),
                HeatMapCollector.GetPerGroupData(project), HeatMapCollector.GetPerElementData(project),
                HeatMapCollector.GetMaterialTotalData(project)
            })
            {
                Assert.Equal("guid1", result.guids[1]);
                Assert.Equal("guid2", result.guids[2]);
                Assert.Equal(new long[] { 1 }, result.entireProjectData.Select(v => v.Id).Distinct());
            }
        }

        [Fact]
        public void TheImportSaysWhatItLeftOut()
        {
            CarboImportReport report = new CarboImportReport();
            Assert.Equal("", report.Text());

            report.AddNoMaterial(1, "Floors");
            report.AddNoMaterial(1, "Floors");
            report.AddNoMaterial(2, "Walls");
            report.AddNoMaterial(3, "Walls");
            report.AddNotMeasured(4, "Structural Rebar");
            report.AddLink("Core.rvt");
            report.AddLink("Core.rvt");

            for (long id = 100; id < 125; id++)
                report.Unread.Add(id);

            string text = report.Text();

            Assert.Contains("25 element(s) could not be read", text);
            Assert.Contains("119, ...", text);
            Assert.DoesNotContain("120", text);
            Assert.Contains("3 element(s) have no material in Revit: Walls 2, Floors 1.", text);
            Assert.Contains("Structural Rebar 1", text);
            Assert.Contains("linked models are not counted: Core.rvt.", text);
        }
    }
}
