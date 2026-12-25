using System.Collections.Generic;
using System.Data.Entity;
using System.Linq;
using System.Web.Mvc;
using EvokesExpress.Core.Entities;
using EvokesExpress.Core.Services;
using EvokesExpress.Web.Infrastructure;
using EvokesExpress.Web.Models;

namespace EvokesExpress.Web.Controllers
{
    public class RateCardsController : BaseController
    {
        private const int BlankLines = 5;

        [Needs(Permission.ManageRateCards)]
        public ActionResult Index()
        {
            return View(Db.RateCards.AsNoTracking().Include(c => c.Service).Include(c => c.Lines).Include(c => c.Customers).OrderBy(c => c.Service.Name).ThenBy(c => c.Name).ToList());
        }

        [Needs(Permission.ManageRateCards)]
        public ActionResult Edit(int? id)
        {
            if (id == null) { return EditView(new RateCardModel { IsActive = true, Currency = "LKR" }); }
            var card = Db.RateCards.AsNoTracking().Include(c => c.Lines).SingleOrDefault(c => c.Id == id);
            if (card == null) { return HttpNotFound(); }
            var model = PropertyCopy.To(card, new RateCardModel());
            model.Lines = card.Lines.OrderBy(l => l.Zone).ThenBy(l => l.UpToKg).Select(l => PropertyCopy.To(l, new RateLineInput())).ToList();
            return EditView(model);
        }

        [HttpPost, Needs(Permission.ManageRateCards)]
        public ActionResult Edit(int? id, RateCardModel model)
        {
            model.Id = id ?? 0;
            model.Lines = model.Lines ?? new List<RateLineInput>();
            if (!ModelState.IsValid) { return EditView(model); }
            try
            {
                var card = new PriceService(Db).SaveCard(CurrentUser, model.Id, model.Name, model.ServiceCode, model.Currency, model.FuelPercent, model.IsDefault, model.IsActive, model.Lines, model.RowVersion);
                TempData["Notice"] = "Saved.";
                return RedirectToAction("Edit", new { id = card.Id });
            }
            catch (BusinessException error)
            {
                ModelState.AddModelError("", error.Message);
                return EditView(model);
            }
        }

        [HttpPost, Needs(Permission.ManageRateCards)]
        public ActionResult SetCustomer(int id, int? customerId, bool uses)
        {
            try { new PriceService(Db).SetCustomer(CurrentUser, id, customerId ?? 0, uses); }
            catch (BusinessException error) { return Message(400, "Not changed", error.Message); }
            return RedirectToAction("Edit", new { id });
        }

        /// <summary>Prices a shipment without booking it.</summary>
        [Needs(Permission.SeePrices)]
        public ActionResult Quote(QuoteModel model)
        {
            if (!string.IsNullOrEmpty(model.ServiceCode) && ModelState.IsValid)
            {
                try
                {
                    var service = Db.ServiceTypes.AsNoTracking().SingleOrDefault(s => s.Code == model.ServiceCode);
                    if (service == null) { throw new BusinessException("Choose a service."); }
                    var package = new PackageInput { Quantity = model.Quantity ?? 1, LengthCm = model.LengthCm ?? 0, WidthCm = model.WidthCm ?? 0, HeightCm = model.HeightCm ?? 0, WeightKg = model.WeightKg ?? 0 };
                    model.Weight = WeightCalculator.Calculate(new[] { package }, service.VolumetricDivisor, service.RoundUpToKg);
                    var town = new PlaceFinder(Db).Town(model.Town);
                    model.Result = new PriceService(Db).Quote(CurrentUser, model.CustomerId, model.ServiceCode, model.Country, town == null ? (int?)null : town.Id, model.Weight.ChargeableKg);
                }
                catch (BusinessException error) { ModelState.AddModelError("", error.Message); }
            }
            model.Services = Services();
            model.Customers = Payers();
            model.Countries = Db.Countries.AsNoTracking().OrderBy(c => c.Name).ToList().Select(c => new SelectListItem { Value = c.Code, Text = c.Name }).ToList();
            model.Towns = new PlaceFinder(Db).TownNames();
            return View(model);
        }

        private ActionResult EditView(RateCardModel model)
        {
            while (model.Lines.Count < BlankLines || !IsBlank(model.Lines[model.Lines.Count - 3])) { model.Lines.Add(new RateLineInput()); }
            model.Services = Services();
            model.Currencies = Db.Currencies.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Code).ToList().Select(c => new SelectListItem { Value = c.Code, Text = c.Code }).ToList();
            model.Zones = Db.Districts.AsNoTracking().Select(d => new { d.Zone, d.Name }).ToList()
                .Concat(Db.Countries.AsNoTracking().Where(c => c.Zone != null).Select(c => new { c.Zone, c.Name }).ToList())
                .GroupBy(x => x.Zone).OrderBy(g => g.Key).Select(g => new KeyValuePair<string, string>(g.Key, string.Join(", ", g.Select(x => x.Name).OrderBy(n => n)))).ToList();
            model.SpecialFor = Db.RateCards.AsNoTracking().Where(c => c.Id == model.Id).SelectMany(c => c.Customers).OrderBy(c => c.Name).ToList();
            model.Customers = Payers();
            return View("Edit", model);
        }

        private static bool IsBlank(RateLineInput line) { return string.IsNullOrWhiteSpace(line.Zone) && line.UpToKg == null && line.Price == null && line.ExtraPerKg == null; }

        private List<SelectListItem> Services()
        {
            return Db.ServiceTypes.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Name).ToList().Select(s => new SelectListItem { Value = s.Code, Text = s.Name }).ToList();
        }
    }
}
