using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Order.Dtos;

public class TransferOrderOwnershipDto
{
    /// <summary>Hedef OrganizationUnit şubesi. Buluta dönüş yalnız başarılı sync ile yapılır.</summary>
    public Guid TargetOrganizationUnitId { get; set; }

    public long ExpectedOwnershipVersion { get; set; }

    [Required]
    [StringLength(OrderConsts.MaxOwnershipTransferReasonLength)]
    public string Reason { get; set; } = string.Empty;
}
