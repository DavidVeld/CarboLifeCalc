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
    /// Replacements (B4): the first build is in A and C, every later one is in B4. They used to be
    /// added to every phase, so a project showed them as upfront carbon, also with module B off.
    ///
    /// The project: 3000 kg that lasts 25 of the 60 years, so it is built 3 times. In kgCO₂e/kg
    /// A1-A3 is 2, A4 0.3, A5 0.2, C 0.5, D -1, sequestration -0.4, mix 0.1 and in use 0.6.
    /// So 7.5 t upfront, and 2 x 9 t of replacements.
    /// </summary>
    public class ReplacementTests
    {
        private const double Precision = 1e-6;
        private const double Replacements = 18000;

        private static CarboProject Project()
        {
            CarboProject project = TestProjects.ThreeElementProject();
            project.designLife = 60;

            CarboGroup group = project.getGroupList.Single();
            CarboMaterial material = group.Material;
            material.ECI_A4 = 0.3;
            material.ECI_A5 = 0.2;
            material.ECI_C1C4 = 0.5;
            material.ECI_D = -1;
            material.ECI_Seq = -0.4;
            material.ECI_Mix = 0.1;

            CarboB1B7Properties inUse = new CarboB1B7Properties();
            inUse.designLifeToEnd = false;
            inUse.elementdesignlife = 25;
            inUse.B2 = 0.6;
            inUse.calculate(60);
            group.inUseProperties = inUse;

            project.calculateA4 = true;
            project.calculateA5 = true;
            project.calculateC = true;
            project.CalculateProject();

            Assert.Equal(3, group.inUseProperties.B4);

            return project;
        }

        private static double Phase(CarboProject project, string name)
        {
            return project.getPhaseTotals(true).Single(p => p.Name == name).Value;
        }

        [Fact]
        public void Every_phase_has_the_first_build_only_and_B_the_replacements()
        {
            CarboProject project = Project();

            Assert.Equal(6000, Phase(project, "A1-A3"), Precision);
            Assert.Equal(900, Phase(project, "A4"), Precision);
            Assert.Equal(600, Phase(project, "A5(Material)"), Precision);
            Assert.Equal(1500, Phase(project, "C1-C4"), Precision);
            Assert.Equal(-3000, Phase(project, "D"), Precision);
            Assert.Equal(-1200, Phase(project, "Sequestration"), Precision);
            Assert.Equal(300, Phase(project, "Additional"), Precision);
            Assert.Equal(1800 + Replacements, Phase(project, "B1-B7"), Precision);
            Assert.Equal(Replacements, project.getGroupList[0].getTotalB4, Precision);

            Assert.Equal(7500, project.getUpfrontTotals(), Precision);
            Assert.Equal(7500 + 1800 + Replacements + 1500 - 1200, project.getEmbodiedTotals(), Precision);
        }

        [Theory]
        [InlineData(false, 9)]
        [InlineData(true, 9 + 1.8 + 18)]
        public void The_total_has_the_replacements_under_the_B_switch(bool calculateB, double expected)
        {
            CarboProject project = Project();
            project.calculateB = calculateB;
            project.CalculateProject();

            Assert.Equal(expected, project.ECTotal, Precision);
            Assert.Equal(expected, project.getPhaseTotals().Sum(p => p.Value) / 1000, Precision);
            Assert.Equal(expected * 1000, project.getGroupList[0].AllElements.Sum(e => e.EC), Precision);
        }

        [Fact]
        public void The_exported_elements_add_up_to_the_group()
        {
            CarboProject project = Project();
            List<JsCarboElement> rows = JsonExportUtils.converToJsProject(project).elementList;

            Assert.Equal(6000, rows.Sum(e => e.EC_A1A3_Total), Precision);
            Assert.Equal(1500, rows.Sum(e => e.EC_C1C4_Total), Precision);
            Assert.Equal(Replacements, rows.Sum(e => e.EC_B4_Total), Precision);
            Assert.Equal(1800 + Replacements, rows.Sum(e => e.EC_B1B7_Total), Precision);
        }

        [Fact]
        public void The_lifetime_graph_has_each_replacement_in_its_own_year()
        {
            CarboProject project = Project();

            double[] years = CarboTimeLine.GetTimeLineDataPoints(project, false, false, true).Select(p => p.Value).ToArray();

            Assert.Equal(7.5, years[0], Precision);
            Assert.Equal(7.5, years[24], Precision);
            Assert.Equal(16.5, years[25], Precision);
            Assert.Equal(16.5, years[49], Precision);
            Assert.Equal(25.5, years[50], Precision);
            Assert.Equal(25.5, years[59], Precision);
            Assert.Equal(27, years[60], Precision);
        }

        [Fact]
        public void Replacements_without_a_fitting_life_are_spread_evenly()
        {
            CarboProject project = Project();
            CarboB1B7Properties inUse = project.getGroupList[0].inUseProperties;
            inUse.elementdesignlife = 60;
            project.getGroupList[0].inUseProperties = inUse;

            double[] years = CarboTimeLine.GetTimeLineDataPoints(project, false, false, true).Select(p => p.Value).ToArray();

            Assert.Equal(7.5, years[19], Precision);
            Assert.Equal(16.5, years[20], Precision);
            Assert.Equal(25.5, years[40], Precision);
            Assert.Equal(27, years[60], Precision);
        }

        [Fact]
        public void LCAx_has_the_replacements_under_B4_and_reads_back_the_same()
        {
            CarboProject project = Project();
            project.calculateB = true;
            project.CalculateProject();

            string path = Path.GetTempFileName();
            try
            {
                Assert.True(JsonExportUtils.ExportToLCAx(path, project));
                Assert.Matches("\"b4\": *18000", File.ReadAllText(path));

                CarboProject read;
                Assert.True(JsonExportUtils.openLCAx(path, out read));
                read.CalculateProject();

                Assert.Equal(project.ECTotal, read.ECTotal, Precision);
            }
            finally
            {
                File.Delete(path);
            }
        }

        // ---- The message for files from before ----

        private static string Note(CarboProject project)
        {
            MethodInfo method = typeof(CarboProject).GetMethod("GetReplacementNote", BindingFlags.NonPublic | BindingFlags.Instance);
            return (string)method.Invoke(project, new object[] { "job.clcx" });
        }

        [Fact]
        public void The_message_shows_what_the_file_had_before()
        {
            string note = Note(Project());

            Assert.StartsWith("job.clcx", note);
            Assert.Contains("Total: " + 9d.ToString("N2") + " tCO₂e, it was " + 27d.ToString("N2"), note);
            Assert.Contains("Upfront (A0-A5): " + 7.5d.ToString("N2") + " tCO₂e, it was " + 22.5d.ToString("N2"), note);
            Assert.Contains("Module B is switched off", note);
        }

        [Fact]
        public void The_message_with_module_B_on()
        {
            CarboProject project = Project();
            project.calculateB = true;
            project.calculateA0 = true;
            project.A0Global = 1000;

            string note = Note(project);

            //Before: 3 x (2 + 0.3 + 0.2 + 0.5 + 0.6) x 3 t, and the tonne of A0.
            Assert.Contains("Total: " + 29.8d.ToString("N2") + " tCO₂e, it was " + 33.4d.ToString("N2"), note);
            Assert.Contains("Upfront (A0-A5): " + 8.5d.ToString("N2") + " tCO₂e, it was " + 23.5d.ToString("N2"), note);
            Assert.DoesNotContain("switched off", note);
        }

        [Fact]
        public void No_message_when_nothing_is_replaced_or_nothing_changes()
        {
            Assert.Equal("", Note(TestProjects.ThreeElementProject()));

            CarboProject project = Project();
            foreach (CarboElement element in project.getAllElements)
                element.includeInCalc = false;

            Assert.Equal("", Note(project));
        }

        [Fact]
        public void A_project_saved_now_opens_without_a_message_and_the_same()
        {
            string path = Path.GetTempFileName();
            try
            {
                CarboProject project = Project();
                Assert.True(project.SerializeXML(path));

                //A message here would wait for somebody to click it away.
                CarboProject read = new CarboProject().DeSerializeXML(path);
                read.CalculateProject();

                Assert.Equal(project.ECTotal, read.ECTotal, Precision);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
