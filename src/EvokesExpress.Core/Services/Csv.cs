using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EvokesExpress.Core.Services
{
    public static class Csv
    {
        public static string Write(IEnumerable<object[]> rows)
        {
            return string.Concat(rows.Select(row => string.Join(",", row.Select(Cell)) + "\r\n"));
        }

        private static string Cell(object value)
        {
            if (value is DateTime) { return ((DateTime)value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            // A spreadsheet would run text that starts with one of these as a formula.
            if (value is string && text.Length > 0 && "=+-@\t\r".IndexOf(text[0]) >= 0) { text = "'" + text; }
            return text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }
}
