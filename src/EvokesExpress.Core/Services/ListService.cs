using System;
using System.Collections;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>One row of a list, as text.</summary>
    public class ListRow
    {
        public string Key { get; set; }
        /// <summary>Null for lists without one.</summary>
        public byte[] RowVersion { get; set; }
        /// <summary>Saved values by field name.</summary>
        public IDictionary<string, string> Values { get; set; }
        /// <summary>What people see: the chosen text instead of an id, and Yes or No.</summary>
        public IDictionary<string, string> Shown { get; set; }
    }

    /// <summary>Shows, saves, imports and exports every list in ListCatalog.</summary>
    public class ListService
    {
        public const int MaxImport = 20000;
        private readonly EvokesExpressContext _db;
        private readonly Dictionary<ListField, IList<KeyValuePair<string, string>>> _choices = new Dictionary<ListField, IList<KeyValuePair<string, string>>>();

        public ListService(EvokesExpressContext db) { _db = db; }

        public IList<KeyValuePair<string, string>> Choices(ListField field)
        {
            IList<KeyValuePair<string, string>> choices;
            if (!_choices.TryGetValue(field, out choices)) { _choices[field] = choices = field.Choices(_db); }
            return choices;
        }

        public IList<ListRow> Rows(User user, ListDefinition list, string search)
        {
            DemandSee(user, list);
            var shown = list.FieldsFor(user);
            var words = (search ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return ((IEnumerable)_db.Set(list.Type).AsNoTracking()).Cast<object>().Where(e => list.Belongs == null || list.Belongs(e)).ToList().Select(entity => Row(list, entity))
                .Where(row => words.All(w => shown.Any(f => row.Shown[f.Name].IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0)))
                .OrderBy(row => list.Key == "statuses" ? row.Values["SortOrder"].PadLeft(5) : row.Shown[list.Fields[0].Name], StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Null when there is no such row. A blank key gives the starting values for a new row.</summary>
        public ListRow Find(User user, ListDefinition list, string key)
        {
            DemandSee(user, list);
            if (string.IsNullOrEmpty(key)) { return list.CanAdd ? Row(list, NewEntity(list)) : null; }
            var entity = Load(list, key);
            return entity == null ? null : Row(list, entity);
        }

        /// <summary>Saves one row. A blank key adds a new row.</summary>
        public void Save(User user, ListDefinition list, string key, IDictionary<string, string> values, byte[] rowVersion = null)
        {
            UserLevels.Demand(user, list.Permission);
            var isNew = string.IsNullOrEmpty(key);
            if (isNew && !list.CanAdd) { throw new BusinessException("Nothing can be added here."); }
            var entity = isNew ? NewEntity(list) : Load(list, key);
            if (entity == null) { throw new BusinessException("This " + list.Singular + " no longer exists."); }
            try
            {
                if (values.Keys.Any(k => list.FieldsFor(user).All(f => f.Name != k))) { throw new BusinessException("You do not have access to this."); }
                Fill(list, entity, values, isNew);
                if (isNew) { Number(list, entity, code => ((IEnumerable)_db.Set(list.Type).AsNoTracking()).Cast<object>().Any(e => string.Equals(MatchKey(list, e), code, StringComparison.OrdinalIgnoreCase))); }
                else if (list.Type.GetProperty("RowVersion") != null) { _db.Entry(entity).Property("RowVersion").OriginalValue = rowVersion ?? new byte[8]; }
                if (isNew) { _db.Set(list.Type).Add(entity); }
                _db.ChangeTracker.DetectChanges();
                var entry = _db.Entry(entity);
                var changed = isNew ? "" : string.Join(", ", list.Fields.Where(f => entry.Property(f.Name).IsModified).Select(f => f.Label + " to " + (Shown(f, Raw(entity, f)) ?? "blank")));
                if (!isNew && changed.Length == 0) { return; }
                _db.Audit(user.Id, isNew ? "list.add" : "list.edit", list.Title + ": " + Raw(entity, list.Fields[0]) + (isNew ? "" : ", " + changed));
                _db.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                Forget();
                throw new BusinessException("Someone else just changed this " + list.Singular + ". Open it again and repeat your change.");
            }
            catch (DbUpdateException error)
            {
                Forget();
                throw Friendly(error, "Another " + list.Singular + " already has this name or code.");
            }
            catch (BusinessException)
            {
                Forget();
                throw;
            }
        }

        /// <summary>Adds new rows and updates matching ones. Saves everything, or nothing if any line has a problem.</summary>
        public string Import(User user, ListDefinition list, string csv)
        {
            UserLevels.Demand(user, list.Permission);
            if (list.Single) { throw new BusinessException("This list cannot be imported."); }
            var rows = Csv.Read(csv);
            if (rows.Count < 2) { throw new BusinessException("The file has no rows. The first line must hold the column names."); }
            if (rows.Count > MaxImport + 1) { throw new BusinessException("Import up to 20,000 rows at a time."); }
            var fields = list.FieldsFor(user);
            var columns = rows[0].Select(h => fields.SingleOrDefault(f => string.Equals(f.Label, h, StringComparison.OrdinalIgnoreCase))).ToArray();
            var start = NewEntity(list);
            var missing = list.Fields.Where(f => ((f.Required && new[] { null, "", "0" }.Contains(Raw(start, f))) || (list.MatchOn.Contains(f.Name) && list.NumberSeries == null)) && !columns.Contains(f)).Select(f => f.Label).ToList();
            if (missing.Count > 0) { throw new BusinessException("The file needs these columns: " + string.Join(", ", missing) + "."); }
            if (columns.Where(c => c != null).GroupBy(c => c).Any(g => g.Count() > 1)) { throw new BusinessException("The file has the same column twice."); }

            var set = _db.Set(list.Type);
            var known = ((IEnumerable)set).Cast<object>().ToList().ToDictionary(e => MatchKey(list, e), StringComparer.OrdinalIgnoreCase);
            var inFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var problems = new List<string>();
            int added = 0, updated = 0;
            _db.Configuration.AutoDetectChangesEnabled = false;
            try
            {
                for (var i = 1; i < rows.Count && problems.Count < 10; i++)
                {
                    try
                    {
                        var values = new Dictionary<string, string>();
                        for (var c = 0; c < columns.Length && c < rows[i].Length; c++)
                        {
                            if (columns[c] == null) { continue; }
                            var cell = rows[i][c];
                            if (columns[c].Kind == FieldKind.YesNo && cell.Length == 0) { continue; }
                            if (columns[c].Kind == FieldKind.Choice && cell.Length > 0)
                            {
                                var found = Choices(columns[c]).Where(p => string.Equals(p.Value, cell, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Key, cell, StringComparison.OrdinalIgnoreCase)).ToList();
                                if (found.Count == 0) { throw new BusinessException(columns[c].Label + " \"" + cell + "\" is not in the list."); }
                                cell = found[0].Key;
                            }
                            values[columns[c].Name] = cell;
                        }
                        var probe = NewEntity(list);
                        Fill(list, probe, values, true);
                        var match = MatchKey(list, probe);
                        if (match.Length == 0) { Number(list, probe, code => known.ContainsKey(code) || !inFile.Add(code)); }
                        else if (!inFile.Add(match)) { throw new BusinessException("The same " + list.Singular + " is in the file twice."); }
                        object existing;
                        if (known.TryGetValue(match, out existing))
                        {
                            Fill(list, existing, values, false);
                            updated++;
                        }
                        else
                        {
                            set.Add(probe);
                            added++;
                        }
                    }
                    catch (BusinessException error) { problems.Add("Line " + (i + 1) + ": " + error.Message); }
                }
                if (problems.Count > 0) { throw new BusinessException("Nothing was imported. " + string.Join(" ", problems)); }
                _db.ChangeTracker.DetectChanges();
                var text = added + " added, " + updated + " already there and updated.";
                _db.Audit(user.Id, "list.import", list.Title + ": " + text);
                _db.SaveChanges();
                return text;
            }
            catch (DbUpdateException error)
            {
                Forget();
                throw Friendly(error, "Nothing was imported, because two rows would have the same name or code.");
            }
            catch (BusinessException)
            {
                Forget();
                throw;
            }
            finally { _db.Configuration.AutoDetectChangesEnabled = true; }
        }

        public IEnumerable<object[]> Export(User user, ListDefinition list, string search)
        {
            UserLevels.Demand(user, list.Permission);
            var rows = Rows(user, list, search);
            var fields = list.FieldsFor(user);
            _db.Audit(user.Id, "list.export", list.Title + ", " + rows.Count + " rows");
            _db.SaveChanges();
            return new[] { fields.Select(f => (object)f.Label).ToArray() }.Concat(rows.Select(r => fields.Select(f => (object)r.Shown[f.Name]).ToArray()));
        }

        private object Load(ListDefinition list, string key)
        {
            object id = key;
            if (list.Type.GetProperty(list.KeyName).PropertyType == typeof(int))
            {
                int number;
                if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out number)) { return null; }
                id = number;
            }
            var entity = _db.Set(list.Type).Find(id);
            return entity != null && list.Belongs != null && !list.Belongs(entity) ? null : entity;
        }

        private static object NewEntity(ListDefinition list)
        {
            var entity = Activator.CreateInstance(list.Type);
            foreach (var field in list.Fields.Where(f => f.Kind == FieldKind.YesNo)) { list.Type.GetProperty(field.Name).SetValue(entity, true); }
            if (list.Prepare != null) { list.Prepare(entity); }
            return entity;
        }

        /// <summary>Fields that are missing from the values keep what they have.</summary>
        private void Fill(ListDefinition list, object entity, IDictionary<string, string> values, bool isNew)
        {
            foreach (var field in list.Fields)
            {
                string text;
                if (field.Fixed && !isNew) { continue; }
                if (!values.TryGetValue(field.Name, out text))
                {
                    if (!isNew || field.Kind == FieldKind.YesNo) { continue; }
                    text = Raw(entity, field); // the starting value
                }
                list.Type.GetProperty(field.Name).SetValue(entity, Parse(field, list.Type.GetProperty(field.Name).PropertyType, text));
            }
            var problem = list.Check == null ? null : list.Check(entity);
            if (problem != null) { throw new BusinessException(problem); }
        }

        private object Parse(ListField field, Type type, string text)
        {
            text = (text ?? "").Trim();
            if (field.Kind == FieldKind.YesNo)
            {
                var yes = new[] { "true", "yes", "y", "1" }.Contains(text.ToLowerInvariant());
                if (!yes && !new[] { "", "false", "no", "n", "0" }.Contains(text.ToLowerInvariant())) { throw new BusinessException("Enter Yes or No for " + field.Label + "."); }
                return yes;
            }
            if (text.Length == 0)
            {
                if (field.Required) { throw new BusinessException("Enter: " + field.Label + "."); }
                return null;
            }
            if (field.Kind == FieldKind.Date)
            {
                DateTime date;
                if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date) || date.Year < 2000) { throw new BusinessException("Enter " + field.Label + " as a date, such as 2026-12-31."); }
                return date;
            }
            if (field.Kind == FieldKind.Number)
            {
                decimal number;
                if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number)
                    || number < field.Min || number > field.Max || decimal.Round(number, field.Decimals) != number)
                {
                    throw new BusinessException(field.Label + " must be " + (field.Decimals == 0 ? "a whole number" : "a number") + " from " + field.Min.ToString("0.##", CultureInfo.InvariantCulture)
                        + " to " + field.Max.ToString("0.##", CultureInfo.InvariantCulture) + (field.Decimals == 0 ? "." : ", with up to " + field.Decimals + " decimals."));
                }
                return type == typeof(int) ? (object)(int)number : number;
            }
            if (field.Kind == FieldKind.Choice)
            {
                if (Choices(field).All(c => c.Key != text)) { throw new BusinessException("Choose from the list: " + field.Label + "."); }
                return type == typeof(int) ? (object)int.Parse(text, CultureInfo.InvariantCulture) : text;
            }
            if (field.Upper) { text = text.ToUpperInvariant(); }
            if (field.PadTo > 0 && text.All(char.IsDigit)) { text = text.PadLeft(field.PadTo, '0'); }
            if (field.MaxLength > 0 && text.Length > field.MaxLength) { throw new BusinessException(field.Label + " is too long."); }
            if (field.Pattern != null && !Regex.IsMatch(text, @"\A(?:" + field.Pattern + @")\z")) { throw new BusinessException(field.PatternError); }
            return text;
        }

        private ListRow Row(ListDefinition list, object entity)
        {
            var values = list.Fields.ToDictionary(f => f.Name, f => Raw(entity, f));
            var version = list.Type.GetProperty("RowVersion");
            return new ListRow
            {
                Key = Convert.ToString(list.Type.GetProperty(list.KeyName).GetValue(entity), CultureInfo.InvariantCulture),
                RowVersion = version == null ? null : (byte[])version.GetValue(entity),
                Values = values,
                Shown = list.Fields.ToDictionary(f => f.Name, f => Shown(f, values[f.Name]) ?? "")
            };
        }

        private static string Raw(object entity, ListField field)
        {
            var value = entity.GetType().GetProperty(field.Name).GetValue(entity);
            if (value is DateTime) { return ((DateTime)value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            if (value is decimal) { return ((decimal)value).ToString("0.######", CultureInfo.InvariantCulture); }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private string Shown(ListField field, string raw)
        {
            if (field.Kind == FieldKind.YesNo) { return raw == "True" ? "Yes" : "No"; }
            if (field.Kind == FieldKind.Choice) { return Choices(field).Where(c => c.Key == raw).Select(c => c.Value).FirstOrDefault(); }
            return raw;
        }

        private static string MatchKey(ListDefinition list, object entity)
        {
            return string.Join("|", list.MatchOn.Select(name => Convert.ToString(list.Type.GetProperty(name).GetValue(entity), CultureInfo.InvariantCulture)));
        }

        private void Number(ListDefinition list, object entity, Func<string, bool> taken)
        {
            var code = list.Type.GetProperty(list.MatchOn[0]);
            if (list.NumberSeries == null || code.GetValue(entity) != null) { return; }
            string next;
            do { next = Numbers.Next(_db, list.NumberSeries, 4); } while (taken(next));
            code.SetValue(entity, next);
        }

        private static void DemandSee(User user, ListDefinition list)
        {
            if (!list.VisibleTo(user)) { throw new BusinessException("You do not have access to this."); }
        }

        private void Forget()
        {
            foreach (var entry in _db.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged).ToList()) { entry.State = EntityState.Detached; }
        }

        private static Exception Friendly(DbUpdateException error, string duplicate)
        {
            var sql = error.GetBaseException() as SqlException;
            return sql != null && (sql.Number == 2601 || sql.Number == 2627) ? new BusinessException(duplicate) : (Exception)error;
        }
    }
}
