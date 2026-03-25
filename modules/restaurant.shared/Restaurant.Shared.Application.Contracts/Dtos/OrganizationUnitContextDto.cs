using System;
using System.Collections.Generic;

namespace Restaurant.Shared.Samples.Dtos
{
    public class OrganizationUnitContextDto
    {
        public Guid? CurrentOrganizationUnitId { get; set; }
        public List<Guid> AccessibleOrganizationUnitIds { get; set; } = new();
    }
}
