using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    /// <summary>A price from a rate card, before tax.</summary>
    public class Quote
    {
        public RateCard Card { get; set; }
        public string Zone { get; set; }
        public decimal ChargeableKg { get; set; }
        public decimal Freight { get; set; }
        public decimal Fuel { get; set; }
        public decimal Total { get { return Freight + Fuel; } }
    }

    public class RateLineInput
    {
        public string Zone { get; set; }
        public decimal? UpToKg { get; set; }
        public decimal? Price { get; set; }
        public decimal? ExtraPerKg { get; set; }
    }

    /// <summary>Rate cards, and the prices they give.</summary>
    public class PriceService
    {
        private readonly EvokesExpressContext _db;

        public PriceService(EvokesExpressContext db) { _db = db; }

        /// <param name="customerId">Null for the default price.</param>
        /// <param name="countryCode">The overseas country, for international services.</param>
        /// <param name="townId">The delivery town, for domestic services.</param>
        public Quote Quote(User user, int? customerId, string serviceCode, string countryCode, int? townId, decimal chargeableKg)
        {
            UserLevels.Demand(user, Permission.SeePrices);
            var service = _db.ServiceTypes.AsNoTracking().SingleOrDefault(s => s.Code == serviceCode);
            if (service == null) { throw new BusinessException("Choose a service."); }
            string zone;
            if (service.JobType == "D")
            {
                zone = _db.Towns.Where(t => t.Id == townId).Select(t => t.District.Zone).SingleOrDefault();
                if (zone == null) { throw new BusinessException("The delivery town is not in the list, so it has no price zone. Choose a town from the list."); }
            }
            else
            {
                var country = _db.Countries.AsNoTracking().SingleOrDefault(c => c.Code == countryCode);
                if (country == null) { throw new BusinessException("Choose the overseas country."); }
                zone = country.Zone;
                if (string.IsNullOrEmpty(zone)) { throw new BusinessException(country.Name + " has no price zone yet. Set it under Countries."); }
            }

            var cards = _db.RateCards.AsNoTracking().Include(c => c.Lines).Where(c => c.ServiceCode == serviceCode && c.IsActive);
            var card = cards.Where(c => customerId != null && c.Customers.Any(x => x.Id == customerId)).OrderByDescending(c => c.Id).FirstOrDefault() ?? cards.SingleOrDefault(c => c.IsDefault);
            if (card == null) { throw new BusinessException("There is no rate card for " + service.Name + " yet."); }
            var lines = card.Lines.Where(l => string.Equals(l.Zone, zone, StringComparison.OrdinalIgnoreCase)).OrderBy(l => l.UpToKg).ToList();
            if (lines.Count == 0) { throw new BusinessException("Rate card " + card.Name + " has no prices for zone " + zone + "."); }
            var freight = Freight(lines, chargeableKg);
            if (freight == null) { throw new BusinessException("Rate card " + card.Name + " has no price above " + lines.Last().UpToKg.ToString("0.###") + " kg for zone " + zone + "."); }
            return new Quote { Card = card, Zone = zone, ChargeableKg = chargeableKg, Freight = freight.Value, Fuel = Money(freight.Value * card.FuelPercent / 100) };
        }

        /// <summary>The first line that covers the weight, or the heaviest line plus its extra price for each kg above it. Null when there is no such price.</summary>
        public static decimal? Freight(IList<RateCardLine> linesByWeight, decimal kg)
        {
            var line = linesByWeight.FirstOrDefault(l => kg <= l.UpToKg);
            if (line != null) { return line.Price; }
            line = linesByWeight.Last();
            return line.ExtraPerKg > 0 ? Money(line.Price + (kg - line.UpToKg) * line.ExtraPerKg) : (decimal?)null;
        }

        public static decimal Money(decimal amount) { return Math.Round(amount, 2, MidpointRounding.AwayFromZero); }

        /// <summary>Adds a card when the id is 0. The lines replace the saved ones.</summary>
        public RateCard SaveCard(User user, int id, string name, string serviceCode, string currency, decimal fuelPercent, bool isDefault, bool isActive, IEnumerable<RateLineInput> lines, byte[] rowVersion)
        {
            UserLevels.Demand(user, Permission.ManageRateCards);
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 80) { throw new BusinessException("Enter a name of up to 80 letters."); }
            if (!_db.ServiceTypes.Any(s => s.Code == serviceCode)) { throw new BusinessException("Choose a service."); }
            if (!_db.Currencies.Any(c => c.Code == currency && c.IsActive)) { throw new BusinessException("Choose a currency."); }
            if (fuelPercent < 0 || fuelPercent > 200 || decimal.Round(fuelPercent, 2) != fuelPercent) { throw new BusinessException("Enter the fuel surcharge as a percentage, such as 12.5."); }
            if (isDefault && !isActive) { throw new BusinessException("The default card must be active."); }
            var prices = new List<RateCardLine>();
            foreach (var l in lines.Where(l => !string.IsNullOrWhiteSpace(l.Zone) || l.UpToKg.HasValue || l.Price.HasValue || l.ExtraPerKg.HasValue))
            {
                var zone = (l.Zone ?? "").Trim().ToUpperInvariant();
                if (!Regex.IsMatch(zone, @"\A[A-Z0-9]{1,5}\z")) { throw new BusinessException("Every price line needs a zone of up to 5 letters or digits."); }
                if (!l.UpToKg.HasValue || l.UpToKg <= 0 || l.UpToKg > 999999 || decimal.Round(l.UpToKg.Value, 3) != l.UpToKg) { throw new BusinessException("Zone " + zone + ": enter the weight as kg above zero."); }
                if (!l.Price.HasValue || !IsPrice(l.Price.Value) || !IsPrice(l.ExtraPerKg ?? 0)) { throw new BusinessException("Zone " + zone + ", up to " + l.UpToKg.Value.ToString("0.###") + " kg: enter the prices as amounts."); }
                if (prices.Any(p => p.Zone == zone && p.UpToKg == l.UpToKg)) { throw new BusinessException("Zone " + zone + " has the weight " + l.UpToKg.Value.ToString("0.###") + " kg twice."); }
                prices.Add(new RateCardLine { Zone = zone, UpToKg = l.UpToKg.Value, Price = l.Price.Value, ExtraPerKg = l.ExtraPerKg ?? 0 });
            }

            RateCard card;
            if (id == 0) { _db.RateCards.Add(card = new RateCard()); }
            else
            {
                card = _db.RateCards.Include(c => c.Lines).SingleOrDefault(c => c.Id == id);
                if (card == null) { throw new BusinessException("Rate card not found."); }
                _db.Entry(card).Property(c => c.RowVersion).OriginalValue = rowVersion ?? new byte[8];
            }
            using (var transaction = _db.Database.BeginTransaction())
            {
                try
                {
                    if (isDefault)
                    {
                        // Saved first, because a service can have only one default card at any moment.
                        foreach (var other in _db.RateCards.Where(c => c.ServiceCode == serviceCode && c.IsDefault && c.Id != id)) { other.IsDefault = false; }
                        if (id != 0) { _db.SaveChanges(); }
                    }
                    card.Name = name;
                    card.ServiceCode = serviceCode;
                    card.Currency = currency;
                    card.FuelPercent = fuelPercent;
                    card.IsDefault = isDefault;
                    card.IsActive = isActive;
                    if (id != 0) { _db.Entry(card).Property(c => c.Name).IsModified = true; }
                    _db.RateCardLines.RemoveRange(card.Lines.ToList());
                    _db.Audit(user.Id, id == 0 ? "ratecard.add" : "ratecard.edit", name + ", " + prices.Count + " prices, fuel " + fuelPercent.ToString("0.##") + "%");
                    _db.SaveChanges(); // the old lines go before the new ones, which may have the same weights
                    foreach (var p in prices) { card.Lines.Add(p); }
                    _db.SaveChanges();
                    transaction.Commit();
                }
                catch (DbUpdateConcurrencyException) { throw new BusinessException("Someone else just changed this rate card. Open it again and repeat your change."); }
                catch (DbUpdateException error) when ((error.GetBaseException() as SqlException)?.Number == 2627) { throw new BusinessException("Another rate card already has this name."); }
            }
            return card;
        }

        /// <summary>Gives a customer this card instead of the default one, or takes it away.</summary>
        public void SetCustomer(User user, int cardId, int customerId, bool uses)
        {
            UserLevels.Demand(user, Permission.ManageRateCards);
            var card = _db.RateCards.Include(c => c.Customers).SingleOrDefault(c => c.Id == cardId);
            var customer = _db.Customers.SingleOrDefault(c => c.Id == customerId && (c.IsCustomer || c.IsAgent));
            if (card == null || customer == null) { throw new BusinessException("Choose a customer."); }
            if (uses == card.Customers.Contains(customer)) { return; }
            if (uses)
            {
                var other = _db.RateCards.Where(c => c.ServiceCode == card.ServiceCode && c.IsActive && c.Id != cardId && c.Customers.Any(x => x.Id == customerId)).Select(c => c.Name).FirstOrDefault();
                if (other != null) { throw new BusinessException(customer.Name + " already uses " + other + " for this service."); }
                card.Customers.Add(customer);
            }
            else { card.Customers.Remove(customer); }
            _db.Audit(user.Id, "ratecard.customer", card.Name + (uses ? ": added " : ": removed ") + customer.Name);
            _db.SaveChanges();
        }

        private static bool IsPrice(decimal value) { return value >= 0 && value < 100000000000m && decimal.Round(value, 2) == value; }
    }
}
