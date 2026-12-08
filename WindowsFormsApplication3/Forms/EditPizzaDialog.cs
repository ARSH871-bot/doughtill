using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Forms
{
    /// <summary>
    /// Modal editor for one pizza already in the order: size, crust, toppings, quantity,
    /// with a live "Was / Now / Difference" price line. Returns state only (SelectedChoice);
    /// it never touches the cart. The caller applies the choice on OK.
    /// </summary>
    internal sealed class EditPizzaDialog : ScaledForm
    {
        private const int DefaultMaxQuantity = 20;
        private static readonly CultureInfo Nzd = new CultureInfo("en-NZ");

        private readonly decimal _originalTotal;
        private readonly Func<PizzaChoice, decimal> _priceOf;
        private readonly IReadOnlyList<string> _toppingOrder;

        internal IReadOnlyDictionary<PizzaSize, RadioButton> SizeButtons  { get; }
        internal IReadOnlyDictionary<CrustType, RadioButton> CrustButtons { get; }
        internal IReadOnlyList<CheckBox> ToppingBoxes { get; }
        internal NumericUpDown NudQuantity { get; }
        internal Label  LblPrice  { get; }
        internal Button BtnSave   { get; }
        internal Button BtnCancel { get; }

        internal decimal NewTotal        { get; private set; }
        internal decimal PriceDifference => NewTotal - _originalTotal;

        internal PizzaChoice SelectedChoice => new PizzaChoice
        {
            Size     = SizeButtons.First(kv => kv.Value.Checked).Key,
            Crust    = CrustButtons.First(kv => kv.Value.Checked).Key,
            Quantity = (int)NudQuantity.Value,
            Toppings = _toppingOrder.Where(t => ToppingBoxes.Any(b => b.Checked && b.Text == t)).ToList(),
        };

        internal EditPizzaDialog(string pizzaName, PizzaChoice current, IReadOnlyList<string> availableToppings,
                                 decimal originalTotal, Func<PizzaChoice, decimal> priceOf)
        {
            if (current == null) throw new ArgumentNullException("current");
            if (availableToppings == null) throw new ArgumentNullException("availableToppings");
            _priceOf       = priceOf ?? throw new ArgumentNullException("priceOf");
            _originalTotal = originalTotal;
            _toppingOrder  = availableToppings;

            Text            = "Edit pizza - " + (pizzaName ?? string.Empty);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox     = false;
            MinimizeBox     = false;
            StartPosition   = FormStartPosition.CenterParent;
            Font            = new Font("Segoe UI", 9.5f);

            int y = 10;

            var sizeBox = new GroupBox { Text = "Size", Location = new Point(12, y), Size = new Size(420, 52) };
            var sizes = new Dictionary<PizzaSize, RadioButton>();
            int x = 10;
            foreach (PizzaSize size in Enum.GetValues(typeof(PizzaSize)))
            {
                var rb = new RadioButton
                {
                    Text     = size == PizzaSize.ExtraLarge ? "Extra Large" : size.ToString(),
                    Location = new Point(x, 20),
                    AutoSize = true,
                    Checked  = size == current.Size,
                };
                sizes[size] = rb;
                sizeBox.Controls.Add(rb);
                x += 100;
            }
            SizeButtons = sizes;
            Controls.Add(sizeBox);
            y += 60;

            var crustBox = new GroupBox { Text = "Crust", Location = new Point(12, y), Size = new Size(420, 52) };
            var crusts = new Dictionary<CrustType, RadioButton>();
            x = 10;
            foreach (CrustType crust in Enum.GetValues(typeof(CrustType)))
            {
                var rb = new RadioButton
                {
                    Text     = crust.ToString(),
                    Location = new Point(x, 20),
                    AutoSize = true,
                    Checked  = crust == current.Crust,
                };
                crusts[crust] = rb;
                crustBox.Controls.Add(rb);
                x += 110;
            }
            CrustButtons = crusts;
            Controls.Add(crustBox);
            y += 60;

            int rows = (availableToppings.Count + 1) / 2;
            var toppingBox = new GroupBox { Text = "Toppings", Location = new Point(12, y), Size = new Size(420, 28 + rows * 24) };
            var selected = new HashSet<string>(current.Toppings ?? new List<string>());
            var boxes = new List<CheckBox>();
            for (int i = 0; i < availableToppings.Count; i++)
            {
                var cb = new CheckBox
                {
                    Text     = availableToppings[i],
                    Location = new Point(10 + (i % 2) * 205, 20 + (i / 2) * 24),
                    AutoSize = true,
                    Checked  = selected.Contains(availableToppings[i]),
                };
                boxes.Add(cb);
                toppingBox.Controls.Add(cb);
            }
            ToppingBoxes = boxes;
            Controls.Add(toppingBox);
            y += toppingBox.Height + 10;

            Controls.Add(new Label { Text = "Quantity:", Location = new Point(14, y + 3), AutoSize = true });
            int quantity = Math.Max(1, current.Quantity);
            NudQuantity = new NumericUpDown
            {
                Location = new Point(90, y),
                Width    = 70,
                Minimum  = 1,
                Maximum  = Math.Max(DefaultMaxQuantity, quantity),   // never clamp an existing quantity
                Value    = quantity,
                AccessibleName = "Pizza quantity",
            };
            Controls.Add(NudQuantity);
            y += 34;

            LblPrice = new Label
            {
                Location  = new Point(14, y),
                AutoSize  = true,
                Font      = new Font("Segoe UI", 10f, FontStyle.Bold),
            };
            Controls.Add(LblPrice);
            y += 34;

            BtnSave   = new Button { Text = "&Save",  Location = new Point(262, y), Width = 80 };
            BtnCancel = new Button { Text = "Cancel", Location = new Point(352, y), Width = 80 };
            BtnSave.Click   += (s, e) => OnSave();
            BtnCancel.Click += (s, e) => OnCancel();
            Controls.Add(BtnSave);
            Controls.Add(BtnCancel);
            AcceptButton = BtnSave;
            CancelButton = BtnCancel;
            ClientSize   = new Size(446, y + 42);

            foreach (var rb in sizes.Values.Concat(crusts.Values)) rb.CheckedChanged += (s, e) => RefreshPrice();
            foreach (var cb in boxes) cb.CheckedChanged += (s, e) => RefreshPrice();
            NudQuantity.ValueChanged += (s, e) => RefreshPrice();

            RefreshPrice();
            FinishLayout();
        }

        private void RefreshPrice()
        {
            // A radio group is briefly empty while one button unchecks before the next checks.
            if (!SizeButtons.Values.Any(r => r.Checked) || !CrustButtons.Values.Any(r => r.Checked)) return;

            NewTotal = _priceOf(SelectedChoice);
            decimal diff = PriceDifference;
            string sign = diff < 0 ? "-" : "+";
            LblPrice.Text = string.Format(
                "Was {0}   Now {1}   Difference {2}{3} (excl. GST)",
                _originalTotal.ToString("C2", Nzd),
                NewTotal.ToString("C2", Nzd),
                sign,
                Math.Abs(diff).ToString("C2", Nzd));
        }

        // Setting DialogResult ends the modal loop when shown with ShowDialog; safe on an unshown form in tests.
        private void OnSave()   => DialogResult = DialogResult.OK;
        private void OnCancel() => DialogResult = DialogResult.Cancel;
    }
}
