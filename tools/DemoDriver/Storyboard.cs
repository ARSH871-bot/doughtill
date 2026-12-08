using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DemoDriver
{
    /// <summary>One pipe table of a storyboard section: the header cells and the data rows.</summary>
    internal sealed class MdTable
    {
        public string Section;
        public string[] Headers;
        public List<string[]> Rows = new List<string[]>();

        public bool HeaderIs(params string[] expected)
        {
            if (Headers.Length < expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
                if (!string.Equals(Headers[i], expected[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
    }

    internal sealed class NarrationLine
    {
        public string Id;
        public int Scene;
        public string Text;
    }

    internal sealed class SceneInfo
    {
        public int Scene;
        public string Title;
        public double Seconds;
    }

    internal sealed class CardLine
    {
        public string Card;
        public int Line;
        public string Text;
    }

    internal sealed class MainStep
    {
        public string Step;
        public int Scene;
        public string Action;
        public string Target;
        public string Value;
    }

    internal sealed class SeedPizza
    {
        public string Size;
        public string Crust;
        public int Quantity;
        public List<string> Toppings = new List<string>();
    }

    internal sealed class SeedDrink
    {
        public string Name;
        public int Quantity;
    }

    /// <summary>One seed order of the Seed table, with its Items cell parsed.</summary>
    internal sealed class SeedOrder
    {
        public int Number;
        public string Type;
        public string FirstName;
        public string LastName;
        public string Phone;
        public string Street;
        public string City;
        public string Region;
        public string Postal;
        public List<SeedPizza> Pizzas = new List<SeedPizza>();
        public List<SeedDrink> Drinks = new List<SeedDrink>();
        public List<string> Sides = new List<string>();
        public string PaymentMethod;
        public decimal AmountPaid;
        public string PaymentReference; // null when "-"
        public string Promo;            // null when "-"
        public string Notes;
        public decimal? ExpectedTotal;  // from "total $X" in Notes
        public string RawItems;
    }

    /// <summary>
    /// The parsed storyboard (docs/demo/storyboard.md). Pipe tables are located by section and read by header,
    /// never by position. Cells may contain "\|" for a literal pipe.
    /// </summary>
    internal sealed class Storyboard
    {
        public Dictionary<string, string> Look = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<SceneInfo> Scenes = new List<SceneInfo>();
        public List<CardLine> Cards = new List<CardLine>();
        public List<NarrationLine> Narration = new List<NarrationLine>();
        public List<SeedOrder> SeedOrders = new List<SeedOrder>();
        public Dictionary<string, string> SeedSettings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<MainStep> MainOrder = new List<MainStep>();
        public Dictionary<string, string> Expected = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Every Expected key the recorded pass reads; a missing one is a load error, not a skipped assertion.</summary>
        public static readonly string[] RecordPassExpectedKeys = RecordPass.ExpectedKeys;

        public string Brand { get { return Look["brand"]; } }

        public NarrationLine Line(string id)
        {
            NarrationLine l = Narration.FirstOrDefault(n => n.Id == id);
            if (l == null) throw new DriverFailure("Narration line '" + id + "' is not in the storyboard.");
            return l;
        }

        public string Expect(string key)
        {
            string v;
            if (!Expected.TryGetValue(key, out v)) throw new DriverFailure("Expected key '" + key + "' is not in the storyboard.");
            return v;
        }

        // ---------------------------------------------------------------- loading

        public static Storyboard Load(string path)
        {
            if (!File.Exists(path)) throw new UsageException("Storyboard not found: " + path);
            string text = File.ReadAllText(path, Encoding.UTF8);
            return Parse(text);
        }

        public static Storyboard Parse(string text)
        {
            var errors = new List<string>();
            string[] lines = text.Replace("\r\n", "\n").Split('\n');

            // ASCII only.
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (char c in lines[i])
                {
                    if (c > 126 || (c < 32 && c != '\t'))
                    {
                        errors.Add("line " + (i + 1) + ": non-ASCII character U+" + ((int)c).ToString("X4"));
                        break;
                    }
                }
            }

            List<MdTable> tables = ReadTables(lines, errors);
            var sb = new Storyboard();

            foreach (MdTable t in tables.Where(x => x.Section == "Look" && x.HeaderIs("Key", "Value")))
                foreach (string[] r in t.Rows) sb.Look[r[0]] = r[1];

            foreach (MdTable t in tables.Where(x => x.Section == "Scenes" && x.HeaderIs("Scene", "Title", "Seconds")))
                foreach (string[] r in t.Rows)
                    sb.Scenes.Add(new SceneInfo { Scene = ToInt(r[0], errors, "Scenes"), Title = r[1], Seconds = ToDouble(r[2], errors, "Scenes") });

            foreach (MdTable t in tables.Where(x => x.Section == "Cards" && x.HeaderIs("Card", "Line", "Text")))
                foreach (string[] r in t.Rows)
                    sb.Cards.Add(new CardLine { Card = r[0], Line = ToInt(r[1], errors, "Cards"), Text = r[2] });

            foreach (MdTable t in tables.Where(x => x.Section == "Narration" && x.HeaderIs("ID", "Scene", "Text")))
                foreach (string[] r in t.Rows)
                    sb.Narration.Add(new NarrationLine { Id = r[0], Scene = ToInt(r[1], errors, "Narration"), Text = r[2] });

            // The Seed section holds two tables with different headers: parse by header.
            foreach (MdTable t in tables.Where(x => x.Section == "Seed"))
            {
                if (t.HeaderIs("#", "Type", "Customer", "Phone", "Address", "Items", "Payment", "Promo", "Notes"))
                {
                    foreach (string[] r in t.Rows)
                    {
                        try { sb.SeedOrders.Add(ParseSeedOrder(r)); }
                        catch (Exception ex) { errors.Add("Seed order '" + r[0] + "': " + ex.Message); }
                    }
                }
                else if (t.HeaderIs("Key", "Value"))
                {
                    foreach (string[] r in t.Rows) sb.SeedSettings[r[0]] = r[1];
                }
            }

            foreach (MdTable t in tables.Where(x => x.Section == "Main order" && x.HeaderIs("Step", "Scene", "Action", "Target", "Value")))
                foreach (string[] r in t.Rows)
                    sb.MainOrder.Add(new MainStep { Step = r[0], Scene = ToInt(r[1], errors, "Main order"), Action = r[2], Target = r[3], Value = r[4] });

            foreach (MdTable t in tables.Where(x => x.Section == "Expected" && x.HeaderIs("Key", "Value")))
                foreach (string[] r in t.Rows)
                {
                    if (sb.Expected.ContainsKey(r[0])) errors.Add("Expected: duplicate key '" + r[0] + "'");
                    sb.Expected[r[0]] = r[1];
                }

            sb.Validate(errors);
            if (errors.Count > 0)
                throw new UsageException("Storyboard is invalid:\r\n  - " + string.Join("\r\n  - ", errors.Take(30)) +
                                         (errors.Count > 30 ? "\r\n  ... and " + (errors.Count - 30) + " more" : string.Empty));
            return sb;
        }

        private void Validate(List<string> errors)
        {
            foreach (string key in new[] { "brand", "band", "font" })
                if (!Look.ContainsKey(key)) errors.Add("Look: key '" + key + "' is missing");
            if (Look.ContainsKey("brand") && !Regex.IsMatch(Look["brand"], "^#[0-9A-Fa-f]{6}$")) errors.Add("Look: brand must be #RRGGBB");
            if (Look.ContainsKey("band") && !Regex.IsMatch(Look["band"], "^#[0-9A-Fa-f]{6}$")) errors.Add("Look: band must be #RRGGBB");

            if (Narration.Count == 0) errors.Add("Narration: no lines found");
            foreach (var dup in Narration.GroupBy(n => n.Id).Where(g => g.Count() > 1))
                errors.Add("Narration: duplicate ID '" + dup.Key + "'");
            foreach (NarrationLine n in Narration)
            {
                if (!Regex.IsMatch(n.Id, @"^s\d+-\d+$")) errors.Add("Narration: ID '" + n.Id + "' is not of the form s<scene>-<nn>");
                if (n.Scene < 0 || n.Scene > 10) errors.Add("Narration " + n.Id + ": scene " + n.Scene + " is outside 0-10");
                if (n.Text.Length > 100) errors.Add("Narration " + n.Id + ": text is " + n.Text.Length + " characters (limit 100)");
                if (string.IsNullOrWhiteSpace(n.Text)) errors.Add("Narration " + n.Id + ": empty text");
            }

            if (SeedOrders.Count < 6 || SeedOrders.Count > 8) errors.Add("Seed: expected 6-8 orders, found " + SeedOrders.Count);
            foreach (string key in new[] { "ShopName", "ShopAddress", "ShopPhone", "GstNumber", "StaffPin", "CashFloat" })
                if (!SeedSettings.ContainsKey(key)) errors.Add("Seed: setting '" + key + "' is missing");

            // A required table that is empty or missing must fail the run, not silently skip its steps or assertions.
            if (Look.Count == 0) errors.Add("Look: table is missing or empty");
            if (Scenes.Count == 0) errors.Add("Scenes: table is missing or empty");
            for (int sc = 0; sc <= 10; sc++)
                if (Scenes.Count > 0 && Scenes.All(x => x.Scene != sc)) errors.Add("Scenes: scene " + sc + " is missing");
            if (Cards.Count == 0) errors.Add("Cards: table is missing or empty");
            if (MainOrder.Count == 0) errors.Add("Main order: table is missing or empty");
            if (Expected.Count == 0) errors.Add("Expected: no keys found");
            foreach (var kv in Expected.Where(k => string.IsNullOrWhiteSpace(k.Value)))
                errors.Add("Expected: key '" + kv.Key + "' has an empty value");
            foreach (string key in RecordPassExpectedKeys)
                if (!Expected.ContainsKey(key)) errors.Add("Expected: key '" + key + "' (used by the recorded pass) is missing");
            foreach (SceneInfo sc in Scenes)
                if (sc.Seconds <= 0) errors.Add("Scenes: scene " + sc.Scene + " has no positive Seconds value");
            foreach (MainStep step in MainOrder.Where(s => s.Action == "assert"))
            {
                foreach (string key in step.Value.Split(',').Select(k => k.Trim()).Where(k => k.Length > 0))
                    if (!Expected.ContainsKey(key))
                        errors.Add("Main order step " + step.Step + ": Expected key '" + key + "' is not defined");
            }
        }

        // ---------------------------------------------------------------- table reader

        internal static List<MdTable> ReadTables(string[] lines, List<string> errors)
        {
            var tables = new List<MdTable>();
            string section = string.Empty;
            MdTable current = null;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd();
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    section = line.Substring(3).Trim();
                    int paren = section.IndexOf(" (", StringComparison.Ordinal);
                    if (paren > 0) section = section.Substring(0, paren); // "Notes (spec items ...)"
                    current = null;
                    continue;
                }

                if (!line.StartsWith("|", StringComparison.Ordinal))
                {
                    current = null;
                    continue;
                }

                string[] cells = SplitRow(line);
                if (current == null)
                {
                    current = new MdTable { Section = section, Headers = cells };
                    tables.Add(current);
                    // The separator row follows; skip it.
                    if (i + 1 < lines.Length && Regex.IsMatch(lines[i + 1].Trim(), @"^\|[\s:\-|]+\|?$")) i++;
                    continue;
                }

                if (cells.Length > current.Headers.Length)
                {
                    errors.Add("line " + (i + 1) + ": table '" + current.Section + "' has " + cells.Length + " cells but " + current.Headers.Length +
                               " columns (an unescaped '|' in a cell?)");
                    continue;
                }

                if (cells.Length < current.Headers.Length)
                {
                    // Pad short rows rather than crash; validation catches missing keys.
                    Array.Resize(ref cells, current.Headers.Length);
                    for (int c = 0; c < cells.Length; c++) if (cells[c] == null) cells[c] = string.Empty;
                }
                current.Rows.Add(cells);
            }
            return tables;
        }

        /// <summary>Splits a markdown table row on unescaped pipes; "\|" becomes a literal pipe.</summary>
        internal static string[] SplitRow(string line)
        {
            string s = line.Trim();
            if (s.StartsWith("|", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.EndsWith("|", StringComparison.Ordinal) && !s.EndsWith("\\|", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);

            var cells = new List<string>();
            var cur = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length && s[i + 1] == '|')
                {
                    cur.Append('|');
                    i++;
                }
                else if (c == '|')
                {
                    cells.Add(cur.ToString().Trim());
                    cur.Clear();
                }
                else
                {
                    cur.Append(c);
                }
            }
            cells.Add(cur.ToString().Trim());
            return cells.ToArray();
        }

        private static int ToInt(string s, List<string> errors, string section)
        {
            int v;
            if (!int.TryParse(s, out v)) { errors.Add(section + ": '" + s + "' is not a number"); return 0; }
            return v;
        }

        private static double ToDouble(string s, List<string> errors, string section)
        {
            double v;
            if (!double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
            {
                errors.Add(section + ": '" + s + "' is not a number");
                return 0;
            }
            return v;
        }

        // ---------------------------------------------------------------- seed orders

        private static SeedOrder ParseSeedOrder(string[] r)
        {
            var o = new SeedOrder();
            o.Number = int.Parse(r[0]);
            o.Type = r[1];

            string customer = r[2].Trim();
            int sp = customer.IndexOf(' ');
            if (sp <= 0 || sp == customer.Length - 1) throw new FormatException("customer '" + customer + "' needs a first and a last name");
            o.FirstName = customer.Substring(0, sp);
            o.LastName = customer.Substring(sp + 1).Trim();

            o.Phone = r[3].Trim();
            if (!Regex.IsMatch(o.Phone, @"^\+?\d{7,15}$")) throw new FormatException("phone '" + o.Phone + "' must be 7-15 digits, no spaces");

            string[] addr = r[4].Split(';').Select(p => p.Trim()).ToArray();
            if (addr.Length != 4) throw new FormatException("address needs 'street; city; region; postal'");
            o.Street = addr[0]; o.City = addr[1]; o.Region = addr[2]; o.Postal = addr[3];

            o.RawItems = r[5];
            foreach (Match m in Regex.Matches(r[5], @"(pizza|drink|side)\(([^)]*)\)"))
            {
                string kind = m.Groups[1].Value;
                string[] parts = m.Groups[2].Value.Split(',').Select(p => p.Trim()).ToArray();
                if (kind == "pizza")
                {
                    if (parts.Length != 4) throw new FormatException("pizza needs (Size,Crust,Qty,Toppings)");
                    var p = new SeedPizza { Size = parts[0], Crust = parts[1], Quantity = int.Parse(parts[2]) };
                    if (parts[3] != "-")
                        p.Toppings.AddRange(parts[3].Split('+').Select(t => t.Trim()).Where(t => t.Length > 0));
                    o.Pizzas.Add(p);
                }
                else if (kind == "drink")
                {
                    if (parts.Length != 2) throw new FormatException("drink needs (Name,Qty)");
                    o.Drinks.Add(new SeedDrink { Name = parts[0], Quantity = int.Parse(parts[1]) });
                }
                else
                {
                    o.Sides.Add(parts[0]);
                }
            }
            if (o.Pizzas.Count == 0 && o.Drinks.Count == 0 && o.Sides.Count == 0) throw new FormatException("no items parsed from '" + r[5] + "'");

            string[] pay = r[6].Split(';').Select(p => p.Trim()).ToArray();
            if (pay.Length != 3) throw new FormatException("payment needs 'Method; amount; reference'");
            o.PaymentMethod = pay[0];
            decimal paid;
            if (!decimal.TryParse(pay[1], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out paid))
                throw new FormatException("amount paid '" + pay[1] + "' is not a number");
            o.AmountPaid = paid;
            o.PaymentReference = pay[2] == "-" ? null : pay[2];
            o.Promo = r[7].Trim() == "-" ? null : r[7].Trim();
            o.Notes = r[8];

            Match tm = Regex.Match(r[8], @"total \$(\d+\.\d\d)");
            if (tm.Success)
                o.ExpectedTotal = decimal.Parse(tm.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            return o;
        }
    }
}
