using System;
using System.Collections.Generic;
using System.Text;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Dtos
{
    public class OrganizationUnitDto : ExtensibleEntityDto<Guid>
    {
        public string DisplayName { get; set; } = string.Empty;

        public Guid? ParentId { get; set; }

        public string Code { get; set; } = string.Empty;

        public int MemberCount { get; set; }

        public int ChildCount { get; set; }
    }
}
