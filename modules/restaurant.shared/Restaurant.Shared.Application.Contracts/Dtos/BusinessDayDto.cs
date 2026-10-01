using System;

namespace Restaurant.Shared.Dtos
{
    public class BusinessDayDto
    {
        public Guid Id { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public DateOnly BusinessDate { get; set; }

        public int Status { get; set; }

        public DateTime OpenedAt { get; set; }

        public Guid OpenedByUserId { get; set; }

        public string? OpenedByUserName { get; set; }

        public DateTime? ClosedAt { get; set; }

        public Guid? ClosedByUserId { get; set; }

        public string? ClosedByUserName { get; set; }
    }
}
