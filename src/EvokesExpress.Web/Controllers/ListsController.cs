using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web;
using System.Web.Mvc;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    /// <summary>The pages of every list in ListCatalog. The id is the list's key. ListService checks who may use it.</summary>
    public class ListsController : BaseController
    {
        private const int PageSize = 100;
        private const int MaxFileBytes = 4 * 1024 * 1024;

        public ActionResult Index(string id, string search, int page = 1)
        {
            var list = Allowed(id);
            if (list == null) { return NotAllowed(); }
            if (list.Single) { return RedirectToAction("Edit", new { id, key = "1" }); }
            var service = new ListService(Db);
            var rows = service.Rows(CurrentUser, list, search);
            page = page < 1 || page > 100000 ? 1 : page;
            return View(new ListModel
            {
                List = list, Fields = list.FieldsFor(CurrentUser), CanEdit = CanEdit(list), Search = search, Page = page, Total = rows.Count, HasNext = rows.Count > page * PageSize,
                Rows = rows.Skip((page - 1) * PageSize).Take(PageSize).ToList()
            });
        }

        public ActionResult Edit(string id, string key)
        {
            var list = Allowed(id);
            if (list == null) { return NotAllowed(); }
            var service = new ListService(Db);
            var row = service.Find(CurrentUser, list, key);
            if (row == null) { return HttpNotFound(); }
            return EditView(service, list, key, row.RowVersion, row.Values);
        }

        [HttpPost]
        public ActionResult Edit(string id, string key, byte[] rowVersion, FormCollection form)
        {
            var list = Allowed(id);
            if (list == null || !CanEdit(list)) { return NotAllowed(); }
            var values = list.FieldsFor(CurrentUser).Where(f => string.IsNullOrEmpty(key) || !f.Fixed).ToDictionary(f => f.Name, f => form[f.Name] ?? "");
            var service = new ListService(Db);
            try { service.Save(CurrentUser, list, key, values, rowVersion); }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                var saved = service.Find(CurrentUser, list, key);
                if (saved == null) { return HttpNotFound(); }
                foreach (var value in values) { saved.Values[value.Key] = value.Value; }
                return EditView(service, list, key, rowVersion, saved.Values);
            }
            TempData["Notice"] = "Saved.";
            return list.Single ? RedirectToAction("Edit", new { id, key }) : RedirectToAction("Index", new { id });
        }

        public ActionResult Export(string id, string search)
        {
            var list = Allowed(id);
            if (list == null || list.Single || !CanEdit(list)) { return NotAllowed(); }
            return CsvFile(new ListService(Db).Export(CurrentUser, list, search), list.Key);
        }

        [HttpPost]
        public ActionResult Import(string id, HttpPostedFileBase file)
        {
            var list = Allowed(id);
            if (list == null || list.Single || !CanEdit(list)) { return NotAllowed(); }
            try
            {
                if (file == null || file.ContentLength == 0) { throw new BusinessException("Choose a CSV file."); }
                if (file.ContentLength > MaxFileBytes) { throw new BusinessException("The file is larger than 4 MB."); }
                string text;
                try
                {
                    using (var reader = new StreamReader(file.InputStream, new UTF8Encoding(false, true))) { text = reader.ReadToEnd(); }
                }
                catch (DecoderFallbackException) { throw new BusinessException("Save the file from Excel as \"CSV UTF-8\", then import it again."); }
                if (text.IndexOf('\0') >= 0) { throw new BusinessException("This is not a CSV file. In Excel, save it as \"CSV UTF-8\"."); }
                TempData["Notice"] = new ListService(Db).Import(CurrentUser, list, text);
            }
            catch (BusinessException error) { return Message(400, "Not imported", error.Message); }
            return RedirectToAction("Index", new { id });
        }

        private ListDefinition Allowed(string id)
        {
            var list = ListCatalog.Find(id);
            return list != null && list.VisibleTo(CurrentUser) ? list : null;
        }

        private bool CanEdit(ListDefinition list) { return UserLevels.Can(CurrentUser, list.Permission); }

        private ActionResult NotAllowed() { return Message(403, "Not allowed", "You do not have access to this page."); }

        private ActionResult EditView(ListService service, ListDefinition list, string key, byte[] rowVersion, IDictionary<string, string> values)
        {
            return View("Edit", new ListEditModel
            {
                List = list, Fields = list.FieldsFor(CurrentUser), CanEdit = CanEdit(list), Key = key, RowVersion = rowVersion, Values = values,
                Choices = list.Fields.Where(f => f.Kind == FieldKind.Choice).ToDictionary(f => f.Name, f => (IList<SelectListItem>)service.Choices(f)
                    .Select(c => new SelectListItem { Value = c.Key, Text = c.Value, Selected = c.Key == values[f.Name] }).ToList())
            });
        }
    }
}
