using System;

using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Tests
{
    [TestClass]
    public class PrintTests
    {
        [TestMethod]
        public void Barcode_has_the_right_shape()
        {
            var svg = Barcode.Svg("EXD261200001-1");
            var width = int.Parse(Regex.Match(svg, "viewBox=\"0 0 ([0-9]+) 1\"").Groups[1].Value);
            Assert.AreEqual((14 + 2) * 11 + 13 + 20, width); // start, text and check at 11 each, stop at 13, two quiet zones
            Assert.AreEqual((14 + 2) * 3 + 4, Regex.Matches(svg, "M").Count);
            StringAssert.Contains(svg, "M10 0h2v1h-2zM13 0h1v1h-1zM16 0h1v1h-1z"); // start B: 211214
        }

        [TestMethod]
        public void Barcode_refuses_other_scripts()
        {
            Assert.ThrowsException<ArgumentException>(() => Barcode.Svg("\u0D9A"));
            Assert.ThrowsException<ArgumentException>(() => Barcode.Svg(""));
        }

        [TestMethod]
        public void Csv_is_safe_to_open_in_a_spreadsheet()
        {
            var csv = Csv.Write(new[] { new object[] { "=1+1", "a,b", "say \"hi\"", -1.5m, new DateTime(2026, 12, 25), null } });
            Assert.AreEqual("'=1+1,\"a,b\",\"say \"\"hi\"\"\",-1.5,2026-12-25,\r\n", csv);
        }
    }
}
