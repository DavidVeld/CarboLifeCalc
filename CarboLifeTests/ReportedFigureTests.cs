using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace CarboLifeTests
{
    /// <summary>
    /// The figures the report, the graphs and the exports show, against the project's own totals.
    /// </summary>
    public class ReportedFigureTests
    {
        private const double Precision = 1e-6;

        private static string Report(string part, CarboProject project)
        {
            MethodInfo method = typeof(ReportBuilder).GetMethod(part, BindingFlags.NonPublic | BindingFlags.Static);
            return (string)method.Invoke(null, new object[] { project });
        }

        [Fact]
        public void Report_shows_A0_in_tonnes()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.calculateA0 = true;
            project.A0Global = 7000;
            project.CalculateProject();

            string html = Report("writeCalculation", project);

            Assert.Contains("<TD>7 </TD>", html);
            Assert.DoesNotContain("7000", html);
        }

        [Fact]
        public void Report_totals_row_adds_up_the_groups_and_fills_every_column()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup second = project.getGroupList.Single().Copy();
            project.AddGroup(second);
            project.CalculateProject();

            string html = Report("writeReportTable", project);
            string totals = html.Substring(html.IndexOf("<TR class=\"totals\">", StringComparison.Ordinal));

            Assert.Contains("<B>6000</B>", totals);     //kg
            Assert.Contains("<B>12</B>", totals);       //tCO2e
            Assert.Contains("<B>12000</B>", totals);    //kgCO2e in A1-A3

            string header = html.Substring(0, html.IndexOf("</TR>", StringComparison.Ordinal));
            Assert.Equal(Cells(header), Cells(totals));
        }

        private static int Cells(string row)
        {
            return row.Split(new[] { "<TD" }, StringSplitOptions.None).Length - 1;
        }

        [Fact]
        public void Summary_without_a_floor_area_does_not_divide_by_it()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.Area = 0;
            project.CalculateProject();

            string text = project.getGeneralText();

            Assert.DoesNotContain(double.PositiveInfinity.ToString("N"), text);
            Assert.DoesNotContain("Infinity", text);
            Assert.Contains("no GIA is set", text);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(4)]
        public void Lifetime_graph_starts_at_the_upfront_total_however_many_groups(int groups)
        {
            CarboProject project = TestProjects.ThreeElementProject();
            for (int i = 1; i < groups; i++)
                project.AddGroup(project.getGroupList[0].Copy());

            project.calculateA0 = true;
            project.A0Global = 3000;
            project.calculateA5 = true;
            project.AreaNew = 1000;
            project.CalculateProject();
            Assert.True(project.A5Global > 0);

            IList<CarboDataPoint> years = CarboTimeLine.GetTimeLineDataPoints(project, true, false, true);

            Assert.Equal(project.getUpfrontTotals() / 1000, years[0].Value, Precision);
        }

        [Fact]
        public void Lifetime_graph_spreads_in_use_carbon_over_the_design_life()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.getGroupList.Single().Material.ECI_B1B5 = 1;
            TestProjects.SetOneTonneOfEnergy(project);

            IList<CarboDataPoint> years = CarboTimeLine.GetTimeLineDataPoints(project, true, true, true);

            //6 t of A1-A3, 3 t of B1-B5 over the 10 years, and 0.1 t of energy every year.
            Assert.Equal(6, years[0].Value, Precision);
            Assert.Equal(6 + 1.5 + 0.5, years[5].Value, Precision);
            Assert.Equal(6 + 3 + 1, years[10].Value, Precision);
            Assert.Equal(6 + 3 + 1.4, years[14].Value, Precision);
        }

        [Fact]
        public void Heat_map_unit_matches_the_element_values()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.CalculateProject();

            CarboGraphResult result = HeatMapCollector.GetPerElementData(project);

            Assert.Equal(2000, result.entireProjectData[0].Value, Precision);
            Assert.Equal("kgCO₂e", result.Unit);
        }

        [Fact]
        public void A_group_without_elements_exports_its_carbon_in_kg_like_the_elements()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup typed = new CarboGroup();
            typed.Material = TestProjects.Material("Typed in");
            typed.Volume = 1;
            project.AddGroup(typed);
            project.CalculateProject();

            JsCarboElement row = JsonExportUtils.converToJsProject(project).elementList.Single(e => e.CarboMaterialName == "Typed in");

            Assert.Equal(2000, row.EC, Precision);
            Assert.Equal(2000, row.EC_Cumulative, Precision);
            Assert.Equal(row.EC_A1A3_Total, row.EC, Precision);
        }

        [Fact]
        public void LCAx_round_trip_keeps_an_element_that_is_in_two_groups()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            CarboGroup second = new CarboGroup();
            second.Material = TestProjects.Material("Second material");
            second.AllElements.Add(TestProjects.Element(1, 0.1));
            project.AddGroup(second);
            project.CalculateProject();

            string path = Path.GetTempFileName();
            try
            {
                Assert.True(JsonExportUtils.ExportToLCAx(path, project));

                CarboProject read;
                Assert.True(JsonExportUtils.openLCAx(path, out read));
                read.CalculateProject();

                Assert.Equal(project.EC, read.EC, Precision);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
