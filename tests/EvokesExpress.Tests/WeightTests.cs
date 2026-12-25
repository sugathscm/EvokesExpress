using Microsoft.VisualStudio.TestTools.UnitTesting;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Tests
{
    [TestClass]
    public class WeightTests
    {
        public static PackageInput Pack(int quantity, decimal length, decimal width, decimal height, decimal weight)
        {
            return new PackageInput { Quantity = quantity, LengthCm = length, WidthCm = width, HeightCm = height, WeightKg = weight };
        }

        private static decimal Chargeable(PackageInput package, decimal roundUpTo)
        {
            return WeightCalculator.Calculate(new[] { package }, 5000, roundUpTo).ChargeableKg;
        }

        [TestMethod] public void Volumetric_weight_wins() { Assert.AreEqual(24m, Chargeable(Pack(2, 50, 40, 30, 8), 0.5m)); }
        [TestMethod] public void Actual_weight_wins() { Assert.AreEqual(10m, Chargeable(Pack(1, 10, 10, 10, 10), 0.5m)); }
        [TestMethod] public void Rounds_up_to_half_a_kilo() { Assert.AreEqual(19.5m, Chargeable(Pack(1, 60, 40, 40, 12), 0.5m)); }
        [TestMethod] public void Rounds_up_to_a_whole_kilo() { Assert.AreEqual(2m, Chargeable(Pack(1, 30, 20, 15, 1.2m), 1m)); }

        [TestMethod]
        public void Refuses_zero_weight()
        {
            Assert.ThrowsException<BusinessException>(() => Chargeable(Pack(1, 10, 10, 10, 0), 0.5m));
        }
    }
}
