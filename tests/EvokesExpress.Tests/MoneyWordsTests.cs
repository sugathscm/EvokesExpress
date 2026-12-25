using Microsoft.VisualStudio.TestTools.UnitTesting;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Tests
{
    [TestClass]
    public class MoneyWordsTests
    {
        [TestMethod]
        public void Amounts_are_written_in_words()
        {
            Assert.AreEqual("Rupees Seventy Five Thousand Eight Hundred Sixty Two Only", MoneyWords.Write(75862, "LKR"));
            Assert.AreEqual("USD One Million Two and Cents Five Only", MoneyWords.Write(1000002.05m, "USD"));
            Assert.AreEqual("Rupees Zero and Cents Fifty Only", MoneyWords.Write(0.5m, "LKR"));
            Assert.AreEqual("Rupees Nineteen Only", MoneyWords.Write(19, "LKR"));
        }
    }
}
