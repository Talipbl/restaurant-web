using System;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-208 - süresiz kilitli şube uyarısı (Sayımda bırakılmış bir oturum şubeyi
    /// süresiz kapatabilir; akşam servisi açılmayabilir). Otomatik iptal yok, yalnızca görünürlük.
    /// </summary>
    public class FrozenBranchWarningDto
    {
        public Guid OrganizationUnitId { get; set; }

        public string OrganizationUnitDisplayName { get; set; } = string.Empty;

        public int FrozenReason { get; set; }

        public DateTime? FrozenAt { get; set; }

        public double HoursFrozen { get; set; }

        public Guid? FrozenReferenceId { get; set; }
    }
}
