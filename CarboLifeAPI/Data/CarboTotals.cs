namespace CarboLifeAPI.Data
{
    /// <summary>The material totals of a project, see CarboProject.getTotalsGroup.</summary>
    public class CarboTotals
    {
        /// <summary>Volume before corrections and waste, in m³.</summary>
        public double Volume { get; internal set; }

        /// <summary>Volume with corrections, waste and uncertainty, in m³.</summary>
        public double TotalVolume { get; internal set; }

        /// <summary>In kg.</summary>
        public double Mass { get; internal set; }

        /// <summary>In tCO₂e, rounded to two decimals.</summary>
        public double EC { get; internal set; }
    }
}
