using System.Linq;
using EvokesExpress.Core.Data;

namespace EvokesExpress.Core.Services
{
    public static class Numbers
    {
        /// <summary>The next number in a series. Inside a transaction the lock is held until the end, so two people cannot share a number and a failed save leaves no gap.</summary>
        public static string Next(EvokesExpressContext db, string series, int digits) { return series + NextValue(db, series).ToString("D" + digits); }

        public static int NextValue(EvokesExpressContext db, string series)
        {
            const string sql = @"MERGE dbo.NumberSeries WITH (HOLDLOCK) AS target
USING (SELECT @p0 AS Name) AS source ON target.Name = source.Name
WHEN MATCHED THEN UPDATE SET LastNumber = target.LastNumber + 1
WHEN NOT MATCHED THEN INSERT (Name, LastNumber) VALUES (source.Name, 1)
OUTPUT inserted.LastNumber;";
            return db.Database.SqlQuery<int>(sql, series).ToList().Single();
        }
    }
}
