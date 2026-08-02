using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>Toplu satır işlemleri (mutfağa gönder, hazır işaretle, teslim işaretle) için satır kimlikleri.</summary>
    public class OrderLineIdsDto
    {
        public List<int> LineIds { get; set; } = new();
    }
}
