using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Turns cart lines into the JSON kept in the draft store, and back. Uses its own data
    /// shape so renaming a model property cannot silently change what is already on disk.
    /// </summary>
    public static class DraftSerializer
    {
        // Raise only when an older app must not read the new shape; added fields need no change.
        private const int FormatVersion = 1;

        public static string Serialize(IReadOnlyList<CartLine> lines)
        {
            if (lines == null) throw new ArgumentNullException("lines");

            var cart = new CartData { Version = FormatVersion, Lines = lines.Select(ToData).ToList() };
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(CartData)).WriteObject(stream, cart);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        /// <summary>
        /// Returns false with a reason, never an exception, for text that is not a usable cart.
        /// </summary>
        public static bool TryDeserialize(string json, out List<CartLine> lines, out string error)
        {
            lines = new List<CartLine>();
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "The saved order is empty.";
                return false;
            }

            try
            {
                CartData cart;
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    cart = (CartData)new DataContractJsonSerializer(typeof(CartData)).ReadObject(stream);

                error = Validate(cart);
                if (error != null) return false;

                lines = cart.Lines.Select(ToLine).ToList();
                return true;
            }
            catch (Exception ex)   // the serializer throws several unrelated types for bad input
            {
                error = "The saved order is damaged: " + ex.Message;
                return false;
            }
        }

        private static string Validate(CartData cart)
        {
            if (cart == null || cart.Lines == null)
                return "The saved order is damaged: it has no list of items.";
            if (cart.Version != FormatVersion)
                return "The saved order was written by a different version of Pizza Express.";

            foreach (var line in cart.Lines)
            {
                if (line == null || line.Quantity < 1 || line.UnitPrice < 0m)
                    return "The saved order has an item with a missing quantity or price.";
                if (line.Size.HasValue && !Enum.IsDefined(typeof(PizzaSize), line.Size.Value))
                    return "The saved order has a pizza size this version does not know.";
                if (line.Crust.HasValue && !Enum.IsDefined(typeof(CrustType), line.Crust.Value))
                    return "The saved order has a crust this version does not know.";
            }
            return null;
        }

        private static LineData ToData(CartLine line)
        {
            return new LineData
            {
                Id           = line.Id,
                Kind         = line.Kind,
                Name         = line.Name,
                Size         = (int?)line.Size,
                Crust        = (int?)line.Crust,
                Toppings     = line.Toppings,
                Quantity     = line.Quantity,
                UnitPrice    = line.UnitPrice,
                NoteChips    = line.NoteChips,
                FreeTextNote = line.FreeTextNote,
                IsEditing    = line.IsEditing,
                GroupId      = line.GroupId,
            };
        }

        private static CartLine ToLine(LineData data)
        {
            return new CartLine
            {
                Id           = data.Id == Guid.Empty ? Guid.NewGuid() : data.Id,
                Kind         = data.Kind ?? string.Empty,
                Name         = data.Name ?? string.Empty,
                Size         = (PizzaSize?)data.Size,
                Crust        = (CrustType?)data.Crust,
                Toppings     = data.Toppings ?? new List<string>(),
                Quantity     = data.Quantity,
                UnitPrice    = data.UnitPrice,
                NoteChips    = data.NoteChips ?? new List<string>(),
                FreeTextNote = data.FreeTextNote ?? string.Empty,
                IsEditing    = data.IsEditing,
                GroupId      = data.GroupId,
            };
        }

        [DataContract]
        private sealed class CartData
        {
            [DataMember] public int            Version { get; set; }
            [DataMember] public List<LineData> Lines   { get; set; }
        }

        [DataContract]
        private sealed class LineData
        {
            [DataMember] public Guid         Id           { get; set; }
            [DataMember] public string       Kind         { get; set; }
            [DataMember] public string       Name         { get; set; }
            [DataMember] public int?         Size         { get; set; }
            [DataMember] public int?         Crust        { get; set; }
            [DataMember] public List<string> Toppings     { get; set; }
            [DataMember] public int          Quantity     { get; set; }
            [DataMember] public decimal      UnitPrice    { get; set; }
            [DataMember] public List<string> NoteChips    { get; set; }
            [DataMember] public string       FreeTextNote { get; set; }
            [DataMember] public bool         IsEditing    { get; set; }
            [DataMember] public Guid?        GroupId      { get; set; }
        }
    }
}
