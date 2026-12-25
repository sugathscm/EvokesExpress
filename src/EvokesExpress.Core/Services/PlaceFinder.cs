using System;
using System.Collections.Generic;
using System.Linq;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>Turns what someone typed or picked into a town, airport or airline from the lists.</summary>
    public class PlaceFinder
    {
        private readonly EvokesExpressContext _db;

        public PlaceFinder(EvokesExpressContext db) { _db = db; }

        /// <summary>Suggestions for a town box. The district is added only where two towns share a name.</summary>
        public IList<string> TownNames()
        {
            var towns = _db.Towns.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name).Select(t => new { t.Name, District = t.District.Name }).ToList();
            return towns.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).SelectMany(g => g.Count() == 1 ? new[] { g.Key } : g.Select(t => t.Name + ", " + t.District)).ToList();
        }

        /// <summary>Null when the text is not one town in the list. Such a place can still be booked, but not priced.</summary>
        public Town Town(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) { return null; }
            var comma = text.LastIndexOf(',');
            var name = comma < 0 ? text : text.Substring(0, comma).Trim();
            var district = comma < 0 ? "" : text.Substring(comma + 1).Trim();
            var found = _db.Towns.AsNoTracking().Include("District").Where(t => t.IsActive && (t.Name == text || (t.Name == name && t.District.Name == district))).Take(2).ToList();
            return found.Count == 1 ? found[0] : null;
        }

        public Airport Airport(string text, string label)
        {
            var code = (text ?? "").Trim().ToUpperInvariant();
            var airport = _db.Airports.AsNoTracking().SingleOrDefault(a => a.Code == code);
            if (airport == null) { throw new BusinessException(label + ": use the 3-letter code of an airport in the list, such as CMB."); }
            return airport;
        }

        /// <summary>Checks the length and the check digit, and returns the number as 603-12345675.</summary>
        public static string MasterAwb(string text)
        {
            var digits = new string((text ?? "").Where(c => c != ' ' && c != '-').ToArray());
            if (digits.Length == 0) { return null; }
            if (digits.Length != 11 || digits.Any(c => c < '0' || c > '9')) { throw new BusinessException("The master AWB has 11 digits, such as 603-12345675."); }
            if (int.Parse(digits.Substring(3, 7)) % 7 != digits[10] - '0') { throw new BusinessException("The master AWB has a typing mistake: its last digit does not match the others."); }
            return digits.Substring(0, 3) + "-" + digits.Substring(3);
        }
    }
}
