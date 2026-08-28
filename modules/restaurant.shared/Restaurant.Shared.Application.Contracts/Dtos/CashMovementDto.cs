using System;

namespace Restaurant.Shared.Dtos
{
    public class CashMovementDto
    {
        public Guid Id { get; set; }

        public Guid CashSessionId { get; set; }

        public int Type { get; set; }

        public decimal Amount { get; set; }

        public string Description { get; set; } = string.Empty;

        public DateTime CreationTime { get; set; }

        public Guid? CreatorId { get; set; }
    }
}
