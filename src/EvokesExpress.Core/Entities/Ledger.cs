using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace EvokesExpress.Core.Entities
{
    public class Account
    {
        [Key] public string Code { get; set; }
        public string Name { get; set; }
        /// <summary>Asset, Liability, Equity, Income or Expense.</summary>
        public string Type { get; set; }
        /// <summary>The heading on reports.</summary>
        public string GroupName { get; set; }
        public bool IsCashOrBank { get; set; }
        public bool IsActive { get; set; }
    }

    /// <summary>A balanced entry in the books, in rupees. The database refuses any change to one.</summary>
    public class Journal
    {
        public Journal() { Lines = new List<JournalLine>(); }

        public int Id { get; set; }
        public string Number { get; set; }
        public DateTime PostedOn { get; set; }
        /// <summary>Manual, or the kind of document that posted it.</summary>
        public string Kind { get; set; }
        public int? DocumentId { get; set; }
        public string Document { get; set; }
        public string Details { get; set; }
        public int? ReversesId { get; set; }
        [ForeignKey("ReversesId")] public virtual Journal Reverses { get; set; }
        public int CreatedById { get; set; }
        public virtual User CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; }
        public virtual ICollection<JournalLine> Lines { get; set; }
    }

    public class JournalLine
    {
        public int Id { get; set; }
        public int JournalId { get; set; }
        public virtual Journal Journal { get; set; }
        public string AccountCode { get; set; }
        [ForeignKey("AccountCode")] public virtual Account Account { get; set; }
        public string Details { get; set; }
        public int? CustomerId { get; set; }
        public virtual Customer Customer { get; set; }
        /// <summary>The staff member, for cash advances.</summary>
        public int? UserId { get; set; }
        public virtual User User { get; set; }
        public int? JobId { get; set; }
        public virtual Job Job { get; set; }
        public decimal Debit { get; set; }
        public decimal Credit { get; set; }
    }
}
