using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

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

        /// <summary>Reads comma-separated text, with quoted cells, into rows. Blank lines are left out.</summary>
        public static IList<string[]> Read(string text)
        {
            var rows = new List<string[]>();
            var row = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;
            text = (text ?? "").TrimStart('\uFEFF');
            for (var i = 0; i <= text.Length; i++)
            {
                var end = i == text.Length;
                var c = end ? '\n' : text[i];
                if (quoted && !end)
                {
                    if (c != '"') { cell.Append(c); }
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else { quoted = false; }
                }
                else if (c == '"' && cell.Length == 0) { quoted = true; }
                else if (c == ',') { row.Add(Clean(cell)); }
                else if (c == '\n')
                {
                    row.Add(Clean(cell));
                    if (row.Any(x => x.Length > 0)) { rows.Add(row.ToArray()); }
                    row.Clear();
                }
                else { cell.Append(c); }
            }
            return rows;
        }

        /// <summary>Also removes the quote mark that Write puts before =, +, - and @.</summary>
        private static string Clean(StringBuilder cell)
        {
            var text = cell.ToString().Trim();
            cell.Clear();
            return text.Length > 1 && text[0] == '\'' && "=+-@".IndexOf(text[1]) >= 0 ? text.Substring(1) : text;
        }
    }
}
