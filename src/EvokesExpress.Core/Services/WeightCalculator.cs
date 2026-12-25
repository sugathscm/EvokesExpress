using System;
using System.Collections.Generic;

namespace EvokesExpress.Core.Services
{
    public class PackageInput
    {
        public int Quantity { get; set; }
        public decimal LengthCm { get; set; }
        public decimal WidthCm { get; set; }
        public decimal HeightCm { get; set; }
        public decimal WeightKg { get; set; }
        public string Description { get; set; }
    }

    public class WeightResult
    {
        public int Pieces { get; set; }
        public decimal ActualKg { get; set; }
        public decimal VolumetricKg { get; set; }
        public decimal ChargeableKg { get; set; }
    }

    public static class WeightCalculator
    {
        public static WeightResult Calculate(IList<PackageInput> packages, int divisor, decimal roundUpToKg)
        {
            if (packages == null || packages.Count == 0) { throw new BusinessException("Add at least one package."); }
            var pieces = 0;
            decimal actual = 0, volume = 0;
            foreach (var p in packages)
            {
                if (p.Quantity < 1 || p.Quantity > 9999 || !IsSane(p.LengthCm) || !IsSane(p.WidthCm) || !IsSane(p.HeightCm) || !IsSane(p.WeightKg))
                {
                    throw new BusinessException("Package count, sizes and weight must be above zero and below 10,000.");
                }
                pieces += p.Quantity;
                actual += p.Quantity * p.WeightKg;
                volume += p.Quantity * p.LengthCm * p.WidthCm * p.HeightCm;
            }
            var volumetric = volume / divisor;
            return new WeightResult
            {
                Pieces = pieces,
                ActualKg = actual,
                VolumetricKg = Math.Round(volumetric, 3, MidpointRounding.AwayFromZero),
                ChargeableKg = Math.Ceiling(Math.Max(actual, volumetric) / roundUpToKg) * roundUpToKg
            };
        }

        private static bool IsSane(decimal value) { return value > 0 && value < 10000; }
    }
}
