using System;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Keeps the draft store in step with the cart. A draft problem is logged and reported,
    /// never thrown: it must not stop start-up or a sale.
    /// </summary>
    public sealed class DraftRecorder
    {
        private readonly ICartStateService _cart;
        private readonly IDraftRepository  _drafts;
        private readonly ILogger           _logger;

        public DraftRecorder(ICartStateService cart, IDraftRepository drafts, ILogger logger = null)
        {
            _cart   = cart   ?? throw new ArgumentNullException("cart");
            _drafts = drafts ?? throw new ArgumentNullException("drafts");
            _logger = logger ?? new NullLogger();
            _cart.Mutated += (s, e) => Record();
        }

        /// <summary>True from a failed write until the next one that works.</summary>
        public bool IsFailing { get; private set; }

        /// <summary>Raised when <see cref="IsFailing"/> changes.</summary>
        public event EventHandler FailingChanged;

        /// <summary>Saves the cart as it is now; an empty cart removes the draft.</summary>
        public void Record()
        {
            if (_cart.Lines.Count == 0) Clear();
            else Write(() => _drafts.Save(_cart.Lines));
        }

        /// <summary>Removes the draft.</summary>
        public void Clear() => Write(() => _drafts.Clear());

        /// <summary>Reads the draft; a store that cannot be read is reported like a damaged draft.</summary>
        public DraftLoad Load()
        {
            try
            {
                return _drafts.Load();
            }
            catch (Exception ex)
            {
                _logger.Error("The unfinished order could not be read", ex);
                return new DraftLoad { WasRejected = true, RejectReason = "It could not be read: " + ex.Message };
            }
        }

        private void Write(Action write)
        {
            try
            {
                write();
                SetFailing(false);
            }
            catch (Exception ex)
            {
                if (!IsFailing)    // once per run of failures, not on every key press
                    _logger.Error("The unfinished order could not be saved", ex);
                SetFailing(true);
            }
        }

        private void SetFailing(bool failing)
        {
            if (IsFailing == failing) return;
            IsFailing = failing;
            FailingChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
