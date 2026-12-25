using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    public class CustomersController : BaseController
    {
        [Needs(Permission.SeeCustomers)]
        public ActionResult Index(string search)
        {
            search = (search ?? "").Trim();
            IQueryable<Customer> customers = Db.Customers.AsNoTracking();
            if (search.Length > 0) { customers = customers.Where(c => c.Name.Contains(search) || c.Phone.Contains(search)); }
            ViewBag.Search = search;
            ViewBag.CanEdit = UserLevels.Can(CurrentUser, Permission.EditCustomers);
            return View(customers.OrderBy(c => c.Name).Take(200).ToList());
        }

        [Needs(Permission.EditCustomers)]
        public ActionResult Edit(int? id)
        {
            if (id == null) { return View(new CustomerModel { IsActive = true }); }
            var customer = Db.Customers.Find(id.Value);
            if (customer == null) { return HttpNotFound(); }
            return View(new CustomerModel
            {
                Id = customer.Id, Name = customer.Name, Phone = customer.Phone, Email = customer.Email, Address = customer.Address,
                VatTin = customer.VatTin, IsActive = customer.IsActive, RowVersion = customer.RowVersion
            });
        }

        [HttpPost, Needs(Permission.EditCustomers)]
        public ActionResult Edit(CustomerModel model)
        {
            if (!ModelState.IsValid) { return View(model); }
            Customer customer;
            if (model.Id == 0)
            {
                customer = new Customer { CreatedAt = Clock.Now };
                Db.Customers.Add(customer);
            }
            else
            {
                customer = Db.Customers.Find(model.Id);
                if (customer == null) { return HttpNotFound(); }
                Db.Entry(customer).Property(c => c.RowVersion).OriginalValue = model.RowVersion;
            }
            customer.Name = model.Name.Trim();
            customer.Phone = model.Phone;
            customer.Email = model.Email;
            customer.Address = model.Address;
            customer.VatTin = model.VatTin;
            customer.IsActive = model.IsActive;
            Db.Audit(CurrentUser.Id, model.Id == 0 ? "customer.create" : "customer.edit", customer.Name);
            try { Db.SaveChanges(); }
            catch (DbUpdateConcurrencyException)
            {
                ModelState.AddModelError("", "Someone else just changed this customer. Open it again and repeat your change.");
                return View(model);
            }
            return RedirectToAction("Index");
        }
    }
}
