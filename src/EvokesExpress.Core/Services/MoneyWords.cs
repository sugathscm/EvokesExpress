using System;
using System.Collections.Generic;

namespace EvokesExpress.Core.Services
{
    /// <summary>An amount in words, as printed on invoices and vouchers.</summary>
    public static class MoneyWords
    {
        private static readonly string[] Small = { "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen" };
        private static readonly string[] Tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };

        public static string Write(decimal amount, string currency)
        {
            amount = Math.Abs(decimal.Round(amount, 2));
            var whole = (long)decimal.Truncate(amount);
            var cents = (long)((amount - whole) * 100);
            return (currency == "LKR" ? "Rupees" : currency) + " " + Words(whole) + (cents > 0 ? " and Cents " + Words(cents) : "") + " Only";
        }

        private static string Words(long n)
        {
            if (n < 20) { return Small[n]; }
            var parts = new List<string>();
            foreach (var unit in new[] { new KeyValuePair<long, string>(1000000000, "Billion"), new KeyValuePair<long, string>(1000000, "Million"), new KeyValuePair<long, string>(1000, "Thousand"), new KeyValuePair<long, string>(100, "Hundred") })
            {
                if (n < unit.Key) { continue; }
                parts.Add(Words(n / unit.Key) + " " + unit.Value);
                n %= unit.Key;
            }
            if (n >= 20)
            {
                parts.Add(Tens[n / 10]);
                n %= 10;
            }
            if (n > 0) { parts.Add(Small[n]); }
            return string.Join(" ", parts);
        }
    }
}
