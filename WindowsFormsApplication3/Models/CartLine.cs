using System;
using System.Collections.Generic;

namespace WindowsFormsApplication3.Models
{
    public sealed class CartLine
    {
        public Guid        Id           { get; set; } = Guid.NewGuid();
        public string      Kind         { get; set; } = string.Empty;
        public string      Name         { get; set; } = string.Empty;
        public PizzaSize?  Size         { get; set; }
        public CrustType?  Crust        { get; set; }
        public List<string> Toppings    { get; set; } = new List<string>();
        public int         Quantity     { get; set; } = 1;
        public decimal     UnitPrice    { get; set; }
        public List<string> NoteChips   { get; set; } = new List<string>();
        public string      FreeTextNote { get; set; } = string.Empty;
        public bool        IsEditing    { get; set; }
        public Guid?       GroupId      { get; set; }   // null for standalone/non-pizza lines (in-memory only)

        public decimal LineTotal =>
            Math.Round(UnitPrice * Math.Max(Quantity, 1), 2, MidpointRounding.AwayFromZero);
    }
}
