using System;
using WindowsFormsApplication3.Models;

namespace WindowsFormsApplication3.Services
{
    /// <summary>
    /// Creates a persistent order record, saves it, and returns the generated receipt text.
    /// </summary>
    public sealed class OrderSubmissionService : IOrderSubmissionService
    {
        private readonly IOrderRepository _repo;
        private readonly IReceiptWriter _receiptWriter;

        public OrderSubmissionService(IOrderRepository repo, IReceiptWriter receiptWriter)
        {
            _repo = repo ?? throw new ArgumentNullException("repo");
            _receiptWriter = receiptWriter ?? throw new ArgumentNullException("receiptWriter");
        }

        public SubmittedOrder Submit(Order order)
        {
            if (order == null) throw new ArgumentNullException("order");

            var record = OrderRecordMapper.ToRecord(order, OrderRecordMapper.NewUniqueId(_repo.Exists));
            _repo.Save(record);
            order.OrderId = record.Id;

            return new SubmittedOrder
            {
                Record = record,
                ReceiptText = _receiptWriter.Build(order),
            };
        }
    }
}
